using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace FlightTools.Tuning;

// The only folder Flight Tools' admin helpers ever write to: %ProgramData%\FlightTools.
//
// Why: the admin helpers run with full rights. If they wrote or deleted files in a folder any program can change
// (like %LOCALAPPDATA%), a malicious program could swap a file for a link to a Windows file and trick the helper into
// overwriting or deleting it, or edit a saved "original state" so Restore switches risky services back on.
// So the admin side keeps its records here, in a folder only administrators can change (everyone may read it,
// which is how the normal app shows results), and it refuses a folder that looks tampered with.
public static class AdminStore
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FlightTools");

    private static string PathOf(string name) => Path.Combine(Dir, name);

    private static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier System_ = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    // ---------------------------------------------------------------- read (normal app and admin side)

    public static string? Read(string name)
    {
        try
        {
            var p = PathOf(name);
            if (!File.Exists(p) || IsLink(p) || IsLink(Dir)) return null;
            return File.ReadAllText(p);
        }
        catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------- write (admin side only)

    private static bool _secured;

    // Creates the folder admin-only, or takes over and locks down one that was there before, emptying it if it was
    // not created by an administrator (anything inside could be a planted link). Throws if the folder is itself a link.
    public static void Secure()
    {
        if (_secured) return;
        var di = new DirectoryInfo(Dir);
        if (di.Exists && IsLink(Dir)) throw new IOException($"{Dir} is a link, not a folder; Flight Tools will not use it.");

        var sec = new DirectorySecurity();
        sec.SetOwner(Admins);
        sec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        sec.AddAccessRule(new FileSystemAccessRule(Admins, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        sec.AddAccessRule(new FileSystemAccessRule(System_, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        sec.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));

        if (!di.Exists)
        {
            di.Create(sec);
        }
        else
        {
            var owner = di.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            bool trusted = owner != null && (owner.Equals(Admins) || owner.Equals(System_));
            di.SetAccessControl(sec);            // lock it first, so nothing new can be planted while we clean
            if (!trusted)
                foreach (var entry in di.EnumerateFileSystemInfos())
                {
                    // Deleting a link removes only the link, never what it points at.
                    if (entry is DirectoryInfo d) d.Delete(recursive: !IsLink(d.FullName)); else entry.Delete();
                }
        }
        _secured = true;
    }

    // Writes a new file and swaps it in, so an existing (possibly hard-linked) file is replaced, never written through.
    public static void Write(string name, string text)
    {
        Secure();
        var target = PathOf(name);
        var temp = PathOf($"{name}.{Guid.NewGuid():N}.tmp");
        using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var w = new StreamWriter(fs))
            w.Write(text);
        File.Move(temp, target, overwrite: true);
    }

    // A path inside the admin-only folder (subfolders allowed); refuses anything that would land outside it.
    public static string Inside(string relative)
    {
        var root = Path.GetFullPath(Dir) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(Dir, relative));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException($"Refused a path outside {Dir}: {relative}");
        return full;
    }

    // Copies a file into the admin-only folder (new file swapped in, like Write). Admin side only.
    public static void CopyIn(string relative, string source)
    {
        Secure();
        var target = Inside(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);       // inherits the admin-only permissions
        var temp = target + $".{Guid.NewGuid():N}.tmp";
        File.Copy(source, temp, overwrite: false);
        File.Move(temp, target, overwrite: true);
    }

    public static void DeleteTree(string relative)
    {
        Secure();
        var p = Inside(relative);
        if (Directory.Exists(p) && !IsLink(p)) Directory.Delete(p, recursive: true);
    }

    public static void Delete(string name)
    {
        Secure();
        var p = PathOf(name);
        if (File.Exists(p)) File.Delete(p);
    }

    private static bool IsLink(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception) { return false; }
    }
}
