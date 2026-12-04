using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace FlightTools.Waypoints;

// One saved point list: the last points you sent with Route on a server, on a map, in an aircraft.
public sealed class SavedSet
{
    public string File { get; init; } = "";
    public string Server { get; init; } = "";
    public string Map { get; init; } = "";
    public string Aircraft { get; init; } = "";
    public DateTime Saved { get; init; }
    public List<WaypointPoint> Points { get; init; } = new();

    public string ServerText => Server.Length == 0 ? "Single player" : Server;
    public string Details => $"{Map} · {FlightTools.Logbook.AircraftNames.Friendly(Aircraft)} · {Points.Count} point{(Points.Count == 1 ? "" : "s")} · {Saved.ToLocalTime():d MMM HH:mm}";
}

// Autosave per server. Every time DCS finishes a Route ("Done: ..."), the points are saved for that server + map +
// aircraft. When you join that server again in that aircraft, the saved points go back into the list (only if the list
// is empty or already saved, so nothing you marked is lost). It never presses Route: you always do that yourself.
//
// The server name comes from DCS's own log (read-only). It is someone else's text, so it is only shown, never used as a
// file name (files are named by a hash) and never run.
public static class WaypointMemory
{
    public const int MaxSets = 200;
    private const int MaxServerName = 80;

    public static event Action<string>? Changed;      // a set was saved, loaded or deleted; the text says what happened

    private static readonly Regex ServerLine = new(@"Server name:\s*(?<n>.*?)\s*$", RegexOptions.Compiled);
    private static readonly Regex TheatreLine = new(@"Terrain theatre\s+(?<map>\S+)", RegexOptions.Compiled);

    private static DispatcherTimer? _timer;
    private static string? _ac;
    private static DateTime _acAt;
    private static string? _log;
    private static DateTime _logCreated, _logLookedAt;
    private static long _pos;
    private static string _server = "", _map = "";
    private static DateTime? _statusSeen;
    private static string? _lastKey;

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "waypoint-sets");

    // The aircraft you are in right now (DCS type name), or null when not flying.
    public static string? CurrentAircraft => _ac != null && (DateTime.UtcNow - _acAt).TotalSeconds < 10 ? _ac : null;

    // From the telemetry packets: the aircraft you sit in right now.
    public static void SetAircraft(string? ac)
    {
        if (string.IsNullOrWhiteSpace(ac) || ac.Length > 64) return;
        _ac = ac;
        _acAt = DateTime.UtcNow;
    }

    public static void Start()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => { try { Tick(); } catch (Exception) { } };   // never a reason to break the app
        _timer.Start();
    }

    private static void Tick()
    {
        ReadLog();
        if (_log == null) return;
        var dcs = Path.GetDirectoryName(Path.GetDirectoryName(_log));
        if (dcs == null || !Directory.Exists(WaypointFiles.Dir(dcs))) return;

        var flying = _ac != null && (DateTime.UtcNow - _acAt).TotalSeconds < 10 && _map.Length > 0;
        var key = flying ? Key(_server, _map, _ac!) : null;

        // 1. Autosave: DCS finished a Route since we last looked.
        var st = WaypointFiles.Status(dcs);
        if (_statusSeen == null) _statusSeen = st?.When ?? DateTime.MinValue;      // an old "Done" from before we started doesn't count
        else if (st is { } s && s.When > _statusSeen)
        {
            _statusSeen = s.When;
            if (key != null && s.Text.StartsWith("Done:", StringComparison.Ordinal))
            {
                var points = WaypointFiles.ReadPoints(dcs);
                if (points.Count > 0)
                {
                    Save(_server, _map, _ac!, points);
                    Changed?.Invoke($"Saved {points.Count} point{(points.Count == 1 ? "" : "s")} for {ServerText(_server)} ({Friendly(_ac!)}).");
                }
            }
        }

        // 2. You just joined a server or changed aircraft: put that server's saved points back in the list.
        if (key == null || key == _lastKey) return;
        _lastKey = key;
        var set = All().FirstOrDefault(x => Key(x.Server, x.Map, x.Aircraft) == key);
        if (set == null) return;
        var now = WaypointFiles.ReadPoints(dcs);
        if (Same(now, set.Points)) return;
        if (now.Count > 0 && !All().Any(x => Same(now, x.Points)))
        {
            Changed?.Invoke($"You have points that aren't saved yet, so your saved ones for {set.ServerText} were left in the Saved list. Press Load there to use them.");
            return;
        }
        WaypointFiles.WritePoints(dcs, set.Points);
        Changed?.Invoke($"Loaded your {set.Points.Count} saved point{(set.Points.Count == 1 ? "" : "s")} for {set.ServerText} ({Friendly(set.Aircraft)}). Press Route when you're ready.");
    }

    // ------------------------------------------------------------------ the saved sets

    public static List<SavedSet> All()
    {
        var list = new List<SavedSet>();
        try
        {
            if (!Directory.Exists(Folder)) return list;
            foreach (var f in Directory.EnumerateFiles(Folder, "*.txt").Take(MaxSets * 2))
            {
                if (new FileInfo(f).Length > 64 * 1024) continue;
                var lines = File.ReadAllLines(f);
                string Get(string k) => lines.FirstOrDefault(l => l.StartsWith(k + "=", StringComparison.Ordinal))?[(k.Length + 1)..] ?? "";
                var split = Array.IndexOf(lines, "--");
                if (split < 0) continue;
                long.TryParse(Get("saved"), out var unix);
                list.Add(new SavedSet
                {
                    File = f,
                    Server = CleanServer(Get("server")),
                    Map = CleanWord(Get("map")),
                    Aircraft = CleanWord(Get("ac")),
                    Saved = DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(unix, 0, 253402300799)).UtcDateTime,
                    Points = WaypointFiles.ParsePoints(lines.Skip(split + 1)),
                });
            }
        }
        catch (Exception) { }
        return list.OrderByDescending(x => x.Saved).ToList();
    }

    public static void Save(string server, string map, string ac, List<WaypointPoint> points)
    {
        Directory.CreateDirectory(Folder);
        server = CleanServer(server); map = CleanWord(map); ac = CleanWord(ac);
        var text = $"server={server}\nmap={map}\nac={ac}\nsaved={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\n--\n" + WaypointFiles.FormatPoints(points);
        WaypointFiles.WriteSwap(Path.Combine(Folder, Key(server, map, ac) + ".txt"), text);

        // keep the newest ones only
        foreach (var old in All().Skip(MaxSets)) Delete(old);
    }

    public static void Delete(SavedSet set)
    {
        // only ever a file in our own folder
        if (Path.GetDirectoryName(Path.GetFullPath(set.File)) != Path.GetFullPath(Folder)) return;
        File.Delete(set.File);
    }

    // ------------------------------------------------------------------ DCS's log

    // Reads only what DCS added to dcs.log since last time.
    private static void ReadLog()
    {
        if (_log == null || (DateTime.UtcNow - _logLookedAt).TotalSeconds > 30)
        {
            _logLookedAt = DateTime.UtcNow;
            var found = FindLog();
            if (found != _log) { _log = found; Reset(); }
        }
        if (_log == null || !File.Exists(_log)) return;

        var info = new FileInfo(_log);
        if (info.CreationTimeUtc != _logCreated || info.Length < _pos) { Reset(); _logCreated = info.CreationTimeUtc; }
        if (info.Length == _pos) return;

        using var stream = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(_pos, SeekOrigin.Begin);
        var buf = new byte[Math.Min(stream.Length - _pos, 8 * 1024 * 1024)];
        var n = stream.Read(buf, 0, buf.Length);
        var end = Array.LastIndexOf(buf, (byte)'\n', Math.Max(0, n - 1));
        if (end < 0) { if (n == buf.Length) _pos += n; return; }       // no full line yet
        _pos += end + 1;

        foreach (var line in Encoding.UTF8.GetString(buf, 0, end).Split('\n'))
        {
            if (line.Contains("Server name:", StringComparison.Ordinal))
            {
                var m = ServerLine.Match(line);
                if (m.Success) { _server = CleanServer(m.Groups["n"].Value); _lastKey = null; }
            }
            else if (line.Contains("disconnected from server", StringComparison.OrdinalIgnoreCase)) { _server = ""; _lastKey = null; }   // rejoining reloads
            else if (line.Contains("Terrain theatre", StringComparison.Ordinal))
            {
                var m = TheatreLine.Match(line);
                if (m.Success) { _map = CleanWord(m.Groups["map"].Value); _lastKey = null; }   // a new mission loads too
            }
        }
    }

    private static void Reset() { _pos = 0; _server = ""; _map = ""; _lastKey = null; }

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

    // ------------------------------------------------------------------ helpers

    private static string Key(string server, string map, string ac)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{server}\n{map}\n{ac}".ToLowerInvariant()));
        return Convert.ToHexString(bytes, 0, 10).ToLowerInvariant();
    }

    private static bool Same(List<WaypointPoint> a, List<WaypointPoint> b) =>
        a.Count == b.Count && WaypointFiles.FormatPoints(a) == WaypointFiles.FormatPoints(b);

    // Printable characters only, no line breaks, short.
    private static string CleanServer(string s)
    {
        var clean = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > MaxServerName ? clean[..MaxServerName] : clean;
    }

    private static string CleanWord(string s)
    {
        var clean = new string(s.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ' ').ToArray()).Trim();
        return clean.Length > 64 ? clean[..64] : clean;
    }

    private static string ServerText(string server) => server.Length == 0 ? "single player" : server;
    private static string Friendly(string ac) => FlightTools.Logbook.AircraftNames.Friendly(ac);
}
