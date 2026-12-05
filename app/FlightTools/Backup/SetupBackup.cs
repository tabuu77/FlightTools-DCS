using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlightTools.Setup;
using Microsoft.Win32;

namespace FlightTools.Backup;

// "Back up my setup" / "Restore my setup": one zip that brings a player's DCS setup back after a Windows reinstall
// or on a new computer.
//
// What goes in (only what exists):
//   DCS\<DCS or DCS.openbeta>\Config\Input\...   all bindings: <device> {GUID}.diff.lua files, modifiers.lua, disabled.lua
//   DCS\<...>\Config\options.lua, Config\autoexec.cfg, Config\View\...
//   DCS\<...>\InputUserProfiles\..., InputCommands\..., Kneeboard\...
//   FlightTools\sorties\..., FlightTools\logging-off.txt   (optional: logbook; never launcher.json, see AppFiles)
//   manifest.json   what is inside, plus the device map below
//
// Why the device map: DCS names each stick's binding file after the stick's DirectInput GUID, and Windows hands out
// new GUIDs after a reinstall or on another PC, so DCS no longer finds the files. Windows keeps the GUID of each stick
// in HKCU\...\DirectInput\VID_xxxx&PID_yyyy\Calibration\<n> (value "GUID"). The backup notes, for each GUID used in
// the binding files, which USB device (VID/PID + index) it belongs to. Restore reads the same registry key on the new
// install and swaps each old GUID for the new one: in file names and inside modifiers.lua / disabled.lua.
//
// Safety rules:
//   * Refuses while DCS runs (DCS rewrites these files when it exits).
//   * Restore never deletes anything: whatever it would replace is moved to
//     Saved Games\<DCS>\FlightTools-before-restore-<time>\ first.
//   * Zip entries are only accepted inside the folders listed above (no paths outside Saved Games or Flight Tools' folder).
//   * GUIDs are only swapped between the same USB device model (VID/PID), never by guessing from a name.
//   * Backups get shared between players, so a zip is size-capped and only known file types are unpacked.
//
// The new IDs come from DirectInput itself (DirectInputDevices), the same list DCS reads, so this works on a fresh
// Windows before DCS has ever started. The registry key above is only a fallback.
public sealed record BackupDevice(string Guid, string VidPid, int Index, List<string> Names);

public sealed class BackupManifest
{
    public int Format { get; set; } = 1;
    public DateTime Created { get; set; }
    public string Computer { get; set; } = "";
    public List<string> DcsFolders { get; set; } = new();
    public bool FlightToolsData { get; set; }
    public List<BackupDevice> Devices { get; set; } = new();
}

public static class SetupBackup
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly Regex GuidInName = new(@"\{([0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12})\}", RegexOptions.Compiled);
    private const string DirectInputKey = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\DirectInput";

    // Inside Saved Games\<DCS>: folders taken whole, and single files.
    private static readonly string[] DcsDirs = { @"Config\Input", @"Config\View", "InputUserProfiles", "InputCommands", "Kneeboard" };
    // autoexec.cfg is left out on purpose: DCS runs it as code at start, and backups get shared.
    private static readonly string[] DcsFiles = { @"Config\options.lua" };
    // Inside %LOCALAPPDATA%\FlightTools.
    private static readonly string[] AppDirs = { "sorties" };
    // launcher.json is left out on purpose: it holds program paths that Start DCS runs, and backups get shared.
    private static readonly string[] AppFiles = { "logging-off.txt" };

    private const int MaxEntries = 50_000;
    private const long MaxTotal = 2L * 1024 * 1024 * 1024, MaxFile = 200L * 1024 * 1024;
    // Only these file types are unpacked (bindings, settings, kneeboard pictures, logbook). Never programs or scripts
    // other than DCS's own .lua settings files.
    private static readonly HashSet<string> FileTypes = new(StringComparer.OrdinalIgnoreCase)
        { ".lua", ".cfg", ".txt", ".json", ".csv", ".png", ".jpg", ".jpeg", ".dds", ".bmp", ".tga", ".pdf" };

    public static string AppData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools");
    public static bool DcsRunning => System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0;

    // True when the path is on the Windows drive, which a Windows reinstall usually wipes.
    public static bool OnWindowsDrive(string path) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(path)), Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- devices (registry)

    // Every DirectInput device Windows knows on this PC: GUID -> (VID/PID, index).
    public static List<(string Guid, string VidPid, int Index)> RegistryDevices()
    {
        var list = new List<(string, string, int)>();
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(DirectInputKey);
            if (root == null) return list;
            foreach (var vidPid in root.GetSubKeyNames())
            {
                if (!vidPid.StartsWith("VID_", StringComparison.OrdinalIgnoreCase)) continue;
                using var cal = root.OpenSubKey(vidPid + @"\Calibration");
                if (cal == null) continue;
                foreach (var n in cal.GetSubKeyNames())
                {
                    if (!int.TryParse(n, out var index)) continue;
                    using var k = cal.OpenSubKey(n);
                    if (k?.GetValue("GUID") is byte[] { Length: 16 } bytes)
                        list.Add((new Guid(bytes).ToString("D").ToUpperInvariant(), vidPid.ToUpperInvariant(), index));
                }
            }
        }
        catch (Exception) { }
        return list;
    }

    // The controllers this PC knows: DirectInput's list (which also makes Windows hand out IDs on a fresh install),
    // with the registry's Calibration index for telling identical devices apart. Name is DirectInput's device name.
    public static List<(string Guid, string VidPid, int Index, string Name)> CurrentDevices()
    {
        var di = DirectInputDevices.List();
        var reg = RegistryDevices();
        var list = new List<(string, string, int, string)>();
        foreach (var d in di)
        {
            var r = reg.FirstOrDefault(x => x.Guid == d.Guid);
            var index = r.VidPid != null ? r.Index : di.Where(x => x.VidPid == d.VidPid).ToList().IndexOf(d);
            list.Add((d.Guid, d.VidPid, index, d.Name));
        }
        foreach (var r in reg)
            if (!list.Any(x => x.Item1 == r.Guid)) list.Add((r.Guid, r.VidPid, r.Index, ""));
        return list;
    }

    // DCS writes GUIDs in file names upper case except the third group ({6CC15030-6693-11f1-800E-444553540000}).
    public static string DcsGuid(string guid)
    {
        var parts = guid.ToUpperInvariant().Split('-');
        if (parts.Length == 5) parts[2] = parts[2].ToLowerInvariant();
        return string.Join("-", parts);
    }

    // ---------------------------------------------------------------- back up

    public static string Create(string zipPath, bool includeFlightTools)
    {
        if (DcsRunning) return "Close DCS first. It rewrites its settings when it exits.";
        var folders = DcsScripts.Folders();
        if (folders.Count == 0) return "No DCS Saved Games folder found on this PC, so there is nothing to back up.";

        var manifest = new BackupManifest { Created = DateTime.Now, FlightToolsData = includeFlightTools };   // no PC name: backups get shared
        var tmp = zipPath + ".tmp";
        int files = 0;
        var names = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);   // GUID -> device names

        try
        {
            using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                foreach (var f in folders)
                {
                    var name = Path.GetFileName(f.Path);
                    manifest.DcsFolders.Add(name);
                    foreach (var (full, rel) in Collect(f.Path, DcsDirs, DcsFiles))
                    {
                        Add(zip, full, $"DCS/{name}/{rel}");
                        files++;
                        var m = GuidInName.Match(Path.GetFileName(full));
                        if (m.Success && rel.StartsWith(@"Config\Input\", StringComparison.OrdinalIgnoreCase))
                        {
                            var g = m.Groups[1].Value.ToUpperInvariant();
                            if (!names.TryGetValue(g, out var set)) names[g] = set = new(StringComparer.OrdinalIgnoreCase);
                            // DCS writes "<name> {GUID}" and keeps the name's own trailing spaces, so only that one space goes.
                            var dev = Path.GetFileName(full)[..m.Index];
                            if (dev.EndsWith(' ')) dev = dev[..^1];
                            if (dev.Length > 0) set.Add(dev);
                        }
                    }
                }
                if (includeFlightTools)
                    foreach (var (full, rel) in Collect(AppData, AppDirs, AppFiles))
                    {
                        Add(zip, full, $"FlightTools/{rel}");
                        files++;
                    }

                var reg = CurrentDevices();
                foreach (var (guid, devNames) in names)
                {
                    var r = reg.FirstOrDefault(d => d.Guid == guid);
                    manifest.Devices.Add(new BackupDevice(guid, r.VidPid ?? "", r.VidPid == null ? -1 : r.Index, devNames.OrderBy(x => x).ToList()));
                }
                var entry = zip.CreateEntry("manifest.json");
                using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                w.Write(JsonSerializer.Serialize(manifest, Json));
            }
            File.Move(tmp, zipPath, overwrite: true);
        }
        catch (Exception ex)
        {
            try { File.Delete(tmp); } catch (Exception) { }
            return "The backup could not be written: " + ex.Message;
        }

        int known = manifest.Devices.Count(d => d.VidPid != "");
        return $"Backed up {files} files" +
               (manifest.Devices.Count > 0 ? $" and {known} of {manifest.Devices.Count} controllers' IDs" : "") +
               $" to {zipPath}.";
    }

    // Files under the listed folders and the listed single files, as (full path, path relative to root).
    private static IEnumerable<(string Full, string Rel)> Collect(string root, string[] dirs, string[] files)
    {
        foreach (var d in dirs)
        {
            var dir = Path.Combine(root, d);
            if (!Directory.Exists(dir)) continue;
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) continue;
                yield return (f, Path.GetRelativePath(root, f));
            }
        }
        foreach (var rel in files)
        {
            var f = Path.Combine(root, rel);
            if (File.Exists(f)) yield return (f, rel);
        }
    }

    private static void Add(ZipArchive zip, string full, string entryName)
    {
        var entry = zip.CreateEntry(entryName.Replace('\\', '/'), CompressionLevel.Optimal);
        entry.LastWriteTime = File.GetLastWriteTime(full);
        using var src = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var dst = entry.Open();
        src.CopyTo(dst);
    }

    // ---------------------------------------------------------------- read a backup (for the confirm box)

    public static BackupManifest? ReadManifest(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var e = zip.GetEntry("manifest.json");
            if (e == null) return null;
            using var r = new StreamReader(e.Open());
            var m = JsonSerializer.Deserialize<BackupManifest>(r.ReadToEnd());
            return m is { Format: 1 } ? m : null;
        }
        catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------- restore

    public static string Restore(string zipPath, bool includeFlightTools)
    {
        if (DcsRunning) return "Close DCS first. It rewrites its settings when it exits and would undo the restore.";
        var manifest = ReadManifest(zipPath);
        if (manifest == null) return "That file is not a Flight Tools setup backup.";

        var stamp = DateTime.Now.ToString("yyyy-MM-dd--HH-mm-ss");
        var staging = Path.Combine(AppData, "restore-staging", stamp);
        var report = new List<string>();
        try
        {
            // 1. Unpack into a staging folder, accepting only the expected folders.
            Directory.CreateDirectory(staging);
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                if (zip.Entries.Count > MaxEntries || zip.Entries.Sum(x => x.Length) > MaxTotal)
                    return "That backup is bigger than any real setup backup, so it was not opened.";
                foreach (var e in zip.Entries)
                {
                    if (e.FullName.EndsWith('/') || !Allowed(e.FullName, manifest) || e.Length > MaxFile) continue;
                    if (!FileTypes.Contains(Path.GetExtension(e.Name))) continue;
                    var dest = Path.GetFullPath(Path.Combine(staging, e.FullName.Replace('/', '\\')));
                    if (!dest.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    e.ExtractToFile(dest, overwrite: true);
                }
            }

            // 2. Work out which old controller IDs become which new ones.
            var (map, missing) = MatchDevices(manifest.Devices, out var newNames, out var twins);

            // 3. Put each DCS folder back.
            int aircraft = 0;
            foreach (var name in manifest.DcsFolders)
            {
                if (name is not ("DCS" or "DCS.openbeta")) continue;      // never a path from the zip
                var src = Path.Combine(staging, "DCS", name);
                if (!Directory.Exists(src)) continue;
                var dest = DestinationFor(name, manifest.DcsFolders);
                var input = Path.Combine(src, "Config", "Input");
                if (Directory.Exists(input))
                {
                    Remap(input, map, newNames, manifest.Devices);
                    aircraft += Directory.GetDirectories(input).Length;
                }
                var keep = Path.Combine(dest, "FlightTools-before-restore-" + stamp);
                // Config\Input is replaced whole (merging would leave stale binding files behind).
                MoveAside(Path.Combine(dest, "Config", "Input"), Path.Combine(keep, "Config", "Input"));
                CopyOver(src, dest, keep);
                report.Add($"Put back {name} into {dest}. What it replaced is in {keep}.");
            }

            // 4. Flight Tools' own data (logbook; never launcher.json).
            if (includeFlightTools && manifest.FlightToolsData && Directory.Exists(Path.Combine(staging, "FlightTools")))
            {
                CopyOver(Path.Combine(staging, "FlightTools"), AppData, Path.Combine(AppData, "before-restore-" + stamp), keepExistingSorties: true);
                report.Add("Put back your logbook and Flight Tools settings.");
            }

            var head = $"Restored your setup from {manifest.Created:d MMM yyyy} ({aircraft} aircraft with custom controls).";
            if (map.Count > 0) head += $" Reconnected {map.Count} controller{(map.Count == 1 ? "" : "s")} to {(map.Count == 1 ? "its" : "their")} new ID{(map.Count == 1 ? "" : "s")}.";
            if (twins.Count > 0)
                head += "\n\nYou have more than one " + string.Join(", ", twins) +
                        ". Windows doesn't always number identical devices the same way, so check in DCS that left and right aren't swapped.";
            if (missing.Count > 0)
                head += "\n\nNot plugged in or not found: " + string.Join(", ", missing) +
                        ". Plug them in and press Restore again.";
            return head + "\n\n" + string.Join("\n", report);
        }
        catch (Exception ex)
        {
            return "The restore stopped: " + ex.Message + "\nAnything it had already replaced is in the FlightTools-before-restore folder in Saved Games.";
        }
        finally
        {
            try { Directory.Delete(staging, recursive: true); } catch (Exception) { }
        }
    }

    private static bool Allowed(string entry, BackupManifest m)
    {
        if (entry.Contains("..") || entry.Contains(':')) return false;
        foreach (var name in m.DcsFolders)
        {
            if (name is not ("DCS" or "DCS.openbeta")) continue;
            var prefix = $"DCS/{name}/";
            if (!entry.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rel = entry[prefix.Length..].Replace('/', '\\');
            if (DcsDirs.Any(d => rel.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase))) return true;
            if (DcsFiles.Any(f => rel.Equals(f, StringComparison.OrdinalIgnoreCase))) return true;
        }
        if (entry.StartsWith("FlightTools/", StringComparison.OrdinalIgnoreCase))
        {
            var rel = entry["FlightTools/".Length..].Replace('/', '\\');
            if (AppDirs.Any(d => rel.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase))) return true;
            if (AppFiles.Any(f => rel.Equals(f, StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    // DCS.openbeta is gone in current DCS, so its backup goes into Saved Games\DCS unless the beta folder still exists
    // (or the backup also holds a DCS folder of its own).
    private static string DestinationFor(string name, List<string> inBackup)
    {
        var saved = DcsScripts.SavedGamesFolder();
        var own = Path.Combine(saved, name);
        if (name == "DCS.openbeta" && !Directory.Exists(own) && !inBackup.Contains("DCS"))
            return Path.Combine(saved, "DCS");
        return own;
    }

    // Old GUID -> new GUID, matched by USB VID/PID and index; plus the names of devices that could not be matched.
    public static (Dictionary<string, string> Map, List<string> Missing) MatchDevices(List<BackupDevice> devices) =>
        MatchDevices(devices, out _, out _);

    // names: new GUID -> the device name DCS will use for it (when DirectInput gave one).
    // twins: names of device models the player has more than one of (their order can't be known for sure).
    public static (Dictionary<string, string> Map, List<string> Missing) MatchDevices(List<BackupDevice> devices,
        out Dictionary<string, string> names, out List<string> twins)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        var current = CurrentDevices();
        names = current.Where(c => c.Name != "").GroupBy(c => c.Guid).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);
        twins = devices.Where(d => d.VidPid != "").GroupBy(d => d.VidPid).Where(g => g.Count() > 1)
                       .Select(g => g.First().Names.FirstOrDefault() ?? g.Key).ToList();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in devices.Where(d => current.Any(c => c.Guid == d.Guid))) used.Add(d.Guid);   // still the same ID

        foreach (var d in devices)
        {
            if (current.Any(c => c.Guid == d.Guid)) continue;
            string? pick = null;
            if (d.VidPid != "")
            {
                var same = current.Where(c => c.VidPid == d.VidPid && !used.Contains(c.Guid)).ToList();
                pick = same.FirstOrDefault(c => c.Index == d.Index).Guid
                    ?? same.FirstOrDefault(c => d.Names.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).Guid
                    ?? (same.Count == 1 ? same[0].Guid : null);
            }
            if (pick != null) { map[d.Guid] = pick; used.Add(pick); }
            else missing.Add(d.Names.FirstOrDefault() ?? d.Guid);
        }
        return (map, missing);
    }

    // Swaps GUIDs in the staged Input folder: in file names, and inside .lua files (modifiers.lua, disabled.lua).
    // Two passes through placeholders, so swaps like A->B and B->A can't collide.
    // When the device's name changed too (a driver update renamed it), "<old name> {GUID}" becomes "<new name> {GUID}".
    // Only exact old names from the backup are replaced, nothing is guessed.
    private static void Remap(string input, Dictionary<string, string> map, Dictionary<string, string> names, List<BackupDevice> devices)
    {
        if (map.Count == 0) return;
        var tokens = map.Keys.Select((k, i) => (Old: k, Token: $"@@FT{i}@@", New: DcsGuid(map[k]))).ToList();
        var renames = new List<(string From, string To)>();
        foreach (var (oldGuid, newGuid) in map)
        {
            var newName = names.FirstOrDefault(n => string.Equals(n.Key, newGuid, StringComparison.OrdinalIgnoreCase)).Value;
            var dev = devices.FirstOrDefault(d => string.Equals(d.Guid, oldGuid, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(newName) || dev == null) continue;
            var fileName = newName.Replace('/', '_');                       // DCS does the same in file names
            foreach (var old in dev.Names)
                if (!string.Equals(old, fileName, StringComparison.Ordinal))
                    renames.Add((old + " {" + DcsGuid(newGuid) + "}", fileName + " {" + DcsGuid(newGuid) + "}"));
        }
        string Swap(string s)
        {
            foreach (var t in tokens) s = Regex.Replace(s, Regex.Escape(t.Old), t.Token, RegexOptions.IgnoreCase);
            foreach (var t in tokens) s = s.Replace(t.Token, t.New);
            foreach (var (from, to) in renames) s = s.Replace(from, to, StringComparison.OrdinalIgnoreCase);
            return s;
        }

        foreach (var f in Directory.GetFiles(input, "*.lua", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(f);
            var swapped = Swap(text);
            if (swapped != text) File.WriteAllText(f, swapped, new UTF8Encoding(false));
        }
        foreach (var f in Directory.GetFiles(input, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(f);
            var newName = Swap(name);
            if (newName != name) File.Move(f, Path.Combine(Path.GetDirectoryName(f)!, newName), overwrite: true);
        }
    }

    private static void MoveAside(string dir, string to)
    {
        if (!Directory.Exists(dir)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        Directory.Move(dir, to);
    }

    // Copies every staged file into place; a file that is already there is first copied into `keep`.
    // Logbook sorties that already exist are left as they are (the newer copy wins).
    private static void CopyOver(string src, string dest, string keep, bool keepExistingSorties = false)
    {
        foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, f);
            var target = Path.Combine(dest, rel);
            if (File.Exists(target))
            {
                if (keepExistingSorties && rel.StartsWith(@"sorties\", StringComparison.OrdinalIgnoreCase)) continue;
                var saved = Path.Combine(keep, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                File.Copy(target, saved, overwrite: true);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target, overwrite: true);
        }
    }
}
