using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlightTools.Launcher;

// "Check for updates": the one place Flight Tools goes online, and only when you press the button.
//
// Safety rules this file follows:
//   * Only HTTPS, only to api.github.com, only the fixed "latest release" address of the projects listed below.
//     Redirects are refused, so an answer can never send it anywhere else. Normal certificate checks apply.
//   * No cookies, no sign-in, nothing about you or your PC is sent beyond what any browser request carries.
//   * The answer is treated as untrusted: at most 1 MB is read, only the release's version tag is used, and it is
//     shown as plain text. Nothing is downloaded, installed or run. The "download page" link is our own fixed
//     address for that project, never a link taken from the answer.
//   * Programs without a public release feed get a fixed link to their website instead of a check.
public static class UpdateCheck
{
    public sealed record Source(string? GitHubRepo, string Website);

    // By the program names the Launcher uses.
    private static readonly Dictionary<string, Source> Sources = new()
    {
        ["SRS (radio)"] = new("ciribob/DCS-SimpleRadioStandalone", "https://github.com/ciribob/DCS-SimpleRadioStandalone/releases/latest"),
        ["TheWay"] = new("aronCiucu/DCSTheWay", "https://github.com/aronCiucu/DCSTheWay/releases/latest"),
        ["OpenKneeboard"] = new("OpenKneeboard/OpenKneeboard", "https://github.com/OpenKneeboard/OpenKneeboard/releases/latest"),
        ["opentrack"] = new("opentrack/opentrack", "https://github.com/opentrack/opentrack/releases/latest"),
        ["VoiceAttack"] = new(null, "https://voiceattack.com/"),
        ["TrackIR"] = new(null, "https://www.trackir.com/downloads/"),
        ["Tacview"] = new(null, "https://www.tacview.net/download/latest/en/"),
        ["TeamSpeak"] = new(null, "https://www.teamspeak.com/en/downloads/"),
    };

    public static Source? For(string appName) => Sources.TryGetValue(appName, out var s) ? s : null;

    private const long MaxBytes = 1 << 20;
    private static readonly Regex RepoShape = new(@"^[A-Za-z0-9-]+/[A-Za-z0-9._-]+$");

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        Credentials = null,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(8),
        MaxResponseHeadersLength = 64,                     // KB
    })
    {
        Timeout = TimeSpan.FromSeconds(15),
        MaxResponseContentBufferSize = MaxBytes,
        DefaultRequestVersion = HttpVersion.Version11,
    };

    static UpdateCheck()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("FlightTools-UpdateCheck/1.0");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    // The newest released version, or an error sentence.
    public static async Task<(string? Latest, string? Error)> LatestAsync(string repo)
    {
        if (!RepoShape.IsMatch(repo)) return (null, "not a project we check");
        var uri = new Uri($"https://api.github.com/repos/{repo}/releases/latest");
        if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != "api.github.com") return (null, "refused");
        try
        {
            using var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            if (resp.StatusCode == HttpStatusCode.Forbidden) return (null, "GitHub says too many checks; try again in an hour");
            if (!resp.IsSuccessStatusCode) return (null, $"GitHub answered {(int)resp.StatusCode}");
            if (resp.Content.Headers.ContentLength is long len && len > MaxBytes) return (null, "answer too large");

            await using var stream = await resp.Content.ReadAsStreamAsync();
            var buffer = new MemoryStream();
            var chunk = new byte[16384];
            int n;
            while ((n = await stream.ReadAsync(chunk)) > 0)
            {
                buffer.Write(chunk, 0, n);
                if (buffer.Length > MaxBytes) return (null, "answer too large");
            }
            using var doc = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
            if (!doc.RootElement.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String) return (null, "no version in the answer");
            var version = Numbers(tag.GetString());
            return version == null ? (null, "could not read the version") : (version, null);
        }
        catch (TaskCanceledException) { return (null, "no answer (offline, or blocked by a firewall?)"); }
        catch (HttpRequestException) { return (null, "could not reach GitHub (offline, or blocked by a firewall?)"); }
        catch (JsonException) { return (null, "unreadable answer"); }
    }

    // "v.2.5.0" -> "2.5.0", "opentrack-2026.1.0" -> "2026.1.0". Null when there is no version number in it.
    public static string? Numbers(string? text)
    {
        if (text == null || text.Length > 100) return null;
        var m = Regex.Match(text, @"\d+(\.\d+){1,3}");
        return m.Success ? m.Value : null;
    }

    // True when latest is newer than installed (both compared as numbers, missing parts count as 0).
    public static bool IsNewer(string latest, string installed)
    {
        var a = Parse(latest);
        var b = Parse(Numbers(installed) ?? "");
        if (a == null || b == null) return false;
        for (int i = 0; i < 4; i++) if (a[i] != b[i]) return a[i] > b[i];
        return false;
    }

    private static int[]? Parse(string v)
    {
        var parts = v.Split('.');
        if (parts.Length is < 1 or > 4) return null;
        var r = new int[4];
        for (int i = 0; i < parts.Length; i++) if (!int.TryParse(parts[i], out r[i])) return null;
        return r;
    }

    // Opens one of the fixed addresses above in your web browser (only those, and only https).
    public static void OpenWebsite(Source s)
    {
        if (!s.Website.StartsWith("https://", StringComparison.Ordinal) || !Sources.Values.Contains(s)) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(s.Website) { UseShellExecute = true });
    }
}
