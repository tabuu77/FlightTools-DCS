using System.Windows.Controls;
using System.Windows.Threading;
using FlightTools.Telemetry;

namespace FlightTools.Views;

// Live readings and graphs: CPU per thread, GPU, video memory, RAM, temperature and DCS frame times.
// The DCS status and the get-ready tools (CPU presets, shader caches, standby memory) live in the Launcher.
public partial class PerformanceView : UserControl
{
    private readonly SystemStats _stats = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _gpuBusy;
    private DateTime _lastFrames = DateTime.MinValue;

    public PerformanceView()
    {
        InitializeComponent();
        CpuLine.Stroke = System.Windows.Media.Color.FromRgb(0x2F, 0x5F, 0xA8);
        GpuLine.Stroke = System.Windows.Media.Color.FromRgb(0x2E, 0x8B, 0x57);
        FrameLine.Stroke = System.Windows.Media.Color.FromRgb(0x1F, 0x7A, 0x8C);

        _timer.Tick += (_, _) => Refresh();
        // Only measure while the page is on screen, so it costs nothing when you are in the Logbook.
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) { Refresh(); _timer.Start(); }
            else _timer.Stop();
        };
    }

    private void Refresh()
    {
        var sys = _stats.ReadSystem();
        CpuValue.Text = $"{sys.CpuTotal:0}%";
        RamValue.Text = $"{sys.RamUsedGb:0.0} / {sys.RamTotalGb:0} GB";
        Cores.Set(sys.Cores);
        CoresTitle.Text = $"EVERY CPU THREAD ({sys.Cores.Length})";
        CpuLine.Add(sys.CpuTotal);

        // Frame packets stop when the mission ends or DCS pauses rendering; clear the numbers rather than leave old ones up.
        if (_lastFrames != DateTime.MinValue && (DateTime.Now - _lastFrames).TotalSeconds > 3)
        {
            _lastFrames = DateTime.MinValue;
            FpsValue.Text = "-";
            FpsLabel.Text = "FPS IN DCS";
        }

        // The graphics card is asked on a background thread, so a slow answer never freezes the window.
        if (!_gpuBusy)
        {
            _gpuBusy = true;
            Task.Run(_stats.ReadGpu).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    _gpuBusy = false;
                    ShowGpu(t.IsCompletedSuccessfully ? t.Result : null);
                });
            });
        }
    }

    // Called for each "perf" packet (once a second while a mission runs), even when this page is hidden,
    // so the frame-time chart already has the last minute in it when you open the page.
    public void ShowFrames(Packet p)
    {
        if (p.Fps is not double fps || p.FrameMs is not double ms) return;
        _lastFrames = DateTime.Now;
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
            return;
        }
        GpuValue.Text = $"{gpu.Util:0}%";
        GpuLabel.Text = "GPU  " + gpu.Name.Replace("NVIDIA GeForce ", "");
        VramValue.Text = $"{gpu.VramUsedGb:0.0} / {gpu.VramTotalGb:0} GB";
        TempValue.Text = $"{gpu.TempC:0}°C";
        GpuLine.Add(gpu.Util);
    }
}
