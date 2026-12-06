using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace FlightTools.Telemetry;

/// <summary>One card on the My PC page: a title and label/value rows.</summary>
public sealed class InfoSection
{
    public string Title { get; }
    public List<(string Label, string Value)> Rows { get; } = new();
    public InfoSection(string title) => Title = title;
    public void Add(string label, string? value) { if (!string.IsNullOrWhiteSpace(value)) Rows.Add((label, value.Trim())); }
}

// The My PC page: what is inside this computer, read the way CPU-Z does but without its kernel driver (a driver would be a
// security risk). Everything here is read-only and built into Windows:
//   * the firmware's SMBIOS table (board, BIOS, processor socket, each memory stick) via GetSystemFirmwareTable,
//   * the registry (processor name, graphics drivers, Windows version),
//   * storage queries on each drive that need no admin rights (model, NVMe/SATA, SSD or HDD, size, temperature if offered),
//   * NVIDIA's own nvidia-smi for the graphics card details.
// Serial numbers are left out on purpose, so the report is safe to paste in a forum or Discord.
// Nothing leaves the PC.
public static class SystemInfo
{
    public static List<InfoSection> Collect()
    {
        var smbios = Smbios.Read();
        var list = new List<InfoSection>();
        Try(list, () => Cpu(smbios));
        Try(list, () => Board(smbios));
        Try(list, () => Memory(smbios));
        Try(list, Graphics);
        Try(list, Storage);
        Try(list, Displays);
        Try(list, WindowsInfo);
        return list;
    }

    private static void Try(List<InfoSection> list, Func<InfoSection?> read)
    {
        try { var s = read(); if (s != null && s.Rows.Count > 0) list.Add(s); }
        catch (Exception) { /* one unreadable part never hides the rest */ }
    }

    /// <summary>The whole page as plain text, for Copy report.</summary>
    public static string AsText(IEnumerable<InfoSection> sections)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Flight Tools for DCS - My PC ({DateTime.Now:yyyy-MM-dd HH:mm})");
        foreach (var s in sections)
        {
            sb.AppendLine();
            sb.AppendLine(s.Title.ToUpperInvariant());
            foreach (var (label, value) in s.Rows) sb.AppendLine($"  {label}: {value}");
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- processor

    private static InfoSection Cpu(Smbios smbios)
    {
        var s = new InfoSection("Processor");
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        s.Add("Name", key?.GetValue("ProcessorNameString") as string);
        s.Add("Maker", (key?.GetValue("VendorIdentifier") as string) switch
        {
            "AuthenticAMD" => "AMD",
            "GenuineIntel" => "Intel",
            var v => v,
        });
        s.Add("Family / model", key?.GetValue("Identifier") as string);

        var p = smbios.Of(4).FirstOrDefault();
        if (p != null)
        {
            s.Add("Socket", p.Str(0x04));
            int cores = p.Byte(0x23), threads = p.Byte(0x25);
            if (cores == 0xFF && p.Length > 0x2B) cores = p.Word(0x2A);
            if (threads == 0xFF && p.Length > 0x2F) threads = p.Word(0x2E);
            if (cores > 0) s.Add("Cores / threads", $"{cores} / {(threads > 0 ? threads : Environment.ProcessorCount)}");
            if (p.Word(0x14) > 0) s.Add("Max clock (firmware)", $"{p.Word(0x14)} MHz");
        }
        if (!s.Rows.Any(r => r.Label == "Cores / threads"))
            s.Add("Cores / threads", $"{CpuCache.Cores()} / {Environment.ProcessorCount}");
        if (key?.GetValue("~MHz") is int mhz) s.Add("Base clock", $"{mhz} MHz");
        foreach (var line in CpuCache.Describe()) s.Add(line.Label, line.Value);
        return s;
    }

    // ---------------------------------------------------------------- motherboard and BIOS

    private static InfoSection Board(Smbios smbios)
    {
        var s = new InfoSection("Motherboard and BIOS");
        var b = smbios.Of(2).FirstOrDefault();
        if (b != null)
        {
            s.Add("Maker", b.Str(0x04));
            s.Add("Model", b.Str(0x05));
            s.Add("Revision", Clean(b.Str(0x06)));
        }
        var sys = smbios.Of(1).FirstOrDefault();
        if (sys != null && b == null)
        {
            s.Add("Maker", sys.Str(0x04));
            s.Add("Model", sys.Str(0x05));
        }
        var bios = smbios.Of(0).FirstOrDefault();
        if (bios != null)
        {
            s.Add("BIOS maker", bios.Str(0x04));
            s.Add("BIOS version", bios.Str(0x05));
            s.Add("BIOS date", Date(bios.Str(0x08)));
        }
        using var fw = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control");
        var firmware = fw?.GetValue("PEFirmwareType") is int t ? (t == 2 ? "UEFI" : t == 1 ? "Legacy BIOS" : null) : null;
        s.Add("Boot mode", firmware);
        return s;
    }

    // Firmware and drivers write dates as "06/27/2024" or "7-2-2026" (month first); show them all as 2024-06-27.
    private static string? Date(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var formats = new[] { "MM/dd/yyyy", "M/d/yyyy", "M-d-yyyy", "MM-dd-yyyy", "MM/dd/yy" };
        return DateTime.TryParseExact(text.Trim(), formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
            ? d.ToString("yyyy-MM-dd") : text.Trim();
    }

    // Board makers often leave filler text like "To be filled by O.E.M." or "Default string".
    private static string? Clean(string? v) =>
        v == null || v.Contains("O.E.M", StringComparison.OrdinalIgnoreCase) || v.Equals("Default string", StringComparison.OrdinalIgnoreCase)
        || v.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ? null : v;

    // ---------------------------------------------------------------- memory

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")] private static extern bool GetPhysicallyInstalledSystemMemory(out ulong kilobytes);

    private static InfoSection Memory(Smbios smbios)
    {
        var s = new InfoSection("Memory");
        if (GetPhysicallyInstalledSystemMemory(out var kb)) s.Add("Installed", Size(kb * 1024.0));
        var st = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref st)) s.Add("Usable by Windows", Size(st.TotalPhys));

        int slots = smbios.Of(16).Where(a => a.Byte(0x05) == 3).Sum(a => a.Word(0x0D));
        var sticks = smbios.Of(17).Select(Stick).ToList();
        var used = sticks.Where(k => k.Bytes > 0).ToList();
        if (slots == 0) slots = sticks.Count;
        if (slots > 0) s.Add("Slots used", $"{used.Count} of {slots}");
        if (used.Count > 0)
        {
            var types = used.Select(k => k.Type).Where(t => t != null).Distinct().ToList();
            if (types.Count == 1) s.Add("Type", types[0]);
            int running = used.Select(k => k.Configured).Where(v => v > 0).DefaultIfEmpty(0).Min();
            var makerRated = used.Select(k => RamTimings.Decode(k.Part)).ToList();
            var kit = makerRated.All(r => r != null) && makerRated.Select(r => (r!.Speed, r!.Timings)).Distinct().Count() == 1 ? makerRated[0] : null;
            // The firmware's "rated" speed is usually the plain JEDEC speed; an EXPO/XMP kit's real rating is in its part number.
            int rated = Math.Max(kit?.Speed ?? 0, used.Select(k => k.Rated).Where(v => v > 0).DefaultIfEmpty(0).Min());
            if (running > 0) s.Add("Running at", $"{running} MT/s" + (rated > running ? $" (sticks rated {rated} MT/s: turn on EXPO/XMP in the BIOS to get it)" : ""));
            if (used.Count >= 2 && used.Count % 2 == 0) s.Add("Channels", "Dual channel likely (even number of matching sticks)");
            if (kit != null)
                s.Add("Timings (rated by maker)", $"{kit.Timings} at {kit.Speed} MT/s, {kit.Maker}");
            else if (makerRated.All(r => r == null))
                s.Add("Timings (rated by maker)", "CL not listed for this part number");
            s.Add("Live timings", "Not shown here. For live timings, CPU-Z or HWiNFO are the tools to use");
        }
        foreach (var k in used)
        {
            var where = string.Join(" ", new[] { k.Bank, k.Slot }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var what = string.Join(", ", new[]
            {
                Size(k.Bytes),
                k.Type,
                k.Rated > 0 ? $"{k.Rated} MT/s" : null,
                Clean(k.Maker) ?? RamTimings.Decode(k.Part)?.Maker,
                Clean(k.Part),
                RamTimings.Decode(k.Part)?.Timings,
                k.VoltsMv > 0 ? $"{k.VoltsMv / 1000.0:0.00} V" : null,
                k.Form,
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
            s.Add(string.IsNullOrWhiteSpace(where) ? "Stick" : where, what);
        }
        return s;
    }

    private sealed record StickInfo(double Bytes, string? Type, int Rated, int Configured, string? Maker, string? Part, string? Slot, string? Bank, int VoltsMv, string? Form);

    private static StickInfo Stick(Smbios.Entry e)
    {
        double bytes = 0;
        int size = e.Word(0x0C);
        if (size == 0x7FFF && e.Length >= 0x20) bytes = e.DWord(0x1C) * 1048576.0;
        else if (size != 0 && size != 0xFFFF) bytes = (size & 0x8000) != 0 ? (size & 0x7FFF) * 1024.0 : size * 1048576.0;
        string? type = e.Byte(0x12) switch
        {
            0x18 => "DDR3", 0x1A => "DDR4", 0x1B => "LPDDR", 0x1C => "LPDDR2", 0x1D => "LPDDR3",
            0x1E => "LPDDR4", 0x22 => "DDR5", 0x23 => "LPDDR5", _ => null,
        };
        int rated = e.Length > 0x16 ? e.Word(0x15) : 0;
        int configured = e.Length > 0x21 ? e.Word(0x20) : 0;
        int mv = e.Length > 0x27 ? e.Word(0x26) : 0;
        string? form = e.Byte(0x0E) switch { 0x09 => "DIMM", 0x0D => "SO-DIMM", _ => null };
        return new StickInfo(bytes, type, rated, configured, e.Str(0x17), e.Str(0x1A), e.Str(0x10), e.Str(0x11), mv, form);
    }

    // ---------------------------------------------------------------- graphics

    private static InfoSection Graphics()
    {
        var s = new InfoSection("Graphics");
        using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        int n = 0;
        if (cls != null)
        {
            foreach (var name in cls.GetSubKeyNames().Where(k => k.Length == 4 && k.All(char.IsDigit)))
            {
                try
                {
                    using var k = cls.OpenSubKey(name);
                    var desc = k?.GetValue("DriverDesc") as string;
                    if (k == null || string.IsNullOrWhiteSpace(desc) || desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase)) continue;
                    // Virtual screens (VR headset links, remote desktop, screen capture) are not graphics cards.
                    if (desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase) || desc.Contains("Remote Display", StringComparison.OrdinalIgnoreCase)
                        || desc.Contains("Indirect Display", StringComparison.OrdinalIgnoreCase)) continue;
                    // AMD and Intel graphics inside the processor.
                    bool builtIn = desc is "AMD Radeon(TM) Graphics" or "AMD Radeon Graphics" || desc.StartsWith("Intel(R) UHD", StringComparison.OrdinalIgnoreCase)
                        || desc.StartsWith("Intel(R) HD", StringComparison.OrdinalIgnoreCase) || desc.StartsWith("Intel(R) Iris", StringComparison.OrdinalIgnoreCase);
                    n++;
                    var mem = k.GetValue("HardwareInformation.qwMemorySize") switch
                    {
                        long l => (double)l,
                        byte[] b when b.Length >= 8 => BitConverter.ToInt64(b, 0),
                        byte[] b when b.Length >= 4 => BitConverter.ToUInt32(b, 0),
                        int i => (uint)i,
                        _ => 0d,
                    };
                    var parts = new[]
                    {
                        mem > 0 ? Size(mem) + " video memory" : null,
                        k.GetValue("DriverVersion") is string v ? "driver " + v : null,
                        Date(k.GetValue("DriverDate") as string),
                    }.Where(x => x != null);
                    s.Add(builtIn ? desc + " (built into the processor)" : desc, string.Join(", ", parts));
                }
                catch (Exception) { }
            }
        }

        // NVIDIA's own tool has the numbers players compare: driver, PCIe link, power limit, clocks.
        var nv = Nvidia.Query("name,driver_version,memory.total,pcie.link.gen.max,pcie.link.width.max,power.limit,clocks.max.graphics,clocks.max.memory,vbios_version");
        if (nv != null && nv.Length >= 9)
        {
            s.Add("NVIDIA card", nv[0]);
            s.Add("NVIDIA driver", nv[1]);
            s.Add("Video memory", $"{Nvidia.Num(nv[2]) / 1024:0} GB");
            if (Nvidia.Num(nv[3]) > 0) s.Add("PCIe link", $"Gen {nv[3]} x{nv[4]} (max)");
            if (Nvidia.Num(nv[5]) > 0) s.Add("Power limit", $"{Nvidia.Num(nv[5]):0} W");
            if (Nvidia.Num(nv[6]) > 0) s.Add("Max clocks", $"{Nvidia.Num(nv[6]):0} MHz graphics, {Nvidia.Num(nv[7]):0} MHz memory");
            s.Add("Video BIOS", nv[8]);
        }
        if (n == 0 && nv == null) s.Add("Card", "Could not read the graphics card from Windows.");
        return s;
    }

    // ---------------------------------------------------------------- drives

    private static InfoSection Storage()
    {
        var s = new InfoSection("Drives");
        var volumes = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
        var byDisk = new Dictionary<int, List<DriveInfo>>();
        foreach (var v in volumes)
        {
            int? disk = DiskIo.DiskOf(v.Name.TrimEnd('\\'));
            if (disk is int d) { if (!byDisk.TryGetValue(d, out var l)) byDisk[d] = l = new(); l.Add(v); }
        }

        int misses = 0;
        for (int i = 0; i < 32 && misses < 4; i++)
        {
            var info = DiskIo.Describe(i);
            if (info == null) { misses++; continue; }
            misses = 0;
            var parts = new List<string?>
            {
                info.Maker != null && !info.Model.StartsWith(info.Maker, StringComparison.OrdinalIgnoreCase) ? info.Maker : null,
                info.Size > 0 ? Size(info.Size, decimalGb: true) : null,
                info.Bus,
                info.Ssd switch { true => "SSD", false => "hard disk (spinning)", _ => info.Bus == "NVMe" ? "SSD" : null },
                info.Firmware != null ? "firmware " + info.Firmware : null,
                info.TempC is int t ? $"{t}°C" : null,
            };
            if (byDisk.TryGetValue(i, out var vols))
                parts.Add(string.Join(", ", vols.Select(v => $"{v.Name.TrimEnd('\\')} {Size(v.AvailableFreeSpace, true)} free of {Size(v.TotalSize, true)}")));
            s.Add(info.Model, string.Join(", ", parts.Where(x => !string.IsNullOrWhiteSpace(x))));
        }
        if (s.Rows.Count == 0)
            foreach (var v in volumes) s.Add(v.Name.TrimEnd('\\'), $"{Size(v.AvailableFreeSpace, true)} free of {Size(v.TotalSize, true)}");
        return s;
    }

    // ---------------------------------------------------------------- displays

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public int ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string deviceName, int mode, ref DevMode devMode);

    private static InfoSection Displays()
    {
        var s = new InfoSection("Monitors");
        int n = 0;
        foreach (var screen in System.Windows.Forms.Screen.AllScreens.OrderByDescending(x => x.Primary))
        {
            n++;
            var dm = new DevMode { DeviceName = "", FormName = "", Size = (short)Marshal.SizeOf<DevMode>() };
            string what = EnumDisplaySettings(screen.DeviceName, -1, ref dm)
                ? $"{dm.PelsWidth} x {dm.PelsHeight} at {dm.DisplayFrequency} Hz"
                : $"{screen.Bounds.Width} x {screen.Bounds.Height}";
            s.Add($"Monitor {n}{(screen.Primary ? " (main)" : "")}", what);
        }
        return s;
    }

    // ---------------------------------------------------------------- Windows

    private static InfoSection WindowsInfo()
    {
        var s = new InfoSection("Windows");
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var product = k?.GetValue("ProductName") as string ?? "Windows";
        int build = int.TryParse(k?.GetValue("CurrentBuild") as string, out var b) ? b : Environment.OSVersion.Version.Build;
        if (build >= 22000) product = product.Replace("Windows 10", "Windows 11");   // Windows 11 still says 10 here
        s.Add("Edition", product);
        s.Add("Version", k?.GetValue("DisplayVersion") as string);
        s.Add("Build", k?.GetValue("UBR") is int ubr ? $"{build}.{ubr}" : build.ToString());
        s.Add("Up since", $"{DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64):ddd d MMM HH:mm} ({TimeSpan.FromMilliseconds(Environment.TickCount64):d'd 'h'h 'm'm'})");
        using var gm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers");
        if (gm?.GetValue("HwSchMode") is int hags) s.Add("Hardware GPU scheduling", hags == 2 ? "On" : "Off");
        using var game = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar");
        if (game?.GetValue("AutoGameModeEnabled") is int gmode) s.Add("Game Mode", gmode == 1 ? "On" : "Off");
        return s;
    }

    // ---------------------------------------------------------------- helpers

    public static string Size(double bytes, bool decimalGb = false)
    {
        double unit = decimalGb ? 1e9 : 1073741824.0;
        double gb = bytes / unit;
        if (gb >= 1000) return $"{gb / 1000:0.##} TB";
        if (gb >= 1) return $"{gb:0.#} GB";
        return $"{bytes / (decimalGb ? 1e6 : 1048576.0):0} MB";
    }
}

// The firmware's SMBIOS table, read with GetSystemFirmwareTable('RSMB'). No admin rights needed.
internal sealed class Smbios
{
    [DllImport("kernel32.dll")] private static extern uint GetSystemFirmwareTable(uint provider, uint id, byte[]? buffer, uint size);

    public sealed class Entry
    {
        private readonly byte[] _d;
        private readonly int _at;
        private readonly List<string> _strings;
        public int Type => _d[_at];
        public int Length => _d[_at + 1];
        public Entry(byte[] d, int at, List<string> strings) { _d = d; _at = at; _strings = strings; }
        public int Byte(int o) => o < Length ? _d[_at + o] : 0;
        public int Word(int o) => o + 1 < Length ? BitConverter.ToUInt16(_d, _at + o) : 0;
        public long DWord(int o) => o + 3 < Length ? BitConverter.ToUInt32(_d, _at + o) : 0;
        public string? Str(int o)
        {
            int i = Byte(o);
            if (i < 1 || i > _strings.Count) return null;
            var v = _strings[i - 1].Trim();
            return v.Length == 0 ? null : v;
        }
    }

    private readonly List<Entry> _entries = new();
    public IEnumerable<Entry> Of(int type) => _entries.Where(e => e.Type == type);

    public static Smbios Read()
    {
        var s = new Smbios();
        try
        {
            const uint rsmb = 0x52534D42;
            uint size = GetSystemFirmwareTable(rsmb, 0, null, 0);
            if (size < 8 || size > 4 * 1024 * 1024) return s;
            var buf = new byte[size];
            if (GetSystemFirmwareTable(rsmb, 0, buf, size) != size) return s;
            int end = (int)Math.Min(size, 8 + BitConverter.ToUInt32(buf, 4));
            int p = 8;
            while (p + 4 <= end)
            {
                int type = buf[p], len = buf[p + 1];
                if (len < 4 || p + len > end) break;
                // the strings follow the formatted part, each ending in 0, the list ending in a double 0
                var strings = new List<string>();
                int q = p + len;
                while (q < end)
                {
                    int z = Array.IndexOf(buf, (byte)0, q, end - q);
                    if (z < 0) { q = end; break; }
                    if (z == q) { q++; break; }
                    strings.Add(Encoding.ASCII.GetString(buf, q, z - q));
                    q = z + 1;
                }
                if (strings.Count == 0 && q < end && buf[q] == 0) q++;   // no strings: the area is just "00 00"
                s._entries.Add(new Entry(buf, p, strings));
                if (type == 127) break;   // end-of-table marker
                p = q;
            }
        }
        catch (Exception) { }
        return s;
    }
}

// Processor caches and core count from GetLogicalProcessorInformation (no admin rights needed).
internal static class CpuCache
{
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint length);

    private const int Record = 32;   // SYSTEM_LOGICAL_PROCESSOR_INFORMATION on 64-bit Windows

    private static List<(int Relationship, int Level, int Type, long Size)> Read()
    {
        var list = new List<(int, int, int, long)>();
        uint len = 0;
        GetLogicalProcessorInformation(IntPtr.Zero, ref len);
        if (len == 0 || len > 1 << 20) return list;
        var buf = Marshal.AllocHGlobal((int)len);
        try
        {
            if (!GetLogicalProcessorInformation(buf, ref len)) return list;
            for (int o = 0; o + Record <= len; o += Record)
            {
                int rel = Marshal.ReadInt32(buf, o + 8);
                int level = Marshal.ReadByte(buf, o + 16);
                long size = (uint)Marshal.ReadInt32(buf, o + 20);
                int type = Marshal.ReadInt32(buf, o + 24);
                list.Add((rel, level, type, size));
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return list;
    }

    public static int Cores() => Math.Max(1, Read().Count(r => r.Relationship == 0));

    public static IEnumerable<(string Label, string Value)> Describe()
    {
        var caches = Read().Where(r => r.Relationship == 2).ToList();
        foreach (var g in caches.GroupBy(c => (c.Level, c.Type)).OrderBy(g => g.Key.Level).ThenBy(g => g.Key.Type))
        {
            string name = g.Key.Level == 1 ? (g.Key.Type == 1 ? "L1 instruction cache" : g.Key.Type == 2 ? "L1 data cache" : "L1 cache") : $"L{g.Key.Level} cache";
            long each = g.First().Size;
            long total = g.Sum(c => c.Size);
            string sz(long b) => b >= 1048576 ? $"{b / 1048576.0:0.#} MB" : $"{b / 1024} KB";
            yield return (name, g.Count() > 1 ? $"{g.Count()} x {sz(each)} ({sz(total)} total)" : sz(each));
        }
    }
}

// Read-only questions to each drive, opened with no read or write access (so no admin rights are needed).
internal static class DiskIo
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, byte[]? inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr overlapped);

    private const uint QueryProperty = 0x2D1400;          // IOCTL_STORAGE_QUERY_PROPERTY
    private const uint GeometryEx = 0x700A0;               // IOCTL_DISK_GET_DRIVE_GEOMETRY_EX
    private const uint VolumeExtents = 0x560000;           // IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS

    public sealed record Disk(string Model, string? Firmware, string? Bus, bool? Ssd, double Size, int? TempC, string? Maker);

    private static Microsoft.Win32.SafeHandles.SafeFileHandle Open(string path) =>
        CreateFile(path, 0, 3 /* share read+write */, IntPtr.Zero, 3 /* open existing */, 0, IntPtr.Zero);

    private static byte[]? Ask(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, byte[]? input, int outSize)
    {
        var output = new byte[outSize];
        return DeviceIoControl(h, code, input, input?.Length ?? 0, output, outSize, out int got, IntPtr.Zero) && got > 0 ? output : null;
    }

    private static byte[] Property(int id) { var q = new byte[12]; BitConverter.GetBytes(id).CopyTo(q, 0); return q; }

    public static Disk? Describe(int number)
    {
        using var h = Open($@"\\.\PhysicalDrive{number}");
        if (h.IsInvalid) return null;

        var d = Ask(h, QueryProperty, Property(0), 1024);   // StorageDeviceProperty
        if (d == null) return null;
        string? Text(int offsetField)
        {
            int at = BitConverter.ToInt32(d, offsetField);
            if (at <= 0 || at >= d.Length) return null;
            int end = Array.IndexOf(d, (byte)0, at);
            var t = Encoding.ASCII.GetString(d, at, (end < 0 ? d.Length : end) - at).Trim();
            return t.Length == 0 ? null : t;
        }
        string model = string.Join(" ", new[] { Text(12), Text(16) }.Where(x => x != null && x != "NVMe" && x != "ATA"));
        string? bus = BitConverter.ToInt32(d, 28) switch
        {
            17 => "NVMe", 11 => "SATA", 3 => "ATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 1 => "SCSI", 12 => "SD card", 16 => "Storage Spaces", _ => null,
        };

        bool? ssd = null;
        var seek = Ask(h, QueryProperty, Property(7), 12);   // StorageDeviceSeekPenaltyProperty
        if (seek != null) ssd = seek[8] == 0;

        int? temp = null;
        var t = Ask(h, QueryProperty, Property(10), 64);     // StorageDeviceTemperatureProperty
        if (t != null && BitConverter.ToUInt16(t, 12) > 0)
        {
            int c = BitConverter.ToInt16(t, 26);
            if (c > 0 && c < 120) temp = c;
        }

        double size = 0;
        var g = Ask(h, GeometryEx, null, 256);
        if (g != null) size = BitConverter.ToInt64(g, 24);

        return new Disk(model.Length > 0 ? model : $"Drive {number}", Text(20), bus, ssd, size, temp, DriveMaker.Find(Text(12), model));
    }

    // Which physical drive a drive letter (like "C:") lives on.
    public static int? DiskOf(string letter)
    {
        try
        {
            using var h = Open($@"\\.\{letter}");
            if (h.IsInvalid) return null;
            var e = Ask(h, VolumeExtents, null, 256);
            if (e == null || BitConverter.ToUInt32(e, 0) < 1) return null;
            return (int)BitConverter.ToUInt32(e, 8);
        }
        catch (Exception) { return null; }
    }
}

// The drive's maker. Windows passes on the vendor name when the drive reports one; NVMe and SATA drives often
// don't, so the model's well-known prefix is used instead (for example "SHPP41" is SK hynix, "WDS" Western Digital).
internal static class DriveMaker
{
    private static readonly (string Prefix, string Maker)[] Prefixes =
    {
        ("Samsung", "Samsung"), ("MZ", "Samsung"),
        ("WDC", "Western Digital"), ("WD", "Western Digital"), ("WDS", "Western Digital"),
        ("SHPP", "SK hynix"), ("SHGP", "SK hynix"), ("SK hynix", "SK hynix"), ("HFS", "SK hynix"), ("HFM", "SK hynix"),
        ("CT", "Crucial"), ("Crucial", "Crucial"), ("Micron", "Micron"), ("MTFD", "Micron"),
        ("KINGSTON", "Kingston"), ("SA400", "Kingston"), ("SNV", "Kingston"), ("SKC", "Kingston"), ("SFYR", "Kingston"),
        ("Seagate", "Seagate"), ("ST", "Seagate"), ("ZP", "Seagate"),
        ("TOSHIBA", "Toshiba"), ("KXG", "Kioxia"), ("KIOXIA", "Kioxia"),
        ("INTEL", "Intel"), ("SSDPE", "Intel"), ("Solidigm", "Solidigm"), ("SSDPF", "Solidigm"),
        ("Sabrent", "Sabrent"), ("ADATA", "ADATA"), ("XPG", "ADATA"), ("Corsair", "Corsair"), ("Force MP", "Corsair"),
        ("TEAM", "TeamGroup"), ("T-FORCE", "TeamGroup"), ("PNY", "PNY"), ("SPCC", "Silicon Power"), ("Lexar", "Lexar"),
        ("HP SSD", "HP"), ("Patriot", "Patriot"), ("Viper", "Patriot"), ("Inland", "Inland"), ("Netac", "Netac"),
        ("Hitachi", "Hitachi"), ("HGST", "HGST"), ("Sandisk", "SanDisk"), ("Phison", "Phison"), ("Gigabyte", "Gigabyte"),
        ("aigo", "Aigo"), ("Fanxiang", "Fanxiang"), ("Acer", "Acer"), ("MSI", "MSI"),
    };

    private static readonly string[] NotAMaker = { "NVMe", "ATA", "SCSI", "USB", "Generic", "Standard" };

    public static string? Find(string? vendor, string model)
    {
        var v = vendor?.Trim();
        if (!string.IsNullOrEmpty(v) && !NotAMaker.Any(n => v.Equals(n, StringComparison.OrdinalIgnoreCase)))
        {
            var fromVendor = Match(v);
            return fromVendor ?? v;
        }
        return Match(model.Trim());
    }

    // Longest matching prefix wins, so "WDS" beats "WD" and "SHPP" beats "SH".
    private static string? Match(string text) =>
        Prefixes.Where(p => text.StartsWith(p.Prefix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p => p.Prefix.Length).Select(p => p.Maker).FirstOrDefault();
}
