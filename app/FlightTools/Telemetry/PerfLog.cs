using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FlightTools.Telemetry;

/// <summary>One moment of the whole PC, as one row of a performance log.</summary>
public sealed class PerfSample
{
    public DateTime Time;
    public double CpuPct, CpuMhz, RamUsedGb, RamTotalGb;
    public double GpuPct, GpuMhz, GpuMemMhz, VramUsedGb, GpuTempC, GpuPowerW, GpuFanPct;
    public double DiskReadMBs, DiskWriteMBs, DiskBusyPct, NetDownMbps, NetUpMbps;
    public double DcsCpuPct, DcsRamGb;
    public double? Fps, FrameMs, FrameP95, FrameMax;   // only while a DCS mission sends frame numbers
}

/// <summary>The columns of a log: CSV header, how to read each value from a sample, and the unit shown in replay.</summary>
public static class PerfColumns
{
    public sealed record Column(string Header, string Name, string Unit, Func<PerfSample, double?> Get, Action<PerfSample, double?> Set);

    private static Column C(string header, string name, string unit, Func<PerfSample, double?> get, Action<PerfSample, double?> set) => new(header, name, unit, get, set);

    public static readonly Column[] All =
    {
        C("cpu_pct", "CPU", "%", s => s.CpuPct, (s, v) => s.CpuPct = v ?? 0),
        C("cpu_mhz", "CPU clock", "MHz", s => s.CpuMhz, (s, v) => s.CpuMhz = v ?? 0),
        C("ram_used_gb", "Memory used", "GB", s => s.RamUsedGb, (s, v) => s.RamUsedGb = v ?? 0),
        C("ram_total_gb", "Memory total", "GB", s => s.RamTotalGb, (s, v) => s.RamTotalGb = v ?? 0),
        C("gpu_pct", "GPU", "%", s => s.GpuPct, (s, v) => s.GpuPct = v ?? 0),
        C("gpu_mhz", "GPU clock", "MHz", s => s.GpuMhz, (s, v) => s.GpuMhz = v ?? 0),
        C("gpu_mem_mhz", "GPU memory clock", "MHz", s => s.GpuMemMhz, (s, v) => s.GpuMemMhz = v ?? 0),
        C("vram_used_gb", "Video memory used", "GB", s => s.VramUsedGb, (s, v) => s.VramUsedGb = v ?? 0),
        C("gpu_temp_c", "GPU temperature", "°C", s => s.GpuTempC, (s, v) => s.GpuTempC = v ?? 0),
        C("gpu_power_w", "GPU power", "W", s => s.GpuPowerW, (s, v) => s.GpuPowerW = v ?? 0),
        C("gpu_fan_pct", "GPU fan", "%", s => s.GpuFanPct, (s, v) => s.GpuFanPct = v ?? 0),
        C("disk_read_mbs", "Disk read", "MB/s", s => s.DiskReadMBs, (s, v) => s.DiskReadMBs = v ?? 0),
        C("disk_write_mbs", "Disk write", "MB/s", s => s.DiskWriteMBs, (s, v) => s.DiskWriteMBs = v ?? 0),
        C("disk_busy_pct", "Disk busy", "%", s => s.DiskBusyPct, (s, v) => s.DiskBusyPct = v ?? 0),
        C("net_down_mbps", "Network down", "Mbit/s", s => s.NetDownMbps, (s, v) => s.NetDownMbps = v ?? 0),
        C("net_up_mbps", "Network up", "Mbit/s", s => s.NetUpMbps, (s, v) => s.NetUpMbps = v ?? 0),
        C("dcs_cpu_pct", "DCS CPU share", "%", s => s.DcsCpuPct, (s, v) => s.DcsCpuPct = v ?? 0),
        C("dcs_ram_gb", "DCS memory", "GB", s => s.DcsRamGb, (s, v) => s.DcsRamGb = v ?? 0),
        C("fps", "FPS in DCS", "", s => s.Fps, (s, v) => s.Fps = v),
        C("frame_ms", "Frame time", "ms", s => s.FrameMs, (s, v) => s.FrameMs = v),
        C("frame_p95_ms", "Frame time (95%)", "ms", s => s.FrameP95, (s, v) => s.FrameP95 = v),
        C("frame_max_ms", "Worst frame", "ms", s => s.FrameMax, (s, v) => s.FrameMax = v),
    };

    public static Column Get(string header) => All.First(c => c.Header == header);
}

/// <summary>Writes and reads performance logs: plain CSV files in Documents\Flight Tools\Performance logs.</summary>
public static class PerfLog
{
    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Flight Tools", "Performance logs");

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Header => "time," + string.Join(",", PerfColumns.All.Select(c => c.Header));

    public static string Row(PerfSample s)
    {
        var sb = new StringBuilder(s.Time.ToString("yyyy-MM-dd HH:mm:ss", Inv));
        foreach (var c in PerfColumns.All)
        {
            sb.Append(',');
            if (c.Get(s) is double v) sb.Append(v.ToString(v >= 100 ? "0" : "0.##", Inv));
        }
        return sb.ToString();
    }

    /// <summary>Saved logs, newest first.</summary>
    public static List<FileInfo> List()
    {
        try
        {
            var dir = new DirectoryInfo(Folder);
            return dir.Exists ? dir.GetFiles("*.csv").OrderByDescending(f => f.LastWriteTimeUtc).ToList() : new();
        }
        catch (Exception) { return new(); }
    }

    /// <summary>Reads a log back. Columns it does not know are skipped, so older and newer logs both open.</summary>
    public static List<PerfSample> Load(string path)
    {
        var list = new List<PerfSample>();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);   // it may still be recording
        using var reader = new StreamReader(stream);
        var header = reader.ReadLine()?.Split(',');
        if (header == null || header.Length < 2 || header[0] != "time") return list;
        var map = header.Select(h => PerfColumns.All.FirstOrDefault(c => c.Header == h.Trim())).ToArray();
        string? line;
        while ((line = reader.ReadLine()) != null && list.Count < 1_000_000)
        {
            var f = line.Split(',');
            if (f.Length == 0 || !DateTime.TryParseExact(f[0], "yyyy-MM-dd HH:mm:ss", Inv, DateTimeStyles.None, out var t)) continue;
            var s = new PerfSample { Time = t };
            for (int i = 1; i < f.Length && i < map.Length; i++)
                if (map[i] is { } col)
                    col.Set(s, double.TryParse(f[i], NumberStyles.Float, Inv, out var v) ? v : null);
            list.Add(s);
        }
        return list;
    }
}

/// <summary>The Recorder's choices, saved in %LOCALAPPDATA%\FlightTools\recorder.json.</summary>
public sealed class RecorderSettings
{
    public int IntervalSeconds { get; set; } = 1;     // 1, 5 or 10
    public int LengthMinutes { get; set; } = 0;       // 0 = until stopped
    public bool AutoWithDcs { get; set; }             // start when DCS starts, stop when it closes

    private static string File_ => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "recorder.json");

    public static RecorderSettings Load()
    {
        try { if (File.Exists(File_)) return JsonSerializer.Deserialize<RecorderSettings>(File.ReadAllText(File_)) ?? new(); }
        catch (Exception) { }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
            File.WriteAllText(File_, JsonSerializer.Serialize(this));
        }
        catch (Exception) { }
    }
}

/// <summary>An open log file being written, one row per sample. Flushed every row so a crash keeps what was recorded.</summary>
public sealed class PerfRecorder : IDisposable
{
    private readonly StreamWriter _writer;
    public string Path_ { get; }
    public DateTime Started { get; } = DateTime.Now;
    public DateTime? StopAt { get; }
    public bool FromDcs { get; }
    public int Rows { get; private set; }

    public PerfRecorder(int lengthMinutes, bool fromDcs)
    {
        Directory.CreateDirectory(PerfLog.Folder);
        Path_ = Path.Combine(PerfLog.Folder, $"Performance {Started:yyyy-MM-dd HHmmss}{(fromDcs ? " DCS" : "")}.csv");
        _writer = new StreamWriter(new FileStream(Path_, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        _writer.WriteLine(PerfLog.Header);
        StopAt = lengthMinutes > 0 ? Started.AddMinutes(lengthMinutes) : null;
        FromDcs = fromDcs;
    }

    public void Write(PerfSample s)
    {
        _writer.WriteLine(PerfLog.Row(s));
        _writer.Flush();
        Rows++;
    }

    public void Dispose() => _writer.Dispose();
}
