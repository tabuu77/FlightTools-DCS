using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace FlightTools.Telemetry;

public sealed class SystemSample
{
    public double CpuTotal;                       // 0 to 100
    public double[] Cores = Array.Empty<double>(); // one value per logical processor, 0 to 100
    public double RamUsedGb, RamTotalGb;
}

public sealed class GpuSample
{
    public string Name = "";
    public double Util;                           // 0 to 100
    public double VramUsedGb, VramTotalGb;
    public double TempC;
}

public sealed class DcsSample
{
    public bool Running;
    public int Pid;
    public double MachinePercent;                 // DCS's share of the whole CPU, 0 to 100
    public double CoresWorth;                     // the same figure as "this many cores' worth of work"
    public double WorkingSetGb;
    public string Priority = "";
    public string Affinity = "";
}

// Read-only readings of the PC. Nothing is changed and nothing leaves the machine. All of it is built into Windows
// and .NET (no extra libraries): processor times and memory through two Windows calls, DCS through its process,
// and the graphics card through NVIDIA's own nvidia-smi tool, if the driver installed it.
public sealed class SystemStats
{
    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returned);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    private const int ProcessorPerformanceInfo = 8;     // SystemProcessorPerformanceInformation
    private const int RecordSize = 48;                  // bytes per logical processor on 64-bit Windows

    private readonly int _count = Environment.ProcessorCount;
    private long[]? _prevIdle, _prevBusy;

    private int _dcsPid;
    private TimeSpan _dcsPrevCpu;
    private DateTime _dcsPrevAt;

    public SystemSample ReadSystem()
    {
        var s = new SystemSample { Cores = new double[_count] };

        var buffer = Marshal.AllocHGlobal(RecordSize * _count);
        try
        {
            if (NtQuerySystemInformation(ProcessorPerformanceInfo, buffer, RecordSize * _count, out _) == 0)
            {
                var idle = new long[_count];
                var busy = new long[_count];
                for (int i = 0; i < _count; i++)
                {
                    long idleTime = Marshal.ReadInt64(buffer, i * RecordSize);
                    long kernel = Marshal.ReadInt64(buffer, i * RecordSize + 8);   // includes idle time
                    long user = Marshal.ReadInt64(buffer, i * RecordSize + 16);
                    idle[i] = idleTime;
                    busy[i] = kernel + user - idleTime;
                }
                if (_prevIdle != null && _prevBusy != null)
                {
                    double totalBusy = 0, totalAll = 0;
                    for (int i = 0; i < _count; i++)
                    {
                        double dIdle = idle[i] - _prevIdle[i], dBusy = busy[i] - _prevBusy[i];
                        double all = dIdle + dBusy;
                        s.Cores[i] = all > 0 ? 100 * dBusy / all : 0;
                        totalBusy += dBusy;
                        totalAll += all;
                    }
                    s.CpuTotal = totalAll > 0 ? 100 * totalBusy / totalAll : 0;
                }
                _prevIdle = idle;
                _prevBusy = busy;
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }

        var mem = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            s.RamTotalGb = mem.TotalPhys / 1073741824.0;
            s.RamUsedGb = (mem.TotalPhys - mem.AvailPhys) / 1073741824.0;
        }
        return s;
    }

    public DcsSample ReadDcs()
    {
        var d = new DcsSample();
        try
        {
            var p = Process.GetProcessesByName("DCS").FirstOrDefault();
            if (p == null) { _dcsPid = 0; return d; }

            d.Running = true;
            d.Pid = p.Id;
            d.WorkingSetGb = p.WorkingSet64 / 1073741824.0;
            d.Priority = p.PriorityClass.ToString();
            d.Affinity = DescribeAffinity((ulong)(long)p.ProcessorAffinity);

            var cpu = p.TotalProcessorTime;
            var now = DateTime.UtcNow;
            if (_dcsPid == p.Id && now > _dcsPrevAt)
            {
                double cores = (cpu - _dcsPrevCpu).TotalSeconds / (now - _dcsPrevAt).TotalSeconds;
                d.CoresWorth = Math.Max(0, cores);
                d.MachinePercent = Math.Min(100, 100 * cores / _count);
            }
            _dcsPid = p.Id;
            _dcsPrevCpu = cpu;
            _dcsPrevAt = now;
        }
        catch (Exception)
        {
            // A process we may not read (for example it just closed): report "not running" instead of failing.
        }
        return d;
    }

    private string DescribeAffinity(ulong mask)
    {
        int on = 0;
        for (int i = 0; i < 64; i++) if ((mask >> i & 1) != 0) on++;
        if (on >= _count) return $"all {_count} threads";
        // Show it as ranges, for example "threads 0-11".
        var parts = new List<string>();
        int start = -1;
        for (int i = 0; i <= _count; i++)
        {
            bool set = i < _count && (mask >> i & 1) != 0;
            if (set && start < 0) start = i;
            if (!set && start >= 0) { parts.Add(start == i - 1 ? $"{start}" : $"{start}-{i - 1}"); start = -1; }
        }
        return "threads " + string.Join(", ", parts);
    }

    // The graphics card, by asking NVIDIA's own nvidia-smi tool. Returns null when the tool is missing or fails.
    public GpuSample? ReadGpu()
    {
        try
        {
            var exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (!File.Exists(exe)) return null;

            var psi = new ProcessStartInfo(exe, "--query-gpu=name,utilization.gpu,memory.used,memory.total,temperature.gpu --format=csv,noheader,nounits")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            using var proc = Process.Start(psi);
            if (proc == null) return null;
            var line = proc.StandardOutput.ReadLine();
            if (!proc.WaitForExit(3000)) { proc.Kill(); return null; }
            if (line == null) return null;

            var f = line.Split(',').Select(x => x.Trim()).ToArray();
            if (f.Length < 5) return null;
            double Num(string t) => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
            return new GpuSample
            {
                Name = f[0],
                Util = Num(f[1]),
                VramUsedGb = Num(f[2]) / 1024.0,
                VramTotalGb = Num(f[3]) / 1024.0,
                TempC = Num(f[4]),
            };
        }
        catch (Exception)
        {
            return null;
        }
    }
}
