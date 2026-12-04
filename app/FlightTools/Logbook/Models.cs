using System.Text.Json.Serialization;

namespace FlightTools.Logbook;

[JsonConverter(typeof(JsonStringEnumConverter))]
// Release, Jettison and Gun are no longer recorded; they stay in the list so older sortie files still open.
public enum EventKind { Start, Info, Takeoff, Landing, Release, Jettison, Gun, Crash, End, Kill }

public sealed class SortieEvent
{
    public SortieEvent() { }
    public SortieEvent(double t, EventKind kind, string text) { T = t; Kind = kind; Text = text; }

    public double T { get; set; }          // DCS model time, seconds
    public EventKind Kind { get; set; }
    public string Text { get; set; } = "";
    public string? Name { get; set; }      // older files: weapon name
    public string? WeaponId { get; set; }  // older files: DCS store id
    public int Count { get; set; }
    public string? Grade { get; set; }     // takeoffs and landings: Perfect, OK, Fair, No grade or Cut

    [JsonIgnore] public bool IsOldWeaponEvent => Kind is EventKind.Release or EventKind.Jettison or EventKind.Gun;
}

public sealed class Sortie : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    // A star the pilot sets on sorties worth keeping. Starred sorties are protected from Delete.
    private bool _important;
    public bool Important
    {
        get => _important;
        set
        {
            if (_important == value) return;
            _important = value;
            PropertyChanged?.Invoke(this, new(nameof(Important)));
            PropertyChanged?.Invoke(this, new(nameof(StarGlyph)));
        }
    }
    [JsonIgnore] public string StarGlyph => Important ? "★" : "☆";

    public string Id { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public string? Aircraft { get; set; }
    public string? Pilot { get; set; }
    public string? MissionName { get; set; }
    public string? Map { get; set; }       // DCS theatre id such as "Caucasus" or "PersianGulf"
    public double StartT { get; set; }     // model time of the first telemetry packet
    public double DurationSec { get; set; }

    public int Takeoffs { get; set; }
    public int Landings { get; set; }
    public int AirKills { get; set; }
    public int GroundKills { get; set; }
    public bool Crashed { get; set; }
    public List<string> TakeoffGrades { get; set; } = new();
    public List<string> LandingGrades { get; set; } = new();

    public List<SortieEvent> Events { get; set; } = new();

    // Display helpers, not stored.
    [JsonIgnore] public string MissionText => MissionName ?? "";
    [JsonIgnore] public string MapText => Map is null ? "" : MapNames.Friendly(Map);
    [JsonIgnore] public string MissionAndMap => string.Join("  ·  ", new[] { MissionText, MapText }.Where(t => t.Length > 0));
    [JsonIgnore] public string DateText => StartedAt.ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public string AircraftName => Aircraft is null ? "" : AircraftNames.Friendly(Aircraft);
    [JsonIgnore] public string DurationText => Format.Duration(DurationSec);
    [JsonIgnore] public string TakeoffGradeText => string.Join(", ", TakeoffGrades);
    [JsonIgnore] public string LandingGradeText => string.Join(", ", LandingGrades);

    // Short stubs with nothing in them: the few seconds DCS exports before a slot loads, or a quick back-out.
    [JsonIgnore]
    public bool IsTrivial =>
        DurationSec < 60 && Takeoffs == 0 && Landings == 0 && AirKills + GroundKills == 0 && !Crashed;
}

public sealed class CareerTotals
{
    public int Sorties, Takeoffs, Landings, AirKills, GroundKills;
    public double Hours;
    public double? TakeoffScore, LandingScore;   // average Navy-style points, 0 to 5

    public static CareerTotals From(IEnumerable<Sortie> sorties)
    {
        var t = new CareerTotals();
        var to = new List<int>();
        var ldg = new List<int>();
        foreach (var s in sorties)
        {
            t.Sorties++;
            t.Hours += s.DurationSec / 3600.0;
            t.Takeoffs += s.Takeoffs;
            t.Landings += s.Landings;
            t.AirKills += s.AirKills;
            t.GroundKills += s.GroundKills;
            to.AddRange(s.TakeoffGrades.Select(Grades.Points).OfType<int>());
            ldg.AddRange(s.LandingGrades.Select(Grades.Points).OfType<int>());
        }
        if (to.Count > 0) t.TakeoffScore = to.Average();
        if (ldg.Count > 0) t.LandingScore = ldg.Average();
        return t;
    }
}

// Grades and points follow the US Navy LSO scale (OK underlined 5, OK 4, Fair 3, No grade 2, Cut 0), with
// "Perfect" standing in for the underlined OK. Landing limits come from US military landing-gear design
// sink speeds: 10 ft/s (600 fpm) for land-based jets, 8 ft/s (480 fpm) for helicopters.
public static class Grades
{
    public const string Perfect = "Perfect", Ok = "OK", Fair = "Fair", NoGrade = "No grade", Cut = "Cut";

    public static int? Points(string grade) => grade switch
    {
        Perfect => 5, Ok => 4, Fair => 3, NoGrade => 2, Cut => 0, _ => null,
    };

    // The grade an average score rounds to, for the career tiles.
    public static string FromScore(double score) =>
        score >= 4.5 ? Perfect : score >= 3.5 ? Ok : score >= 2.5 ? Fair : score >= 1 ? NoGrade : Cut;

    public static double SinkLimit(bool helo) => helo ? 2.44 : 3.05;   // m/s
    public static double GLimit(bool helo) => helo ? 2.0 : 2.5;

    // Sink at touchdown against the design limit: under a third Perfect, half OK, three quarters Fair, up to the
    // limit No grade, past it (or past the G limit) Cut.
    public static string Landing(double sinkMs, double g, bool helo)
    {
        if (g > GLimit(helo)) return Cut;
        double f = sinkMs / SinkLimit(helo);
        return f < 1.0 / 3 ? Perfect : f < 0.5 ? Ok : f < 0.75 ? Fair : f < 1 ? NoGrade : Cut;
    }

    // Takeoff, judged over the first 15 seconds after liftoff: settling back onto the ground or crashing is a Cut;
    // sinking toward the ground below 50 ft or pulling hard costs grades.
    public static string Takeoff(bool touchedDown, double sinkMs, double g, bool helo)
    {
        if (touchedDown) return Cut;
        if (sinkMs > 1.5 || g > GLimit(helo)) return NoGrade;
        if (sinkMs > 0.5 || g > GLimit(helo) - 0.5) return Fair;
        if (sinkMs > 0.1 || g > (helo ? 1.3 : 1.5)) return Ok;
        return Perfect;
    }
}

public static class Format
{
    public static string Duration(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}" : $"{ts.Minutes}:{ts.Seconds:00}";
    }

    public static double Knots(double ms) => ms * 1.94384;
    public static double Feet(double m) => m * 3.28084;
    public static double FeetPerMinute(double ms) => ms * 196.85;
}

public static class MapNames
{
    // DCS names its maps with run-together ids ("PersianGulf"); show them the way pilots say them.
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PersianGulf"] = "Persian Gulf",
        ["MarianaIslands"] = "Mariana Islands",
        ["Marianas"] = "Mariana Islands",
        ["TheChannel"] = "The Channel",
        ["SouthAtlantic"] = "South Atlantic",
        ["GermanyColdWar"] = "Germany Cold War",
        ["GermanyCW"] = "Germany Cold War",
    };

    public static string Friendly(string theatre)
    {
        // The DCS log says "SinaiMap" where the mission file says "Sinai".
        if (theatre.Length > 3 && theatre.EndsWith("Map", StringComparison.Ordinal)) theatre = theatre[..^3];
        if (Known.TryGetValue(theatre, out var name)) return name;
        return System.Text.RegularExpressions.Regex.Replace(theatre, "(?<=[a-z])(?=[A-Z])", " ");
    }
}

public static class AircraftNames
{
    private static readonly (string prefix, string name)[] Map =
    {
        ("F-16C", "F-16C Viper"),
        ("A-4E", "A-4E-C Skyhawk"),
        ("AH-64D", "AH-64D Apache"),
        ("CH-47", "CH-47 Chinook"),
        ("FA-18C", "F/A-18C Hornet"),
        ("F-15E", "F-15E Strike Eagle"),
        ("A-10C", "A-10C Warthog"),
        ("UH-1H", "UH-1H Huey"),
        ("Mi-24P", "Mi-24P Hind"),
        ("Ka-50", "Ka-50 Black Shark"),
        ("F-14", "F-14 Tomcat"),
        ("AV8B", "AV-8B Harrier"),
        ("OH-58D", "OH-58D Kiowa"),
        ("SA342", "SA342 Gazelle"),
        ("Mi-8", "Mi-8 Hip"),
    };

    private static readonly string[] Helicopters =
        { "AH-64", "CH-47", "UH-1", "UH-60", "Mi-8", "Mi-24", "Mi-28", "Ka-50", "SA342", "OH-58", "OH-6", "AH-1" };

    public static bool IsHelicopter(string? dcsName) =>
        dcsName != null && Helicopters.Any(p => dcsName.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    public static string Friendly(string dcsName)
    {
        foreach (var (prefix, name) in Map)
            if (dcsName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return name;
        return dcsName;
    }
}
