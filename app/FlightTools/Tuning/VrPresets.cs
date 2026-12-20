using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using FlightTools.Setup;

namespace FlightTools.Tuning;

// VR presets for DCS: writes a few well-known keys in Saved Games\DCS\Config\options.lua (the file DCS's own
// Options screen saves). Only keys that are already in the file are changed; nothing is added or removed.
// Before the first change the whole file is copied to %LOCALAPPDATA%\FlightTools\vr\options-before.lua, and
// Restore puts that exact copy back. DCS must be closed: it rewrites options.lua when it exits.
public static class VrPresets
{
    public sealed record Preset(string Name, string Hint, (string Section, string Key, string Lua)[] Values);

    // Shadows: 0 off ... 4 high. Clouds: 0 lowest ... 3 highest. Grass (clutter) in metres. Trees: 0.5 near ... 1.5 far.
    public static readonly Preset[] All =
    {
        new("Smooth", "Most frames. For older graphics cards or busy multiplayer servers. Low shadows, short grass and trees, medium visibility.",
            new[]
            {
                ("VR", "pixel_density", "1"),
                ("graphics", "shadows", "2"), ("graphics", "secondaryShadows", "0"),
                ("graphics", "SSAO", "0"), ("graphics", "SSLR", "0"), ("graphics", "DOF", "0"), ("graphics", "motionBlur", "0"),
                ("graphics", "heatBlr", "0"), ("graphics", "clouds", "1"), ("graphics", "visibRange", "\"Medium\""),
                ("graphics", "clutterMaxDistance", "0"), ("graphics", "forestDistanceFactor", "0.5"), ("graphics", "forestDetailsFactor", "0.5"),
            }),
        new("Balanced", "A good start for most VR players. Medium shadows, some grass, high visibility.",
            new[]
            {
                ("VR", "pixel_density", "1"),
                ("graphics", "shadows", "3"), ("graphics", "secondaryShadows", "0"),
                ("graphics", "SSAO", "0"), ("graphics", "SSLR", "0"), ("graphics", "DOF", "0"), ("graphics", "motionBlur", "0"),
                ("graphics", "heatBlr", "0"), ("graphics", "clouds", "1"), ("graphics", "visibRange", "\"High\""),
                ("graphics", "clutterMaxDistance", "500"), ("graphics", "forestDistanceFactor", "0.75"), ("graphics", "forestDetailsFactor", "0.75"),
            }),
        new("Sharp", "Clearest picture, for strong graphics cards. Renders 20% more pixels, medium shadows, more grass and trees.",
            new[]
            {
                ("VR", "pixel_density", "1.2"),
                ("graphics", "shadows", "3"), ("graphics", "secondaryShadows", "0"),
                ("graphics", "SSAO", "0"), ("graphics", "SSLR", "0"), ("graphics", "DOF", "0"), ("graphics", "motionBlur", "0"),
                ("graphics", "heatBlr", "1"), ("graphics", "clouds", "2"), ("graphics", "visibRange", "\"High\""),
                ("graphics", "clutterMaxDistance", "1000"), ("graphics", "forestDistanceFactor", "1"), ("graphics", "forestDetailsFactor", "1"),
            }),
    };

    // What the "Your settings now" card shows: label, section, key.
    public static readonly (string Label, string Section, string Key)[] Shown =
    {
        ("VR on", "VR", "enable"),
        ("Pixel density", "VR", "pixel_density"),
        ("Anti-aliasing", "graphics", "AA"),
        ("MSAA mask size", "VR", "msaaMaskSize"),
        ("Upscaling", "graphics", "Upscaling"),
        ("Textures", "graphics", "textures"),
        ("Terrain textures", "graphics", "terrainTextures"),
        ("Shadows", "graphics", "shadows"),
        ("Clouds", "graphics", "clouds"),
        ("Visibility range", "graphics", "visibRange"),
        ("Grass distance", "graphics", "clutterMaxDistance"),
        ("Tree distance", "graphics", "forestDistanceFactor"),
        ("Ambient occlusion", "graphics", "SSAO"),
        ("Heat blur", "graphics", "heatBlr"),
    };

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "vr");
    private static string BackupFile => Path.Combine(Folder, "options-before.lua");
    private static string ChosenFile => Path.Combine(Folder, "preset.txt");

    public static bool DcsRunning => System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0;
    public static bool HasBackup => File.Exists(BackupFile);

    // Saved Games\DCS\Config\options.lua (or DCS.openbeta on older installs); null when DCS has not saved options yet.
    public static string? OptionsFile()
    {
        foreach (var f in DcsScripts.Folders())
        {
            var p = Path.Combine(f.Path, "Config", "options.lua");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    public static string? Chosen()
    {
        try { return File.Exists(ChosenFile) ? File.ReadAllText(ChosenFile).Trim() : null; } catch (Exception) { return null; }
    }

    // Current values, keyed "section.key", as the raw Lua text (strings keep their quotes).
    public static Dictionary<string, string> Read(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        Walk(text, (section, key, value) => { map[section + "." + key] = value; return null; });
        return map;
    }

    // Applies a preset. Returns the message to show.
    public static string Apply(Preset preset)
    {
        if (DcsRunning) return "Close DCS first. It rewrites its settings when it exits and would undo this.";
        var file = OptionsFile();
        if (file == null) return "No DCS settings file found yet. Start DCS once, open Options, press OK, then try again.";
        try
        {
            var text = File.ReadAllText(file);
            var wanted = preset.Values.ToDictionary(v => v.Section + "." + v.Key, v => v.Lua, StringComparer.Ordinal);
            var done = new HashSet<string>(StringComparer.Ordinal);
            var updated = Walk(text, (section, key, value) =>
            {
                var id = section + "." + key;
                if (!wanted.TryGetValue(id, out var lua)) return null;
                done.Add(id);
                return lua;
            });

            Directory.CreateDirectory(Folder);
            if (!File.Exists(BackupFile)) File.Copy(file, BackupFile);   // the player's own settings, kept once
            WriteSafely(file, updated);
            File.WriteAllText(ChosenFile, preset.Name);

            int skipped = wanted.Count - done.Count;
            return $"{preset.Name} is set. Start DCS to fly with it." +
                   (skipped > 0 ? $" {skipped} setting(s) were left alone because your DCS version doesn't have them." : "");
        }
        catch (Exception ex) { return "Couldn't change the DCS settings: " + ex.Message; }
    }

    // Puts back the exact file from before the first preset.
    public static string Restore()
    {
        if (DcsRunning) return "Close DCS first. It rewrites its settings when it exits and would undo this.";
        if (!HasBackup) return "Nothing to restore. Flight Tools hasn't changed your DCS settings.";
        var file = OptionsFile();
        if (file == null) return "No DCS settings file found.";
        try
        {
            WriteSafely(file, File.ReadAllText(BackupFile));
            File.Delete(BackupFile);
            if (File.Exists(ChosenFile)) File.Delete(ChosenFile);
            return "Your own DCS settings are back, exactly as they were.";
        }
        catch (Exception ex) { return "Couldn't restore the DCS settings: " + ex.Message; }
    }

    private static void WriteSafely(string file, string text)
    {
        var tmp = file + ".ft-tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        File.Move(tmp, file, overwrite: true);
    }

    private static readonly Regex Open = new(@"^\s*(?:\[""(?<k>[^""]+)""\]|(?<k>\w+))\s*=\s*\{\s*$", RegexOptions.Compiled);
    private static readonly Regex Close = new(@"^\s*\}\s*,?\s*$", RegexOptions.Compiled);
    private static readonly Regex Value = new(@"^(?<pre>\s*\[""(?<k>[^""]+)""\]\s*=\s*)(?<v>[^{\r\n]*?)(?<post>,?\s*)$", RegexOptions.Compiled);

    // Walks options.lua line by line (DCS writes one key per line). For each value directly inside
    // options.<section>, calls change(section, key, value); a non-null result replaces the value.
    // Returns the text with any changes; line endings are kept.
    private static string Walk(string text, Func<string, string, string, string?> change)
    {
        var lines = text.Split('\n');
        var path = new List<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            bool cr = line.EndsWith('\r');
            var body = cr ? line[..^1] : line;
            Match m;
            if ((m = Open.Match(body)).Success) { path.Add(m.Groups["k"].Value); continue; }
            if (Close.IsMatch(body)) { if (path.Count > 0) path.RemoveAt(path.Count - 1); continue; }
            if (path.Count != 2 || path[0] != "options") continue;
            if (!(m = Value.Match(body)).Success) continue;
            var replacement = change(path[1], m.Groups["k"].Value, m.Groups["v"].Value.Trim());
            if (replacement == null) continue;
            lines[i] = m.Groups["pre"].Value + replacement + m.Groups["post"].Value + (cr ? "\r" : "");
        }
        return string.Join('\n', lines);
    }

    // Plain-English value for the settings card.
    public static string Friendly(string key, string? lua)
    {
        if (lua == null) return "not in your DCS version";
        var v = lua.Trim('"');
        double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n);
        return key switch
        {
            "enable" => v == "true" ? "Yes" : "No",
            "shadows" => $"Level {v} of 4 (0 is off)",
            "clouds" => $"Level {v} of 3",
            "textures" => $"Level {v} of 2",
            "clutterMaxDistance" => n == 0 ? "Off" : $"{v} m",
            "forestDistanceFactor" => $"{n:0.##}x",
            "pixel_density" => $"{n:0.##}",
            "msaaMaskSize" => $"{n:0.##}",
            "SSAO" or "heatBlr" => v == "0" ? "Off" : "On",
            _ => v == "" ? "-" : v,
        };
    }
}
