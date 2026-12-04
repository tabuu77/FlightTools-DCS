using System.Windows;
using System.Windows.Controls;
using FlightTools.Mods;
using FlightTools.Setup;
using Microsoft.Win32;

namespace FlightTools.Views;

public sealed class ModRow
{
    public ModEntry Mod { get; }
    public ModRow(ModEntry m) => Mod = m;
    public string Name => Mod.Name;
    public string SwitchText => Mod.On ? "On" : "Off";
    public string SwitchTag => Mod.On ? "on" : "off";        // lights the button's LED and gold (PresetButton style)
    public string Detail => $"{Mod.Files.Count} file{(Mod.Files.Count == 1 ? "" : "s")}  ·  goes to " +
        (Mod.InInstall ? "the DCS install folder" : Mod.Target == "" ? "Saved Games\\DCS" : Mod.Target) + $"  ·  added {Mod.Added:d MMM yyyy}";

    // Install-folder mods only: switch where it goes (while off), and the after-a-DCS-update warning.
    public Visibility WhereVisibility => !Mod.On && Mod.Target == "" ? Visibility.Visible : Visibility.Collapsed;
    public string WhereText => Mod.InInstall ? "Use Saved Games" : "Use install folder";
    public bool NeedsReapply { get; init; }
    public Visibility ReapplyVisibility => NeedsReapply ? Visibility.Visible : Visibility.Collapsed;
    public Visibility InstallNoteVisibility => Mod.InInstall ? Visibility.Visible : Visibility.Collapsed;
}

public partial class ModsView : UserControl
{
    private ModManager? _mods;

    public ModsView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) LoadFolders(); };
    }

    private void LoadFolders()
    {
        var folders = DcsScripts.Folders();
        var keep = DcsFolder.SelectedItem as string;
        DcsFolder.ItemsSource = folders.Select(f => f.Path).ToList();
        DcsFolder.SelectedItem = folders.Any(f => f.Path == keep) ? keep : folders.FirstOrDefault()?.Path;
        if (folders.Count == 0) { Status.Text = "No DCS Saved Games folder found yet. Start DCS once, then come back here."; Refresh(); }
    }

    private void DcsFolder_Changed(object sender, SelectionChangedEventArgs e)
    {
        _mods = DcsFolder.SelectedItem is string dir ? new ModManager(dir) : null;
        Refresh();
    }

    private void Refresh()
    {
        var list = _mods?.Load() ?? new();
        var rows = list.Select(m => new ModRow(m) { NeedsReapply = m.On && m.InInstall && InstallMods.NeedsReapply(m.Name) }).ToList();
        ModList.ItemsSource = rows;
        if (rows.Any(r => r.NeedsReapply))
            Status.Text = "A DCS update put back DCS's own file for a mod that was on. Press Re-apply next to it (one admin prompt).";
        Empty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var found = _mods?.FoundMods() ?? new();
        Found.ItemsSource = found;
        NoneFound.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Adopt_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null || (sender as FrameworkElement)?.DataContext is not ModManager.FoundMod found) return;
        Status.Text = $"Copying \"{found.Name}\" into Flight Tools' library... (other Manage clicks wait their turn)";
        var mods = _mods;
        // Big aircraft mods take a while to copy, so it runs off the window's thread.
        Task.Run(() => mods.Adopt(found)).ContinueWith(t => Dispatcher.Invoke(() =>
        {
            Status.Text = t.IsCompletedSuccessfully ? t.Result : "Could not take it over.";
            Refresh();
        }));
    }

    private void AddZip_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null) return;
        var dlg = new OpenFileDialog { Title = "Pick a DCS mod (.zip)", Filter = "Zip files (*.zip)|*.zip" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        Status.Text = "Unpacking...";
        var mods = _mods;
        var path = dlg.FileName;
        // Big mods take a while to unpack, so it runs off the window's thread.
        Task.Run(() => mods.AddZip(path)).ContinueWith(t => Dispatcher.Invoke(() =>
        {
            Status.Text = t.IsCompletedSuccessfully ? t.Result : "Could not add the zip.";
            Refresh();
        }));
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null) return;
        var dlg = new OpenFolderDialog { Title = "Pick an unpacked DCS mod folder" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        Status.Text = "Copying...";
        var mods = _mods;
        var path = dlg.FolderName;
        Task.Run(() => mods.AddFolder(path)).ContinueWith(t => Dispatcher.Invoke(() =>
        {
            Status.Text = t.IsCompletedSuccessfully ? t.Result : "Could not add the folder.";
            Refresh();
        }));
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null || (sender as FrameworkElement)?.DataContext is not ModRow row) return;
        Status.Text = row.Mod.On ? _mods.TurnOff(row.Name) : _mods.TurnOn(row.Name);
        Refresh();
    }

    private void Where_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null || (sender as FrameworkElement)?.DataContext is not ModRow row) return;
        Status.Text = _mods.SetLocation(row.Name, install: !row.Mod.InInstall);
        Refresh();
    }

    private void Reapply_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null || (sender as FrameworkElement)?.DataContext is not ModRow row) return;
        Status.Text = Tuning.Cleanup.RunModInstall("modapply", row.Name);
        Refresh();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null || (sender as FrameworkElement)?.DataContext is not ModRow row) return;
        var answer = MessageBox.Show(Window.GetWindow(this),
            $"Remove \"{row.Name}\" from Flight Tools?\n\nIf it is on, it is switched off first (its files come out of DCS). Flight Tools' copy goes to the Recycle Bin.",
            "Mods", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        Status.Text = _mods.Remove(row.Name);
        Refresh();
    }
}
