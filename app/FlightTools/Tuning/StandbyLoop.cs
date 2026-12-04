using System.Diagnostics;
using System.IO;

namespace FlightTools.Tuning;

// Auto-clear of the standby list every few minutes while Flight Tools is open (the ISLC / EmptyStandbyList routine).
// Clearing needs admin, and a Windows prompt on every pass would be useless (and invisible in VR), so one admin
// helper is started once ("FlightTools.exe --standby-loop <app pid>"). It clears, waits the chosen interval, repeats,
// and quits on its own as soon as Flight Tools closes or the switch is turned off. It does nothing else.
// The interval (1 to 30 minutes, set by the slider) is read from a small file on every pass, so moving the slider
// takes effect without a new admin prompt. Anything outside 1 to 30 is clamped.
public static class StandbyLoop
{
    public const int DefaultMinutes = 4, MinMinutes = 1, MaxMinutes = 30;

    private static string Folder => Cleanup.Folder;
    private static string OnFile => Path.Combine(Folder, "auto-standby.on");      // remembered switch
    private static string StopFile => Path.Combine(Folder, "standby-loop.stop");
    private const string IntervalName = "standby-interval.txt";

    public static int Minutes
    {
        get => ReadMinutes(Folder);
        set => File.WriteAllText(Path.Combine(Folder, IntervalName), Math.Clamp(value, MinMinutes, MaxMinutes).ToString());
    }

    private static int ReadMinutes(string folder)
    {
        try
        {
            var path = Path.Combine(folder, IntervalName);
            if (File.Exists(path) && int.TryParse(File.ReadAllText(path).Trim(), out var m)) return Math.Clamp(m, MinMinutes, MaxMinutes);
        }
        catch (Exception) { }
        return DefaultMinutes;
    }

    public static bool Enabled
    {
        get => File.Exists(OnFile);
        set { if (value) File.WriteAllText(OnFile, ""); else if (File.Exists(OnFile)) File.Delete(OnFile); }
    }

    // ---------------------------------------------------------------- app side (no admin)

    private static Process? _helper;

    public static bool Running
    {
        get
        {
            try { return _helper != null && !_helper.HasExited; }
            catch (Exception) { return false; }
        }
    }

    // Starts the admin helper. Returns null when started, otherwise why not.
    public static string? Start()
    {
        if (Running) return null;
        if (File.Exists(StopFile)) File.Delete(StopFile);
        try
        {
            _helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",
                ArgumentList = { "--standby-loop", Environment.ProcessId.ToString() },
            });
            return null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "Windows did not get admin permission, so auto-clear is off.";
        }
    }

    public static void Stop()
    {
        try { File.WriteAllText(StopFile, ""); } catch { }
        _helper = null;
    }

    // "Last cleared 14:32, freed 4.1 GB" from the helper's status file (in the admin-only folder; we only read it).
    public static string? LastStatus() => AdminStore.Read(StatusName);

    private const string StatusName = "standby-status.txt";

    // ---------------------------------------------------------------- the admin helper
    //
    // It only READS from your user folder (the stop file and the interval) and writes its status to the admin-only
    // AdminStore folder, so a planted link in your folders can never make it overwrite or delete anything.

    public static void Run(int appPid)
    {
        // Your folder's path only (never created or changed from here).
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "cleanup");
        var stop = Path.Combine(folder, "standby-loop.stop");
        AdminStore.Secure();
        Process? app;
        try { app = Process.GetProcessById(appPid); } catch (Exception) { return; }

        bool Alive() { try { return !app.HasExited && !File.Exists(stop); } catch (Exception) { return false; } }

        while (Alive())
        {
            var before = StandbyMemory.StandbyGb();
            var error = StandbyMemory.Clear();
            var after = StandbyMemory.StandbyGb();
            var text = error != null
                ? $"Last try {DateTime.Now:HH:mm}: {error}"
                : $"Last cleared {DateTime.Now:HH:mm}" + (before is double b && after is double a ? $", freed {Math.Max(0, b - a):0.0} GB" : "");
            try { AdminStore.Write(StatusName, text); } catch { }

            // Re-read the interval while waiting, so a shorter setting applies at once.
            var cleared = DateTime.Now;
            while (DateTime.Now < cleared.AddMinutes(ReadMinutes(folder)) && Alive()) Thread.Sleep(2000);
        }
        // The stop file is left for the app to remove (it does, next time it starts the helper).
    }
}
