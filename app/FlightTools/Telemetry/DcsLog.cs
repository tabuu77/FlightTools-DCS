using System.IO;
using System.Text.RegularExpressions;

namespace FlightTools.Telemetry;

// A fallback for the mission name and map when the Hooks script has not run (for example DCS was already open when the
// hook was installed). DCS writes the mission it loads and the map into its own log, so we read that log, read-only.
public static class DcsLog
{
    // Only a line that carries a file path counts; DCS also logs "loadMission Done: Control passed to the player".
    private static readonly Regex Load = new(@"loadMission\s+(?<path>[A-Za-z]:[\\/].+?)\s*$", RegexOptions.Compiled);
    private static readonly Regex Theatre = new(@"Terrain theatre\s+(?<map>\S+)", RegexOptions.Compiled);
    private static readonly Regex TrackStamp = new(@"-\d{8}-\d{6}$", RegexOptions.Compiled);

    public static (string? Mission, string? Map) ReadCurrent()
    {
        try
        {
            var log = FindLog();
            if (log == null) return (null, null);

            string? path = null, map = null;
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Contains("loadMission", StringComparison.Ordinal))
                {
                    var m = Load.Match(line);
                    if (m.Success) { path = m.Groups["path"].Value; map = null; }   // a new mission: forget the previous map
                }
                else if (path != null && map == null && line.Contains("Terrain theatre", StringComparison.Ordinal))
                {
                    var m = Theatre.Match(line);
                    if (m.Success) map = m.Groups["map"].Value;
                }
            }
            return (path == null ? null : MissionNameFrom(path), map);
        }
        catch (Exception)
        {
            return (null, null);   // a log we cannot read just means no mission name; never a reason to fail
        }
    }

    // The newest dcs.log under Saved Games (DCS, or DCS.openbeta for the beta).
    private static string? FindLog()
    {
        var saved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games");
        if (!Directory.Exists(saved)) return null;
        return Directory.EnumerateDirectories(saved, "DCS*")
            .Select(d => Path.Combine(d, "Logs", "dcs.log"))
            .Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    // "...\Tracks\Multiplayer\North Afica border war-20261101-174844.trk" becomes "North Afica border war".
    private static string MissionNameFrom(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path.Trim('"'));
        return TrackStamp.Replace(name, "").Trim();
    }
}
