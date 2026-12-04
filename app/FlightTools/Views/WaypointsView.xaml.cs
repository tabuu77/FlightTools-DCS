using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlightTools.Setup;
using FlightTools.Waypoints;

namespace FlightTools.Views;

public sealed class PointRow
{
    public WaypointPoint Point { get; }
    public int Number { get; set; }
    public PointRow(WaypointPoint p, int n) { Point = p; Number = n; }
    public string Name { get => Point.Name; set => Point.Name = WaypointFiles.CleanName(value); }
    public string LatText => Point.LatText;
    public string LonText => Point.LonText;
    public int ElevFt { get => Point.ElevFt; set => Point.ElevFt = Math.Clamp(value, 0, 30000); }
}

public partial class WaypointsView : UserControl
{
    private string? _dcs;
    private readonly ObservableCollection<PointRow> _rows = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTime _pointsStamp;
    private bool _dirty;          // the list has edits that are not saved yet
    private bool _loading;        // filling the controls; ignore their change events

    public WaypointsView()
    {
        InitializeComponent();
        PointGrid.ItemsSource = _rows;
        HelpAircraft.ItemsSource = Help.Select(h => h.Name).ToList();
        HelpAircraft.SelectedIndex = 0;
        _timer.Tick += (_, _) => Poll();
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) { LoadFolders(); LoadSaved(); PickHelpForCurrentAircraft(); _timer.Start(); }
            else _timer.Stop();
        };
        WaypointMemory.Changed += text => Dispatcher.BeginInvoke(() =>
        {
            if (!IsVisible) return;
            Status.Text = text;
            LoadSaved();
            if (!_dirty) ReloadPoints();
        });
    }

    private void LoadFolders()
    {
        var folders = DcsScripts.Folders();
        var keep = DcsFolder.SelectedItem as string;
        DcsFolder.ItemsSource = folders.Select(f => f.Path).ToList();
        DcsFolder.SelectedItem = folders.Any(f => f.Path == keep) ? keep : folders.FirstOrDefault()?.Path;
        if (folders.Count == 0) Status.Text = "No DCS Saved Games folder found yet. Start DCS once, then come back here.";
        LoadAll();
    }

    private void DcsFolder_Changed(object sender, SelectionChangedEventArgs e)
    {
        _dcs = DcsFolder.SelectedItem as string;
        _dirty = false;
        LoadAll();
    }

    private void LoadAll()
    {
        if (_dcs == null) return;
        var state = DcsScripts.Folders().FirstOrDefault(f => f.Path == _dcs)?.State;
        SetupWarning.Visibility = state == ScriptState.Installed ? Visibility.Collapsed : Visibility.Visible;

        _loading = true;
        var s = WaypointFiles.ReadKeys(_dcs, "settings.txt");
        var seat = s.TryGetValue("seat", out var v) && v == "left" ? "left" : "right";
        Seat.SelectedItem = Seat.Items.OfType<ComboBoxItem>().First(i => (string)i.Tag == seat);
        var mode = s.TryGetValue("mode", out var m) && m == "overwrite" ? "overwrite" : "add";
        RouteMode.SelectedItem = RouteMode.Items.OfType<ComboBoxItem>().First(i => (string)i.Tag == mode);
        var o = WaypointFiles.ReadKeys(_dcs, "overlay.txt");
        AutoShow.IsChecked = o.TryGetValue("show", out var sh) && sh == "1";
        Hotkey.Text = o.TryGetValue("hotkey", out var hk) && WaypointFiles.ValidHotkey(hk) ? hk : "Ctrl+Shift+w";
        _loading = false;

        ReloadPoints();
        Poll();
    }

    private void ReloadPoints()
    {
        if (_dcs == null) return;
        _rows.Clear();
        int i = 1;
        foreach (var p in WaypointFiles.ReadPoints(_dcs)) _rows.Add(new PointRow(p, i++));
        _pointsStamp = Stamp();
        _dirty = false;
    }

    private DateTime Stamp()
    {
        try { return _dcs == null ? default : File.GetLastWriteTimeUtc(Path.Combine(WaypointFiles.Dir(_dcs), "points.txt")); }
        catch (Exception) { return default; }
    }

    // Once a second: show what DCS says, and pick up points grabbed in the cockpit (unless you are editing the list).
    private void Poll()
    {
        if (_dcs == null) return;
        var st = WaypointFiles.Status(_dcs);
        DcsStatus.Text = st is { } s ? $"{s.Text}\n({s.When:t})" : "Nothing yet. Start a mission in a Chinook, Apache, Hornet, Strike Eagle, A-10C/C II or F-16C.";
        if (!_dirty && Stamp() != _pointsStamp) ReloadPoints();
    }

    private void Send(string word, string done)
    {
        if (_dcs == null) return;
        if (_dirty) { Status.Text = "Save or undo your changes to the list first (Save changes)."; return; }
        try
        {
            WaypointFiles.Request(_dcs, word);
            Status.Text = System.Diagnostics.Process.GetProcessesByName("DCS").Length > 0
                ? done
                : done + " DCS is not running, so it will happen when you are in a mission.";
        }
        catch (Exception ex) { Status.Text = "Could not send that to DCS: " + ex.Message; }
    }

    private void Grab_Click(object sender, RoutedEventArgs e) => Send("grab", "Asked DCS to mark the spot in the middle of the F10 map.");
    private void Undo_Click(object sender, RoutedEventArgs e) => EditList(list => { if (list.Count > 0) list.RemoveAt(list.Count - 1); }, "Removed the last point.");
    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0) return;
        if (MessageBox.Show(Window.GetWindow(this), $"Remove all {_rows.Count} points from the list?", "Flight Tools",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        EditList(list => list.Clear(), "List cleared.");
    }
    private void Stop_Click(object sender, RoutedEventArgs e) => Send("stop", "Asked DCS to stop typing.");

    private void Route_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(Window.GetWindow(this),
                "Chinook: this erases the current flight plan and builds a new one from your points.\nA-10C/C II: this adds your points as new waypoints.\nF-16C: this overwrites steerpoints from 1 upward.\nAH-64D: this replaces waypoints from W01 upward.\nF/A-18C: this overwrites the waypoints after your selected one.\nF-15E: this overwrites steerpoints from 1A upward.\nC-130J: this replaces route 1, starting from where you are.\nOH-58D: this overwrites waypoints from 1W upward.\nWant your home field in the route? Mark it first.\n\nGo ahead?",
                "Flight Tools", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Send("route", "Asked DCS to store the points and build the route. Keep your hands off the CDU until it says Done.");
    }

    // Undo and Clear work on the file directly, so they also work while DCS is closed.
    private void EditList(Action<List<WaypointPoint>> change, string done)
    {
        if (_dcs == null) return;
        try
        {
            var list = _rows.Select(r => r.Point).ToList();
            change(list);
            WaypointFiles.WritePoints(_dcs, list);
            ReloadPoints();
            Status.Text = done;
        }
        catch (Exception ex) { Status.Text = "Could not change the list: " + ex.Message; }
    }

    private void PointGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Commit) { _dirty = true; Status.Text = "Changed. Press Save changes to keep it."; }
    }

    private void PointGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && PointGrid.SelectedItem is PointRow && !IsEditing())
        {
            _dirty = true;
            Status.Text = "Point removed. Press Save changes to keep it.";
            Dispatcher.BeginInvoke(Renumber);
        }
    }

    private bool IsEditing() => Keyboard.FocusedElement is TextBox;

    private void Renumber()
    {
        int i = 1;
        foreach (var r in _rows) r.Number = i++;
        PointGrid.Items.Refresh();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_dcs == null) return;
        PointGrid.CommitEdit(DataGridEditingUnit.Row, true);
        try
        {
            WaypointFiles.WritePoints(_dcs, _rows.Select(r => r.Point));
            ReloadPoints();
            Status.Text = "Saved.";
        }
        catch (Exception ex) { Status.Text = "Could not save: " + ex.Message; }
    }

    private void InstallScripts_Click(object sender, RoutedEventArgs e)
    {
        if (_dcs == null) return;
        Status.Text = DcsScripts.Install(_dcs);
        LoadAll();
    }

    // ---------------------------------------------------------------- aircraft notes

    // Name shown in the picker, DCS type names it matches (lower case, "contains"), and the notes.
    private static readonly (string Name, string[] Types, string[] Notes)[] Help =
    {
        ("CH-47F Chinook", new[] { "ch-47" }, new[]
        {
            "Route erases the flight plan first, then enters your points as the new one.",
            "Pick your seat (right panel or the bar's R/L button) so it types into your CDU.",
            "Names up to 9 letters and digits. A named point is also saved in the ACP list.",
        }),
        ("C-130J", new[] { "c-130", "c130" }, new[]
        {
            "Route starts a new route 1 from where you are (a mark point).",
            "Your points are saved as custom waypoints and added on LEGS.",
            "Names up to 5 letters; unnamed ones become WP1, WP2 and so on.",
        }),
        ("OH-58D Kiowa", new[] { "oh58", "oh-58" }, new[]
        {
            "Route writes your points over waypoints 1W, 2W and so on and makes them Route 1.",
            "Set the bar's R MFD / L MFD button (or your seat in the right panel) to match your seat.",
            "Keep the NEW WPT page on UTM. Heights are filled in by the cockpit.",
            "Names up to 5 letters.",
        }),
        ("AH-64D Apache", new[] { "ah-64" }, new[]
        {
            "Route clears the old waypoints and enters yours as W01, W02 and so on.",
            "Hazards and other points are kept.",
            "Names up to 3 letters.",
        }),
        ("F/A-18C Hornet", new[] { "fa-18", "f/a-18" }, new[]
        {
            "Route writes your points over the waypoints after the one you have selected.",
            "Before Route: have the HSI on the center screen. Route opens the waypoint page and turns PRECISE on by itself.",
        }),
        ("F-15E Strike Eagle", new[] { "f-15e" }, new[]
        {
            "Route writes your points over steerpoints 1A, 2A and so on, then steers you to 1A.",
            "Front seat only.",
        }),
        ("A-10C / A-10C II", new[] { "a-10c" }, new[]
        {
            "Route adds your points as new waypoints and leaves the flight plan alone.",
            "Names up to 12 letters and digits.",
        }),
        ("F-16C Viper", new[] { "f-16" }, new[]
        {
            "Route writes your points over steerpoints 1, 2, 3 and so on (up to 25).",
            "Names are not used in the F-16.",
        }),
    };

    private void HelpAircraft_Changed(object sender, SelectionChangedEventArgs e)
    {
        var i = HelpAircraft.SelectedIndex;
        HelpNotes.ItemsSource = i >= 0 && i < Help.Length ? Help[i].Notes : null;
    }

    // Open the notes on the aircraft you are flying, when we know it.
    private void PickHelpForCurrentAircraft()
    {
        var ac = WaypointMemory.CurrentAircraft?.ToLowerInvariant();
        if (ac == null) return;
        var i = Array.FindIndex(Help, h => h.Types.Any(t => ac.Contains(t)));
        if (i >= 0) HelpAircraft.SelectedIndex = i;
    }

    // ---------------------------------------------------------------- saved per server

    private void LoadSaved()
    {
        var sets = WaypointMemory.All();
        SavedList.ItemsSource = sets;
        NoSaved.Visibility = sets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoadSet_Click(object sender, RoutedEventArgs e)
    {
        if (_dcs == null || (sender as FrameworkElement)?.Tag is not SavedSet set) return;
        if (_dirty) { Status.Text = "Save or undo your changes to the list first (Save changes)."; return; }
        if (_rows.Count > 0 && MessageBox.Show(Window.GetWindow(this), $"Replace the {_rows.Count} points in the list with the {set.Points.Count} saved for {set.ServerText}?",
                "Flight Tools", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        EditList(list => { list.Clear(); list.AddRange(set.Points); }, $"Loaded {set.Points.Count} points for {set.ServerText}. Press Route in the cockpit to enter them.");
    }

    private void DeleteSet_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SavedSet set) return;
        if (MessageBox.Show(Window.GetWindow(this), $"Forget the saved points for {set.ServerText} ({set.Details})?", "Flight Tools",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { WaypointMemory.Delete(set); Status.Text = "Deleted."; }
        catch (Exception ex) { Status.Text = "Could not delete it: " + ex.Message; }
        LoadSaved();
    }

    // ---------------------------------------------------------------- settings

    private void SaveSettings()
    {
        if (_dcs == null || _loading) return;
        try
        {
            var keys = WaypointFiles.ReadKeys(_dcs, "settings.txt");      // keep any other keys
            keys["seat"] = (Seat.SelectedItem as ComboBoxItem)?.Tag as string ?? "right";
            keys["mode"] = (RouteMode.SelectedItem as ComboBoxItem)?.Tag as string ?? "add";
            WaypointFiles.WriteKeys(_dcs, "settings.txt", keys);
        }
        catch (Exception ex) { Status.Text = "Could not save the setting: " + ex.Message; }
    }

    private void SaveOverlay()
    {
        if (_dcs == null || _loading) return;
        try
        {
            var hk = Hotkey.Text.Trim();
            if (!WaypointFiles.ValidHotkey(hk)) { hk = "Ctrl+Shift+w"; Hotkey.Text = hk; Status.Text = "Hotkeys use letters, numbers and + only, like Ctrl+Shift+w."; }
            WaypointFiles.WriteKeys(_dcs, "overlay.txt", new() { ["show"] = AutoShow.IsChecked == true ? "1" : "0", ["hotkey"] = hk });
        }
        catch (Exception ex) { Status.Text = "Could not save the setting: " + ex.Message; }
    }

    private void Seat_Changed(object sender, SelectionChangedEventArgs e) => SaveSettings();
    private void RouteMode_Changed(object sender, SelectionChangedEventArgs e) => SaveSettings();
    private void AutoShow_Click(object sender, RoutedEventArgs e) => SaveOverlay();
    // Hotkey box: click it, then press the combination. At least one of Ctrl/Shift/Alt plus a letter or number, so
    // it can't clash with plain typing. Saved straight away; DCS picks it up at its next start.
    private string _hotkeyBefore = "";

    private void Hotkey_GotFocus(object sender, RoutedEventArgs e)
    {
        _hotkeyBefore = Hotkey.Text;
        HotkeyHint.Text = "Press your keys now (Esc cancels)";
    }

    private void Hotkey_LostFocus(object sender, RoutedEventArgs e) => HotkeyHint.Text = "Click the box and press your keys";

    private void Hotkey_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { Hotkey.Text = _hotkeyBefore; Keyboard.ClearFocus(); return; }
        if (key == Key.Tab) { e.Handled = false; return; }
        string? main = key switch
        {
            >= Key.A and <= Key.Z => key.ToString().ToLowerInvariant(),
            >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
            _ => null,
        };
        if (main == null) return;                                  // a modifier on its own: wait for the rest
        var mods = Keyboard.Modifiers;
        if ((mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift)) == 0)
        {
            HotkeyHint.Text = "Hold Ctrl, Shift or Alt too";
            return;
        }
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        parts.Add(main);
        Hotkey.Text = string.Join("+", parts);
        SaveOverlay();
        Keyboard.ClearFocus();                          // (this resets the hint, so set the message after it)
        HotkeyHint.Text = "Saved. Restart DCS to use it.";
    }
}
