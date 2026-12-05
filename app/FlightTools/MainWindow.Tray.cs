using System.Runtime.InteropServices;
using System.Windows;
using FlightTools.Logbook;
using FlightTools.Tray;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace FlightTools;

// The system tray icon (next to the clock) and the Window and tray tick boxes on the Launcher tab.
// No balloons or toasts: the icon only changes colour, and everything else happens in the window.
public partial class MainWindow
{
    private Forms.NotifyIcon? _notify;
    private Forms.ToolStripMenuItem? _menuVr, _menuFlat, _menuLog;
    private Drawing.Bitmap? _iconArt;
    private IntPtr _iconHandle;
    private string _iconState = "";
    private bool _exiting;              // Exit from the tray menu, Windows shutting down, or the installer closing us
    private bool _dcsWasRunning;
    private bool _hiddenForDcs;

    private static TraySettings TrayOptions => TraySettings.Current;

    private void SetUpTray()
    {
        TraySettings.Changed += () => Dispatcher.BeginInvoke(() => ApplyTrayOptions());
        Application.Current.SessionEnding += (_, _) => _exiting = true;   // never hold up a Windows shutdown or the installer

        // The X button: with "Close to tray" ticked it hides the window instead of quitting.
        Closing += (_, e) =>
        {
            if (_exiting || !TrayOptions.CloseToTray || _notify == null) return;
            e.Cancel = true;
            Hide();
        };
        Closed += (_, _) => RemoveTrayIcon();

        _dcsWasRunning = FlightTools.Launcher.Launch.IsRunning("DCS");
        ApplyTrayOptions();
    }

    // Puts the icon in the tray or takes it out, to match the tick box.
    private void ApplyTrayOptions()
    {
        if (TrayOptions.TrayIcon && _notify == null) CreateTrayIcon();
        else if (!TrayOptions.TrayIcon && _notify != null)
        {
            RemoveTrayIcon();
            ShowFromTray();   // never leave the window hidden with no icon to bring it back
        }
        UpdateTray();
    }

    private void CreateTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        _menuVr = new Forms.ToolStripMenuItem("Start DCS in VR", null, (_, _) => LauncherModule.Fly(vr: true));
        _menuFlat = new Forms.ToolStripMenuItem("Start DCS in 2D", null, (_, _) => LauncherModule.Fly(vr: false));
        _menuLog = new Forms.ToolStripMenuItem("Logbook recording", null, (_, _) =>
        {
            bool on = !LogSwitch.Enabled;
            LogKey.SetInstant(on);
            SetLogging(on);
        });
        menu.Items.Add(_menuVr);
        menu.Items.Add(_menuFlat);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_menuLog);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Open Flight Tools", null, (_, _) => ShowFromTray()) { Font = new Drawing.Font(menu.Font, Drawing.FontStyle.Bold) });
        menu.Items.Add(new Forms.ToolStripMenuItem("Exit", null, (_, _) => ExitApp()));
        menu.Opening += (_, _) => UpdateMenu();

        _notify = new Forms.NotifyIcon { ContextMenuStrip = menu, Text = "Flight Tools for DCS" };
        _notify.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowFromTray(); };
        _iconState = "";
        UpdateTray();
        _notify.Visible = true;
    }

    private void RemoveTrayIcon()
    {
        if (_notify == null) return;
        _notify.Visible = false;
        _notify.ContextMenuStrip?.Dispose();
        _notify.Dispose();
        _notify = null;
        if (_iconHandle != IntPtr.Zero) { DestroyIcon(_iconHandle); _iconHandle = IntPtr.Zero; }
        _iconState = "";
    }

    public void ShowFromTray()
    {
        _hiddenForDcs = false;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    // Once a second (from the watchdog): follow DCS starting and closing, and keep the icon's colour right.
    private void TrayTick()
    {
        bool dcs = FlightTools.Launcher.Launch.IsRunning("DCS");
        if (dcs && !_dcsWasRunning && TrayOptions.HideWhileDcs && IsVisible && WindowState != WindowState.Minimized)
        {
            // With the tray icon: out of the way completely. Without it: minimized to the taskbar.
            if (_notify != null) Hide(); else WindowState = WindowState.Minimized;
            _hiddenForDcs = true;
        }
        else if (!dcs && _dcsWasRunning && _hiddenForDcs)
        {
            ShowFromTray();
        }
        _dcsWasRunning = dcs;
        UpdateTray();
    }

    // Grey while waiting for DCS, green while a flight is being logged, red when the logbook key is off.
    private void UpdateTray()
    {
        if (_notify == null) return;
        bool live = _lastPacket != DateTime.MinValue && (DateTime.Now - _lastPacket).TotalSeconds <= 3;
        var (state, color, tip) = !LogSwitch.Enabled ? ("off", Drawing.Color.FromArgb(0xE0, 0x5A, 0x5A), "Flight Tools: logbook off")
            : live ? ("live", Drawing.Color.FromArgb(0x4C, 0xC3, 0x7A), "Flight Tools: logging " + LiveAircraft.Text)
            : ("wait", Drawing.Color.FromArgb(0x9A, 0x9A, 0x9A), "Flight Tools: waiting for DCS");
        if (tip.Length > 63) tip = tip[..63];   // Windows' limit for tray tooltips
        if (_notify.Text != tip) _notify.Text = tip;
        if (state == _iconState) return;
        _iconState = state;

        var old = _iconHandle;
        _iconHandle = DrawIcon(color);
        _notify.Icon = Drawing.Icon.FromHandle(_iconHandle);
        if (old != IntPtr.Zero) DestroyIcon(old);
    }

    private void UpdateMenu()
    {
        if (_menuVr == null || _menuFlat == null || _menuLog == null) return;
        bool canFly = !FlightTools.Launcher.Launch.IsRunning("DCS") && !LauncherModule.Launching;
        _menuVr.Enabled = _menuFlat.Enabled = canFly;
        _menuLog.Checked = LogSwitch.Enabled;
    }

    // The app icon with a coloured dot in the corner.
    private IntPtr DrawIcon(Drawing.Color dot)
    {
        var size = Forms.SystemInformation.SmallIconSize;
        if (_iconArt == null || _iconArt.Size != size)
        {
            _iconArt?.Dispose();
            var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/FlightTools.ico"));
            using (var stream = res.Stream)
            using (var ico = new Drawing.Icon(stream, size))
            using (var art = ico.ToBitmap())
                _iconArt = new Drawing.Bitmap(art, size);
        }
        using var bmp = new Drawing.Bitmap(_iconArt);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int d = Math.Max(6, bmp.Width / 2);
            var r = new Drawing.Rectangle(bmp.Width - d, bmp.Height - d, d - 1, d - 1);
            using var fill = new Drawing.SolidBrush(dot);
            using var edge = new Drawing.Pen(Drawing.Color.Black, Math.Max(1f, bmp.Width / 16f));
            g.FillEllipse(fill, r);
            g.DrawEllipse(edge, r);
        }
        return bmp.GetHicon();
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
