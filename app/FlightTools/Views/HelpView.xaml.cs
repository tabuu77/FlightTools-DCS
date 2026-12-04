using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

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
        Scroller.ScrollToTop();
    }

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
