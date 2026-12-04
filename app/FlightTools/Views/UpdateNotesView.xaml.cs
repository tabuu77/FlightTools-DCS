using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace FlightTools.Views;

// What changed in each update, newest first. Read from CHANGELOG.md, which is built into the exe (nothing downloaded).
// "## " lines are date headings, "- " lines are notes; everything else is skipped.
public partial class UpdateNotesView : UserControl
{
    public UpdateNotesView()
    {
        InitializeComponent();
        VersionLine.Text = $"You have version {FlightTools.Launcher.SelfUpdate.Installed}. Press Check for updates to get the newest one.";
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG.md");
            if (stream == null) return;
            using var reader = new StreamReader(stream);
            bool first = true;
            while (reader.ReadLine() is { } line)
            {
                if (line.StartsWith("## "))
                {
                    Notes.Children.Add(new TextBlock
                    {
                        Text = line[3..].Trim(), FontSize = 15, FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(0, first ? 0 : 14, 0, 4),
                    });
                    first = false;
                }
                else if (line.StartsWith("- "))
                {
                    Notes.Children.Add(new TextBlock
                    {
                        Text = "•  " + line[2..].Trim(), FontSize = 13, TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(8, 1, 0, 1),
                    });
                }
            }
        }
        catch (IOException) { }
    }
}
