using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FlightTools.Controls;
using FlightTools.Telemetry;

namespace FlightTools.Views;

// The Performance tab: Live readings, the Recorder with replay of saved logs, and My PC.
// Everything is read-only and stays on this PC. The DCS status and the get-ready tools live in the Launcher.
public partial class PerformanceView : UserControl
{
    private readonly SystemStats _stats = new();
    private LiveCounters? _io;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _gpuBusy;
    private GpuSample? _gpu;
    private DateTime _lastFrames = DateTime.MinValue;
    private Packet? _frames;
    private double _frameMaxSince;
    private long _tick;

    private readonly RecorderSettings _settings = RecorderSettings.Load();
    private PerfRecorder? _rec;
    private bool _dcsWas;
    private bool _loading = true;

    public PerformanceView()
    {
        InitializeComponent();
        CpuLine.Stroke = Color.FromRgb(0x2F, 0x5F, 0xA8);
        GpuLine.Stroke = Color.FromRgb(0x2E, 0x8B, 0x57);
        FrameLine.Stroke = Color.FromRgb(0x1F, 0x7A, 0x8C);
        VramLine.Stroke = Color.FromRgb(0xC8, 0x6A, 0x14);
        DiskLine.Stroke = Color.FromRgb(0x5A, 0x6B, 0x2E);
        NetLine.Stroke = Color.FromRgb(0x4A, 0x4A, 0x4A);

        Select(IntervalBox, _settings.IntervalSeconds);
        Select(LengthBox, _settings.LengthMinutes);
        AutoBox.IsChecked = _settings.AutoWithDcs;
        _loading = false;

        _timer.Tick += (_, _) => Tick();
        _play.Tick += (_, _) => PlayStep();
        // Measure only while the page is on screen, a log is recording, or DCS sessions are being watched for the recorder.
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) { Tick(); if (TabRecorder.IsChecked == true) RefreshLogs(); }
            else StopPlay();
            UpdateTimer();
        };
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        bool need = IsVisible || _rec != null || _settings.AutoWithDcs;
        if (need && !_timer.IsEnabled) _timer.Start();
        else if (!need && _timer.IsEnabled) _timer.Stop();
    }

    private void Page_Checked(object sender, RoutedEventArgs e)
    {
        if (LivePage == null) return;   // still loading
        LivePage.Visibility = TabLive.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        RecorderPage.Visibility = TabRecorder.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PcPage.Visibility = TabPc.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (TabRecorder.IsChecked == true) RefreshLogs();
        else StopPlay();
        if (TabPc.IsChecked == true && _pcSections == null) ReadPc();
        VrPage.Visibility = TabVr.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (TabVr.IsChecked == true) { RefreshVr(); RefreshLink(); RefreshQv(); RefreshProfiles(); }
    }

    // ================================================================ VR presets

    private sealed record VrRow(string Name, string Hint, string Tag);
    private sealed record VrLine(string Label, string Value);

    private void RefreshVr(string? status = null)
    {
        var chosen = FlightTools.Tuning.VrPresets.Chosen();
        VrPresetList.ItemsSource = FlightTools.Tuning.VrPresets.All
            .Select(p => new VrRow(p.Name, p.Hint, p.Name == chosen ? "on" : "off")).ToList();

        var file = FlightTools.Tuning.VrPresets.OptionsFile();
        Dictionary<string, string> now = new();
        try { if (file != null) now = FlightTools.Tuning.VrPresets.Read(File.ReadAllText(file)); } catch (Exception) { }
        VrCurrent.ItemsSource = file == null ? null : FlightTools.Tuning.VrPresets.Shown
            .Select(s => new VrLine(s.Label, FlightTools.Tuning.VrPresets.Friendly(s.Key, now.GetValueOrDefault(s.Section + "." + s.Key))))
            .ToList();
        VrFileNote.Text = file == null
            ? "No DCS settings file found yet. Start DCS once, open Options and press OK."
            : "Read from " + file;

        VrStatus.Text = status
            ?? (FlightTools.Tuning.VrPresets.DcsRunning ? "DCS is running. Close it before picking a preset."
                : chosen != null ? $"{chosen} is set. Restore puts your own settings back."
                : "Your own settings are in use.");
    }

    private void RefreshLink(string? status = null)
    {
        bool meta = FlightTools.Tuning.LinkPresets.MetaInstalled();
        var chosen = FlightTools.Tuning.LinkPresets.Chosen();
        LinkPresetList.ItemsSource = FlightTools.Tuning.LinkPresets.All
            .Select(p => new VrRow(p.Name, p.Hint, p.Name == chosen ? "on" : "off")).ToList();
        LinkPresetList.IsEnabled = meta;
        LinkNow.Text = meta ? "Now: " + FlightTools.Tuning.LinkPresets.Describe() : "";
        LinkStatus.Text = status
            ?? (!meta ? "Meta Quest Link isn't installed on this PC, so there is nothing to set here."
                : chosen != null ? $"{chosen} is set. Restore puts your own Link settings back."
                : "Your own Link settings are in use.");
    }

    private void LinkPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Content: string name }) return;
        var preset = FlightTools.Tuning.LinkPresets.All.First(p => p.Name == name);
        RefreshLink(FlightTools.Tuning.LinkPresets.Apply(preset));
    }

    private async void LinkRestore_Click(object sender, RoutedEventArgs e)
    {
        if (!FlightTools.Tuning.LinkPresets.HasBackup) { RefreshLink("Nothing to restore. Flight Tools hasn't changed your Link settings."); return; }
        if (!await MainWindow.Ask("Put back your Link settings from before the first Link preset?", "Restore")) return;
        RefreshLink(FlightTools.Tuning.LinkPresets.Restore());
    }

    private void RefreshQv(string? status = null)
    {
        var (installed, enabled) = FlightTools.Tuning.QuadViews.State();
        var chosen = FlightTools.Tuning.QuadViews.Chosen();
        QvPresetList.ItemsSource = FlightTools.Tuning.QuadViews.All
            .Select(p => new VrRow(p.Name, p.Hint, p.Name == chosen ? "on" : "off")).ToList();
        QvPresetList.IsEnabled = installed;
        QvDownload.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        QvRestore.Visibility = installed || FlightTools.Tuning.QuadViews.HasBackup ? Visibility.Visible : Visibility.Collapsed;
        QvStatus.Text = status
            ?? (!installed ? "Not installed on this PC. Press Get Quad Views to download it, then come back here."
                : !enabled ? "Installed but switched off in its own settings app."
                : chosen != null ? $"{chosen} is set. Restore puts your own settings back."
                : "Installed and using its own default sizes.");
    }

    private void QvPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Content: string name }) return;
        var preset = FlightTools.Tuning.QuadViews.All.First(p => p.Name == name);
        RefreshQv(FlightTools.Tuning.QuadViews.Apply(preset));
    }

    private async void QvRestore_Click(object sender, RoutedEventArgs e)
    {
        if (!FlightTools.Tuning.QuadViews.HasBackup) { RefreshQv("Nothing to restore. Flight Tools hasn't changed your Quad Views settings."); return; }
        if (!await MainWindow.Ask("Put back your Quad Views settings from before the first preset?", "Restore")) return;
        RefreshQv(FlightTools.Tuning.QuadViews.Restore());
    }

    private void QvDownload_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(FlightTools.Tuning.QuadViews.DownloadPage) { UseShellExecute = true }); }
        catch (Exception) { QvStatus.Text = "Couldn't open the browser. The page is " + FlightTools.Tuning.QuadViews.DownloadPage; }
    }

    private sealed record CheckLine(string Mark, Brush Color, string Title, string Text);

    private void VrCheck_Click(object sender, RoutedEventArgs e)
    {
        var found = FlightTools.Tuning.VrChecker.Run();
        VrCheckList.ItemsSource = found.Select(f => f.Level switch
        {
            FlightTools.Tuning.VrChecker.Level.Good => new CheckLine("✓", new SolidColorBrush(Color.FromRgb(0x1E, 0x6B, 0x3A)), f.Title, f.Text),
            FlightTools.Tuning.VrChecker.Level.Tip => new CheckLine("!", new SolidColorBrush(Color.FromRgb(0xA8, 0x5A, 0x00)), f.Title, f.Text),
            _ => new CheckLine("i", new SolidColorBrush(Color.FromRgb(0x2F, 0x5F, 0xA8)), f.Title, f.Text),
        }).ToList();
        int tips = found.Count(f => f.Level == FlightTools.Tuning.VrChecker.Level.Tip);
        VrCheckNote.Text = tips == 0 ? "All good. Nothing to fix." : $"{tips} thing(s) worth a look. Nothing was changed.";
    }

    private string? _profile;   // the lit profile (last applied or saved)

    private void RefreshProfiles(string? status = null)
    {
        var list = FlightTools.Tuning.VrProfiles.Load();
        if (_profile != null && !list.Any(p => p.Name == _profile)) _profile = null;
        ProfileButtons.Children.Clear();
        foreach (var p in list)
        {
            var b = new Button
            {
                Content = p.Name,
                Style = (Style)FindResource("PresetButton"),
                Tag = p.Name == _profile ? "on" : "off",
                Margin = new Thickness(0, 0, 8, 6),
                ToolTip = FlightTools.Tuning.VrProfiles.Describe(p) + ". Click to switch to it (close DCS first).",
            };
            b.Click += (_, _) => ProfileApply(p);
            ProfileButtons.Children.Add(b);
        }
        ProfileDelete.IsEnabled = _profile != null;
        if (status != null) ProfileStatus.Text = status;
        else if (list.Count == 0) ProfileStatus.Text = "No profiles yet. Pick presets below, type a name and press Save current picks.";
        else if (string.IsNullOrEmpty(ProfileStatus.Text)) ProfileStatus.Text = "Click a profile to switch to it.";
    }

    private void ProfileApply(FlightTools.Tuning.VrProfiles.Profile p)
    {
        var msg = FlightTools.Tuning.VrProfiles.Apply(p);
        if (msg.StartsWith("\"" + p.Name + "\" is on", StringComparison.Ordinal)) _profile = p.Name;
        RefreshVr(); RefreshLink(); RefreshQv();
        RefreshProfiles(msg);
    }

    private void ProfileSave_Click(object sender, RoutedEventArgs e)
    {
        var msg = FlightTools.Tuning.VrProfiles.SaveCurrent(ProfileName.Text);
        if (msg.StartsWith("Saved", StringComparison.Ordinal)) { _profile = ProfileName.Text.Trim(); ProfileName.Text = ""; }
        RefreshProfiles(msg);
    }

    private async void ProfileDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_profile == null) { RefreshProfiles("Click a profile first, then Delete profile."); return; }
        var name = _profile;
        if (!await MainWindow.Ask($"Delete the profile \"{name}\"? Your settings stay as they are.", "Delete")) return;
        _profile = null;
        RefreshProfiles(FlightTools.Tuning.VrProfiles.Delete(name));
    }

    private void VrPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Content: string name }) return;
        var preset = FlightTools.Tuning.VrPresets.All.First(p => p.Name == name);
        RefreshVr(FlightTools.Tuning.VrPresets.Apply(preset));
    }

    private async void VrRestore_Click(object sender, RoutedEventArgs e)
    {
        if (!FlightTools.Tuning.VrPresets.HasBackup) { RefreshVr("Nothing to restore. Flight Tools hasn't changed your DCS settings."); return; }
        if (!await MainWindow.Ask("Put back your DCS settings from before the first preset? Changes you made in DCS Options since then are replaced too.", "Restore")) return;
        RefreshVr(FlightTools.Tuning.VrPresets.Restore());
    }

    private void VrRefresh_Click(object sender, RoutedEventArgs e) { RefreshVr(); RefreshLink(); RefreshQv(); }

    // ================================================================ sampling (Live and Recorder)

    private void Tick()
    {
        _tick++;
        WatchDcs();

        bool live = IsVisible && LivePage.Visibility == Visibility.Visible;
        bool sample = _rec != null && _tick % Math.Max(1, _settings.IntervalSeconds) == 0;
        if (!live && !sample) return;

        var sys = _stats.ReadSystem();
        _io ??= new LiveCounters();
        var io = _io.Read();
        if (live || _rec != null) AskGpu();

        // Frame packets stop when the mission ends or DCS pauses rendering; clear the numbers rather than leave old ones up.
        bool framesFresh = _lastFrames != DateTime.MinValue && (DateTime.Now - _lastFrames).TotalSeconds <= 3;
        if (!framesFresh && _lastFrames != DateTime.MinValue)
        {
            _lastFrames = DateTime.MinValue;
            _frames = null;
            FpsValue.Text = "-";
            FpsLabel.Text = "FPS IN DCS";
        }

        if (live) ShowLive(sys, io);
        if (sample && _rec != null) WriteSample(sys, io, framesFresh);
    }

    private void ShowLive(SystemSample sys, IoSample io)
    {
        CpuValue.Text = $"{sys.CpuTotal:0}%";
        CpuLabel.Text = io.CpuMhz > 0 ? $"CPU  {io.CpuMhz / 1000:0.00} GHz" : "CPU";
        RamValue.Text = $"{sys.RamUsedGb:0.0} / {sys.RamTotalGb:0} GB";
        Cores.Set(sys.Cores);
        CoresTitle.Text = $"EVERY CPU THREAD ({sys.Cores.Length})";
        CpuLine.Add(sys.CpuTotal);

        double disk = io.DiskReadMBs + io.DiskWriteMBs;
        DiskValue.Text = $"{io.DiskReadMBs:0} / {io.DiskWriteMBs:0}";
        DiskLabel.Text = $"DISK READ / WRITE MB/s  ({io.DiskBusyPct:0}% busy)";
        DiskLine.Add(disk);
        DiskTitle.Text = $"DISK READ + WRITE, LAST MINUTE (top = {DiskLine.Top:0} MB/s)";

        NetValue.Text = $"{io.NetDownMbps:0.0} / {io.NetUpMbps:0.0}";
        NetLine.Add(io.NetDownMbps);
        NetTitle.Text = $"NETWORK DOWN, LAST MINUTE (top = {NetLine.Top:0.#} Mbit/s)";
    }

    // The graphics card is asked on a background thread, so a slow answer never freezes the window.
    private void AskGpu()
    {
        if (_gpuBusy) return;
        _gpuBusy = true;
        Task.Run(_stats.ReadGpu).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            _gpuBusy = false;
            _gpu = t.IsCompletedSuccessfully ? t.Result : null;
            if (IsVisible && LivePage.Visibility == Visibility.Visible) ShowGpu(_gpu);
        }));
    }

    // Called for each "perf" packet (once a second while a mission runs), even when this page is hidden,
    // so the frame-time chart already has the last minute in it when you open the page.
    public void ShowFrames(Packet p)
    {
        if (p.Fps is not double fps || p.FrameMs is not double ms) return;
        _lastFrames = DateTime.Now;
        _frames = p;
        _frameMaxSince = Math.Max(_frameMaxSince, p.FrameMax ?? ms);
        FrameLine.Add(p.FrameP95 ?? ms);
        if (!IsVisible) return;
        FpsValue.Text = $"{fps:0}";
        FpsLabel.Text = $"FPS IN DCS  ({ms:0.0} ms a frame)";
    }

    private void ShowGpu(GpuSample? gpu)
    {
        if (gpu == null)
        {
            GpuValue.Text = VramValue.Text = TempValue.Text = "-";
            GpuLabel.Text = "GPU (no NVIDIA reading)";
            TempLabel.Text = "GPU TEMP";
            return;
        }
        GpuValue.Text = $"{gpu.Util:0}%";
        GpuLabel.Text = "GPU  " + gpu.Name.Replace("NVIDIA GeForce ", "") + (gpu.ClockMhz > 0 ? $"  {gpu.ClockMhz:0} MHz" : "");
        VramValue.Text = $"{gpu.VramUsedGb:0.0} / {gpu.VramTotalGb:0} GB";
        TempValue.Text = $"{gpu.TempC:0}°C";
        var extra = new List<string>();
        if (gpu.PowerW > 0) extra.Add($"{gpu.PowerW:0} W");
        if (gpu.FanPct > 0) extra.Add($"fan {gpu.FanPct:0}%");
        TempLabel.Text = extra.Count > 0 ? "GPU TEMP  " + string.Join(", ", extra) : "GPU TEMP";
        GpuLine.Add(gpu.Util);
        VramLine.Maximum = Math.Max(1, gpu.VramTotalGb);
        VramLine.Add(gpu.VramUsedGb);
        VramTitle.Text = $"VIDEO MEMORY, LAST MINUTE (top = {gpu.VramTotalGb:0} GB)";
    }

    // ================================================================ recorder

    private static void Select(ComboBox box, int tag)
    {
        foreach (ComboBoxItem item in box.Items)
            if (item.Tag is string t && t == tag.ToString()) { box.SelectedItem = item; return; }
        box.SelectedIndex = 0;
    }

    private static int TagOf(ComboBox box, int fallback) =>
        box.SelectedItem is ComboBoxItem { Tag: string t } && int.TryParse(t, out var v) ? v : fallback;

    private void RecorderSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.IntervalSeconds = TagOf(IntervalBox, 1);
        _settings.LengthMinutes = TagOf(LengthBox, 0);
        _settings.AutoWithDcs = AutoBox.IsChecked == true;
        _settings.Save();
        if (_settings.AutoWithDcs) _dcsWas = false;   // a DCS that is already running gets recorded straight away
        UpdateTimer();
        ShowRecorderStatus();
    }

    private void Record_Click(object sender, RoutedEventArgs e)
    {
        if (_rec != null) StopRecording("Stopped.");
        else StartRecording(fromDcs: false);
    }

    private void WatchDcs()
    {
        if (_rec?.StopAt is DateTime end && DateTime.Now >= end) StopRecording("Finished: the set length was reached.");
        if (!_settings.AutoWithDcs && _rec?.FromDcs != true) return;
        bool dcs = FlightTools.Launcher.Launch.IsRunning("DCS");
        if (dcs && !_dcsWas && _rec == null && _settings.AutoWithDcs) StartRecording(fromDcs: true);
        else if (!dcs && _rec?.FromDcs == true) StopRecording("DCS closed, so the log was finished.");
        _dcsWas = dcs;
    }

    private void StartRecording(bool fromDcs)
    {
        try
        {
            _rec = new PerfRecorder(_settings.LengthMinutes, fromDcs);
            _tick = 0;
            _frameMaxSince = 0;
            _stats.ReadDcs();   // sets the starting point for DCS's CPU share
        }
        catch (Exception ex)
        {
            _rec = null;
            RecorderStatus.Text = "Could not start a log: " + ex.Message;
            return;
        }
        UpdateTimer();
        ShowRecorderStatus();
    }

    private void StopRecording(string why)
    {
        if (_rec == null) return;
        var file = _rec.Path_;
        int rows = _rec.Rows;
        _rec.Dispose();
        _rec = null;
        UpdateTimer();
        ShowRecorderStatus();
        RecorderStatus.Text = $"{why} Saved {rows} rows to {Path.GetFileName(file)}.";
        if (IsVisible) RefreshLogs(select: file);
    }

    private void WriteSample(SystemSample sys, IoSample io, bool framesFresh)
    {
        if (_rec == null) return;
        var d = _stats.ReadDcs();
        var g = _gpu;
        var s = new PerfSample
        {
            Time = DateTime.Now,
            CpuPct = sys.CpuTotal, CpuMhz = io.CpuMhz, RamUsedGb = sys.RamUsedGb, RamTotalGb = sys.RamTotalGb,
            GpuPct = g?.Util ?? 0, GpuMhz = g?.ClockMhz ?? 0, GpuMemMhz = g?.MemClockMhz ?? 0, VramUsedGb = g?.VramUsedGb ?? 0,
            GpuTempC = g?.TempC ?? 0, GpuPowerW = g?.PowerW ?? 0, GpuFanPct = g?.FanPct ?? 0,
            DiskReadMBs = io.DiskReadMBs, DiskWriteMBs = io.DiskWriteMBs, DiskBusyPct = io.DiskBusyPct,
            NetDownMbps = io.NetDownMbps, NetUpMbps = io.NetUpMbps,
            DcsCpuPct = d.MachinePercent, DcsRamGb = d.WorkingSetGb,
        };
        if (framesFresh && _frames != null)
        {
            s.Fps = _frames.Fps;
            s.FrameMs = _frames.FrameMs;
            s.FrameP95 = _frames.FrameP95;
            s.FrameMax = _frameMaxSince > 0 ? _frameMaxSince : _frames.FrameMax;   // the worst frame since the last row
        }
        _frameMaxSince = 0;
        try { _rec.Write(s); }
        catch (Exception ex) { StopRecording("The log could not be written (" + ex.Message + ")."); return; }
        ShowRecorderStatus();
    }

    private void ShowRecorderStatus()
    {
        RecordButton.Content = _rec != null ? "Stop recording" : "Start recording";
        RecordingBadge.Visibility = _rec != null ? Visibility.Visible : Visibility.Collapsed;
        if (_rec != null)
        {
            var took = DateTime.Now - _rec.Started;
            var until = _rec.StopAt is DateTime end ? $", stops by itself at {end:HH:mm}" : "";
            RecorderStatus.Text = $"Recording to {Path.GetFileName(_rec.Path_)}: {took:hh\\:mm\\:ss}, {_rec.Rows} rows{until}." +
                                  (_rec.FromDcs ? " It stops when DCS closes." : "");
        }
        else if (_settings.AutoWithDcs)
            RecorderStatus.Text = "Not recording. Waiting for DCS to start: the next DCS session is recorded by itself.";
        else
            RecorderStatus.Text = "Not recording.";
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(PerfLog.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{PerfLog.Folder}\"") { UseShellExecute = false });
        }
        catch (Exception ex) { RecorderStatus.Text = "Could not open the folder: " + ex.Message; }
    }

    // ================================================================ replay

    private sealed record Series(string Title, string Unit, Color Color, double FixedTop, Func<PerfSample, double?> Get);

    private static readonly Series[] ReplaySeries =
    {
        new("CPU", "%", Color.FromRgb(0x2F, 0x5F, 0xA8), 100, s => s.CpuPct),
        new("GPU", "%", Color.FromRgb(0x2E, 0x8B, 0x57), 100, s => s.GpuPct),
        new("Worst frame in DCS", "ms", Color.FromRgb(0x1F, 0x7A, 0x8C), 50, s => s.FrameMax ?? s.FrameMs),
        new("FPS in DCS", "", Color.FromRgb(0x1F, 0x7A, 0x8C), 0, s => s.Fps),
        new("Video memory", "GB", Color.FromRgb(0xC8, 0x6A, 0x14), 0, s => s.VramUsedGb),
        new("Memory used", "GB", Color.FromRgb(0x7A, 0x4F, 0xA0), 0, s => s.RamUsedGb),
        new("Disk read + write", "MB/s", Color.FromRgb(0x5A, 0x6B, 0x2E), 0, s => s.DiskReadMBs + s.DiskWriteMBs),
        new("Network down", "Mbit/s", Color.FromRgb(0x4A, 0x4A, 0x4A), 0, s => s.NetDownMbps),
        new("GPU temperature", "°C", Color.FromRgb(0xB3, 0x1B, 0x33), 0, s => s.GpuTempC > 0 ? s.GpuTempC : null),
    };

    private List<PerfSample> _log = new();
    private readonly List<TimelineChart> _charts = new();
    private readonly DispatcherTimer _play = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private double _playPos;
    private double _stepSeconds = 1;

    private sealed record LogItem(string Path, string Text) { public override string ToString() => Text; }
    public sealed record Stutter(int Index, string Text);

    private void RefreshLogs_Click(object sender, RoutedEventArgs e) => RefreshLogs();

    private void RefreshLogs(string? select = null)
    {
        var current = select ?? (LogBox.SelectedItem as LogItem)?.Path;
        var items = PerfLog.List().Select(f => new LogItem(f.FullName, $"{Path.GetFileNameWithoutExtension(f.Name)}  ({f.Length / 1024.0:0} KB)")).ToList();
        LogBox.ItemsSource = items;
        var pick = items.FirstOrDefault(i => i.Path == current);
        if (pick != null) LogBox.SelectedItem = pick;
        if (items.Count == 0) ReplaySummary.Text = "No logs yet. Start a recording above, or tick \"Record every DCS session by itself\".";
    }

    private async void LogBox_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (LogBox.SelectedItem is not LogItem item) return;
        StopPlay();
        ReplaySummary.Text = "Reading the log...";
        try { _log = await Task.Run(() => PerfLog.Load(item.Path)); }
        catch (Exception ex) { _log = new(); ReplaySummary.Text = "Could not read that log: " + ex.Message; return; }
        if (_log.Count < 2) { ReplaySummary.Text = "That log has fewer than two rows, so there is nothing to replay yet."; Charts.Children.Clear(); return; }
        ShowLog();
    }

    private void ShowLog()
    {
        Charts.Children.Clear();
        _charts.Clear();
        foreach (var s in ReplaySeries)
        {
            var values = _log.Select(s.Get).ToArray();
            if (!values.Any(v => v is > 0)) continue;   // nothing recorded for it (for example no DCS frames)
            var chart = new TimelineChart { Title = s.Title, Unit = s.Unit, Stroke = s.Color, Height = 90, Margin = new Thickness(0, 0, 0, 6), Position = 0 };
            chart.SetData(values, s.FixedTop);
            chart.Seek += i => ReplaySlider.Value = i;
            Charts.Children.Add(chart);
            _charts.Add(chart);
        }

        var gaps = _log.Zip(_log.Skip(1), (a, b) => (b.Time - a.Time).TotalSeconds).Where(x => x > 0).OrderBy(x => x).ToList();
        _stepSeconds = gaps.Count > 0 ? gaps[gaps.Count / 2] : 1;

        var took = _log[^1].Time - _log[0].Time;
        var lines = new List<string>
        {
            $"{_log[0].Time:yyyy-MM-dd HH:mm} to {_log[^1].Time:HH:mm}, {took:hh\\:mm\\:ss} long, a row every {_stepSeconds:0} s.",
            Stat("CPU", s => s.CpuPct, "%"),
            Stat("GPU", s => s.GpuPct, "%"),
            Stat("FPS", s => s.Fps, ""),
            Stat("Worst frame", s => s.FrameMax ?? s.FrameMs, " ms"),
            Stat("Video memory", s => s.VramUsedGb, " GB"),
            Stat("Memory", s => s.RamUsedGb, " GB"),
            Stat("GPU temp", s => s.GpuTempC > 0 ? s.GpuTempC : null, "°C"),
        };
        ReplaySummary.Text = string.Join("\n", lines.Where(l => l.Length > 0));

        StutterList.ItemsSource = FindStutters();
        ReplaySlider.Maximum = _log.Count - 1;
        ReplaySlider.Value = 0;
        ShowCursor(0);
    }

    private string Stat(string name, Func<PerfSample, double?> get, string unit)
    {
        var v = _log.Select(get).Where(x => x is > 0).Select(x => x!.Value).ToList();
        if (v.Count == 0) return "";
        return $"{name,-13} min {TimelineChart.Fmt(v.Min())}{unit}   avg {TimelineChart.Fmt(v.Average())}{unit}   max {TimelineChart.Fmt(v.Max())}{unit}";
    }

    // The worst frames: well above the typical frame time, at least 10 rows apart, worst first.
    private List<Stutter> FindStutters()
    {
        var frames = _log.Select((s, i) => (i, ms: s.FrameMax ?? s.FrameMs)).Where(x => x.ms is > 0).Select(x => (x.i, ms: x.ms!.Value)).ToList();
        if (frames.Count < 5) return new() { new Stutter(-1, "No DCS frame times in this log.") };
        var typical = frames.Select(x => x.ms).OrderBy(x => x).ElementAt(frames.Count / 2);
        var limit = Math.Max(typical * 2, typical + 8);
        var picked = new List<(int i, double ms)>();
        foreach (var f in frames.Where(x => x.ms >= limit).OrderByDescending(x => x.ms))
        {
            if (picked.Any(p => Math.Abs(p.i - f.i) < 10)) continue;
            picked.Add(f);
            if (picked.Count == 8) break;
        }
        if (picked.Count == 0) return new() { new Stutter(-1, $"No stutters: frames stayed near {typical:0} ms.") };
        return picked.Select(p => new Stutter(p.i, $"{_log[p.i].Time:HH:mm:ss}   {p.ms:0} ms   (typical {typical:0})")).ToList();
    }

    private void Stutter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int i } && i >= 0) { StopPlay(); ReplaySlider.Value = i; }
    }

    private void ReplaySlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_log.Count == 0) return;
        int i = (int)Math.Round(e.NewValue);
        if (!_play.IsEnabled) _playPos = i;
        ShowCursor(i);
    }

    private void ShowCursor(int i)
    {
        if (i < 0 || i >= _log.Count) return;
        foreach (var c in _charts) c.Position = i;
        var s = _log[i];
        CursorTime.Text = $"{s.Time:HH:mm:ss}  ({s.Time - _log[0].Time:hh\\:mm\\:ss} in)";
        var rows = PerfColumns.All
            .Where(c => c.Header != "ram_total_gb")
            .Select(c => (c, v: c.Get(s)))
            .Where(x => x.v is double d && d > 0)
            .Select(x => $"{x.c.Name,-18} {TimelineChart.Fmt(x.v!.Value)} {x.c.Unit}");
        CursorReadout.Text = string.Join("\n", rows);
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_play.IsEnabled) { StopPlay(); return; }
        if (_log.Count < 2) return;
        if (ReplaySlider.Value >= ReplaySlider.Maximum) ReplaySlider.Value = 0;
        _playPos = ReplaySlider.Value;
        _play.Start();
        PlayButton.Content = "❚❚ Pause";
    }

    private void PlayStep()
    {
        double speed = TagOf(SpeedBox, 30);
        _playPos += speed * _play.Interval.TotalSeconds / Math.Max(0.5, _stepSeconds);
        if (_playPos >= _log.Count - 1) { ReplaySlider.Value = _log.Count - 1; StopPlay(); return; }
        ReplaySlider.Value = _playPos;
    }

    private void StopPlay()
    {
        _play.Stop();
        PlayButton.Content = "▶ Play";
    }

    // ================================================================ My PC

    public sealed record PcLine(string Label, string Value);
    public sealed record PcCard(string Title, List<PcLine> Lines);
    private List<InfoSection>? _pcSections;

    private void PcRefresh_Click(object sender, RoutedEventArgs e) => ReadPc();

    private async void ReadPc()
    {
        PcStatus.Text = "Reading the hardware...";
        try { _pcSections = await Task.Run(SystemInfo.Collect); }
        catch (Exception ex) { PcStatus.Text = "Could not read the hardware: " + ex.Message; return; }
        PcCards.ItemsSource = _pcSections.Select(s => new PcCard(s.Title, s.Rows.Select(r => new PcLine(r.Label, r.Value)).ToList())).ToList();
        PcStatus.Text = "Read straight from Windows and the board's firmware. No driver is installed and nothing leaves this PC.";
    }

    private void PcCopy_Click(object sender, RoutedEventArgs e)
    {
        if (_pcSections == null) return;
        try
        {
            Clipboard.SetText(SystemInfo.AsText(_pcSections));
            PcStatus.Text = "Copied. Paste it anywhere: serial numbers are never included.";
        }
        catch (Exception) { PcStatus.Text = "The clipboard is busy. Try Copy report again."; }
    }
}
