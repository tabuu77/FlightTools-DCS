using System.Text.RegularExpressions;

namespace FlightTools.Telemetry;

/// <summary>
/// The timings a memory maker prints for a stick, worked out from its part number. Reading the live timings
/// (or the EXPO/XMP profiles) needs a kernel driver, which Flight Tools will not install, so these are
/// "rated by the manufacturer" values only. Unknown part numbers give null instead of a guess.
/// </summary>
public static class RamTimings
{
    public sealed record Rated(int Speed, string Timings, string Maker);

    // Each pattern pulls the rated speed and CAS latency (and tRCD where the part number carries it).
    private static readonly (Regex Pattern, string Maker, Func<Match, Rated?> Read)[] Rules =
    {
        // Crucial: CT16G48C40U5 = 16 GB, DDR5-4800, CL40, unbuffered, DDR5. Also CT16G56C46S5 (laptop).
        (new(@"^CT\d+G(\d{2})C(\d{2})[US]5", RegexOptions.IgnoreCase), "Crucial", m => Crucial(m)),
        // Crucial Ballistix / Pro: BL16G32C16U4B = DDR4-3200 CL16.
        (new(@"^BL[SMT]?\d+G(\d{2})C(\d{2})", RegexOptions.IgnoreCase), "Crucial Ballistix", m => Basic(m, "Crucial Ballistix", 100)),
        // Corsair: CMK32GX5M2B5600C36 or CMK16GX4M2B3200C16 = speed then C + CAS.
        (new(@"^CM[A-Z]+\d+GX[45]M\d[A-Z](\d{4})C(\d{2})", RegexOptions.IgnoreCase), "Corsair", m => Basic(m, "Corsair", 1)),
        // G.Skill DDR5: F5-6000J3038F16GX2-TZ5N = DDR5-6000 CL30, tRCD 38.
        (new(@"^F5-(\d{4})[A-Z](\d{2})(\d{2})", RegexOptions.IgnoreCase), "G.Skill", m => GSkill5(m)),
        // G.Skill DDR4: F4-3200C16D-32GVK = DDR4-3200 CL16.
        (new(@"^F4-(\d{4})C(\d{2})", RegexOptions.IgnoreCase), "G.Skill", m => Basic(m, "G.Skill", 1)),
        // Kingston Fury: KF560C36BBEK2-32 = 5600 CL36. KF432C16BB = 3200 CL16.
        (new(@"^KF(\d{3})C(\d{2})", RegexOptions.IgnoreCase), "Kingston Fury", m => Basic(m, "Kingston Fury", 10)),
        // Kingston ValueRAM: KVR48U40BS8-16 = 4800 CL40. KVR32N22S8/16 = 3200 CL22.
        (new(@"^KVR(\d{2})[A-Z](\d{2})", RegexOptions.IgnoreCase), "Kingston", m => Basic(m, "Kingston", 100)),
        // TeamGroup (T-Force, T-Create): FF3D532G6000HC30DC01 = 6000 CL30.
        (new(@"(\d{4})HC(\d{2})", RegexOptions.IgnoreCase), "TeamGroup", m => Basic(m, "TeamGroup", 1)),
        // Samsung DDR5 speed codes on the end of the part number (M323R4GA3BB0-CQKOD).
        (new(@"^M3\d{2}R\w+-C(QK|WM)", RegexOptions.IgnoreCase), "Samsung", m => Samsung(m)),
    };

    public static Rated? Decode(string? partNumber)
    {
        var part = partNumber?.Trim();
        if (string.IsNullOrEmpty(part)) return null;
        foreach (var (pattern, _, read) in Rules)
        {
            var m = pattern.Match(part);
            if (!m.Success) continue;
            try { if (read(m) is { } r) return r; } catch (FormatException) { }
        }
        return null;
    }

    private static Rated? Basic(Match m, string maker, int speedScale)
    {
        int speed = int.Parse(m.Groups[1].Value) * speedScale, cl = int.Parse(m.Groups[2].Value);
        return Sane(speed, cl) ? new Rated(speed, $"CL{cl}", maker) : null;
    }

    // Crucial publishes the full set for its plain DDR5 sticks; other speeds show CAS only.
    private static Rated? Crucial(Match m)
    {
        int speed = int.Parse(m.Groups[1].Value) * 100, cl = int.Parse(m.Groups[2].Value);
        if (!Sane(speed, cl)) return null;
        string t = (speed, cl) switch
        {
            (4800, 40) => "CL40-39-39",
            (5600, 46) => "CL46-45-45",
            _ => $"CL{cl}",
        };
        return new Rated(speed, t, "Crucial");
    }

    // G.Skill DDR5 part numbers carry CAS and tRCD; their tRP is the same as tRCD.
    private static Rated? GSkill5(Match m)
    {
        int speed = int.Parse(m.Groups[1].Value), cl = int.Parse(m.Groups[2].Value), rcd = int.Parse(m.Groups[3].Value);
        return Sane(speed, cl) && rcd >= cl / 2 && rcd < 80 ? new Rated(speed, $"CL{cl}-{rcd}-{rcd}", "G.Skill") : null;
    }

    private static Rated? Samsung(Match m) => m.Groups[1].Value.ToUpperInvariant() switch
    {
        "QK" => new Rated(4800, "CL40-40-40", "Samsung"),
        "WM" => new Rated(5600, "CL46-45-45", "Samsung"),
        _ => null,
    };

    private static bool Sane(int speed, int cl) => speed is >= 1600 and <= 12000 && cl is >= 9 and <= 80;
}
