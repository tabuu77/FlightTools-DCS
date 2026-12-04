using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using FlightTools.Kneeboard;
using FlightTools.Setup;

namespace FlightTools.Views;

public sealed class PackRow
{
    public KneeboardPack Pack { get; }
    public PackState State { get; }
    public PackRow(KneeboardPack p, PackState s) { Pack = p; State = s; }
    public string Name => Pack.Name;
    public string Description => Pack.Description;
    public string Sub => $"{Pack.Aircraft}  ·  {Pack.Pages.Length} pages  ·  " + State switch
    {
        PackState.Installed => "installed",
        PackState.Outdated => "installed, an update is ready",
        _ => "not installed",
    };
    public string InstallText => State switch { PackState.Installed => "Installed", PackState.Outdated => "Update", _ => "Install" };
    public string InstallTag => State == PackState.Installed ? "on" : "off";   // lights the button's LED (PresetButton style)
}

public partial class KneeboardView : UserControl
{
    private string? _dcs;
    private KneeboardPack? _preview;
    private int _page;

    public KneeboardView()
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
        if (folders.Count == 0) Status.Text = "No DCS Saved Games folder found yet. Start DCS once, then come back here.";
        Refresh();
        if (_preview == null && KneeboardPacks.All.Length > 0) ShowPreview(KneeboardPacks.All[0], 0);
    }

    private void DcsFolder_Changed(object sender, SelectionChangedEventArgs e)
    {
        _dcs = DcsFolder.SelectedItem as string;
        Refresh();
    }

    private void Refresh()
    {
        PackList.ItemsSource = KneeboardPacks.All
            .Select(p => new PackRow(p, _dcs == null ? PackState.NotInstalled : KneeboardPacks.StateOf(_dcs, p)))
            .ToList();
    }

    private static KneeboardPack? PackOf(object sender) => ((FrameworkElement)sender).DataContext is PackRow r ? r.Pack : null;

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        if (_dcs == null || PackOf(sender) is not { } p) return;
        Status.Text = KneeboardPacks.Install(_dcs, p);
        Refresh();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_dcs == null || PackOf(sender) is not { } p) return;
        Status.Text = KneeboardPacks.Remove(_dcs, p);
        Refresh();
    }

    // Clicking a guide's row shows it in the preview panel (the panel is always up, so there is no Preview button).
    private void Row_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (PackOf(sender) is { } p && p != _preview) ShowPreview(p, 0);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_dcs == null || PackOf(sender) is not { } p) return;
        var dir = KneeboardPacks.FolderPath(_dcs, p);
        if (!Directory.Exists(dir)) { Status.Text = "That kneeboard folder does not exist yet. Install the guide first."; return; }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = false });
    }

    private void Prev_Click(object sender, RoutedEventArgs e) { if (_preview != null) ShowPreview(_preview, _page - 1); }
    private void Next_Click(object sender, RoutedEventArgs e) { if (_preview != null) ShowPreview(_preview, _page + 1); }

    private void ShowPreview(KneeboardPack p, int page)
    {
        _preview = p;
        _page = Math.Clamp(page, 0, p.Pages.Length - 1);
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = new MemoryStream(KneeboardPacks.Page(p, p.Pages[_page]));
            img.EndInit();
            img.Freeze();
            PageImage.Source = img;
            PageText.Text = $"{p.Name}  ·  page {_page + 1} of {p.Pages.Length}";
        }
        catch (Exception ex) { PageImage.Source = null; PageText.Text = ex.Message; }
    }
}
