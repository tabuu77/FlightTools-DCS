using System.Windows;
using System.Windows.Controls;
using FlightTools.Tuning;

namespace FlightTools.Views;

public partial class CleanupView : UserControl
{
    private List<CleanupItem> _items = new();
    private bool _scanned;

    public CleanupView()
    {
        InitializeComponent();
        // Scan the first time the page is opened; it only reads, so it is quick and changes nothing.
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue && !_scanned) Scan(); };
    }

    private void Scan()
    {
        _scanned = true;
        _items = Cleanup.Scan();
        Items.ItemsSource = _items;
        RestoreButton.IsEnabled = Cleanup.HasBackup;
        Status.Text = _items.Count == 0
            ? "Nothing left to clean up: everything on the safe list is already off."
            : $"{_items.Count} item{(_items.Count == 1 ? "" : "s")} found. Ticked ones are the safe picks; unticked ones are a trade-off, so read the line first.";
    }

    private void Scan_Click(object sender, RoutedEventArgs e) => Scan();

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _items.Where(i => i.Selected).ToList();
        if (chosen.Count == 0) { Status.Text = "Tick at least one item first."; return; }
        var answer = MessageBox.Show(Window.GetWindow(this),
            $"Turn off {chosen.Count} item{(chosen.Count == 1 ? "" : "s")}?\n\n" + string.Join("\n", chosen.Select(c => "  " + c.Title)) +
            "\n\nWindows will ask for admin permission. Restore everything puts them all back.",
            "Background cleanup", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        var result = Cleanup.Apply(chosen);
        Scan();
        Status.Text = result;
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        var backup = Cleanup.LoadBackup();
        var answer = MessageBox.Show(Window.GetWindow(this),
            $"Put {backup.Count} item{(backup.Count == 1 ? "" : "s")} back the way they were before Flight Tools changed them?\n\nWindows will ask for admin permission.",
            "Background cleanup", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        var result = Cleanup.Restore();
        Scan();
        Status.Text = result;
    }
}
