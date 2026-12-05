using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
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
//   * Admin is used only when the DCS folder really needs it (only administrators can change it, as under Program Files).
//     A folder any program can change (Steam, D:\DCS) is handled by the normal app with no admin prompt, because an
//     admin step there could be redirected by a planted folder link into Windows itself.
//   * The admin step refuses links anywhere on the way, both in the DCS folder and in the mod's own copy.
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

    // Records and saved originals: in the admin-only folder when the DCS folder needs admin, otherwise in your own
    // app folder (a folder anyone can change gains nothing from admin-only records).
    private static string UserDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "install-mods");

    private static string? StoreRead(bool admin, string name)
    {
        if (admin) return AdminStore.Read(name);
        try { var p = Path.Combine(UserDir, name); return File.Exists(p) ? File.ReadAllText(p) : null; } catch (Exception) { return null; }
    }

    private static void StoreWrite(bool admin, string name, string text)
    {
        if (admin) { AdminStore.Write(name, text); return; }
        Directory.CreateDirectory(UserDir);
        File.WriteAllText(Path.Combine(UserDir, name), text);
    }

    private static string StoreInside(bool admin, string rel)
    {
        if (admin) return AdminStore.Inside(rel);
        var root = Path.GetFullPath(UserDir) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(UserDir, rel));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("Refused a path outside the app folder.");
        return full;
    }

    private static void StoreCopyIn(bool admin, string rel, string source)
    {
        if (admin) { AdminStore.CopyIn(rel, source); return; }
        var target = StoreInside(false, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, overwrite: true);
    }

    private static void StoreDeleteTree(bool admin, string rel)
    {
        if (admin) { AdminStore.DeleteTree(rel); return; }
        var p = StoreInside(false, rel);
        if (Directory.Exists(p)) Directory.Delete(p, recursive: true);
    }

    // True when only administrators (and Windows itself) can change this folder. Any rule that lets another account
    // or group write, create, delete or change permissions there counts as "anyone can change it".
    public static bool NeedsAdmin(string folder)
    {
        try
        {
            var trusted = new[]
            {
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                new SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"),   // TrustedInstaller
                new SecurityIdentifier(WellKnownSidType.CreatorOwnerSid, null),
            };
            const FileSystemRights write = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes
                | FileSystemRights.WriteAttributes | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.Delete
                | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
            var acl = new DirectoryInfo(folder).GetAccessControl();
            var owner = acl.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (owner == null || !trusted.Contains(owner)) return false;
            foreach (FileSystemAccessRule r in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                if (r.AccessControlType == AccessControlType.Allow && (r.FileSystemRights & write) != 0
                    && r.IdentityReference is SecurityIdentifier sid && !trusted.Contains(sid))
                    return false;
            return true;
        }
        catch (Exception) { return false; }
    }

    // Every folder from root down to (and including) the file's own folder: none may be a link, and in admin mode
    // none may be changeable by other programs (so nothing can be swapped for a link while the admin step runs).
    private static string? PathProblem(string root, string full, bool admin)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd('\\');
        var dir = Path.GetDirectoryName(full);
        while (dir != null && dir.Length >= rootFull.Length)
        {
            if (Directory.Exists(dir))
            {
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return $"{dir} is a link, refused";
                if (admin && !NeedsAdmin(dir)) return $"{dir} can be changed without admin, refused";
            }
            if (dir.Equals(rootFull, StringComparison.OrdinalIgnoreCase)) break;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    // The normal app's entry point: admin only when the DCS folder needs it.
    public static string Run(string verb, string name)
    {
        var root = DcsRoot();
        if (root != null && Directory.Exists(root) && !NeedsAdmin(root))
            return verb == "modapply" ? Apply(name, admin: false) : Remove(name, admin: false);
        return Tuning.Cleanup.RunModInstall(verb, name);
    }

    // The DCS install folder (where DCS.exe's bin folder sits), from DCS's registry entry or the usual places.
    public static string? DcsRoot() => Launch.DcsRoot(Launch.FindDcs() ?? "");

    public static List<ModRecord> Records() => Records(AdminMode());

    private static bool AdminMode() => DcsRoot() is string r && Directory.Exists(r) && NeedsAdmin(r);

    private static List<ModRecord> Records(bool admin)
    {
        var text = StoreRead(admin, RecordName);
        try { return text == null ? new() : JsonSerializer.Deserialize<List<ModRecord>>(text) ?? new(); }
        catch (Exception) { return new(); }
    }

    private static void SaveRecords(bool admin, List<ModRecord> records) =>
        StoreWrite(admin, RecordName, JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));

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

    private static string? Check(string root, string rel, bool admin)
    {
        if (Blocked.Contains(Path.GetExtension(rel).ToLowerInvariant())) return $"{rel}: program files are never copied into DCS";
        // MissionScripting.lua is DCS's lock that keeps mission scripts away from your files and programs.
        if (Path.GetFileName(rel).Equals("MissionScripting.lua", StringComparison.OrdinalIgnoreCase))
            return $"{rel}: this is DCS's safety lock for mission scripts; Flight Tools never replaces it";
        var full = Path.GetFullPath(Path.Combine(root, rel));
        if (!full.StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return $"{rel}: outside the DCS folder";
        if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return $"{rel}: is a link, refused";
        return PathProblem(root, full, admin) is string p ? $"{rel}: {p}" : null;
    }

    // The mod's own copy (in your app folder): no links on the way, so the admin step only ever reads the mod's files.
    private static string? SourceProblem(string library, string source)
    {
        if (!File.Exists(source)) return $"{Path.GetFileName(source)}: missing from the mod's copy";
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) return $"{Path.GetFileName(source)}: is a link, refused";
        var lib = Path.GetFullPath(library).TrimEnd('\\');
        var dir = Path.GetDirectoryName(Path.GetFullPath(source));
        if (dir == null || !dir.StartsWith(lib, StringComparison.OrdinalIgnoreCase)) return "the mod's copy is outside the mod library, refused";
        // Down to and including the library folder itself and its FlightTools parent (a link there would redirect it all).
        var stop = Path.GetDirectoryName(Path.GetDirectoryName(lib)) ?? lib;
        while (dir != null && dir.Length > stop.Length)
        {
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return $"{dir} is a link, refused";
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    public static string AdminApply(string name) => Apply(name, admin: true);
    public static string AdminRemove(string name) => Remove(name, admin: true);

    // The admin step works only on a DCS folder inside Program Files that only administrators can change, with no
    // link or user-changeable folder anywhere between Program Files and it. (Where the path came from doesn't matter
    // then: nothing a normal program can make passes these checks.) Any other folder gets the no-admin path.
    private static string? RootFor(bool admin)
    {
        var root = DcsRoot();
        if (root == null || !Directory.Exists(root)) return null;
        if (!admin) return NeedsAdmin(root) ? null : root;
        if (!NeedsAdmin(root)) return null;
        var full = Path.GetFullPath(root).TrimEnd('\\');
        foreach (var pf in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var pfPath = Environment.GetFolderPath(pf);
            if (string.IsNullOrEmpty(pfPath)) continue;
            var baseDir = Path.GetFullPath(pfPath).TrimEnd('\\');
            if (full.StartsWith(baseDir + "\\", StringComparison.OrdinalIgnoreCase)
                && PathProblem(baseDir, Path.Combine(full, "x"), admin: true) == null)
                return root;
        }
        return null;
    }

    private static string Apply(string name, bool admin)
    {
        if (System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0) return "Close DCS first.";
        var root = RootFor(admin);
        if (root == null) return admin ? "Nothing was changed: the DCS install folder was not found, or it doesn't need admin." : "The DCS install folder was not found.";
        var (mod, error) = Request(name);
        if (mod == null) return error!;
        var manager = new ModManager(".", ModManager.DefaultLibrary);

        foreach (var rel in mod.Files)
        {
            if (Check(root, rel, admin) is string problem) return "Nothing was changed. " + problem;
            if (SourceProblem(ModManager.DefaultLibrary, manager.SourceOf(mod, rel)) is string bad) return "Nothing was changed. " + bad;
        }

        var records = Records(admin);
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
                StoreCopyIn(admin, BackupRel(name, rel), target);
                file.HadOriginal = true;
                file.ExistedBefore = true;
            }
            else if (!exists) { file.HadOriginal = false; file.ExistedBefore ??= false; }
            else file.ExistedBefore ??= true;     // the mod was already in place (copied by hand): no original to save

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            CopyChecked(source, target);
            file.ModHash = Hash(target);
            written++;
        }
        rec.DcsVersion = Launch.DcsVersion(Path.Combine(root, "bin", "DCS.exe")) ?? "";
        rec.Applied = DateTime.Now;
        SaveRecords(admin, records);
        return $"Done: {written} file{(written == 1 ? "" : "s")} in the DCS install folder replaced; the originals are saved for when you switch it off.";
    }

    private static string Remove(string name, bool admin)
    {
        if (System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0) return "Close DCS first.";
        var root = RootFor(admin);
        if (root == null) return admin ? "Nothing was changed: the DCS install folder was not found, or it doesn't need admin." : "The DCS install folder was not found.";
        var records = Records(admin);
        var rec = records.FirstOrDefault(r => r.Name == name);
        if (rec == null) return "Done: nothing of this mod was in the DCS folder.";

        int restored = 0, kept = 0, unknown = 0;
        foreach (var f in rec.Files)
        {
            if (Check(root, f.Rel, admin) != null) continue;
            var target = Path.Combine(root, f.Rel);
            bool ours = File.Exists(target) && Hash(target) == f.ModHash;
            if (!ours) { kept++; continue; }                     // DCS already replaced it with its own (newer) file
            var backup = StoreInside(admin, BackupRel(name, f.Rel));
            if (f.HadOriginal && File.Exists(backup)) { File.Copy(backup, target, overwrite: true); restored++; }
            else if (f.ExistedBefore == false) { File.Delete(target); restored++; }   // a file the mod added that DCS never had
            else unknown++;                                       // DCS's original was never available: leave it, never delete
        }
        StoreDeleteTree(admin, Path.Combine("install-backup", Safe(name)));
        records.Remove(rec);
        SaveRecords(admin, records);
        var text = restored > 0 ? $"Done: DCS's original file{(restored == 1 ? "" : "s")} put back" : "Done";
        if (kept > 0) text += $"; {kept} had already been replaced by a DCS update and were left as DCS has them";
        if (unknown > 0) text += $". {unknown} file{(unknown == 1 ? " was" : "s were")} already modded before Flight Tools took over, so DCS's original was never saved: " +
                                 "the mod's file is left in place. Use Repair DCS on the Launcher to get DCS's own file back";
        return text + ".";
    }

    // After a DCS update: save DCS's new original, then put the mod's file back.

    // Copies the mod's file only if the file Windows actually opened is the one that was checked (not something a
    // link swapped in a moment later), so the admin step can never be made to copy another file of this PC.
    private static void CopyChecked(string source, string target)
    {
        using var src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        var buf = new System.Text.StringBuilder(1024);
        uint n = GetFinalPathNameByHandle(src.SafeFileHandle, buf, (uint)buf.Capacity, 0);
        if (n == 0 || n >= buf.Capacity) throw new IOException("Could not confirm the mod's file.");
        var opened = buf.ToString();
        if (opened.StartsWith(@"\\?\", StringComparison.Ordinal)) opened = opened[4..];
        if (!opened.Equals(Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
            throw new IOException($"{Path.GetFileName(source)} is a link, refused.");
        using var dst = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
        src.CopyTo(dst);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, System.Text.StringBuilder path, uint length, uint flags);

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
