using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using FlightTools.Launcher;
using FlightTools.Waypoints;

namespace FlightTools.Views;

// Feedback tab: sends one short message to the Flight Tools inbox on our own server, only when Send is pressed.
// What is sent is shown word for word before sending. No logs, files, names or IDs are added.
public partial class FeedbackView : UserControl
{
    // Fixed in the app on purpose (same server as updates).
    private const string Inbox = "https://downloads.openhangar.net/dcs-flight-tools/feedback/";

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        Credentials = null,
        ConnectTimeout = TimeSpan.FromSeconds(10),
    })
    {
        Timeout = TimeSpan.FromSeconds(20),
        DefaultRequestVersion = HttpVersion.Version11,
    };

    private DateTime _lastSent = DateTime.MinValue;
    private bool _ready;

    public FeedbackView()
    {
        InitializeComponent();
        _ready = true;
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); };
        Refresh();
    }

    private string KindTag => (Kind.SelectedItem as ComboBoxItem)?.Tag as string ?? "Other";

    private Dictionary<string, string> Body()
    {
        var body = new Dictionary<string, string>
        {
            ["kind"] = KindTag,
            ["message"] = Message.Text.Trim(),
            ["contact"] = Contact.Text.Trim(),
        };
        if (AddInfo.IsChecked == true)
        {
            body["app"] = SelfUpdate.Installed;
            body["aircraft"] = WaypointMemory.CurrentAircraft ?? "";
            body["windows"] = $"Windows {Environment.OSVersion.Version}";
        }
        return body;
    }

    private void Refresh()
    {
        if (!_ready) return;
        Count.Text = $"{Message.Text.Length} / 4000";
        var b = Body();
        var sb = new StringBuilder();
        sb.AppendLine($"Kind: {b["kind"]}");
        sb.AppendLine($"Contact: {(b["contact"].Length == 0 ? "(none)" : b["contact"])}");
        if (b.TryGetValue("app", out var app))
        {
            sb.AppendLine($"Flight Tools: {app}");
            sb.AppendLine($"Aircraft: {(b["aircraft"].Length == 0 ? "(not flying)" : b["aircraft"])}");
            sb.AppendLine(b["windows"]);
        }
        sb.Append($"Message: {(b["message"].Length == 0 ? "(empty)" : b["message"])}");
        Preview.Text = sb.ToString();
    }

    private void Kind_Changed(object sender, SelectionChangedEventArgs e) => Refresh();
    private void Text_Changed(object sender, TextChangedEventArgs e) => Refresh();
    private void Check_Changed(object sender, RoutedEventArgs e) => Refresh();

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        var body = Body();
        if (body["message"].Length < 3) { Status.Text = "Please write a message first."; return; }
        if ((DateTime.UtcNow - _lastSent).TotalSeconds < 60) { Status.Text = "Thanks! Please wait a minute before sending another."; return; }

        SendButton.IsEnabled = false;
        Status.Text = "Sending...";
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Inbox)
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
            };
            req.Headers.Add("X-FlightTools", "feedback");
            req.Headers.UserAgent.ParseAdd($"FlightTools/{SelfUpdate.Installed}");
            using var res = await Http.SendAsync(req);
            var text = await ReadSmall(res);
            string? error = null, id = null;
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("error", out var er) && er.ValueKind == JsonValueKind.String) error = er.GetString();
                if (doc.RootElement.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String) id = i.GetString();
            }
            catch (JsonException) { }

            if (res.IsSuccessStatusCode && id != null)
            {
                _lastSent = DateTime.UtcNow;
                Message.Text = "";
                Status.Text = "Sent. Thank you!";
            }
            else
            {
                // The server's own words only when short and plain; otherwise a fixed message (e.g. a Cloudflare page).
                var plain = error != null && error.Length <= 120 && error.All(c => !char.IsControl(c));
                Status.Text = plain ? $"Not sent: {error}" : $"Not sent (the server answered {(int)res.StatusCode}). Please try again later.";
            }
        }
        catch (Exception)
        {
            Status.Text = "Not sent: couldn't reach the server. Check your internet and try again.";
        }
        finally { SendButton.IsEnabled = true; }
    }

    private static async Task<string> ReadSmall(HttpResponseMessage res)
    {
        await using var s = await res.Content.ReadAsStreamAsync();
        var buf = new byte[4096];
        var n = 0;
        while (n < buf.Length)
        {
            var r = await s.ReadAsync(buf.AsMemory(n));
            if (r == 0) break;
            n += r;
        }
        return Encoding.UTF8.GetString(buf, 0, n);
    }
}
