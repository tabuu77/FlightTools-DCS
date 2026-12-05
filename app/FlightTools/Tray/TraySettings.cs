using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace FlightTools.Tray;

// The Window and tray choices on the Launcher tab. Saved next to the other settings in %LOCALAPPDATA%\FlightTools.
public sealed class TraySettings
{
    public bool TrayIcon { get; set; } = true;            // show Flight Tools in the system tray
    public bool HideWhileDcs { get; set; }                // go to the tray when DCS starts, come back when it closes
    public bool CloseToTray { get; set; }                 // the X button hides to the tray; Exit in the tray menu quits

    private static TraySettings? _current;

    /// <summary>The one copy the window and the Launcher tab share.</summary>
    public static TraySettings Current => _current ??= Load();

    /// <summary>Raised after a tick box changed, so the tray icon can follow.</summary>
    public static event Action? Changed;

    private static string File_ => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "tray.json");

    public static TraySettings Load()
    {
        try { if (File.Exists(File_)) return JsonSerializer.Deserialize<TraySettings>(File.ReadAllText(File_)) ?? new(); }
        catch (Exception) { }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
            File.WriteAllText(File_, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { }
        Changed?.Invoke();
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "FlightTools";

    // 0.4.4 had a "Start with Windows" tick box. It is gone: this takes out the Run entry it may have left behind.
    public static void RemoveOldStartWithWindows()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(RunName) != null) key.DeleteValue(RunName, throwOnMissingValue: false);
        }
        catch (Exception) { }
    }
}
