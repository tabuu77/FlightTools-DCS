using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FlightTools.Controls;
using FlightTools.Logbook;
using FlightTools.Telemetry;

namespace FlightTools;

public partial class MainWindow : Window
{
    private readonly Store _store;
    private readonly SortieTracker _tracker = new();
    private readonly ObservableCollection<Sortie> _sorties = new();
    private readonly DispatcherTimer _watchdog = new() { Interval = TimeSpan.FromSeconds(1) };

    private UdpListener? _listener;
    private DateTime _lastPacket = DateTime.MinValue;
    private Sortie? _live;

    private static readonly Brush Grey = new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77));
    private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x4C, 0xC3, 0x7A));
    private static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xE0, 0x5A, 0x5A));
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x00));   // DCS not sending (off, paused or closed)

    public MainWindow(Store store)
    {
        InitializeComponent();
        VersionText.Text = "Version " + FlightTools.Launcher.SelfUpdate.Installed;
        StartAutoUpdateCheck();
        _store = store;
        BuildNav();
        StateChanged += OnStateChanged;
        _tellTimer.Tick += (_, _) => HideMessage();
        Loaded += (_, _) => FitToScreen();

        // Ask Windows for its dark title bar so the window frame matches the black background.
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int on = 1;
            DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));   // Windows 10 2004 and later
            DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));   // earlier Windows 10 builds
        };

        foreach (var s in _store.LoadAll()) _sorties.Add(s);
        SortieGrid.ItemsSource = _sorties;
        CollectionViewSource.GetDefaultView(_sorties).Filter = o => Matches((Sortie)o);
        RefreshAll();

        _tracker.SortieStarted += OnSortieStarted;
        _tracker.SortieUpdated += OnSortieUpdated;
        _tracker.SortieEnded += OnSortieEnded;

        _watchdog.Tick += (_, _) =>
        {
            if (_lastPacket != DateTime.MinValue && (DateTime.Now - _lastPacket).TotalSeconds > 3)
                SetStatus("DCS paused or closed", Amber);
            // DCS crashed or was ended in Task Manager: it never says goodbye, so after a minute of silence while it
            // is no longer running, save the sortie in progress. (A paused DCS is still running and is left alone.)
            if (_tracker.Current != null && (DateTime.Now - _lastPacket).TotalSeconds > 60
                && System.Diagnostics.Process.GetProcessesByName("DCS").Length == 0)
                _tracker.Flush();
            TrayTick();
        };
        _watchdog.Start();
        Waypoints.WaypointMemory.Start();   // autosave waypoints per server

        // Closing Flight Tools mid-flight saves the sortie so far instead of dropping it.
        Closed += (_, _) => { _tracker.Flush(); _listener?.Dispose(); };

        // The logbook key starts where it was left.
        LogKey.SetInstant(LogSwitch.Enabled);
        ShowLogKey();
        LogKey.Toggled += SetLogging;

        SetUpTray();
    }

    // The logbook key and the tray menu both switch logging here.
    private void SetLogging(bool on)
    {
        LogSwitch.Enabled = on;
        if (on) LogSwitch.PlayOn();
        else
        {
            LogSwitch.PlayOff();
            _tracker.Flush();        // keep what was flown up to now, then stop recording
        }
        ShowLogKey();
        UpdateTray();
    }

    private void ShowLogKey() => LogKeyText.Text = LogSwitch.Enabled ? "Recording" : "Off";

    private void SortieGrid_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Delete)
        {
            DeleteSelected();
            e.Handled = true;
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelected();

    // Export: the whole logbook to .json (Flight Tools can import it again) or .csv (for spreadsheets).
    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_sorties.Count == 0)
        {
            Tell("There are no sorties to export yet.");
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export logbook",
            FileName = $"FlightTools-Logbook-{DateTime.Now:yyyy-MM-dd}",
            Filter = "Flight Tools logbook, can be imported again (*.json)|*.json|Spreadsheet: Excel, Google Sheets (*.csv)|*.csv",
            DefaultExt = ".json",
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var all = _sorties.OrderBy(s => s.StartedAt).ToList();
            if (dlg.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) LogbookFile.ExportCsv(dlg.FileName, all);
            else LogbookFile.ExportJson(dlg.FileName, all);
            Tell($"Exported {all.Count} sorties to {dlg.FileName}");
        }
        catch (Exception ex)
        {
            Tell("Could not export: " + ex.Message);
        }
    }

    // Import: adds the sorties from a Flight Tools .json export. Sorties already in the logbook are skipped.
    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import logbook",
            Filter = "Flight Tools logbook (*.json)|*.json",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var have = _sorties.Select(s => s.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var (added, skipped) = LogbookFile.Import(dlg.FileName, _store, have);
            foreach (var s in added) _sorties.Add(s);
            var sorted = _sorties.OrderByDescending(s => s.StartedAt).ToList();
            _sorties.Clear();
            foreach (var s in sorted) _sorties.Add(s);
            RefreshAll();
            Tell($"Imported {added.Count} sorties." + (skipped > 0 ? $" Skipped {skipped} you already have." : ""));
        }
        catch (Exception ex)
        {
            Tell("Could not import that file: " + ex.Message);
        }
    }

    // Clicking the star on a row flips it.
    private void Star_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Sortie s })
            SetImportant(new[] { s }, !s.Important);
        e.Handled = true;
    }

    private void MarkImportant_Click(object sender, RoutedEventArgs e) =>
        SetImportant(SortieGrid.SelectedItems.Cast<Sortie>().ToList(), true);

    private void UnmarkImportant_Click(object sender, RoutedEventArgs e) =>
        SetImportant(SortieGrid.SelectedItems.Cast<Sortie>().ToList(), false);

    private void SetImportant(IEnumerable<Sortie> sorties, bool important)
    {
        foreach (var s in sorties.ToList())
        {
            if (s.Important == important) continue;
            s.Important = important;
            _store.Update(s);
        }
        RefreshAll();
    }

    // Deleting asks first, then moves the sortie files to a "deleted" folder next to the sorties, so nothing is lost for good.
    private async void DeleteSelected()
    {
        var picked = SortieGrid.SelectedItems.Cast<Sortie>().ToList();
        if (picked.Count == 0)
        {
            Tell("Select one or more sorties first (hold Ctrl or Shift to pick several).");
            return;
        }

        // Starred sorties are the ones to keep, so they are never deleted from here: remove the star first.
        var chosen = picked.Where(s => !s.Important).ToList();
        int kept = picked.Count - chosen.Count;
        if (chosen.Count == 0)
        {
            Tell("Those sorties are starred, so they are protected. Remove the star first if you really want to delete them.");
            return;
        }

        var what = chosen.Count == 1
            ? $"the {chosen[0].AircraftName} sortie from {chosen[0].DateText}"
            : $"{chosen.Count} sorties";
        var note = kept > 0 ? $" {kept} starred {(kept == 1 ? "sortie is" : "sorties are")} protected and will stay." : "";
        if (!await Ask($"Delete {what}?{note} They stop counting in your totals. The files are moved to the \"deleted\" folder next to your sorties, so they can be put back.",
                "Delete", "Keep")) return;

        foreach (var s in chosen)
            if (_store.Delete(s)) _sorties.Remove(s);
        RefreshAll();
    }

    // Every PresetButton-style button: a one-shot button (no Tag) lights gold with a green LED for a moment so you can
    // see the click landed. Latching buttons (Tag "off"/"on", the CPU presets) are switched by their own page.
    private void Button_Flash(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is "off" or "on") return;
        b.Tag = "on";
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
        t.Tick += (_, _) => { t.Stop(); if (b.Tag is "on") b.Tag = null; };
        t.Start();
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // A maximized borderless-style window overhangs the screen by its resize border, so pull the content back in.
    // Never let the window be taller or wider than the screen's usable area (above the taskbar), and keep it on screen.
    private void FitToScreen()
    {
        var work = SystemParameters.WorkArea;
        if (Height > work.Height) Height = work.Height;
        if (Width > work.Width) Width = work.Width;
        if (Top + Height > work.Bottom) Top = Math.Max(work.Top, work.Bottom - Height);
        if (Left + Width > work.Right) Left = Math.Max(work.Left, work.Right - Width);
        if (Top < work.Top) Top = work.Top;
        if (Left < work.Left) Left = work.Left;
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        bool maximized = WindowState == WindowState.Maximized;
        // With our own title bar, a maximized window would otherwise slide under the taskbar and hide the bottom row.
        MaxHeight = maximized ? SystemParameters.WorkArea.Height + 2 * SystemParameters.WindowResizeBorderThickness.Top : double.PositiveInfinity;
        Root.Margin = maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        BtnMax.Content = maximized ? "" : "";
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public void StartListening()
    {
        try
        {
            _listener = new UdpListener();
            _listener.PacketReceived += p => Dispatcher.BeginInvoke(() => OnPacket(p));
            _listener.Error += msg => Dispatcher.BeginInvoke(() => SetStatus("Listener error: " + msg, Red));
            _listener.Start();
            SetStatus($"Waiting for DCS on 127.0.0.1:{UdpListener.Port}", Amber);
            _listening = true;
            CheckScripts();
            Activated += (_, _) => CheckScripts();
        }
        catch (System.Net.Sockets.SocketException ex) when (ex.SocketErrorCode == System.Net.Sockets.SocketError.AddressAlreadyInUse)
        {
            // Almost always a second copy of Flight Tools: only one copy can receive DCS's flight data.
            SetStatus("Flight Tools is already open in another window. Close one copy so this one can log flights.", Red);
        }
        catch (Exception ex)
        {
            SetStatus("Cannot connect to DCS's flight data: " + ex.Message, Red);
        }
    }

    public void ImportReplay(string path)
    {
        var imported = Replay.Import(path, _store);
        foreach (var s in imported.OrderBy(s => s.StartedAt)) _sorties.Insert(0, s);
        RefreshAll();
        DetailTitle.Text = $"Imported {imported.Count} sorties from {System.IO.Path.GetFileName(path)}";
    }

    private void OnPacket(Packet p)
    {
        _lastPacket = DateTime.Now;
        ScriptsButton.Visibility = Visibility.Collapsed;
        if (p.K == "tel")
        {
            SetStatus("Live: " + AircraftNames.Friendly(p.Ac ?? "?"), Green);
            Waypoints.WaypointMemory.SetAircraft(p.Ac);
            UpdateLive(p);
        }
        else if (p.K == "perf")
        {
            PerformanceModule.ShowFrames(p);
            LauncherModule.Boost.ShowFrames(p);
            return;
        }
        // Logbook key off: the live gauges keep working, but no sortie is started or recorded. Mission name and
        // end-of-mission packets still go through, so turning the key on mid-mission starts a correctly named sortie.
        if (!LogSwitch.Enabled && p.K is "tel" or "start") return;
        _tracker.Feed(p);
    }

    private void UpdateLive(Packet p)
    {
        LiveAircraft.Text = AircraftNames.Friendly(p.Ac ?? "-");
        if (p.Ias is double ias) GaugeIas.Set(Format.Knots(ias), $"{Format.Knots(ias):0}"); else GaugeIas.Set(0, "-");
        if (p.Alt is double alt) GaugeAlt.Set(Math.Max(0, Format.Feet(alt)), $"{Format.Feet(alt):0}"); else GaugeAlt.Set(0, "-");
        LiveAgl.Text = p.Agl is double agl ? $"{Format.Feet(agl):0} ft" : "-";
        LiveVs.Text = p.Vs is double vs ? $"{Format.FeetPerMinute(vs):+0;-0;0} fpm" : "-";
        LiveG.Text = p.Gy is double g ? $"{g:0.0}" : "-";
    }

    private void OnSortieStarted(Sortie s)
    {
        _live = s;
        LiveEvents.ItemsSource = null;
        LiveKills.Text = "0 / 0";

        // No mission info from the Hooks script (DCS was already running when it was installed)? Use DCS's own log.
        if (string.IsNullOrEmpty(s.MissionName) || string.IsNullOrEmpty(s.Map))
        {
            var (mission, map) = DcsLog.ReadCurrent();
            if (string.IsNullOrEmpty(s.MissionName)) s.MissionName = mission;
            if (string.IsNullOrEmpty(s.Map)) s.Map = map;
        }
        LiveMission.Text = s.MissionAndMap;
    }

    private void OnSortieUpdated(Sortie s)
    {
        if (!ReferenceEquals(s, _live)) return;
        LiveMission.Text = s.MissionAndMap;
        LiveKills.Text = $"{s.AirKills} / {s.GroundKills}";
        LiveEvents.ItemsSource = s.Events.Select(e => EventRow.From(s, e)).ToList();
        if (LiveEvents.Items.Count > 0) LiveEvents.ScrollIntoView(LiveEvents.Items[^1]);
    }

    private void OnSortieEnded(Sortie s)
    {
        if (ReferenceEquals(s, _live)) _live = null;
        if (_store.Save(s))
        {
            _sorties.Insert(0, s);
            RefreshAll();
            if (Matches(s)) SortieGrid.SelectedItem = s;
        }
    }

    // Main modules. Only Logbook exists so far; the others show a placeholder until they are built.
    private static readonly (string Name, string Blurb)[] Modules =
    {
        ("Logbook", ""),
        ("Kneeboard", ""),
        ("Mods & Config", "One-click mod switching, plus a backup of your controls and options before every DCS update."),
        ("Cleanup", ""),
        ("Performance", "CPU core and priority presets, a frame-time overlay, per-aircraft graphics presets and shader cache cleanup."),
        ("Launcher", "Start DCS in 2D or VR together with SRS, Tacview, VoiceAttack and your other tools."),
        ("Waypoints", ""),
        ("Update notes", ""),
        ("Feedback", ""),
        ("Help!", ""),
    };

    private void BuildNav()
    {
        foreach (var (name, blurb) in Modules)
        {
            var tab = new RadioButton
            {
                Content = name,
                GroupName = "module",
                Style = (Style)FindResource("NavStyle"),
                IsChecked = name == "Logbook",
            };
            tab.Checked += (_, _) => ShowModule(name, blurb);
            NavBar.Children.Add(tab);
        }
    }

    private void ShowModule(string name, string blurb)
    {
        HideMessage();   // a question belongs to the page it was asked on
        bool logbook = name == "Logbook";
        bool performance = name == "Performance";
        bool cleanup = name == "Cleanup";
        bool launcher = name == "Launcher";
        bool setup = name == "Mods & Config";      // for now: the DCS scripts setup; mod switching comes later
        bool kneeboard = name == "Kneeboard";
        bool waypoints = name == "Waypoints";
        bool notes = name == "Update notes";
        bool help = name == "Help!";
        bool feedback = name == "Feedback";
        LogbookView.Visibility = logbook ? Visibility.Visible : Visibility.Collapsed;
        PerformanceModule.Visibility = performance ? Visibility.Visible : Visibility.Collapsed;
        CleanupModule.Visibility = cleanup ? Visibility.Visible : Visibility.Collapsed;
        LauncherModule.Visibility = launcher ? Visibility.Visible : Visibility.Collapsed;
        SetupModule.Visibility = setup ? Visibility.Visible : Visibility.Collapsed;
        KneeboardModule.Visibility = kneeboard ? Visibility.Visible : Visibility.Collapsed;
        WaypointsModule.Visibility = waypoints ? Visibility.Visible : Visibility.Collapsed;
        NotesModule.Visibility = notes ? Visibility.Visible : Visibility.Collapsed;
        HelpModule.Visibility = help ? Visibility.Visible : Visibility.Collapsed;
        FeedbackModule.Visibility = feedback ? Visibility.Visible : Visibility.Collapsed;
        PlaceholderView.Visibility = logbook || performance || cleanup || launcher || setup || kneeboard || waypoints || notes || help || feedback ? Visibility.Collapsed : Visibility.Visible;
        PlaceholderTitle.Text = name;
        PlaceholderBlurb.Text = blurb;
    }

    // Opens the setup page (used by the first-start question).
    public void ShowSetup()
    {
        foreach (var tab in NavBar.Children.OfType<RadioButton>())
            if ((string)tab.Content == "Mods & Config") tab.IsChecked = true;
    }

    // The selected aircraft tab; null means All.
    private string? _filter;

    // A special tab key for the starred filter; it cannot collide with an aircraft name.
    private const string StarKey = "★ Starred";

    private bool Matches(Sortie s) =>
        _filter == null || (_filter == StarKey ? s.Important : s.AircraftName == _filter);

    private IEnumerable<Sortie> Filtered() => _sorties.Where(Matches);

    private void RefreshAll()
    {
        BuildTabs();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        CollectionViewSource.GetDefaultView(_sorties).Refresh();
        RefreshTotals();
    }

    private void BuildTabs()
    {
        TabBar.Children.Clear();
        AddTab("All", null, _sorties.Count);
        AddTab(StarKey, StarKey, _sorties.Count(s => s.Important));
        foreach (var g in _sorties.GroupBy(s => s.AircraftName).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
            AddTab(g.Key, g.Key, g.Count());
    }

    private void AddTab(string label, string? key, int count)
    {
        var tab = new RadioButton
        {
            Content = $"{label}  {count}",
            GroupName = "aircraft",
            Style = (Style)FindResource("TabStyle"),
            IsChecked = _filter == key,
        };
        tab.Checked += (_, _) => { _filter = key; ApplyFilter(); };
        TabBar.Children.Add(tab);
    }

    private void SortieGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SortieGrid.SelectedItem is not Sortie s)
        {
            SortieEvents.ItemsSource = null;
            DetailTitle.Text = "Select a sortie to see its events";
            _shown = null;
            EventTabBar.Children.Clear();
            return;
        }
        DetailTitle.Text = $"{s.DateText}  {s.AircraftName}  {s.DurationText}"
            + (s.MissionAndMap.Length > 0 ? $"  ·  {s.MissionAndMap}" : "")
            + (s.Pilot is null ? "" : $"  ·  pilot {s.Pilot}");
        _shown = s;
        BuildEventTabs();
        ShowEvents();
    }

    // Tabs over the flight timeline: the same events, split by kind. Weapon events in older sorties are no longer shown.
    private enum EventGroup { All, Flight, Kills, Mission }

    private EventGroup _eventGroup = EventGroup.All;
    private Sortie? _shown;

    private static bool InGroup(EventKind kind, EventGroup group) => group switch
    {
        _ when kind is EventKind.Release or EventKind.Jettison or EventKind.Gun => false,
        EventGroup.All => true,
        EventGroup.Flight => kind is EventKind.Takeoff or EventKind.Landing,
        EventGroup.Kills => kind is EventKind.Kill,
        _ => kind is EventKind.Start or EventKind.Info or EventKind.End or EventKind.Crash,
    };

    private static string GroupLabel(EventGroup group) => group switch
    {
        EventGroup.All => "All",
        EventGroup.Flight => "Takeoff & Landing",
        EventGroup.Kills => "Kills",
        _ => "Mission",
    };

    private void BuildEventTabs()
    {
        EventTabBar.Children.Clear();
        if (_shown == null) return;
        foreach (var group in Enum.GetValues<EventGroup>())
        {
            int count = _shown.Events.Count(e => InGroup(e.Kind, group));
            var tab = new RadioButton
            {
                Content = $"{GroupLabel(group)}  {count}",
                GroupName = "events",
                Style = (Style)FindResource("TabStyle"),
                FontSize = 12,
                IsChecked = _eventGroup == group,
            };
            tab.Checked += (_, _) => { _eventGroup = group; ShowEvents(); };
            EventTabBar.Children.Add(tab);
        }
    }

    private void ShowEvents()
    {
        if (_shown == null) return;
        var s = _shown;
        SortieEvents.ItemsSource = s.Events.Where(e => InGroup(e.Kind, _eventGroup)).Select(e => EventRow.From(s, e)).ToList();
    }

    private static string FormatEvent(Sortie s, SortieEvent e)
    {
        var rel = TimeSpan.FromSeconds(Math.Max(0, e.T - s.StartT));
        return $"{(int)rel.TotalMinutes:00}:{rel.Seconds:00}  {e.Text}";
    }

    private void RefreshTotals()
    {
        var t = CareerTotals.From(Filtered());
        TotSorties.Text = t.Sorties.ToString();
        TotHours.Text = t.Hours.ToString("0.0");
        TotAirKills.Text = t.AirKills.ToString();
        TotGroundKills.Text = t.GroundKills.ToString();
        TotTakeoffs.Text = t.Takeoffs.ToString();
        TotLandings.Text = t.Landings.ToString();
        TotTakeoffGrade.Text = t.TakeoffScore is double ts ? $"{Grades.FromScore(ts)} {ts:0.0}" : "-";
        TotLandingGrade.Text = t.LandingScore is double ls ? $"{Grades.FromScore(ls)} {ls:0.0}" : "-";
    }

    private bool _listening;

    // Before DCS has sent anything: if DCS is missing our scripts, say so and offer the Set up button, because without
    // them the Logbook would just wait forever.
    private void CheckScripts()
    {
        if (!_listening || _lastPacket != DateTime.MinValue) { ScriptsButton.Visibility = Visibility.Collapsed; return; }
        bool missing = Setup.DcsScripts.NeedsSetup();
        ScriptsButton.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
        if (missing) SetStatus("DCS scripts not set up, so flights can't be logged yet", Amber);
        else if (StatusText.Text.StartsWith("DCS scripts not set up", StringComparison.Ordinal))
            SetStatus($"Waiting for DCS on 127.0.0.1:{UdpListener.Port}", Amber);
    }

    private void SetupScripts_Click(object sender, RoutedEventArgs e)
    {
        var results = Setup.DcsScripts.Folders().Select(f => Setup.DcsScripts.Install(f.Path)).ToList();
        CheckScripts();
        Tell(string.Join(" ", results) + (Setup.DcsScripts.NeedsSetup() ? "" : " Start DCS (or restart it) and your flights will be logged."));
    }

    private void SetStatus(string text, Brush dot)
    {
        StatusText.Text = text;
        StatusDot.Fill = dot;
    }

    // ---------------------------------------------------------------- Flight Tools' own updates

    private FlightTools.Launcher.SelfUpdate.Offer? _offer;
    private readonly DispatcherTimer _updateTimer = new();

    private static string AutoUpdateFile => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "auto-update-check.txt");

    // On unless the player turned it off.
    private static bool AutoUpdateOn
    {
        get { try { return !System.IO.File.Exists(AutoUpdateFile) || System.IO.File.ReadAllText(AutoUpdateFile).Trim() != "0"; } catch (Exception) { return true; } }
        set
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AutoUpdateFile)!);
                System.IO.File.WriteAllText(AutoUpdateFile, value ? "1" : "0");
            }
            catch (Exception) { }
        }
    }

    // Checks by itself 20 seconds after start, then every 6 hours. Quiet when up to date or offline; when there is a
    // newer version it only lights up the button. Downloading and installing always wait for a click.
    private void StartAutoUpdateCheck()
    {
        AutoUpdate.IsChecked = AutoUpdateOn;
        _updateTimer.Interval = TimeSpan.FromSeconds(20);
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(6);
            if (!AutoUpdateOn || _offer != null || !UpdateButton.IsEnabled) return;
            try
            {
                var (offer, error) = await FlightTools.Launcher.SelfUpdate.CheckAsync();
                if (error == null && offer != null && _offer == null) ShowOffer(offer);
            }
            catch (Exception) { }
        };
        _updateTimer.Start();
    }

    private void AutoUpdate_Click(object sender, RoutedEventArgs e) => AutoUpdateOn = AutoUpdate.IsChecked == true;

    private void ShowOffer(FlightTools.Launcher.SelfUpdate.Offer offer)
    {
        _offer = offer;
        UpdateText.Text = $"Version {offer.Version} is available ({Math.Max(1, offer.Size / 1048576.0):0} MB{(offer.Small ? ", small update" : "")}).";
        UpdateButton.Content = "Update to " + offer.Version;
        UpdateButton.Foreground = Amber;     // lit up so the player notices
        UpdateText.Foreground = Amber;
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        try
        {
            if (_offer == null)
            {
                UpdateText.Text = "Checking...";
                var (offer, error) = await FlightTools.Launcher.SelfUpdate.CheckAsync();
                if (error != null) { UpdateText.Text = "Could not check: " + error + "."; return; }
                if (offer == null) { UpdateText.Text = "Up to date."; return; }
                ShowOffer(offer);
                return;
            }
            var progress = new Progress<double>(p => UpdateText.Text = $"Downloading... {p:P0}");
            var err = await FlightTools.Launcher.SelfUpdate.DownloadAndRunAsync(_offer, progress);
            if (err != null) { UpdateText.Text = "Update stopped: " + err + "."; return; }
            _exiting = true;   // the installer closes Flight Tools: the X-to-tray choice must not hold it open
            UpdateText.Text = "Checked and safe. The installer is starting; it closes Flight Tools and installs the new version.";
        }
        finally { UpdateButton.IsEnabled = true; }
    }
}
