using System.IO;
using System.IO.Compression;
using System.Text;

namespace FlightTools.Setup;

// "Get my logs": zips Flight Tools' crash.log and DCS's newest dcs.log onto the Desktop, to share when asking for help.
// The Windows user name and profile path are blanked out of the text first. Nothing is sent anywhere.
public static class LogBundle
{
    public static string Make()
    {
        try
        {
            var files = new List<(string Name, string Path)>();
            var crash = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "crash.log");
            if (File.Exists(crash)) files.Add(("FlightTools-crash.log", crash));
            var dcs = DcsScripts.Folders()
                .Select(f => Path.Combine(f.Path, "Logs", "dcs.log"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (dcs != null) files.Add(("dcs.log", dcs));
            var server = ServerLog.Newest();
            if (server != null) files.Add(("server-" + Path.GetFileName(server), server));

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var zipPath = Path.Combine(desktop, $"FlightTools-logs-{DateTime.Now:yyyyMMdd-HHmm}.zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var info = new StringBuilder()
                    .AppendLine($"Flight Tools {typeof(LogBundle).Assembly.GetName().Version}")
                    .AppendLine($"Windows {Environment.OSVersion.Version}")
                    .AppendLine($"Made {DateTime.Now:yyyy-MM-dd HH:mm}")
                    .AppendLine(files.Count == 0 ? "No log files were found." : "Files: " + string.Join(", ", files.Select(f => f.Name)));
                Write(zip, "info.txt", info.ToString());
                foreach (var (name, path) in files)
                    Write(zip, name, Clean(ReadShared(path)));
            }
            return files.Count == 0
                ? $"No logs found yet, but a small info file was saved to your Desktop: {Path.GetFileName(zipPath)}"
                : $"Saved to your Desktop: {Path.GetFileName(zipPath)}. Drop it in Discord or attach it when you ask for help.";
        }
        catch (Exception ex) { return "Couldn't make the log file: " + ex.Message; }
    }

    // DCS keeps dcs.log open while it runs, so read it without locking.
    private static string ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs);
        return reader.ReadToEnd();
    }

    // Blank out the Windows user name (it is in every Saved Games path).
    private static string Clean(string text)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
        {
            text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase)
                       .Replace(profile.Replace('\\', '/'), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }
        var user = Environment.UserName;
        if (user.Length >= 3) text = text.Replace(user, "<user>", StringComparison.OrdinalIgnoreCase);
        return text;
    }

    private static void Write(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(text);
    }
}
