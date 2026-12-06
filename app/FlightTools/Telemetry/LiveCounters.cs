using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace FlightTools.Telemetry;

public sealed class IoSample
{
    public double CpuMhz;                       // effective clock across all cores (boost included), 0 if unknown
    public double DiskReadMBs, DiskWriteMBs;    // all drives together, megabytes a second
    public double DiskBusyPct;                  // the busiest a drive was, 0 to 100
    public double NetDownMbps, NetUpMbps;       // all network adapters together, megabits a second
}

// Disk, network and CPU clock readings from Windows' own performance counters (PDH) and the network adapter
// totals. Read-only, no admin rights, nothing leaves the PC. Call Read about once a second: rates are worked
// out from the change since the last call.
public sealed class LiveCounters : IDisposable
{
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern int PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
    [DllImport("pdh.dll")] private static extern int PdhCloseQuery(IntPtr query);

    [StructLayout(LayoutKind.Explicit)]
    private struct CounterValue { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Double; }

    private const uint FormatDouble = 0x200, NoCap100 = 0x8000;

    private IntPtr _query;
    private IntPtr _read, _write, _idle, _freq, _perf;
    private long _prevDown = -1, _prevUp = -1;
    private DateTime _prevNetAt;

    public LiveCounters()
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) { _query = IntPtr.Zero; return; }
        _read = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
        _write = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        _idle = Add(@"\PhysicalDisk(*)\% Idle Time");
        _freq = Add(@"\Processor Information(_Total)\Processor Frequency");
        _perf = Add(@"\Processor Information(_Total)\% Processor Performance");
        PdhCollectQueryData(_query);   // the first collection only sets the starting point
    }

    private IntPtr Add(string path) => PdhAddEnglishCounter(_query, path, IntPtr.Zero, out var h) == 0 ? h : IntPtr.Zero;

    private static double Get(IntPtr counter, uint extra = 0) =>
        counter != IntPtr.Zero && PdhGetFormattedCounterValue(counter, FormatDouble | extra, IntPtr.Zero, out var v) == 0 && v.Status <= 1 ? v.Double : 0;

    public IoSample Read()
    {
        var s = new IoSample();
        if (_query != IntPtr.Zero && PdhCollectQueryData(_query) == 0)
        {
            s.DiskReadMBs = Get(_read) / 1048576.0;
            s.DiskWriteMBs = Get(_write) / 1048576.0;
            s.DiskBusyPct = BusiestDisk();
            double mhz = Get(_freq), perf = Get(_perf, NoCap100);
            s.CpuMhz = mhz > 0 && perf > 0 ? mhz * perf / 100 : mhz;
        }
        ReadNetwork(s);
        return s;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref int bufferSize, out int count, IntPtr buffer);

    // "% Idle Time" for each drive; the busiest one is what makes loading stutter.
    private double BusiestDisk()
    {
        if (_idle == IntPtr.Zero) return 0;
        int size = 0;
        PdhGetFormattedCounterArrayW(_idle, FormatDouble, ref size, out _, IntPtr.Zero);
        if (size <= 0) return 0;
        var buf = Marshal.AllocHGlobal(size);
        try
        {
            if (PdhGetFormattedCounterArrayW(_idle, FormatDouble, ref size, out int count, buf) != 0) return 0;
            // Each item: a name pointer, then the counter value (status, padding, double). 24 bytes on 64-bit.
            int itemSize = IntPtr.Size + 16;
            double busiest = 0;
            for (int i = 0; i < count; i++)
            {
                var item = buf + i * itemSize;
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                if (name == "_Total") continue;
                uint status = (uint)Marshal.ReadInt32(item + IntPtr.Size);
                if (status > 1) continue;
                double idle = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item + IntPtr.Size + 8));
                busiest = Math.Max(busiest, Math.Clamp(100 - idle, 0, 100));
            }
            return busiest;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    private void ReadNetwork(IoSample s)
    {
        try
        {
            long down = 0, up = 0;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var st = nic.GetIPStatistics();
                down += st.BytesReceived;
                up += st.BytesSent;
            }
            var now = DateTime.UtcNow;
            double secs = (now - _prevNetAt).TotalSeconds;
            if (_prevDown >= 0 && secs > 0.2 && down >= _prevDown && up >= _prevUp)
            {
                s.NetDownMbps = (down - _prevDown) * 8 / 1e6 / secs;
                s.NetUpMbps = (up - _prevUp) * 8 / 1e6 / secs;
            }
            _prevDown = down; _prevUp = up; _prevNetAt = now;
        }
        catch (Exception) { }
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) { PdhCloseQuery(_query); _query = IntPtr.Zero; }
    }
}
