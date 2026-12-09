using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace FlightTools.Launcher;

// Reads ED's public DCS changelog page, only when the player presses Load on the Help tab.
// Plain text only: the page is never shown as a web page and nothing from it runs. Links are rebuilt
// from the version number (digits and dots only), so a link can only ever point at ED's changelog.
public static class DcsChangelog
{
    public const string Host = "www.digitalcombatsimulator.com";
    public const string PageUrl = "https://" + Host + "/en/news/changelog/";
    private const int MaxBytes = 3 * 1024 * 1024;
    private const int MaxLines = 2000;

    // Notes lines: "## " starts a heading, "- " a bullet, anything else is a plain paragraph.
    public sealed record Update(string Version, string Date, string Link, List<string> Notes);

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            Credentials = null,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        })
        {
            Timeout = TimeSpan.FromSeconds(20),
            DefaultRequestVersion = HttpVersion.Version11,
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"FlightTools/{SelfUpdate.Installed}");
        http.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        return http;
    }

    private static readonly Regex VersionOk = new(@"^\d{1,3}(\.\d{1,6}){1,4}$", RegexOptions.CultureInvariant);
    private static readonly Regex ReleaseLink = new(
        @"<a\b[^>]*href=""(?:https://www\.digitalcombatsimulator\.com)?/en/news/changelog/release/(?<v>\d{1,3}(?:\.\d{1,6}){1,4})/?""[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex DateRx = new(@"\b(\d{2})\.(\d{2})\.(\d{4})\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex ListItem = new(@"<li\b[^>]*>(?<t>.*?)</li>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex Block = new(@"<(?<k>h[1-6]|li|p)\b[^>]*>(?<t>.*?)</\k<k>>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    private static readonly Regex Tag = new(@"<[^>]*>", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex Space = new(@"\s+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    public static string LinkFor(string version) => VersionOk.IsMatch(version) ? $"{PageUrl}release/{version}/" : PageUrl;

    // Opens a changelog link in the browser, but only if it really is ED's changelog over https.
    public static void Open(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(u.Host, Host, StringComparison.OrdinalIgnoreCase) || !u.AbsolutePath.StartsWith("/en/news/changelog/", StringComparison.Ordinal) ||
            !string.IsNullOrEmpty(u.Query) || !string.IsNullOrEmpty(u.UserInfo)) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
    }

    // Downloads the page and returns the newest release updates (newest first). Throws on any failure.
    public static async Task<List<Update>> LoadAsync(int count, CancellationToken ct = default)
    {
        var html = await GetPageAsync(PageUrl, ct).ConfigureAwait(false);
        var list = Parse(html, count);
        if (list.Count == 0) throw new InvalidDataException("No updates found on the page.");
        // Full notes come from each update's own page. If that page can't be read, keep the short notes.
        for (int k = 0; k < list.Count; k++)
        {
            try
            {
                var page = await GetPageAsync(list[k].Link, ct).ConfigureAwait(false);
                var full = ParseDetail(page, list[k].Version);
                if (full.Count(l => l.StartsWith("- ", StringComparison.Ordinal)) >= list[k].Notes.Count && full.Count > 0)
                    list[k] = list[k] with { Notes = full };
            }
            catch (Exception e) when (e is HttpRequestException or InvalidDataException or TaskCanceledException or IOException or RegexMatchTimeoutException) { }
        }
        return list;
    }

    // One update's own page: everything from its title down to the end of the article, in page order.
    public static List<string> ParseDetail(string html, string version)
    {
        var lines = new List<string>();
        int start = html.IndexOf("<h1", StringComparison.OrdinalIgnoreCase);
        if (start < 0) start = html.IndexOf(version, StringComparison.Ordinal);
        if (start < 0) return lines;
        int end = html.Length;
        foreach (var stop in new[] { "<footer", "</article>", "</main>" })
        {
            var i = html.IndexOf(stop, start, StringComparison.OrdinalIgnoreCase);
            if (i > start && i < end) end = i;
        }
        bool first = true;
        foreach (Match m in Block.Matches(html.Substring(start, end - start)))
        {
            var kind = m.Groups["k"].Value.ToLowerInvariant();
            var text = Clean(m.Groups["t"].Value);
            if (text.Length == 0) continue;
            if (first && kind.StartsWith('h')) { first = false; if (text.Contains(version)) continue; }
            first = false;
            if (lines.Count == MaxLines) { lines.Add("…and more on ED's site."); break; }
            lines.Add(kind.StartsWith('h') ? "## " + text : kind == "li" ? "- " + text : text);
        }
        return lines;
    }

    private static async Task<string> GetPageAsync(string address, CancellationToken ct)
    {
        var url = new Uri(address);
        if (url.Scheme != Uri.UriSchemeHttps || !string.Equals(url.Host, Host, StringComparison.OrdinalIgnoreCase))
            throw new HttpRequestException("Not ED's site.");
        for (int hop = 0; hop < 3; hop++)
        {
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            var code = (int)resp.StatusCode;
            if (code is >= 300 and < 400 && resp.Headers.Location is { } loc)
            {
                // Follow a redirect only if it stays on ED's site over https.
                var next = loc.IsAbsoluteUri ? loc : new Uri(url, loc);
                if (next.Scheme != Uri.UriSchemeHttps || !string.Equals(next.Host, Host, StringComparison.OrdinalIgnoreCase))
                    throw new HttpRequestException("ED's page moved somewhere else.");
                url = next;
                continue;
            }
            resp.EnsureSuccessStatusCode();
            if (resp.Content.Headers.ContentLength > MaxBytes) throw new InvalidDataException("Page too big.");
            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var mem = new MemoryStream();
            var buf = new byte[81920];
            int n;
            while ((n = await stream.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                if (mem.Length + n > MaxBytes) throw new InvalidDataException("Page too big.");
                mem.Write(buf, 0, n);
            }
            return Encoding.UTF8.GetString(mem.GetBuffer(), 0, (int)mem.Length);
        }
        throw new HttpRequestException("Too many redirects.");
    }

    // The page lists each release twice: once in the short list at the top (with its date), and once
    // as a heading over its notes. We take the date from the first and the notes from the last.
    public static List<Update> Parse(string html, int count)
    {
        var result = new List<Update>();
        var matches = ReleaseLink.Matches(html);
        var order = new List<string>();
        var first = new Dictionary<string, int>();
        var last = new Dictionary<string, int>();
        foreach (Match m in matches)
        {
            var v = m.Groups["v"].Value;
            if (!first.ContainsKey(v)) { first[v] = m.Index + m.Length; order.Add(v); }
            last[v] = m.Index + m.Length;
        }
        var starts = matches.Select(m => m.Index).ToList();
        foreach (var v in order.Take(count))
        {
            var near = html.Substring(first[v], Math.Min(400, html.Length - first[v]));
            var d = DateRx.Match(near);
            var date = d.Success ? $"{d.Groups[3].Value}-{d.Groups[2].Value}-{d.Groups[1].Value}" : "";

            var notes = new List<string>();
            if (last[v] != first[v])
            {
                var end = starts.FirstOrDefault(s => s > last[v], html.Length);
                end = Math.Min(end, last[v] + 400_000);
                foreach (Match li in ListItem.Matches(html.Substring(last[v], end - last[v])))
                {
                    var text = Clean(li.Groups["t"].Value);
                    if (text.Length == 0) continue;
                    if (notes.Count == MaxLines) { notes.Add("…and more on ED's site."); break; }
                    notes.Add("- " + text);
                }
            }
            result.Add(new Update(v, date, LinkFor(v), notes));
        }
        return result;
    }

    private static string Clean(string fragment)
    {
        var text = WebUtility.HtmlDecode(Tag.Replace(fragment, " "));
        text = new string(text.Where(c => !char.IsControl(c) || c == ' ').ToArray());
        return Space.Replace(text, " ").Trim();
    }
}
