using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace FlightTools.Tuning;

// Quest Link / Air Link presets. These are the same per-user values Meta's Oculus Debug Tool saves, in
// HKCU\Software\Oculus\RemoteHeadset (no admin needed, nothing else touched). Before the first change the
// values Flight Tools may touch are saved (or noted as missing) in %LOCALAPPDATA%\FlightTools\vr\link-before.json,
// and Restore writes or deletes them back exactly. Meta reads them the next time Link connects.
public static class LinkPresets
{
    private const string KeyPath = @"Software\Oculus\RemoteHeadset";

    // Values (all DWORD) Flight Tools may change. Missing means Meta's own default.
    // LinkSharpeningEnabled: 1 off, 2 normal, 3 quality. DBR: dynamic bitrate 1 on, 0 off.
    private static readonly string[] Owned = { "BitrateMbps", "EncodeWidth", "EncodeResolutionWidth", "DBR", "LinkSharpeningEnabled" };

    public sealed record Preset(string Name, string Hint, (string Value, int? Data)[] Values);   // Data null = remove (Meta decides)

    public static readonly Preset[] All =
    {
        new("Cable", "For a USB cable. Sharper picture: high fixed bitrate (500), wider encode (3664) and quality sharpening.",
            new (string, int?)[] { ("BitrateMbps", 500), ("DBR", 0), ("EncodeWidth", 3664), ("EncodeResolutionWidth", 3664), ("LinkSharpeningEnabled", 3) }),
        new("Air Link", "For Wi-Fi. Lets Meta pick the bitrate so the picture doesn't break up, with a wider encode (3664) and quality sharpening.",
            new (string, int?)[] { ("BitrateMbps", null), ("DBR", null), ("EncodeWidth", 3664), ("EncodeResolutionWidth", 3664), ("LinkSharpeningEnabled", 3) }),
    };

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "vr");
    private static string BackupFile => Path.Combine(Folder, "link-before.json");
    private static string ChosenFile => Path.Combine(Folder, "link-preset.txt");

    public static bool HasBackup => File.Exists(BackupFile);

    // True when Meta's PC app is installed (or has saved Link settings) for this Windows user.
    public static bool MetaInstalled()
    {
        try
        {
            using var own = Registry.CurrentUser.OpenSubKey(KeyPath);
            if (own != null) return true;
            using var lm = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Oculus VR, LLC\Oculus")
                        ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Oculus VR, LLC\Oculus");
            return lm != null;
        }
        catch (Exception) { return false; }
    }

    public static string? Chosen()
    {
        try { return File.Exists(ChosenFile) ? File.ReadAllText(ChosenFile).Trim() : null; } catch (Exception) { return null; }
    }

    // Plain-English summary of the current Link values.
    public static string Describe()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            int? Get(string n) => key?.GetValue(n) is int i ? i : null;
            var bitrate = Get("BitrateMbps") is int b and > 0 ? $"{b} Mbps" : "Meta decides";
            var dbr = Get("DBR") switch { 1 => ", dynamic on", 0 => ", dynamic off", _ => "" };
            var width = (Get("EncodeWidth") ?? Get("EncodeResolutionWidth")) is int w and > 0 ? w.ToString() : "Meta decides";
            var sharp = Get("LinkSharpeningEnabled") switch { 1 => "Off", 2 => "Normal", 3 => "Quality", _ => "Meta decides" };
            return $"Bitrate: {bitrate}{dbr}.  Encode width: {width}.  Sharpening: {sharp}.";
        }
        catch (Exception) { return "Couldn't read the Link settings."; }
    }

    public static string Apply(Preset preset)
    {
        if (!MetaInstalled()) return "Meta Quest Link isn't installed for this Windows user.";
        try
        {
            Directory.CreateDirectory(Folder);
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
            if (!File.Exists(BackupFile))   // the player's own values, kept once
            {
                var before = Owned.ToDictionary(n => n, n => key.GetValue(n) is int i ? (int?)i : null);
                File.WriteAllText(BackupFile, JsonSerializer.Serialize(before));
            }
            foreach (var (name, data) in preset.Values)
            {
                if (data is int d) key.SetValue(name, d, RegistryValueKind.DWord);
                else key.DeleteValue(name, throwOnMissingValue: false);
            }
            File.WriteAllText(ChosenFile, preset.Name);
            return $"{preset.Name} is set. It takes effect the next time you start Link (or restart the Meta app).";
        }
        catch (Exception ex) { return "Couldn't change the Link settings: " + ex.Message; }
    }

    public static string Restore()
    {
        if (!HasBackup) return "Nothing to restore. Flight Tools hasn't changed your Link settings.";
        try
        {
            var before = JsonSerializer.Deserialize<Dictionary<string, int?>>(File.ReadAllText(BackupFile)) ?? new();
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
            foreach (var name in Owned)   // only our own names, whatever the file says
            {
                if (before.TryGetValue(name, out var v) && v is int d) key.SetValue(name, d, RegistryValueKind.DWord);
                else key.DeleteValue(name, throwOnMissingValue: false);
            }
            File.Delete(BackupFile);
            if (File.Exists(ChosenFile)) File.Delete(ChosenFile);
            return "Your own Link settings are back. They take effect the next time you start Link.";
        }
        catch (Exception ex) { return "Couldn't restore the Link settings: " + ex.Message; }
    }
}
