using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace FlightTools.Mods;

// A mod manager for DCS's Saved Games folder (community aircraft, liveries, scripts, sound packs...).
//
// How it works: each mod is kept in Flight Tools' own library (%LOCALAPPDATA%\FlightTools\mods\<name>). Turning a mod
// ON copies its files into Saved Games\DCS; turning it OFF takes exactly those files out again. A list of every file
// is kept, so nothing else is ever removed.
//
// Safety rules this file follows:
//   * Only the Saved Games\DCS folder is changed. The DCS install folder is never touched, and nothing needs admin.
//   * Zips are unpacked defensively: no paths outside the mod ("..\" or "C:\..."), no links, size and file-count caps.
//   * A file a mod would overwrite is backed up first and put back when the mod is turned off.
//   * Two mods that want the same file cannot both be on; the second is refused with the name of the first.
//   * A file you changed after the mod put it there is moved into the backup folder instead of deleted.
//   * Removing a mod from the library sends its copy to the Recycle Bin. Nothing is downloaded from the internet.
public sealed class ModEntry
{
    public string Name { get; set; } = "";
    public bool On { get; set; }
    public string Target { get; set; } = "";                            // where it lands, relative to Saved Games\DCS
    public List<string> Files { get; set; } = new();                    // relative to Saved Games\DCS
    public Dictionary<string, string> Hashes { get; set; } = new();     // file -> SHA-256 when we put it there
    public List<string> BackedUp { get; set; } = new();                 // files that existed before, saved by us
    public DateTime Added { get; set; }

    // "SavedGames" (normal mods) or "Install": core-file mods that replace a file in the DCS install folder, like the
    // Empty VR Hangar. Those go through InstallMods (one admin prompt, originals kept in the admin-only folder).
    public string Location { get; set; } = "SavedGames";
    public bool InInstall => Location == "Install";
}

public sealed class ModManager
{
    private readonly string _library;      // our copies of every mod
    private readonly string _dcs;          // Saved Games\DCS (or DCS.openbeta)

    public ModManager(string dcsFolder, string? library = null)
    {
        _dcs = dcsFolder;
        _library = library ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "mods");
        Directory.CreateDirectory(_library);
    }

    public static string DefaultLibrary => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "mods");

    private string ListFile => Path.Combine(_library, "mods.json");
    private string BackupRoot(string mod) => Path.Combine(_library, ".backup", mod);
    private string Copy(string mod) => Path.Combine(_library, mod);

    // Our copy of a mod's file, given its path relative to where it installs.
    public string SourceOf(ModEntry mod, string rel) => Path.Combine(Copy(mod.Name), mod.Target == "" ? rel : rel[(mod.Target.Length + 1)..]);

    // Switch a mod between Saved Games and the DCS install folder (only while it is off).
    public string SetLocation(string name, bool install)
    {
        var mods = Load();
        var mod = mods.FirstOrDefault(m => m.Name == name);
        if (mod == null) return "Not found.";
        if (mod.On) return "Switch the mod off first, then change where it goes.";
        if (install && mod.Target != "") return "Only mods laid out like the DCS folder (Scripts\\..., Mods\\...) can go to the install folder.";
        mod.Location = install ? "Install" : "SavedGames";
        Save(mods);
        return install ? $"\"{name}\" will go into the DCS install folder." : $"\"{name}\" will go into Saved Games\\DCS.";
    }

    // Saves the on/off flag for an install-folder mod after the admin step has done the real work.
    public void MarkOn(string name, bool on)
    {
        var mods = Load();
        var mod = mods.FirstOrDefault(m => m.Name == name);
        if (mod == null) return;
        mod.On = on;
        Save(mods);
    }

    public List<ModEntry> Load()
    {
        try { return File.Exists(ListFile) ? JsonSerializer.Deserialize<List<ModEntry>>(File.ReadAllText(ListFile)) ?? new() : new(); }
        catch (Exception) { return new(); }
    }

    private void Save(List<ModEntry> mods)
    {
        var tmp = ListFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(mods, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, ListFile, overwrite: true);
    }

    private static bool DcsRunning => System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0;

    // ---------------------------------------------------------------- adding to the library

    private const long MaxTotalBytes = 60L << 30;      // 60 GB: big enough for a terrain, small enough to stop a zip bomb
    private const int MaxFiles = 200_000;

    public string AddZip(string zipPath)
    {
        var name = SafeName(Path.GetFileNameWithoutExtension(zipPath));
        var mods = Load();
        if (mods.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return $"\"{name}\" is already in your mod list.";
        var dest = Copy(name);
        var staging = dest + ".unpacking";
        try
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);
            var root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.Entries.Count > MaxFiles) return "That zip has too many files to be a DCS mod.";
            long total = 0;
            foreach (var e in zip.Entries)
            {
                var full = Path.GetFullPath(Path.Combine(staging, e.FullName));
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return $"Refused: the zip tries to write outside its own folder ({e.FullName}).";
                // Unix-style link entries (the zip's external attributes say "symlink") are not unpacked.
                if (((e.ExternalAttributes >> 16) & 0xF000) == 0xA000) continue;
                if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) { Directory.CreateDirectory(full); continue; }
                total += e.Length;
                if (total > MaxTotalBytes) return "That zip unpacks to more than 60 GB; refused.";
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                e.ExtractToFile(full, overwrite: false);
            }
            return Register(name, staging, dest, mods);
        }
        catch (Exception ex) { return "Could not add the zip: " + ex.Message; }
        finally { try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { } }
    }

    public string AddFolder(string folder)
    {
        var name = SafeName(Path.GetFileName(folder.TrimEnd('\\', '/')));
        var mods = Load();
        if (mods.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return $"\"{name}\" is already in your mod list.";
        var dest = Copy(name);
        var staging = dest + ".unpacking";
        try
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            CopyTree(folder, Path.Combine(staging, Path.GetFileName(folder.TrimEnd('\\', '/'))));
            return Register(name, staging, dest, mods);
        }
        catch (Exception ex) { return "Could not add the folder: " + ex.Message; }
        finally { try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { } }
    }

    // Works out where the mod goes, keeps only that part as our library copy, and lists it (off).
    private string Register(string name, string staging, string dest, List<ModEntry> mods)
    {
        var (source, target, error) = Locate(staging);
        if (error != null) return error;
        // A livery is named after itself and its aircraft ("Blue (FA-18C_hornet)"), not after the folder it came in.
        var parts = target!.Split('\\');
        if (parts.Length == 3 && parts[0] == "Liveries")
        {
            var better = SafeName($"{parts[2]} ({parts[1]})");
            if (!mods.Any(m => m.Name.Equals(better, StringComparison.OrdinalIgnoreCase))) { name = better; dest = Copy(name); }
        }
        if (Directory.Exists(dest)) return $"\"{name}\" is already in your mod list.";
        Directory.Move(source!, dest);
        // For a Saved-Games-shaped mod only its Mods\, Liveries\, Scripts\... parts are installed (no readmes in the DCS folder).
        var files = Directory.EnumerateFiles(dest, "*", SearchOption.AllDirectories)
            .Select(f => Path.Combine(target!, Path.GetRelativePath(dest, f)))
            .Where(rel => target != "" || DcsRoots.Contains(rel.Split('\\')[0], StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (files.Count == 0) { Directory.Delete(dest, true); return "That mod has no files."; }
        var entry = new ModEntry { Name = name, Target = target!, Files = files, Added = DateTime.Now };
        // A core-file mod (like the Empty VR Hangar): every file it brings already exists in the DCS install folder and
        // none in Saved Games, so it is meant to replace DCS's own file. Suggest the install folder; you can switch it.
        var root = InstallMods.DcsRoot();
        if (target == "" && root != null
            && files.All(f => File.Exists(Path.Combine(root, f))) && !files.Any(f => File.Exists(Path.Combine(_dcs, f))))
            entry.Location = "Install";
        mods.Add(entry);
        Save(mods);
        var where = entry.InInstall ? "the DCS install folder (it replaces DCS's own file)" : target == "" ? "Saved Games\\DCS" : target;
        return $"Added \"{name}\" ({Count(files.Count, "file")}, goes to {where}). Switch it on to install it.";
    }

    // Folders that sit directly inside Saved Games\DCS.
    private static readonly string[] DcsRoots = { "Mods", "Liveries", "Scripts", "Kneeboard", "Missions", "Config", "Sounds", "Tracks" };

    // Finds the mod's content in the unpacked tree:
    //   * a tree that already starts at Saved Games\DCS level (has Mods\, Liveries\, Scripts\...), possibly inside a wrapper folder;
    //   * an aircraft/tech mod: a folder with entry.lua  -> Mods\aircraft\<that folder>;
    //   * a livery: a folder with description.lua whose parent is named after the aircraft -> Liveries\<aircraft>\<livery>.
    private static (string? Source, string? Target, string? Error) Locate(string staging)
    {
        for (string dir = staging; ;)
        {
            var subs = Directory.GetDirectories(dir).Select(Path.GetFileName).ToArray();
            if (subs.Any(s => DcsRoots.Contains(s, StringComparer.OrdinalIgnoreCase)))
                return (dir, "", null);
            var only = Directory.GetDirectories(dir);
            if (only.Length == 1 && Directory.GetFiles(dir).All(IsReadme)) { dir = only[0]; continue; }
            break;
        }

        var entry = Directory.EnumerateFiles(staging, "entry.lua", SearchOption.AllDirectories).OrderBy(p => p.Length).FirstOrDefault();
        if (entry != null)
        {
            var modDir = Path.GetDirectoryName(entry)!;
            var text = SafeRead(entry);
            var kind = text.Contains("declare_plugin", StringComparison.Ordinal) && text.Contains("\"terrain\"", StringComparison.OrdinalIgnoreCase) ? "terrains"
                     : Path.GetFileName(Path.GetDirectoryName(modDir) ?? "").Equals("tech", StringComparison.OrdinalIgnoreCase) ? "tech" : "aircraft";
            return (modDir, Path.Combine("Mods", kind, Path.GetFileName(modDir)), null);
        }

        var desc = Directory.EnumerateFiles(staging, "description.lua", SearchOption.AllDirectories).OrderBy(p => p.Length).FirstOrDefault();
        if (desc != null)
        {
            var livery = Path.GetDirectoryName(desc)!;
            var aircraft = Path.GetFileName(Path.GetDirectoryName(livery) ?? "");
            if (aircraft != "" && Path.GetFullPath(Path.GetDirectoryName(livery)!) != Path.GetFullPath(staging))
                return (livery, Path.Combine("Liveries", aircraft, Path.GetFileName(livery)), null);
            return (null, null, "This looks like a livery, but it does not say which aircraft it is for. Put it in a folder named after the aircraft " +
                                "(for example F-16C_50\\My Livery) and add that folder.");
        }

        return (null, null, "Flight Tools could not tell where this mod goes. It understands mods laid out like Saved Games\\DCS " +
                            "(with Mods, Liveries or Scripts folders), aircraft/tech mods with an entry.lua, and liveries in an aircraft folder.");
    }

    private static bool IsReadme(string f) =>
        Path.GetExtension(f).ToLowerInvariant() is ".txt" or ".md" or ".pdf" or ".url" or ".jpg" or ".png" or ".rtf";

    // ---------------------------------------------------------------- on / off

    public string TurnOn(string name)
    {
        if (DcsRunning) return "Close DCS first; it locks its files while running.";
        var mods = Load();
        var mod = mods.FirstOrDefault(m => m.Name == name);
        if (mod == null) return "Not found.";
        if (mod.On) return $"\"{name}\" is already on.";
        if (mod.InInstall)
        {
            var result = Tuning.Cleanup.RunModInstall("modapply", name);
            if (result.StartsWith("Done", StringComparison.Ordinal)) MarkOn(name, true);
            return result;
        }

        // Refuse if another mod that is on already owns one of these files.
        foreach (var other in mods.Where(m => m.On && m != mod))
        {
            var clash = other.Files.Intersect(mod.Files, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (clash != null) return $"\"{name}\" and \"{other.Name}\" both change {clash}. Turn \"{other.Name}\" off first.";
        }

        mod.BackedUp.Clear();
        mod.Hashes.Clear();
        var copy = Copy(name);
        foreach (var rel in mod.Files)
        {
            var src = Path.Combine(copy, mod.Target == "" ? rel : rel[(mod.Target.Length + 1)..]);
            var dst = Inside(rel);
            if (File.Exists(dst))
            {
                var bak = Path.Combine(BackupRoot(name), rel);
                Directory.CreateDirectory(Path.GetDirectoryName(bak)!);
                File.Copy(dst, bak, overwrite: true);
                mod.BackedUp.Add(rel);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(src, dst, overwrite: true);
            mod.Hashes[rel] = Hash(dst);
        }
        mod.On = true;
        Save(mods);
        return $"\"{name}\" is on ({Count(mod.Files.Count, "file")} in Saved Games\\DCS" + (mod.BackedUp.Count > 0 ? $", {Count(mod.BackedUp.Count, "replaced file")} backed up" : "") + ").";
    }

    public string TurnOff(string name)
    {
        if (DcsRunning) return "Close DCS first; it locks its files while running.";
        var mods = Load();
        var mod = mods.FirstOrDefault(m => m.Name == name);
        if (mod == null) return "Not found.";
        if (!mod.On) return $"\"{name}\" is already off.";
        if (mod.InInstall)
        {
            var result = Tuning.Cleanup.RunModInstall("modremove", name);
            if (result.StartsWith("Done", StringComparison.Ordinal)) { MarkOn(name, false); return $"\"{name}\" is off. " + result[5..].Trim(); }
            return result;
        }

        int kept = 0;
        foreach (var rel in mod.Files)
        {
            var dst = Inside(rel);
            if (!File.Exists(dst)) continue;
            if (mod.Hashes.TryGetValue(rel, out var h) && Hash(dst) != h)
            {
                // You changed this file after the mod put it there: keep your version in the backup folder.
                var keep = Path.Combine(_library, ".changed", name, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(keep)!);
                File.Move(dst, keep, overwrite: true);
                kept++;
            }
            else File.Delete(dst);
        }
        foreach (var rel in mod.BackedUp)
        {
            var bak = Path.Combine(BackupRoot(name), rel);
            if (File.Exists(bak)) { Directory.CreateDirectory(Path.GetDirectoryName(Inside(rel))!); File.Move(bak, Inside(rel), overwrite: true); }
        }
        RemoveEmptyFolders(mod.Files);
        int restored = mod.BackedUp.Count;
        mod.On = false;
        mod.BackedUp.Clear();
        mod.Hashes.Clear();
        Save(mods);
        return $"\"{name}\" is off." + (restored > 0 ? $" {Count(restored, "replaced file")} put back." : "") +
               (kept > 0 ? $" {Count(kept, "file")} you had changed kept in Flight Tools' mods\\.changed folder." : "");
    }

    // Takes a mod out of the library (turning it off first). Our copy goes to the Recycle Bin.
    public string Remove(string name)
    {
        var mods = Load();
        var mod = mods.FirstOrDefault(m => m.Name == name);
        if (mod == null) return "Not found.";
        if (mod.On)
        {
            var off = TurnOff(name);
            if (!off.Contains("is off")) return off;
            mods = Load();
            mod = mods.First(m => m.Name == name);
        }
        var copy = Copy(name);
        if (Directory.Exists(copy))
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(copy, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        mods.Remove(mod);
        Save(mods);
        return $"Removed \"{name}\" from your mod list (its copy is in the Recycle Bin).";
    }

    // ---------------------------------------------------------------- mods installed by hand (read-only)

    // A mod found in Saved Games\DCS that Flight Tools did not put there. It is shown as on, and left exactly as it is.
    public sealed record FoundMod(string Rel, string Name, string Kind);

    // Scans for mods installed by hand: Mods\aircraft, Mods\tech and Mods\terrains folders, and livery folders
    // (Liveries\<aircraft>\<livery>). Read-only: nothing in DCS is changed by the scan.
    public List<FoundMod> FoundMods()
    {
        var managed = Load().Where(m => m.On).Select(m => m.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = new List<FoundMod>();
        foreach (var kind in new[] { "aircraft", "tech", "terrains" })
        {
            var dir = Path.Combine(_dcs, "Mods", kind);
            if (!Directory.Exists(dir)) continue;
            foreach (var d in Directory.GetDirectories(dir))
            {
                var rel = Path.Combine("Mods", kind, Path.GetFileName(d));
                if (!managed.Contains(rel)) list.Add(new FoundMod(rel, Path.GetFileName(d), kind == "aircraft" ? "Aircraft mod" : kind == "tech" ? "Tech mod" : "Terrain mod"));
            }
        }
        var liveries = Path.Combine(_dcs, "Liveries");
        if (Directory.Exists(liveries))
            foreach (var aircraft in Directory.GetDirectories(liveries))
                foreach (var d in Directory.GetDirectories(aircraft))
                {
                    var rel = Path.Combine("Liveries", Path.GetFileName(aircraft), Path.GetFileName(d));
                    if (!managed.Contains(rel)) list.Add(new FoundMod(rel, $"{Path.GetFileName(d)} ({Path.GetFileName(aircraft)})", "Livery"));
                }
        return list;
    }

    // "Let Flight Tools manage it": copies a hand-installed mod into the library and lists it as ON. Nothing in DCS is
    // moved or changed; from then on the On/Off switch works on it like any other mod.
    // One at a time: clicking Manage on several mods quickly used to run copies side by side, and each one saved the
    // mod list over the others' (a copy ended up in the library but missing from the list).
    private static readonly object AdoptLock = new();

    public string Adopt(FoundMod found)
    {
        lock (AdoptLock) return AdoptOne(found);
    }

    private string AdoptOne(FoundMod found)
    {
        var src = Inside(found.Rel);
        if (!Directory.Exists(src)) return "That folder is no longer there.";
        var mods = Load();
        var name = SafeName(found.Name);
        if (mods.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return $"\"{name}\" is already in your mod list.";
        var dest = Copy(name);
        // A copy left in the library without a list entry (from the old side-by-side bug, or an interrupted copy) is
        // replaced with a fresh one.
        if (Directory.Exists(dest)) Directory.Delete(dest, true);
        try
        {
            CopyTree(src, dest);
            var files = Directory.EnumerateFiles(dest, "*", SearchOption.AllDirectories)
                .Select(f => Path.Combine(found.Rel, Path.GetRelativePath(dest, f))).ToList();
            var entry = new ModEntry { Name = name, Target = found.Rel, Files = files, Added = DateTime.Now, On = true };
            foreach (var rel in files) if (File.Exists(Inside(rel))) entry.Hashes[rel] = Hash(Inside(rel));
            mods = Load();   // re-read: the list may have changed (a switch, a zip) during the long copy
            mods.Add(entry);
            Save(mods);
            return $"Flight Tools now manages \"{name}\" ({Count(files.Count, "file")}). It is still on; nothing in DCS was changed.";
        }
        catch (Exception ex)
        {
            try { if (Directory.Exists(dest)) Directory.Delete(dest, true); } catch { }
            return "Could not take it over: " + ex.Message;
        }
    }

    // ---------------------------------------------------------------- helpers

    // A path inside Saved Games\DCS, refusing anything that would land outside it.
    private string Inside(string rel)
    {
        var root = Path.GetFullPath(_dcs) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(_dcs, rel));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException($"Refused a path outside Saved Games\\DCS: {rel}");
        return full;
    }

    private void RemoveEmptyFolders(IEnumerable<string> files)
    {
        var root = Path.GetFullPath(_dcs).TrimEnd('\\');
        foreach (var dir in files.Select(f => Path.GetDirectoryName(Inside(f))!).Distinct().OrderByDescending(d => d.Length))
        {
            for (var d = dir; d != null && d.Length > root.Length; d = Path.GetDirectoryName(d))
            {
                if (DcsRoots.Any(r => Path.Combine(root, r).Equals(d, StringComparison.OrdinalIgnoreCase))) break;   // never remove Mods\, Liveries\ ...
                try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); else break; }
                catch (Exception) { break; }
            }
        }
    }

    private static void CopyTree(string from, string to)
    {
        var src = new DirectoryInfo(from);
        if ((src.Attributes & FileAttributes.ReparsePoint) != 0) return;          // do not follow links
        Directory.CreateDirectory(to);
        foreach (var f in src.EnumerateFiles())
            if ((f.Attributes & FileAttributes.ReparsePoint) == 0) f.CopyTo(Path.Combine(to, f.Name));
        foreach (var d in src.EnumerateDirectories()) CopyTree(d.FullName, Path.Combine(to, d.Name));
    }

    private static string Count(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";

    private static string Hash(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    private static string SafeRead(string f)
    {
        try { return File.ReadAllText(f); } catch (Exception) { return ""; }
    }

    private static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim().Trim('.');
        return name.Length == 0 ? "mod" : name.StartsWith('.') ? "_" + name : name;
    }
}
