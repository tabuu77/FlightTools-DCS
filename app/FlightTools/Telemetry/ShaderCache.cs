using System.Diagnostics;
using System.IO;
using Microsoft.VisualBasic.FileIO;

namespace FlightTools.Telemetry;

// DCS's compiled shader caches in Saved Games (fxo and metashaders2). DCS rebuilds them on the next start, which is
// the usual fix after a driver or DCS update leaves stutters or odd graphics. Clearing sends the folders to the
// Recycle Bin, so it can be undone, and only while DCS is closed. The DCS install folder is never touched.
public static class ShaderCache
{
    private static readonly string[] Names = { "fxo", "metashaders2" };

    public static List<string> Folders()
    {
        var saved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games");
        var list = new List<string>();
        foreach (var root in new[] { "DCS", "DCS.openbeta" })
            foreach (var name in Names)
            {
                var dir = Path.Combine(saved, root, name);
                if (Directory.Exists(dir)) list.Add(dir);
            }
        return list;
    }

    public static long SizeBytes()
    {
        long total = 0;
        foreach (var dir in Folders())
        {
            try { total += new DirectoryInfo(dir).EnumerateFiles("*", System.IO.SearchOption.AllDirectories).Sum(f => f.Length); }
            catch (Exception) { }
        }
        return total;
    }

    public static string Clear()
    {
        if (Process.GetProcessesByName("DCS").Length > 0) return "Close DCS first; it keeps these files open.";
        var folders = Folders();
        if (folders.Count == 0) return "There are no shader caches to clear.";
        int done = 0;
        foreach (var dir in folders)
        {
            try
            {
                FileSystem.DeleteDirectory(dir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                done++;
            }
            catch (Exception ex) { return $"Could not move {Path.GetFileName(dir)} to the Recycle Bin: {ex.Message}"; }
        }
        return $"Moved {done} cache folder{(done == 1 ? "" : "s")} to the Recycle Bin. DCS rebuilds them on its next start (the first load is slower).";
    }
}
