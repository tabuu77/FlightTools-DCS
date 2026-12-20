using System.IO;
using System.Text;
using Microsoft.Win32;

namespace FlightTools.Tuning;

// Quad Views Foveated (a free OpenXR add-on by mbucchia): sharp centre, lighter edges. Flight Tools never installs it.
// Presets go in a marked block at the end of the player's own %LOCALAPPDATA%\Quad-Views-Foveated\settings.cfg,
// in an [exe:DCS] section so other games are not affected. Before the first change the whole file is copied
// (or noted as missing); Restore puts that exact copy back.
public static class QuadViews
{
    public const string DownloadPage = "https://github.com/mbucchia/Quad-Views-Foveated/releases";

    private const string Start = "# --- Flight Tools (DCS) start: changed by Flight Tools, use its Restore to remove ---";
    private const string End = "# --- Flight Tools (DCS) end ---";

    public sealed record Preset(string Name, string Hint, (string Key, string Value)[] Values);

    // fixed_section = the sharp box on headsets without eye tracking (Quest 3), focus_section = with eye tracking.
    // peripheral_multiplier = detail outside the box (lower is faster). Values follow the add-on's own defaults.
    public static readonly Preset[] All =
    {
        new("Wide", "Large sharp area, edges a little softer. Small boost, hard to notice.",
            new[] { ("horizontal_fixed_section", "0.6"), ("vertical_fixed_section", "0.55"), ("horizontal_focus_section", "0.4"),
                    ("vertical_focus_section", "0.38"), ("peripheral_multiplier", "0.5"), ("focus_multiplier", "1.0") }),
        new("Balanced", "The add-on's own recommended sizes. A good boost for most players.",
            new[] { ("horizontal_fixed_section", "0.5"), ("vertical_fixed_section", "0.45"), ("horizontal_focus_section", "0.33"),
                    ("vertical_focus_section", "0.31"), ("peripheral_multiplier", "0.4"), ("focus_multiplier", "1.1") }),
        new("Fast", "Smaller sharp area and softer edges. Biggest boost, for busy servers or older graphics cards.",
            new[] { ("horizontal_fixed_section", "0.42"), ("vertical_fixed_section", "0.38"), ("horizontal_focus_section", "0.28"),
                    ("vertical_focus_section", "0.26"), ("peripheral_multiplier", "0.3"), ("focus_multiplier", "1.0") }),
    };

    private static string ConfigFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Quad-Views-Foveated");
    private static string ConfigFile => Path.Combine(ConfigFolder, "settings.cfg");
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "vr");
    private static string BackupFile => Path.Combine(Folder, "quadviews-before.cfg");
    private static string NoFileMark => Path.Combine(Folder, "quadviews-before.none");
    private static string ChosenFile => Path.Combine(Folder, "quadviews-preset.txt");

    // Byte-for-byte text (the add-on's own tool reads the file the same way).
    private static readonly Encoding Latin1 = Encoding.Latin1;

    public static bool HasBackup => File.Exists(BackupFile) || File.Exists(NoFileMark);

    // Installed = registered as an OpenXR layer (its installer does this). Disabled = registered but switched off (value not 0).
    public static (bool Installed, bool Enabled) State()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = root.OpenSubKey(@"SOFTWARE\Khronos\OpenXR\1\ApiLayers\Implicit");
                if (key == null) continue;
                foreach (var name in key.GetValueNames())
                    if (name.Contains("Quad-Views-Foveated", StringComparison.OrdinalIgnoreCase) || name.Contains("QuadViews", StringComparison.OrdinalIgnoreCase))
                        return (true, key.GetValue(name) is int v && v == 0);
            }
            catch (Exception) { }
        }
        return (false, false);
    }

    public static string? Chosen()
    {
        try { return File.Exists(ChosenFile) ? File.ReadAllText(ChosenFile).Trim() : null; } catch (Exception) { return null; }
    }

    public static string Apply(Preset preset)
    {
        if (!State().Installed) return "Quad Views Foveated isn't installed.";
        try
        {
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(ConfigFolder);
            bool exists = File.Exists(ConfigFile);
            if (!HasBackup)   // the player's own file, kept once
            {
                if (exists) File.Copy(ConfigFile, BackupFile);
                else File.WriteAllText(NoFileMark, "");
            }
            var text = exists ? File.ReadAllText(ConfigFile, Latin1) : "";
            text = WithoutBlock(text).TrimEnd('\r', '\n');
            var nl = text.Contains("\r\n") || text.Length == 0 ? "\r\n" : "\n";
            var block = new StringBuilder();
            if (text.Length > 0) block.Append(text).Append(nl).Append(nl);
            block.Append(Start).Append(nl).Append("[exe:DCS]").Append(nl);
            foreach (var (k, v) in preset.Values) block.Append(k).Append('=').Append(v).Append(nl);
            block.Append(End).Append(nl);
            var tmp = ConfigFile + ".ft-tmp";
            File.WriteAllText(tmp, block.ToString(), Latin1);
            File.Move(tmp, ConfigFile, overwrite: true);
            File.WriteAllText(ChosenFile, preset.Name);
            return $"{preset.Name} is set. It takes effect the next time DCS starts in VR.";
        }
        catch (Exception ex) { return "Couldn't change the Quad Views settings: " + ex.Message; }
    }

    public static string Restore()
    {
        if (!HasBackup) return "Nothing to restore. Flight Tools hasn't changed your Quad Views settings.";
        try
        {
            if (File.Exists(BackupFile)) { File.Copy(BackupFile, ConfigFile, overwrite: true); File.Delete(BackupFile); }
            else { if (File.Exists(ConfigFile)) File.Delete(ConfigFile); File.Delete(NoFileMark); }
            if (File.Exists(ChosenFile)) File.Delete(ChosenFile);
            return "Your own Quad Views settings are back, exactly as they were.";
        }
        catch (Exception ex) { return "Couldn't restore the Quad Views settings: " + ex.Message; }
    }

    private static string WithoutBlock(string text)
    {
        int s = text.IndexOf(Start, StringComparison.Ordinal);
        if (s < 0) return text;
        int e = text.IndexOf(End, s, StringComparison.Ordinal);
        e = e < 0 ? text.Length : e + End.Length;
        return text[..s] + text[e..].TrimStart('\r', '\n');
    }
}
