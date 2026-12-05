using System.Windows;
using System.Windows.Threading;

namespace FlightTools;

// Flight Tools has no pop-up windows. Every question and every result shows in the message bar under the page tabs,
// with the answer buttons right next to it. Ask waits for the answer; Tell just shows a line and fades it after a while.
public partial class MainWindow
{
    private TaskCompletionSource<bool>? _asking;
    private readonly DispatcherTimer _tellTimer = new() { Interval = TimeSpan.FromSeconds(15) };

    private static MainWindow? Main => Application.Current?.MainWindow as MainWindow;

    /// <summary>Asks on the page and waits for Yes or Cancel. A newer question, or no window, counts as Cancel.</summary>
    public static Task<bool> Ask(string question, string yes = "Yes", string no = "Cancel") =>
        Main?.AskHere(question, yes, no) ?? Task.FromResult(false);

    /// <summary>Shows a result or a hint on the page. It goes away by itself, or with OK.</summary>
    public static void Tell(string text) => Main?.TellHere(text);

    private Task<bool> AskHere(string question, string yes, string no)
    {
        _asking?.TrySetResult(false);
        _tellTimer.Stop();
        _asking = new TaskCompletionSource<bool>();
        MessageText.Text = question;
        MessageYes.Content = yes;
        MessageYes.Visibility = Visibility.Visible;
        MessageNo.Content = no;
        MessageBar.Visibility = Visibility.Visible;
        MessageYes.Focus();
        return _asking.Task;
    }

    private void TellHere(string text)
    {
        _asking?.TrySetResult(false);
        _asking = null;
        MessageText.Text = text;
        MessageYes.Visibility = Visibility.Collapsed;
        MessageNo.Content = "OK";
        MessageBar.Visibility = Visibility.Visible;
        _tellTimer.Stop();
        _tellTimer.Start();
    }

    private void HideMessage()
    {
        _tellTimer.Stop();
        MessageBar.Visibility = Visibility.Collapsed;
        var asking = _asking;
        _asking = null;
        asking?.TrySetResult(false);
    }

    private void MessageYes_Click(object sender, RoutedEventArgs e)
    {
        var asking = _asking;
        _asking = null;
        _tellTimer.Stop();
        MessageBar.Visibility = Visibility.Collapsed;
        asking?.TrySetResult(true);
    }

    private void MessageNo_Click(object sender, RoutedEventArgs e) => HideMessage();
}
