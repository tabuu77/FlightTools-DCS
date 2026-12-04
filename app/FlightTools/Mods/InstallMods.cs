using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using FlightTools.Launcher;
using FlightTools.Tuning;

namespace FlightTools.Mods;

// Core-file mods: mods that replace one of DCS's own files in the DCS INSTALL folder (for example the Empty VR Hangar,
// which swaps Scripts\DemoScenes\sceneVR.lua for an empty scene to save video memory in VR).
//
// Safety rules this file follows:
//   * Writing in the install folder needs admin, so it runs in Flight Tools' one-off admin helper (one Windows prompt).
//   * Only files inside the DCS install folder are touched (found from DCS's own registry entry, not from a settings
//     file), and never program files: .exe, .dll, .bat, scripts for Windows and the like are refused outright.
//   * Every original DCS file is copied into the admin-only %ProgramData%\FlightTools folder before it is replaced,
//     together with a fingerprint (SHA-256) of what the mod wrote. Off puts the originals back.
//   * A DCS update puts its own files back. Flight Tools notices (the file no longer matches the fingerprint) and offers
//     Re-apply, which first saves the NEW original, so Off always restores the file from your current DCS version.
//   * Changing DCS's own files can make some multiplayer servers reject you (integrity check); the page says so.
public static class InstallMods
{
    private static readonly string[] Blocked =
        { ".exe", ".dll", ".sys", ".bat", ".cmd", ".com", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".msi",
          ".scr", ".lnk", ".reg", ".cpl", ".ocx", ".drv", ".jar", ".hta", ".pif", ".url" };

    public sealed class FileRecord
    {
        public string Rel { get; set; } = "";
        public string ModHash { get; set; } = "";     // what we wrote
        public bool HadOriginal { get; set; }         // DCS had a file there; its copy is in the backup folder
        // Was there a file at that spot before Flight Tools wrote? null = not recorded (older records) or unknown.
        // When the mod was already in place by hand, DCS's real original is not available to back up; Off then leaves
        // the file alone and points to Repair DCS instead of deleting a file DCS needs.
        public bool? ExistedBefore { get; set; }
    }

    public sealed class ModRecord
    {
        public string Name { get; set; } = "";
        public string DcsVersion { get; set; } = "";
        public DateTime Applied { get; set; }
        public List<FileRecord> Files { get; set; } = new();
    }

    private const string RecordName = "install-mods.json";
    private static string BackupRel(string mod, string rel) => Path.Combine("install-backup", Safe(mod), rel);

    // The DCS install folder (where DCS.exe's bin folder sits), from DCS's registry entry or the usual places.
    public static string? DcsRoot() => Launch.DcsRoot(Launch.FindDcs() ?? "");

    public static List<ModRecord> Records()
    {
        var text = AdminStore.Read(RecordName);
        try { return text == null ? new() : JsonSerializer.Deserialize<List<ModRecord>>(text) ?? new(); }
        catch (Exception) { return new(); }
    }

    private static void SaveRecords(List<ModRecord> records) =>
        AdminStore.Write(RecordName, JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));

    // ---------------------------------------------------------------- read-only checks (normal app)

    // True when a mod that is on no longer matches what Flight Tools put there: a DCS update (or repair) replaced it.
    public static bool NeedsReapply(string name)
    {
        var root = DcsRoot();
        var rec = Records().FirstOrDefault(r => r.Name == name);
        if (root == null || rec == null) return false;
        return rec.Files.Any(f =>
        {
            var p = Path.Combine(root, f.Rel);
            return !File.Exists(p) || Hash(p) != f.ModHash;
        });
    }

    // ---------------------------------------------------------------- admin side (FlightTools.exe --cleanup mod...)

    private static (ModEntry? Mod, string? Error) Request(string name)
    {
        var mods = new ModManager(".", ModManager.DefaultLibrary).Load();
        var mod = mods.FirstOrDefault(m => m.Name == name);
        if (mod == null) return (null, "That mod is not in Flight Tools' list.");
        if (!mod.InInstall || mod.Target != "") return (null, "That mod is not set to go into the DCS install folder.");
        return (mod, null);
    }

    private static string? Check(string root, string rel)
    {
        if (Blocked.Contains(Path.GetExtension(rel).ToLowerInvariant())) return $"{rel}: program files are never copied into DCS";
        var full = Path.GetFullPath(Path.Combine(root, rel));
        if (!full.StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return $"{rel}: outside the DCS folder";
        if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return $"{rel}: is a link, refused";
        return null;
    }

    public static string AdminApply(string name)
    {
        if (System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0) return "Close DCS first.";
        var root = DcsRoot();
        if (root == null) return "The DCS install folder was not found.";
        var (mod, error) = Request(name);
        if (mod == null) return error!;
        var manager = new ModManager(".", ModManager.DefaultLibrary);

        foreach (var rel in mod.Files)
            if (Check(root, rel) is string problem) return "Nothing was changed. " + problem;

        var records = Records();
        var rec = records.FirstOrDefault(r => r.Name == name);
        if (rec == null) { rec = new ModRecord { Name = name }; records.Add(rec); }

        int written = 0;
        foreach (var rel in mod.Files)
        {
            var target = Path.Combine(root, rel);
            var source = manager.SourceOf(mod, rel);
            var file = rec.Files.FirstOrDefault(f => f.Rel.Equals(rel, StringComparison.OrdinalIgnoreCase));
            if (file == null) { file = new FileRecord { Rel = rel }; rec.Files.Add(file); }

            // Save DCS's current original first, unless what is there is already the mod's file.
            bool exists = File.Exists(target);
            if (exists && Hash(target) != Hash(source))
            {
                AdminStore.CopyIn(BackupRel(name, rel), target);
                file.HadOriginal = true;
                file.ExistedBefore = true;
            }
            else if (!exists) { file.HadOriginal = false; file.ExistedBefore ??= false; }
            else file.ExistedBefore ??= true;     // the mod was already in place (copied by hand): no original to save

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
            file.ModHash = Hash(target);
            written++;
        }
        rec.DcsVersion = Launch.DcsVersion(Path.Combine(root, "bin", "DCS.exe")) ?? "";
        rec.Applied = DateTime.Now;
        SaveRecords(records);
        return $"Done: {written} file{(written == 1 ? "" : "s")} in the DCS install folder replaced; the originals are saved for when you switch it off.";
    }

    public static string AdminRemove(string name)
    {
        if (System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0) return "Close DCS first.";
        var root = DcsRoot();
        if (root == null) return "The DCS install folder was not found.";
        var records = Records();
        var rec = records.FirstOrDefault(r => r.Name == name);
        if (rec == null) return "Done: nothing of this mod was in the DCS folder.";

        int restored = 0, kept = 0, unknown = 0;
        foreach (var f in rec.Files)
        {
            if (Check(root, f.Rel) != null) continue;
            var target = Path.Combine(root, f.Rel);
            bool ours = File.Exists(target) && Hash(target) == f.ModHash;
            if (!ours) { kept++; continue; }                     // DCS already replaced it with its own (newer) file
            var backup = AdminStore.Inside(BackupRel(name, f.Rel));
            if (f.HadOriginal && File.Exists(backup)) { File.Copy(backup, target, overwrite: true); restored++; }
            else if (f.ExistedBefore == false) { File.Delete(target); restored++; }   // a file the mod added that DCS never had
            else unknown++;                                       // DCS's original was never available: leave it, never delete
        }
        AdminStore.DeleteTree(Path.Combine("install-backup", Safe(name)));
        records.Remove(rec);
        SaveRecords(records);
        var text = restored > 0 ? $"Done: DCS's original file{(restored == 1 ? "" : "s")} put back" : "Done";
        if (kept > 0) text += $"; {kept} had already been replaced by a DCS update and were left as DCS has them";
        if (unknown > 0) text += $". {unknown} file{(unknown == 1 ? " was" : "s were")} already modded before Flight Tools took over, so DCS's original was never saved: " +
                                 "the mod's file is left in place. Use Repair DCS on the Launcher to get DCS's own file back";
        return text + ".";
    }

    // After a DCS update: save DCS's new original, then put the mod's file back.
    public static string AdminReapply(string name) => AdminApply(name);

    private static string Hash(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    private static string Safe(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim('.', ' ');
    }
}
