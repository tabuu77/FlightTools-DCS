using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using FlightTools.Launcher;

namespace FlightTools.Views;

// The Help! tab. Text comes from docs/help.md, built into the exe (nothing downloaded):
// "# " starts a section (listed on the left), "## " is a question, "- " and "1. " are lines, **bold** is bold.
public partial class HelpView : UserControl
{
    private readonly List<(string Title, List<string> Lines)> _sections = new();

    public HelpView()
    {
        InitializeComponent();
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("help.md");
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                bool inComment = false;
                while (reader.ReadLine() is { } line)
                {
                    if (line.TrimStart().StartsWith("<!--")) inComment = true;
                    if (inComment) { if (line.Contains("-->")) inComment = false; continue; }
                    if (line.StartsWith("# ")) _sections.Add((line[2..].Trim(), new List<string>()));
                    else if (_sections.Count > 0 && line.Trim().Length > 0) _sections[^1].Lines.Add(line.TrimEnd());
                }
            }
        }
        catch (IOException) { }
        Sections.ItemsSource = _sections.Select(s => s.Title).ToList();
        if (_sections.Count > 0) Sections.SelectedIndex = 0;
    }

    private void GetLogs_Click(object sender, RoutedEventArgs e) => LogsStatus.Text = FlightTools.Setup.LogBundle.Make();

    // Opens a section by its title (e.g. from another tab's help button).
    public void Show(string title)
    {
        var i = _sections.FindIndex(s => string.Equals(s.Title, title, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) Sections.SelectedIndex = i;
    }

    private void Sections_Changed(object sender, SelectionChangedEventArgs e)
    {
        Body.Children.Clear();
        var i = Sections.SelectedIndex;
        if (i < 0 || i >= _sections.Count) return;
        Body.Children.Add(new TextBlock { Text = _sections[i].Title, FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        foreach (var line in _sections[i].Lines)
        {
            if (line.StartsWith("## "))
                Body.Children.Add(Para(line[3..], 18, FontWeights.SemiBold, new Thickness(0, 16, 0, 4)));
            else if (line.StartsWith("- "))
                Body.Children.Add(Para("•  " + line[2..], 15, FontWeights.Normal, new Thickness(10, 3, 0, 3)));
            else if (line.Length > 2 && char.IsDigit(line[0]) && line.IndexOf(". ", StringComparison.Ordinal) is > 0 and < 4)
                Body.Children.Add(Para(line, 15, FontWeights.Normal, new Thickness(10, 3, 0, 3)));
            else
                Body.Children.Add(Para(line, 15, FontWeights.Normal, new Thickness(0, 3, 0, 3)));
        }
        if (_sections[i].Title == PatchNotesTitle) AddPatchNotes();
        Scroller.ScrollToTop();
    }

    // "DCS patch notes": ED's changelog, fetched only when the player presses Load. Shown as plain text.
    private const string PatchNotesTitle = "DCS patch notes";
    private List<DcsChangelog.Update>? _patchNotes;
    private string _patchStatus = "";
    private bool _loading;

    private void AddPatchNotes()
    {
        var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
        var load = new Button { Content = _patchNotes == null ? "Load" : "Load again", MinWidth = 90, IsEnabled = !_loading,
            ToolTip = "Reads ED's changelog page now. Nothing is fetched until you press this." };
        load.SetResourceReference(StyleProperty, "PresetButton");
        load.Click += async (_, _) => await LoadPatchNotes();
        var site = new Button { Content = "Open ED's changelog", MinWidth = 90, ToolTip = "Opens ED's changelog page in your web browser." };
        site.SetResourceReference(StyleProperty, "PresetButton");
        site.Click += (_, _) => DcsChangelog.Open(DcsChangelog.PageUrl);
        row.Children.Add(load);
        row.Children.Add(site);
        Body.Children.Add(row);
        if (_patchStatus.Length > 0) Body.Children.Add(Para(_patchStatus, 15, FontWeights.Normal, new Thickness(0, 3, 0, 3)));
        if (_patchNotes == null) return;
        foreach (var u in _patchNotes)
        {
            var title = "DCS " + u.Version + (u.Date.Length > 0 ? "  (" + u.Date + ")" : "");
            Body.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 4), TextWrapping = TextWrapping.Wrap });
            if (u.Notes.Count == 0)
                Body.Children.Add(Plain("Notes not shown here. Use the button below to read them on ED's site.", new Thickness(0, 3, 0, 3)));
            foreach (var n in u.Notes)
            {
                if (n.StartsWith("## ", StringComparison.Ordinal))
                    Body.Children.Add(new TextBlock { Text = n[3..], FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 2) });
                else if (n.StartsWith("- ", StringComparison.Ordinal))
                    Body.Children.Add(Plain("•  " + n[2..], new Thickness(10, 3, 0, 3)));
                else
                    Body.Children.Add(Plain(n, new Thickness(0, 3, 0, 3)));
            }
            var open = new Button { Content = "Open on ED's site", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0),
                ToolTip = "Opens this update's notes on ED's website in your web browser." };
            open.SetResourceReference(StyleProperty, "PresetButton");
            var link = u.Link;
            open.Click += (_, _) => DcsChangelog.Open(link);
            Body.Children.Add(open);
        }
    }

    private async Task LoadPatchNotes()
    {
        if (_loading) return;
        _loading = true;
        _patchStatus = "Loading ED's changelog…";
        Redraw();
        try
        {
            _patchNotes = await DcsChangelog.LoadAsync(3);
            _patchStatus = $"Newest {_patchNotes.Count} DCS updates, read from ED's site at {DateTime.Now:HH:mm}.";
        }
        catch (Exception)
        {
            _patchStatus = "Couldn't read ED's changelog right now (no internet, or ED changed their page). Press Open ED's changelog to read it in your browser.";
        }
        _loading = false;
        Redraw();
    }

    private void Redraw()
    {
        if (Sections.SelectedItem as string == PatchNotesTitle) Sections_Changed(Sections, null!);
    }

    // Text from ED's page: shown exactly as plain text, never as **bold** or links.
    private static TextBlock Plain(string text, Thickness margin) =>
        new() { Text = text, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = margin };

    // A wrapped paragraph; **text** becomes bold.
    private static TextBlock Para(string text, double size, FontWeight weight, Thickness margin)
    {
        var tb = new TextBlock { FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, Margin = margin };
        var parts = text.Split("**");
        for (int k = 0; k < parts.Length; k++)
        {
            if (parts[k].Length == 0) continue;
            tb.Inlines.Add(k % 2 == 1 ? new Bold(new Run(parts[k])) : new Run(parts[k]));
        }
        return tb;
    }
}
