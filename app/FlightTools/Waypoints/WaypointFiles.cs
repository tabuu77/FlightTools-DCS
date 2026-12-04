using System.Globalization;
using System.IO;
using System.Text;

namespace FlightTools.Waypoints;

// The CH-47F waypoint loader's small text files in Saved Games\DCS\Scripts\FlightTools\waypoints.
//
//   points.txt    one point per line: NAME;lat;lon;elev_ft   (shared with the in-game bar)
//   request.txt   one-word requests for DCS: grab, undo, clear, route, stop, seat left|right
//   status.txt    what DCS is doing now (written by DCS)
//   settings.txt  seat=left|right (Chinook)
//   overlay.txt   show=1|0 (pop up in a Chinook), hotkey=Ctrl+Shift+w
//
// The requests are fixed words; DCS never runs anything from these files as code.
public sealed class WaypointPoint
{
    public string Name { get; set; } = "";
    public double Lat { get; set; }
    public double Lon { get; set; }
    public int ElevFt { get; set; }

    // Shown in the list the way the CDU wants it typed (degrees and decimal minutes).
    public string LatText => Ddm(Lat, 'N', 'S', 2);
    public string LonText => Ddm(Lon, 'E', 'W', 3);

    private static string Ddm(double v, char pos, char neg, int degDigits)
    {
        var hemi = v < 0 ? neg : pos;
        v = Math.Abs(v);
        int deg = (int)Math.Floor(v);
        double min = Math.Round((v - deg) * 60, 3);
        if (min >= 60) { deg++; min = 0; }
        return $"{hemi}{deg.ToString("D" + degDigits, CultureInfo.InvariantCulture)}° {min.ToString("00.000", CultureInfo.InvariantCulture)}'";
    }
}

public static class WaypointFiles
{
    public const int MaxPoints = 89;
    public static readonly string[] Words = { "grab", "undo", "clear", "route", "stop", "seat left", "seat right" };

    public static string Dir(string dcs) => Path.Combine(dcs, "Scripts", "FlightTools", "waypoints");

    private static string FileIn(string dcs, string name) => Path.Combine(Dir(dcs), name);

    // A-Z and 0-9 only, at most 12 characters (the A-10C II's limit). The loader cuts them to 9 for the Chinook.
    public static string CleanName(string? s)
    {
        var sb = new StringBuilder();
        foreach (var c in (s ?? "").ToUpperInvariant())
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) sb.Append(c);
        return sb.Length > 12 ? sb.ToString(0, 12) : sb.ToString();
    }

    public static List<WaypointPoint> ReadPoints(string dcs)
    {
        try
        {
            var path = FileIn(dcs, "points.txt");
            if (!File.Exists(path) || new FileInfo(path).Length > 64 * 1024) return new();
            return ParsePoints(File.ReadAllLines(path));
        }
        catch (Exception) { return new(); }
    }

    // name;lat;lon;elev_ft lines. Anything that doesn't fit is skipped.
    public static List<WaypointPoint> ParsePoints(IEnumerable<string> lines)
    {
        var list = new List<WaypointPoint>();
        foreach (var line in lines)
        {
            var p = line.Split(';');
            if (p.Length < 4) continue;
            if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)) continue;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)) continue;
            if (!double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var elev)) continue;
            if (lat < -90 || lat > 90 || lon < -180 || lon > 180) continue;
            list.Add(new WaypointPoint { Name = CleanName(p[0]), Lat = lat, Lon = lon, ElevFt = (int)Math.Round(elev) });
            if (list.Count >= MaxPoints) break;
        }
        return list;
    }

    public static string FormatPoints(IEnumerable<WaypointPoint> points)
    {
        var sb = new StringBuilder();
        foreach (var p in points.Take(MaxPoints))
            sb.Append(CultureInfo.InvariantCulture, $"{CleanName(p.Name)};{p.Lat:F7};{p.Lon:F7};{Math.Max(0, p.ElevFt)}\n");
        return sb.ToString();
    }

    public static void WritePoints(string dcs, IEnumerable<WaypointPoint> points)
    {
        Directory.CreateDirectory(Dir(dcs));
        WriteSwap(FileIn(dcs, "points.txt"), FormatPoints(points));
    }

    // Appends one request for DCS. Only the fixed words above are ever written.
    public static void Request(string dcs, string word)
    {
        if (!Words.Contains(word)) throw new ArgumentException("unknown request", nameof(word));
        Directory.CreateDirectory(Dir(dcs));
        File.AppendAllText(FileIn(dcs, "request.txt"), word + "\n");
    }

    // The last status line DCS wrote and when.
    public static (string Text, DateTime When)? Status(string dcs)
    {
        try
        {
            var path = FileIn(dcs, "status.txt");
            if (!File.Exists(path)) return null;
            var lines = File.ReadAllLines(path);
            if (lines.Length < 2 || !long.TryParse(lines[0], out var t)) return null;
            return (lines[1], DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime);
        }
        catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------- settings.txt and overlay.txt

    public static Dictionary<string, string> ReadKeys(string dcs, string file)
    {
        var d = new Dictionary<string, string>();
        try
        {
            var path = FileIn(dcs, file);
            if (!File.Exists(path)) return d;
            foreach (var line in File.ReadAllLines(path))
            {
                int i = line.IndexOf('=');
                if (i > 0) d[line[..i].Trim()] = line[(i + 1)..].Trim();
            }
        }
        catch (Exception) { }
        return d;
    }

    public static void WriteKeys(string dcs, string file, Dictionary<string, string> keys)
    {
        Directory.CreateDirectory(Dir(dcs));
        WriteSwap(FileIn(dcs, file), string.Concat(keys.Select(k => $"{k.Key}={k.Value}\n")));
    }

    // Hotkeys like Ctrl+Shift+w: letters, digits and + only.
    public static bool ValidHotkey(string s) =>
        s.Length is > 0 and <= 32 && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '+');

    // Write a new file and swap it in, so DCS never reads a half-written list.
    public static void WriteSwap(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
