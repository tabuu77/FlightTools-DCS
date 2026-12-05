using System.Windows;
using System.Windows.Controls;
using FlightTools.Backup;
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
        Report(row.Mod.On ? _mods.TurnOff(row.Name) : _mods.TurnOn(row.Name));
        Refresh();
    }

    private void Where_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null || (sender as FrameworkElement)?.DataContext is not ModRow row) return;
        Report(_mods.SetLocation(row.Name, install: !row.Mod.InInstall));
        Refresh();
    }

    private void Reapply_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null || (sender as FrameworkElement)?.DataContext is not ModRow row) return;
        Report(InstallMods.Run("modapply", row.Name));
        Refresh();
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_mods == null || (sender as FrameworkElement)?.DataContext is not ModRow row) return;
        if (!await MainWindow.Ask($"Remove \"{row.Name}\" from Flight Tools? If it is on, it is switched off first (its files come out of DCS). Flight Tools' copy goes to the Recycle Bin.",
                "Remove")) return;
        if (_mods == null) return;
        Report(_mods.Remove(row.Name));
        Refresh();
    }

    // Every switch says what happened, also when the admin step sent nothing back.
    private void Report(string? result) => Status.Text = string.IsNullOrWhiteSpace(result)
        ? $"{DateTime.Now:HH:mm}: finished, but no report came back. The list below shows the mod's state now."
        : $"{DateTime.Now:HH:mm}: {result}";

    // ---------------------------------------------------------------- Back up / Restore my setup

    private async void Backup_Click(object sender, RoutedEventArgs e)
    {
        if (SetupBackup.DcsRunning) { BackupStatus.Text = "Close DCS first. It rewrites its settings when it exits."; return; }
        var dlg = new SaveFileDialog
        {
            Title = "Save your setup backup",
            Filter = "Flight Tools setup backup (*.zip)|*.zip",
            FileName = $"FlightTools-setup-{DateTime.Now:yyyy-MM-dd}.zip",
        };
        if (dlg.ShowDialog() != true) return;
        if (SetupBackup.OnWindowsDrive(dlg.FileName) &&
            !await MainWindow.Ask("This is on your Windows drive, which a Windows reinstall wipes. Save it here anyway? A USB stick or another drive is safer.",
                "Save here")) return;
        BackupStatus.Text = "Backing up...";
        IsEnabled = false;
        try { BackupStatus.Text = await Task.Run(() => SetupBackup.Create(dlg.FileName, includeFlightTools: true)); }
        finally { IsEnabled = true; }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (SetupBackup.DcsRunning) { BackupStatus.Text = "Close DCS first. It rewrites its settings when it exits and would undo the restore."; return; }
        var dlg = new OpenFileDialog { Title = "Pick your setup backup", Filter = "Flight Tools setup backup (*.zip)|*.zip" };
        if (dlg.ShowDialog() != true) return;
        var m = SetupBackup.ReadManifest(dlg.FileName);
        if (m == null) { BackupStatus.Text = "That file is not a Flight Tools setup backup."; return; }
        var (map, missing) = SetupBackup.MatchDevices(m.Devices);
        int same = m.Devices.Count - map.Count - missing.Count;
        var text = $"Restore your setup from {m.Created:d MMM yyyy HH:mm}? " +
                   $"Controllers: {m.Devices.Count} in the backup. {same + map.Count} found on this PC" +
                   (map.Count > 0 ? $" ({map.Count} with a new ID, which Flight Tools fixes)" : "") + "." +
                   (missing.Count > 0 ? $" Not plugged in or not found: {string.Join(", ", missing)}. Their bindings are restored but won't work until they match. Plug them in first if you can." : "") +
                   " Your current controls and settings are moved to a FlightTools-before-restore folder first, so nothing is lost." +
                   " Only restore backups you made yourself or got from someone you trust: DCS reads the settings files in a backup as code.";
        if (!await MainWindow.Ask(text, "Restore")) return;
        BackupStatus.Text = "Restoring...";
        IsEnabled = false;
        try { BackupStatus.Text = await Task.Run(() => SetupBackup.Restore(dlg.FileName, includeFlightTools: true)); }
        finally { IsEnabled = true; }
        Refresh();
    }
}
