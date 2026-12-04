using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FlightTools.Telemetry;

namespace FlightTools.Views;

// DCS status plus the get-ready tools: CPU presets, shader caches and standby memory. Lives in the Launcher, so
// everything you set before flying is on one page. Reads only while it is on screen.
public partial class GameBoostView : UserControl
{
    private readonly SystemStats _stats = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTime _lastFrames = DateTime.MinValue;
    private bool _intervalReady;

    public GameBoostView()
    {
        InitializeComponent();

        // Toggle buttons (Tag "off"/"on"): click one to apply it (gold, LED lit), click the lit one again to turn it off
        // and put DCS back to Windows' normal settings. Refresh lights whichever preset DCS really has, and the buttons
        // can only be pressed while DCS is running.
        foreach (var preset in DcsTuning.Presets())
        {
            var b = new Button { Content = preset.Name, ToolTip = preset.Description, Tag = "off", IsEnabled = false };
            ToolTipService.SetShowOnDisabled(b, true);
            b.SetResourceReference(StyleProperty, "PresetButton");
            b.Click += (_, _) =>
            {
                PresetStatus.Text = DcsTuning.Apply(b.Tag is "on" ? DcsTuning.Default : preset);
                Refresh();
            };
            PresetButtons.Children.Add(b);
        }

        IntervalSlider.Value = Tuning.StandbyLoop.Minutes;
        _intervalReady = true;
        ShowInterval();

        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) { Refresh(); ShowCacheSize(); _timer.Start(); }
            else _timer.Stop();
        };
    }

    private void Refresh()
    {
        // Frame packets stop when the mission ends or DCS pauses rendering; clear the line rather than leave an old one up.
        if (_lastFrames != DateTime.MinValue && (DateTime.Now - _lastFrames).TotalSeconds > 3)
        {
            _lastFrames = DateTime.MinValue;
            DcsFrames.Text = "Waiting for DCS";
        }

        var standby = Tuning.StandbyMemory.StandbyGb();
        StandbySize.Text = standby is double gb ? $"{gb:0.0} GB cached" : "-";
        AutoStandby.IsChecked = Tuning.StandbyLoop.Enabled;
        AutoStandbyStatus.Text = !Tuning.StandbyLoop.Enabled ? ""
            : Tuning.StandbyLoop.Running ? (Tuning.StandbyLoop.LastStatus() ?? "Starting...")
            : "Not running: Windows admin permission was not given. Untick and tick again to retry.";

        var dcs = _stats.ReadDcs();
        if (dcs.Running)
        {
            DcsStatus.Text = "Running";
            DcsCpu.Text = $"{dcs.CoresWorth:0.0} cores' worth ({dcs.MachinePercent:0}% of the CPU)";
            DcsMem.Text = $"{dcs.WorkingSetGb:0.0} GB";
            DcsPriority.Text = dcs.Priority;
            DcsAffinity.Text = dcs.Affinity;
        }
        else
        {
            DcsStatus.Text = "Not running";
            DcsCpu.Text = DcsMem.Text = DcsPriority.Text = DcsAffinity.Text = "-";
        }

        // Presets: pressable only while DCS runs; the light shows the preset DCS really has right now.
        var current = dcs.Running ? DcsTuning.Current() : null;
        foreach (var b in PresetButtons.Children.OfType<Button>())
        {
            b.IsEnabled = dcs.Running;
            b.Tag = current != null && (string)b.Content == current ? "on" : "off";
        }
    }

    // Called for each "perf" packet (once a second while a mission runs).
    public void ShowFrames(Packet p)
    {
        if (p.Fps is not double fps || p.FrameMs is not double ms) return;
        _lastFrames = DateTime.Now;
        if (!IsVisible) return;
        DcsFrames.Text = $"{fps:0} fps, average {ms:0.0} ms, 95% under {p.FrameP95 ?? ms:0.0} ms, worst {p.FrameMax ?? ms:0} ms";
    }

    private void ShowCacheSize()
    {
        var folders = ShaderCache.Folders();
        CacheSize.Text = folders.Count == 0 ? "None (DCS rebuilds them on start)" : $"{ShaderCache.SizeBytes() / 1048576.0:0.0} MB in {folders.Count} folder{(folders.Count == 1 ? "" : "s")}";
    }

    private void ClearCache_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(Window.GetWindow(this),
            "Move DCS's shader caches (fxo and metashaders2 in Saved Games) to the Recycle Bin?\n\nDCS rebuilds them on its next start, so the first load will be slower.",
            "Clear shader caches", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        CacheStatus.Text = ShaderCache.Clear();
        ShowCacheSize();
    }

    private void ClearStandby_Click(object sender, RoutedEventArgs e)
    {
        var before = Tuning.StandbyMemory.StandbyGb();
        var result = Tuning.Cleanup.ClearStandby();
        var after = Tuning.StandbyMemory.StandbyGb();
        StandbyStatus.Text = before is double b && after is double a && result.StartsWith("Done", StringComparison.Ordinal)
            ? $"Cleared: {b:0.0} GB down to {a:0.0} GB. Windows refills it as you use the PC; that is normal."
            : result;
        Refresh();
    }

    // The slider is set once in the constructor; this saves each move (the running helper picks it up by itself).
    private void IntervalSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_intervalReady) return;   // ignore the slider settling on its minimum while the page is built
        Tuning.StandbyLoop.Minutes = (int)IntervalSlider.Value;
        ShowInterval();
    }

    private void ShowInterval()
    {
        if (IntervalText == null) return;
        int m = (int)IntervalSlider.Value;
        IntervalText.Text = $"every {m} min{(m == 1 ? "" : "s")}";
    }

    private void AutoStandby_Click(object sender, RoutedEventArgs e)
    {
        if (AutoStandby.IsChecked == true)
        {
            Tuning.StandbyLoop.Enabled = true;
            var error = Tuning.StandbyLoop.Start();
            if (error != null) { Tuning.StandbyLoop.Enabled = false; StandbyStatus.Text = error; }
        }
        else
        {
            Tuning.StandbyLoop.Enabled = false;
            Tuning.StandbyLoop.Stop();
        }
        Refresh();
    }
}
