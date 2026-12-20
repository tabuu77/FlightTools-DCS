using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using FlightTools.Launcher;
using FlightTools.Tray;
using Microsoft.Win32;

namespace FlightTools.Views;

// One row of the companion list: the saved program plus its live "running" light.
public sealed class AppRow : INotifyPropertyChanged
{
    private static readonly Brush RedOff = Frozen(new LinearGradientBrush(Color.FromRgb(0x7A, 0x22, 0x22), Color.FromRgb(0x2E, 0x07, 0x07), 90));
    private static readonly Brush GreenOn = Frozen(new RadialGradientBrush(Color.FromRgb(0xE6, 0xFF, 0xEC), Color.FromRgb(0x12, 0xA8, 0x3A)));
    private static readonly Effect Glow = new DropShadowEffect { Color = Color.FromRgb(0x3C, 0xFF, 0x6E), BlurRadius = 9, ShadowDepth = 0, Opacity = 0.95 };
    private static Brush Frozen(Brush b) { b.Freeze(); return b; }

    public LaunchApp App { get; }
    public AppRow(LaunchApp app)
    {
        App = app;
        var v = app.Version;
        VersionText = v == "" ? "" : "Installed version " + v;
        Update();
    }

    public string Name => App.Name;
    public string Path => App.Args == "" ? App.Path : App.Path + " " + App.Args;
    public bool Vr { get => App.Vr; set => App.Vr = value; }
    public bool Flat { get => App.Flat; set => App.Flat = value; }
    public Visibility RemoveVisibility => App.Custom ? Visibility.Visible : Visibility.Collapsed;
    public string VersionText { get; } = "";

    // Filled by "Check for updates".
    private string _update = "";
    public string UpdateText { get => _update; set { _update = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UpdateText))); } }
    private bool _hasPage;
    public Visibility PageVisibility => _hasPage ? Visibility.Visible : Visibility.Collapsed;
    public void ShowPage(bool on) { _hasPage = on; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PageVisibility))); }

    private bool _running;
    public string State => !App.Found ? "Not found" : _running ? "Running" : "Not running";
    public Brush Led => _running ? GreenOn : RedOff;
    public Effect? LedEffect => _running ? Glow : null;

    public void Update()
    {
        bool running = App.Found && Launch.IsRunning(App.Process);
        if (running == _running && PropertyChanged != null) return;
        _running = running;
        foreach (var p in new[] { nameof(State), nameof(Led), nameof(LedEffect) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class LauncherView : UserControl
{
    private LaunchSettings _settings = new();
    private readonly List<AppRow> _rows = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _launching;

    public LauncherView()
    {
        InitializeComponent();
        Reload();
        LoadServerLog();
        _timer.Tick += (_, _) => RefreshStatus();
        // Only look at running programs while the page is on screen.
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) { RefreshStatus(); _timer.Start(); }
            else _timer.Stop();
        };
    }

    private void Reload()
    {
        _settings = Launch.Load();
        Launch.Save(_settings);
        _rows.Clear();
        _rows.AddRange(_settings.Apps.Select(a => new AppRow(a)));
        Apps.ItemsSource = null;
        Apps.ItemsSource = _rows;
        DcsPath.Text = _settings.DcsPath == "" ? "DCS.exe not found" : "DCS: " + _settings.DcsPath;

        var runtime = Launch.ActiveVr();
        StartVrFirst.IsChecked = _settings.StartVrFirst;
        StartVrFirst.IsEnabled = runtime?.Start != null;
        StartVrFirstText.Text = runtime?.Start != null
            ? $"Start {runtime.Name} first and wait for it"
            : "Start the VR software first (not available for " + (runtime?.Name ?? "this PC") + "; start it yourself)";

        MetaLinkPanel.Visibility = runtime?.Name == "Meta Quest Link" ? Visibility.Visible : Visibility.Collapsed;

        var layers = Launch.OpenXrLayers();
        Layers.Text = layers.Count == 0 ? "None installed."
            : string.Join("\n", layers.Select(l => (l.On ? "On:  " : "Off: ") + l.Name));

        var version = Launch.DcsVersion(_settings.DcsPath);
        DcsVersion.Text = version == null ? "Version unknown" : "Installed version " + version;
        ShowTrayOptions();
    }

    // ---------------------------------------------------------------- Window and tray

    private void ShowTrayOptions()
    {
        var t = TraySettings.Current;
        TrayIcon.IsChecked = t.TrayIcon;
        HideWhileDcs.IsChecked = t.HideWhileDcs;
        CloseToTray.IsChecked = t.CloseToTray;
        // Close to tray needs the icon to get the window back.
        CloseToTray.IsEnabled = t.TrayIcon;
    }

    private void Tray_Click(object sender, RoutedEventArgs e)
    {
        var t = TraySettings.Current;
        t.TrayIcon = TrayIcon.IsChecked == true;
        t.HideWhileDcs = HideWhileDcs.IsChecked == true;
        t.CloseToTray = CloseToTray.IsChecked == true && t.TrayIcon;
        t.Save();
        ShowTrayOptions();
    }

    // Online, only on this button: asks GitHub for each listed project's newest release (see UpdateCheck).
    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdates.IsEnabled = false;
        Status.Text = "Checking for updates online...";
        int newer = 0, checkedCount = 0, failed = 0;
        try
        {
            foreach (var row in _rows)
            {
                var source = UpdateCheck.For(row.App.Name);
                if (source == null || !row.App.Found) { row.UpdateText = ""; row.ShowPage(false); continue; }
                if (source.GitHubRepo == null) { row.UpdateText = "No update feed: check the website"; row.ShowPage(true); continue; }
                row.UpdateText = "Checking...";
                var (latest, error) = await UpdateCheck.LatestAsync(source.GitHubRepo);
                checkedCount++;
                if (error != null) { row.UpdateText = "Check failed: " + error; row.ShowPage(false); failed++; }
                else if (UpdateCheck.IsNewer(latest!, row.App.Version)) { row.UpdateText = $"Update available: {latest}"; row.ShowPage(true); newer++; }
                else { row.UpdateText = $"Up to date ({latest})"; row.ShowPage(false); }
            }
            Status.Text = checkedCount == 0 ? "None of your programs have an update feed we can check."
                : failed == checkedCount ? "Could not reach GitHub. If you use a firewall (like SimpleWall), allow FlightTools.exe to reach api.github.com, then check again."
                : newer == 0 && failed > 0 ? "No updates found, but some checks failed (see the list)."
                : newer == 0 ? "Everything that can be checked is up to date." : $"{newer} update{(newer == 1 ? "" : "s")} available. Use Download page to get it from the project's own site.";
        }
        finally { CheckUpdates.IsEnabled = true; }
    }

    private void Page_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AppRow row && UpdateCheck.For(row.App.Name) is { } source)
            UpdateCheck.OpenWebsite(source);
    }

    private void StopLink_Click(object sender, RoutedEventArgs e)
    {
        Status.Text = Tuning.Cleanup.StopMetaLink();
        RefreshStatus();
    }

    private void StartVrFirst_Click(object sender, RoutedEventArgs e)
    {
        _settings.StartVrFirst = StartVrFirst.IsChecked == true;
        Launch.Save(_settings);
    }

    private void UpdateDcs_Click(object sender, RoutedEventArgs e) => Status.Text = Launch.RunDcsUpdater(_settings.DcsPath, "update");
    private void RepairDcs_Click(object sender, RoutedEventArgs e) => Status.Text = Launch.RunDcsUpdater(_settings.DcsPath, "repair");

    private void RefreshStatus()
    {
        foreach (var r in _rows) r.Update();
        var runtime = Launch.ActiveVr();
        LinkStatus.Text = runtime == null ? "No VR headset software found (fine for 2D)."
            : Launch.VrReady(runtime) switch
            {
                true => $"{runtime.Name} is running",
                false => $"{runtime.Name} is not running. Start it and connect the headset before Fly in VR.",
                null => $"{runtime.Name} is your VR software",
            };
        bool dcs = Launch.IsRunning("DCS");
        DcsStatus.Text = dcs ? "Running" : "Not running";
        FlyVr.IsEnabled = FlyFlat.IsEnabled = !dcs && !_launching;
        UpdateDcs.IsEnabled = RepairDcs.IsEnabled = !dcs && !_launching;
        FlyHint.Visibility = dcs && !_launching ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>True while a Fly button (or the tray menu) is starting things.</summary>
    public bool Launching => _launching;

    // Also used by the tray menu.
    public async void Fly(bool vr)
    {
        if (_launching || Launch.IsRunning("DCS")) return;
        var runtime = Launch.ActiveVr();
        bool willStartIt = _settings.StartVrFirst && runtime?.Start != null;
        // VR software not running: start anyway and say so (no question).
        var vrNote = vr && !willStartIt && (runtime == null || Launch.VrReady(runtime) == false)
            ? " " + (runtime == null ? "No VR headset software is set up on this PC" : $"{runtime.Name} is not running") + ", so DCS may open on the monitor."
            : "";
        _launching = true;
        RefreshStatus();
        try { Status.Text = await Launch.Fly(_settings, vr, msg => Status.Text = msg) + vrNote; }
        finally { _launching = false; RefreshStatus(); }
    }

    private void FlyVr_Click(object sender, RoutedEventArgs e) => Fly(vr: true);
    private void FlyFlat_Click(object sender, RoutedEventArgs e) => Fly(vr: false);

    private void Tick_Click(object sender, RoutedEventArgs e) => Launch.Save(_settings);

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Pick a program to start with DCS", Filter = "Programs (*.exe)|*.exe" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
        _settings.Apps.Add(new LaunchApp { Name = name, Path = dlg.FileName, Process = name, Vr = true, Flat = true, Custom = true });
        Launch.Save(_settings);
        Reload();
        RefreshStatus();
        Status.Text = $"Added {name}. Untick VR or 2D if it should only start in one mode.";
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not AppRow row) return;
        _settings.Apps.Remove(row.App);
        Launch.Save(_settings);
        Reload();
        RefreshStatus();
        Status.Text = $"Removed {row.Name} from the list (the program itself is untouched).";
    }

    private void DcsPath_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Pick DCS.exe", Filter = "DCS.exe|DCS.exe" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        _settings.DcsPath = dlg.FileName;
        Launch.Save(_settings);
        DcsPath.Text = "DCS: " + _settings.DcsPath;
    }

    // ================================================================ my server log

    private void LoadServerLog()
    {
        var s = FlightTools.Setup.ServerLog.Load();
        SlFolderPath.Text = s.Folder;
        SlHost.Text = s.Host;
        SlPort.Text = s.Port > 0 ? s.Port.ToString() : "";
        SlUser.Text = s.User;
        SlRemote.Text = s.RemotePath;
        SlKey.Text = s.KeyFile;
        SlFtps.IsChecked = s.Ftps;
        (s.Kind switch { FlightTools.Setup.ServerLog.Kind.Ssh => SlSsh, FlightTools.Setup.ServerLog.Kind.Ftp => SlFtp, _ => SlFolder }).IsChecked = true;
        ShowServerKind();
        ServerLogStatus.Text = FlightTools.Setup.ServerLog.IsSetUp(s) ? "" : "Not set up yet. Press Set up.";
    }

    private void ShowServerKind()
    {
        bool folder = SlFolder.IsChecked == true, ssh = SlSsh.IsChecked == true;
        SlFolderPanel.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
        SlRemotePanel.Visibility = folder ? Visibility.Collapsed : Visibility.Visible;
        SlKeyPanel.Visibility = ssh ? Visibility.Visible : Visibility.Collapsed;
        SlPasswordPanel.Visibility = !folder && !ssh ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SlKind_Checked(object sender, RoutedEventArgs e) { if (SlFolderPanel != null) ShowServerKind(); }

    private void ServerLogSetup_Click(object sender, RoutedEventArgs e) =>
        ServerLogSetup.Visibility = ServerLogSetup.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void SlKeyBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Pick your SSH private key", Filter = "All files|*.*" };
        var ssh = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        if (System.IO.Directory.Exists(ssh)) dlg.InitialDirectory = ssh;
        if (dlg.ShowDialog() == true) SlKey.Text = dlg.FileName;
    }

    private void SlSave_Click(object sender, RoutedEventArgs e)
    {
        var s = FlightTools.Setup.ServerLog.Load();
        s.Kind = SlSsh.IsChecked == true ? FlightTools.Setup.ServerLog.Kind.Ssh
               : SlFtp.IsChecked == true ? FlightTools.Setup.ServerLog.Kind.Ftp
               : FlightTools.Setup.ServerLog.Kind.Folder;
        s.Folder = SlFolderPath.Text.Trim();
        s.Host = SlHost.Text.Trim();
        s.Port = int.TryParse(SlPort.Text.Trim(), out var port) && port is > 0 and < 65536 ? port : 0;
        s.User = SlUser.Text.Trim();
        s.RemotePath = SlRemote.Text.Trim();
        s.KeyFile = SlKey.Text.Trim();
        s.Ftps = SlFtps.IsChecked == true;
        if (SlPassword.Password.Length > 0) s.PasswordLocked = FlightTools.Setup.ServerLog.Lock(SlPassword.Password);
        SlPassword.Clear();
        try
        {
            FlightTools.Setup.ServerLog.Save(s);
            ServerLogStatus.Text = FlightTools.Setup.ServerLog.IsSetUp(s)
                ? "Saved. Press Get server log."
                : "Saved, but something is missing: fill in every box for your server type.";
            if (FlightTools.Setup.ServerLog.IsSetUp(s)) ServerLogSetup.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) { ServerLogStatus.Text = "Couldn't save: " + ex.Message; }
    }

    private bool _fetching;

    private async void ServerLogGet_Click(object sender, RoutedEventArgs e)
    {
        if (_fetching) return;
        _fetching = true;
        if (sender is Button b) b.IsEnabled = false;
        ServerLogStatus.Text = "Getting the log from your server...";
        try { ServerLogStatus.Text = await FlightTools.Setup.ServerLog.FetchAsync(FlightTools.Setup.ServerLog.Load()); }
        finally { _fetching = false; if (sender is Button b2) b2.IsEnabled = true; }
    }

    private void ServerLogOpen_Click(object sender, RoutedEventArgs e)
    {
        var newest = FlightTools.Setup.ServerLog.Newest();
        if (newest == null) { ServerLogStatus.Text = "No server log yet. Press Get server log first."; return; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{newest}\"") { UseShellExecute = false }); }
        catch (Exception ex) { ServerLogStatus.Text = "Couldn't open it: " + ex.Message; }
    }
}
