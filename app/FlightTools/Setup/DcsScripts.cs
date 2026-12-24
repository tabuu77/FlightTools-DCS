using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.VisualBasic.FileIO;

namespace FlightTools.Setup;

// Puts Flight Tools' two small DCS scripts into each DCS Saved Games folder, and takes them out again.
//
//   Scripts\FlightTools\FlightToolsExport.lua   sends flight data to Flight Tools (send-only, 127.0.0.1)
//   Scripts\Hooks\FlightToolsHook.lua           notes the mission name and map for the logbook
//   Scripts\FlightTools\FlightToolsWaypoints.lua types CH-47F waypoints into the CDU (loaded by the export script)
//   Scripts\Hooks\FlightToolsWaypointsHook.lua  the in-game waypoint bar (+ its two .dlg layout files)
//   Scripts\Export.lua                          gets ONE line that loads our export script
//
// Safety rules this file follows:
//   * Export.lua is backed up before its first change, and only our one line is ever added or removed. Lines that
//     belong to other tools (SRS, TheWay, Tacview...) are never touched or reordered.
//   * The scripts come from inside FlightTools.exe itself, not from a download.
//   * Only DCS's Saved Games folders are touched; the DCS install folder never is.
//   * Removing sends our files to the Recycle Bin.
public enum ScriptState { NotInstalled, Installed, Outdated }

public sealed record DcsFolder(string Path, ScriptState State)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

public static class DcsScripts
{
    public const string ExportLine = "pcall(function() local lfs=require('lfs');dofile(lfs.writedir()..'Scripts/FlightTools/FlightToolsExport.lua'); end)";
    private const string Marker = "Scripts/FlightTools/FlightToolsExport.lua";

    private static readonly (string Resource, string RelativePath)[] Files =
    {
        ("FlightToolsExport.lua", @"Scripts\FlightTools\FlightToolsExport.lua"),
        ("FlightToolsHook.lua", @"Scripts\Hooks\FlightToolsHook.lua"),
        ("FlightToolsWaypoints.lua", @"Scripts\FlightTools\FlightToolsWaypoints.lua"),
        ("WaypointsOverlay.dlg", @"Scripts\FlightTools\WaypointsOverlay.dlg"),
        ("WaypointsCrosshair.dlg", @"Scripts\FlightTools\WaypointsCrosshair.dlg"),
        ("FlightToolsWaypointsHook.lua", @"Scripts\Hooks\FlightToolsWaypointsHook.lua"),
    };

    // ---------------------------------------------------------------- finding DCS's Saved Games folders

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    // Saved Games can be moved to another drive, so ask Windows where it is.
    public static string SavedGamesFolder() => SavedGames();

    private static string SavedGames()
    {
        try
        {
            if (SHGetKnownFolderPath(new Guid("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4"), 0, IntPtr.Zero, out var p) == 0)
            {
                var path = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                if (!string.IsNullOrEmpty(path)) return path;
            }
        }
        catch (Exception) { }
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games");
    }

    // DCS and DCS.openbeta (older installs). A folder only counts once DCS has run there (it has Config or Logs).
    public static List<DcsFolder> Folders()
    {
        var list = new List<DcsFolder>();
        foreach (var name in new[] { "DCS", "DCS.openbeta" })
        {
            var dir = System.IO.Path.Combine(SavedGames(), name);
            if (!Directory.Exists(System.IO.Path.Combine(dir, "Config")) && !Directory.Exists(System.IO.Path.Combine(dir, "Logs"))) continue;
            list.Add(new DcsFolder(dir, StateOf(dir)));
        }
        return list;
    }

    private static ScriptState StateOf(string dir)
    {
        bool lineThere = ExportText(dir).Contains(Marker, StringComparison.Ordinal);
        bool anyFile = false, allCurrent = true;
        foreach (var (res, rel) in Files)
        {
            var path = System.IO.Path.Combine(dir, rel);
            if (!File.Exists(path)) { allCurrent = false; continue; }
            anyFile = true;
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(Embedded(res))) allCurrent = false;
        }
        if (!lineThere && !anyFile) return ScriptState.NotInstalled;
        return lineThere && allCurrent ? ScriptState.Installed : ScriptState.Outdated;
    }

    // True when DCS has a Saved Games folder but none of them loads our export script, so no flight data can arrive.
    public static bool NeedsSetup()
    {
        var folders = Folders();
        if (folders.Count == 0) return false;
        foreach (var f in folders)
            if (ExportText(f.Path).Contains(Marker, StringComparison.Ordinal)) return false;
        return true;
    }

    private static string ExportText(string dir)
    {
        var p = System.IO.Path.Combine(dir, "Scripts", "Export.lua");
        try { return File.Exists(p) ? File.ReadAllText(p) : ""; } catch (Exception) { return ""; }
    }

    private static byte[] Embedded(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                      ?? throw new InvalidOperationException($"{name} is missing from FlightTools.exe");
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    // ---------------------------------------------------------------- refresh after an app update

    private static string RefreshedFile => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "scripts-refreshed-for.txt");

    // After Flight Tools updates, puts the new scripts into every DCS folder that already HAS them (outdated copies
    // only; folders without them are left alone). Runs once per app version, so a hand-copied test script is not
    // overwritten again on every start. If DCS is running it waits for the next start.
    public static void RefreshAfterUpdate()
    {
        try
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";
            string done = File.Exists(RefreshedFile) ? File.ReadAllText(RefreshedFile).Trim() : "";
            if (done == version) return;
            if (System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0) return;
            foreach (var f in Folders())
                if (f.State == ScriptState.Outdated && ExportText(f.Path).Contains(Marker, StringComparison.Ordinal))
                    Install(f.Path);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(RefreshedFile)!);
            File.WriteAllText(RefreshedFile, version);
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- install / remove

    // Copies our scripts in (replacing older copies of OUR files only) and adds our line to Export.lua if missing.
    public static string Install(string dir)
    {
        try
        {
            if (System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0)
                return "Close DCS first; it reads these scripts when a mission starts.";
            foreach (var (res, rel) in Files)
            {
                var path = System.IO.Path.Combine(dir, rel);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, Embedded(res));
            }

            var export = System.IO.Path.Combine(dir, "Scripts", "Export.lua");
            var text = File.Exists(export) ? File.ReadAllText(export) : "";
            if (!text.Contains(Marker, StringComparison.Ordinal))
            {
                Backup(export);
                var nl = text.Contains("\r\n") ? "\r\n" : "\n";
                var addition = (text.Length == 0 || text.EndsWith('\n') ? "" : nl) + ExportLine + nl;
                File.AppendAllText(export, addition);
            }
            return $"Installed in {System.IO.Path.GetFileName(dir)}. It starts working at your next mission.";
        }
        catch (Exception ex) { return $"Could not install in {System.IO.Path.GetFileName(dir)}: {ex.Message}"; }
    }

    // Takes out our line and sends our files to the Recycle Bin. Other tools' lines stay exactly as they are.
    public static string Remove(string dir)
    {
        try
        {
            if (System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0)
                return "Close DCS first.";
            var export = System.IO.Path.Combine(dir, "Scripts", "Export.lua");
            if (File.Exists(export) && !Linked(export))
            {
                var text = File.ReadAllText(export);
                if (text.Contains(Marker, StringComparison.Ordinal))
                {
                    Backup(export);
                    var nl = text.Contains("\r\n") ? "\r\n" : "\n";
                    var kept = text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !l.Contains(Marker, StringComparison.Ordinal));
                    File.WriteAllText(export, string.Join(nl, kept));
                }
            }
            foreach (var (_, rel) in Files)
            {
                var path = System.IO.Path.Combine(dir, rel);
                if (File.Exists(path) && !Linked(path)) FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            return $"Removed from {System.IO.Path.GetFileName(dir)} (our files are in the Recycle Bin).";
        }
        catch (Exception ex) { return $"Could not remove from {System.IO.Path.GetFileName(dir)}: {ex.Message}"; }
    }

    // The uninstaller runs this with admin rights inside your own folders, so a file, or any folder between it and
    // Saved Games, that is a link (which could point somewhere else on the PC) is left alone.
    private static bool Linked(string path)
    {
        try
        {
            var stop = System.IO.Path.GetFullPath(SavedGames()).TrimEnd('\\');
            for (var p = System.IO.Path.GetFullPath(path); p != null && p.Length > stop.Length; p = System.IO.Path.GetDirectoryName(p))
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return true;
            return false;
        }
        catch (Exception) { return true; }
    }

    // One backup per change, next to the file: Export.lua.flighttools-20261121-154500.bak
    private static void Backup(string export)
    {
        if (!File.Exists(export)) return;
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var target = $"{export}.flighttools-{stamp}.bak";
        for (int i = 2; File.Exists(target); i++) target = $"{export}.flighttools-{stamp}-{i}.bak";   // two changes in one second
        File.Copy(export, target, overwrite: false);
    }

    // ---------------------------------------------------------------- first start

    private static string AskedFile => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "setup-asked.txt");

    // True once, on a PC where DCS exists but Flight Tools is not set up and the player has not been asked yet.
    public static bool ShouldAsk()
    {
        if (File.Exists(AskedFile)) return false;
        var folders = Folders();
        return folders.Count > 0 && folders.All(f => f.State == ScriptState.NotInstalled);
    }

    public static void MarkAsked()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AskedFile)!);
            File.WriteAllText(AskedFile, DateTime.Now.ToString("s"));
        }
        catch (Exception) { }
    }
}
