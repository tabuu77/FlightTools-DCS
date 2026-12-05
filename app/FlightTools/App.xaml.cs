using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using FlightTools.Logbook;

// Every Windows DLL this app calls (ntdll, kernel32, advapi32, pdh) is loaded from System32 only, never from the
// app's own folder, so a planted DLL next to FlightTools.exe cannot ride along into the admin helpers.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace FlightTools;

public partial class App : Application
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetDefaultDllDirectories(uint flags);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool helper = e.Args.Length > 0 && (e.Args[0] == "--standby-loop" || e.Args[0] == "--cleanup");
        if (helper)
        {
            // Admin helpers: any DLL loaded from here on comes from System32 only (LOAD_LIBRARY_SEARCH_SYSTEM32).
            SetDefaultDllDirectories(0x00000800);
        }

        // flighttools.exe --standby-loop <app pid>: the admin helper that clears standby memory on a timer
        // until Flight Tools closes (Tuning.StandbyLoop). No window.
        if (e.Args.Length == 2 && e.Args[0] == "--standby-loop" && int.TryParse(e.Args[1], out var appPid) && appPid > 0)
        {
            Tuning.StandbyLoop.Run(appPid);
            Shutdown();
            return;
        }

        // flighttools.exe --cleanup apply|restore|standby <token>: the one-off admin run started by the Cleanup page.
        // It changes only items on Tuning.Cleanup's safe list, reports to the admin-only folder and exits.
        if (e.Args.Length == 3 && e.Args[0] == "--cleanup" && e.Args[1] is "apply" or "restore" or "standby" or "stoplink" or "modapply" or "modremove"
            && Regex.IsMatch(e.Args[2], "^[0-9a-f]{32}$"))
        {
            Tuning.Cleanup.RunAdmin(e.Args[1], e.Args[2]);
            Shutdown();
            return;
        }

        // flighttools.exe --remove-dcs-scripts: run by the Windows uninstaller. Takes our line out of Export.lua and our two
        // scripts out of every DCS Saved Games folder (exactly what the setup put in), then exits. No window.
        if (e.Args.Length == 1 && e.Args[0] == "--remove-dcs-scripts")
        {
            foreach (var f in Setup.DcsScripts.Folders())
                if (f.State != Setup.ScriptState.NotInstalled) Setup.DcsScripts.Remove(f.Path);
            Shutdown();
            return;
        }

        // Anything else that looks like a helper call is refused rather than opening the full app with odd arguments.
        if (helper)
        {
            Shutdown();
            return;
        }

        // Any unexpected error goes to a local log file next to the sortie files, never anywhere else.
        DispatcherUnhandledException += (_, ex) => { LogCrash(ex.Exception); ex.Handled = false; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => LogCrash(ex.ExceptionObject as Exception);

        // --store <folder> keeps sorties somewhere else, so tests never touch the real logbook.
        var storeDir = e.Args.SkipWhile(a => a != "--store").Skip(1).FirstOrDefault();
        bool test = storeDir != null || e.Args.Contains("--replay") || e.Args.Contains("--no-listen");

        // One copy at a time: starting Flight Tools again (Start menu, desktop icon) brings the running copy up
        // instead, even when it is hidden in the tray.
        if (!test && !TakeSingleInstance())
        {
            Shutdown();
            return;
        }

        // --tray: started with Windows, so stay hidden in the tray (only when the tray icon is on).
        bool startHidden = e.Args.Contains("--tray") && Tray.TraySettings.Current.TrayIcon;
        if (!test) Tray.TraySettings.Current.ApplyStartWithWindows();   // keeps the Run entry pointing at this copy (never a test copy)
        var store = new Store(storeDir);
        var window = new MainWindow(store);

        // --replay <capture.jsonl> imports a recording made by tools/listen.py, for testing without DCS.
        var replay = e.Args.SkipWhile(a => a != "--replay").Skip(1).FirstOrDefault();
        if (replay != null)
            window.ImportReplay(replay);

        if (!startHidden) window.Show();

        // First start on a PC with DCS: offer, on the page, to put our scripts into DCS (asked once; the setup page has it after).
        if (!startHidden && replay == null && storeDir == null && Setup.DcsScripts.ShouldAsk())
        {
            Setup.DcsScripts.MarkAsked();
            OfferDcsScripts();
        }

        // After an update, bring the DCS scripts already installed up to date (once per version).
        Setup.DcsScripts.RefreshAfterUpdate();

        // Auto-clear of standby memory was left on last time: start it again (one Windows admin prompt).
        if (Tuning.StandbyLoop.Enabled)
            Tuning.StandbyLoop.Start();

        // Put the last CPU preset back on DCS each time it starts.
        Telemetry.DcsTuning.StartAutoApply();

        if (!e.Args.Contains("--no-listen"))
            window.StartListening();
    }

    private static async void OfferDcsScripts()
    {
        if (!await FlightTools.MainWindow.Ask("Welcome! Flight Tools found DCS on this PC. The Logbook and the FPS readings need two small Flight Tools scripts in DCS's Saved Games folder, " +
                "plus one line in Export.lua (backed up first; lines from SRS, TheWay and other tools are left as they are). They only send flight data to this PC. " +
                "Set that up now? It is removed again when you uninstall Flight Tools.", "Set up", "Not now")) return;
        foreach (var f in Setup.DcsScripts.Folders()) Setup.DcsScripts.Install(f.Path);
        FlightTools.MainWindow.Tell("Done. Start DCS (or restart it if it is open) and Flight Tools will start logging.");
    }

    private static Mutex? _single;

    // True when this is the only copy. Otherwise it asks the running copy to show itself, then waits a few seconds in
    // case that copy is just closing (an update restarting Flight Tools), and gives up if it is still there.
    private static bool TakeSingleInstance()
    {
        _single = new Mutex(false, @"Local\FlightTools-Main");
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\FlightTools-Show");
        bool mine;
        try { mine = _single.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
        if (!mine)
        {
            show.Set();
            try { mine = _single.WaitOne(TimeSpan.FromSeconds(5)); } catch (AbandonedMutexException) { mine = true; }
            if (!mine) return false;
        }
        // Listen for later copies asking us to come up.
        var thread = new Thread(() =>
        {
            while (show.WaitOne())
                Current?.Dispatcher.BeginInvoke(() => (Current.MainWindow as MainWindow)?.ShowFromTray());
        }) { IsBackground = true, Name = "Show when started again" };
        thread.Start();
        return true;
    }

    private static void LogCrash(Exception? ex)
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "crash.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {ex}\r\n\r\n");
        }
        catch { /* nothing more we can do */ }
    }
}
