using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlightTools.Launcher;

// Flight Tools' own "Check for updates": only when you press the button, only from our one update folder.
//
// Same scheme as Open Hangar's updater. The GitHub "Release" workflow builds the installer, uploads it over SSH and
// signs the list; each lane folder (beta/, stable/) on the server then holds:
//   latest.json       {"product":"FlightTools","version":"0.2.5","runtime":"10.0.1",
//                      "full": {"file":"FlightTools-Setup-0.2.5.exe","sha256":"...","size":52000000},
//                      "small":{"file":"FlightTools-Update-0.2.5.exe","sha256":"...","size":2000000}}
//   latest.json.sig   openssl dgst -sha256 -sign: ECDSA P-256 signature of latest.json (DER)
//   FlightTools-Setup-0.2.5.exe    full installer (Flight Tools + the .NET it runs on)
//   FlightTools-Update-0.2.5.exe   small update: only Flight Tools' own files. Used only when this copy already runs
//                                  on exactly that .NET ("runtime"); both installers go into Program Files.
//
// Safety rules this file follows:
//   * HTTPS only, to the fixed UpdateBase below. Redirects are refused, no cookies, no sign-in.
//   * latest.json counts only if its signature checks out against a public key built into this app
//     (Assets\update-signing.pub: the release key, then the offline backup key). The private key is only a GitHub
//     Actions secret plus an offline backup, never on the web server, a PC or in the repo, so someone who breaks into
//     the server (or Cloudflare in front of it) still can't make Flight Tools install anything.
//   * The installer's address is UpdateBase + a file name of a fixed shape; nothing else from the answer is used as
//     an address. Its size and SHA-256 must match the signed file before it is run.
//   * Never goes back: a version that isn't newer than the installed one (or than the newest one already seen) is
//     refused, so an old signed file can't be replayed to downgrade you.
//   * Size limits on every download; anything wrong deletes the download and stops.
public static class SelfUpdate
{
    // Fixed in the app on purpose: nothing the server says can change where updates come from.
    private const string UpdatesRoot = "https://downloads.openhangar.net/dcs-flight-tools/updates/";
    private const string Lane = "beta";
    public const string UpdateBase = UpdatesRoot + Lane + "/";

    // The trusted public keys (SubjectPublicKeyInfo, base64, one per line), from the embedded update-signing.pub.
    // None = updates switched off in this build. Made with tools\KeyTool.
    private static readonly IReadOnlyList<byte[]> PublicKeys = LoadKeys();

    private static IReadOnlyList<byte[]> LoadKeys()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("update-signing.pub");
            if (stream == null) return Array.Empty<byte[]>();
            var text = new StreamReader(stream).ReadToEnd();
            return text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).Select(Convert.FromBase64String).ToList();
        }
        catch (FormatException) { return Array.Empty<byte[]>(); }
    }

    private const long MaxManifest = 16 * 1024;
    private const long MaxInstaller = 400L * 1024 * 1024;
    private static readonly Regex FileShape = new(@"^FlightTools-(Setup|Update)-\d+(\.\d+){1,3}\.exe$");
    private static readonly Regex HexShape = new(@"^[0-9a-f]{64}$");

    public sealed record Offer(string Version, string File, string Sha256, long Size, bool Small);

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        Credentials = null,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        MaxResponseHeadersLength = 64,
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,     // the installer download has its own stall check
        DefaultRequestVersion = HttpVersion.Version11,
    };

    static SelfUpdate()
    {
        // A plain, honest name. Cloudflare's bot checks may still challenge non-browser apps; that shows as a clear message.
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"FlightTools/{Installed}");
    }

    public static string Installed
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version;
            return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }

    public static bool Enabled => PublicKeys.Count > 0;

    // Newest signed version on the server: (offer, null) when newer, (null, null) when up to date, (null, error) on failure.
    public static async Task<(Offer? Offer, string? Error)> CheckAsync()
    {
        if (!Enabled) return (null, "updates are not set up in this build");
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var (manifest, err1) = await GetSmallAsync("latest.json", cts.Token);
            if (manifest == null) return (null, err1);
            var (sig, err2) = await GetSmallAsync("latest.json.sig", cts.Token);
            if (sig == null) return (null, err2);

            if (!SignatureOk(manifest, sig)) return (null, "the update file is not signed by Flight Tools, so it was ignored");

            using var doc = JsonDocument.Parse(manifest, new JsonDocumentOptions { MaxDepth = 4 });
            var root = doc.RootElement;
            string? Str(string name) => root.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
            if (Str("product") != "FlightTools") return (null, "the update file is for another program");
            var version = UpdateCheck.Numbers(Str("version"));
            if (version == null || version != Str("version")) return (null, "the update file is not in the expected shape");
            var full = ReadInstaller(root, "full", version, "FlightTools-Setup-");
            if (full == null) return (null, "the update file is not in the expected shape");
            // The small update only swaps Flight Tools' own files, so it is used only when this copy already runs on
            // exactly the .NET the new version was built with. Anything unclear: the full installer.
            var small = root.TryGetProperty("small", out _) ? ReadInstaller(root, "small", version, "FlightTools-Update-") : null;
            bool useSmall = small != null && SameRuntime(Str("runtime"));
            var pick = (useSmall ? small : full)!.Value;

            var highest = HighestSeen();
            if (highest != null && UpdateCheck.IsNewer(highest, version)) return (null, "the server offers an older version than one already seen, so it was ignored");
            RememberSeen(version);
            if (!UpdateCheck.IsNewer(version, Installed)) return (null, null);
            return (new Offer(version, pick.File, pick.Sha256, pick.Size, useSmall), null);
        }
        catch (OperationCanceledException) { return (null, "no answer (offline, or blocked by a firewall?)"); }
        catch (HttpRequestException) { return (null, "could not reach the update server (offline, or blocked by a firewall?)"); }
        catch (JsonException) { return (null, "unreadable update file"); }
    }

    // One installer entry ("full" or "small") of latest.json, or null when anything about it is off.
    private static (string File, string Sha256, long Size)? ReadInstaller(JsonElement root, string name, string version, string prefix)
    {
        if (!root.TryGetProperty(name, out var e) || e.ValueKind != JsonValueKind.Object) return null;
        string? Str(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var file = Str("file");
        var sha = Str("sha256")?.ToLowerInvariant();
        long size = e.TryGetProperty("size", out var s) && s.TryGetInt64(out var l) ? l : -1;
        if (file == null || !FileShape.IsMatch(file) || file != prefix + version + ".exe") return null;
        if (sha == null || !HexShape.IsMatch(sha) || size <= 0 || size > MaxInstaller) return null;
        return (file, sha, size);
    }

    // True when this copy runs on the given .NET version AND was installed with it (the full installer leaves
    // flighttools-runtime.txt next to the exe; the small update refuses to install without a matching one too).
    private static bool SameRuntime(string? runtime)
    {
        // "10.0.1+wf": the .NET version, plus "+wf" when the bundle includes Windows Forms (the tray icon).
        if (runtime == null || !runtime.EndsWith("+wf", StringComparison.Ordinal) || !Version.TryParse(runtime[..^3], out var want)) return false;
        var now = Environment.Version;
        if (now.Major != want.Major || now.Minor != want.Minor || now.Build != want.Build) return false;
        try { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "flighttools-runtime.txt")).Trim() == runtime; }
        catch { return false; }
    }

    // Downloads the installer, checks size and SHA-256, then starts it (Windows asks for admin). Returns an error or null.
    public static async Task<string?> DownloadAndRunAsync(Offer offer, IProgress<double>? progress = null)
    {
        if (!Enabled || !FileShape.IsMatch(offer.File)) return "refused";
        // A new, randomly named folder for every try: nothing can be planted next to the installer ahead of time
        // (it runs as admin), and a retry never trips over a file still locked from an earlier try.
        var dir = Path.Combine(Path.GetTempPath(), "FlightTools-Update-" + Guid.NewGuid().ToString("N"));
        var part = Path.Combine(dir, offer.File + ".part");
        var final = Path.Combine(dir, offer.File);
        try
        {
            Directory.CreateDirectory(dir);
            using var resp = await Http.GetAsync(new Uri(UpdateBase + offer.File), HttpCompletionOption.ResponseHeadersRead);
            var bad = Problem(resp);
            if (bad != null) return bad;
            if (resp.Content.Headers.ContentLength is long len && len != offer.Size) return "the download is not the size the update file says";

            await using (var src = await resp.Content.ReadAsStreamAsync())
            await using (var dst = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buf = new byte[81920];
                long total = 0;
                while (true)
                {
                    using var stall = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    int n = await src.ReadAsync(buf, stall.Token);
                    if (n == 0) break;
                    total += n;
                    if (total > offer.Size) return "the download is bigger than the update file says";
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    progress?.Report((double)total / offer.Size);
                }
                if (total != offer.Size) return "the download stopped early";
            }
            File.Move(part, final);

            // The temp folder is writable by other programs, so lock the file (read-only sharing: nobody can change or
            // swap it) BEFORE checking its fingerprint, and keep it locked until Setup has started and this app closes.
            var locked = new FileStream(final, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(locked)).ToLowerInvariant();
            if (hash != offer.Sha256 || locked.Length != offer.Size)
            {
                locked.Dispose();
                File.Delete(final);
                return "the download does not match its fingerprint (SHA-256), so it was deleted";
            }
            _lockedInstaller?.Dispose();
            _lockedInstaller = locked;
            // The installer closes Flight Tools itself (CloseApplications) and needs admin, so Windows asks first.
            Process.Start(new ProcessStartInfo(final) { UseShellExecute = true, WorkingDirectory = dir });
            return null;
        }
        catch (OperationCanceledException) { return "the download stalled"; }
        catch (HttpRequestException) { return "could not reach the update server"; }
        catch (IOException e) { return "could not save the download: " + e.Message; }
        catch (UnauthorizedAccessException) { return "could not save the download (no permission in the temp folder)"; }
        catch (System.ComponentModel.Win32Exception) { _lockedInstaller?.Dispose(); _lockedInstaller = null; return "the installer was not started (the Windows prompt was cancelled?)"; }
        finally { try { File.Delete(part); } catch { } }
    }

    // Held open (read-only sharing) from the fingerprint check until the app closes, so the checked file is the one that runs.
    private static FileStream? _lockedInstaller;

    private static async Task<(byte[]? Data, string? Error)> GetSmallAsync(string name, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(new Uri(UpdateBase + name), HttpCompletionOption.ResponseHeadersRead, ct);
        var bad = Problem(resp);
        if (bad != null) return (null, bad);
        if (resp.Content.Headers.ContentLength is long len && len > MaxManifest) return (null, "answer too large");
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int n;
        while ((n = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, n);
            if (buffer.Length > MaxManifest) return (null, "answer too large");
        }
        return (buffer.ToArray(), null);
    }

    private static string? Problem(HttpResponseMessage resp)
    {
        if (resp.Headers.TryGetValues("cf-mitigated", out var m) && m.Contains("challenge"))
            return "Cloudflare asked for a browser check. Allow the update folder in Cloudflare (a WAF Skip rule for /dcs-flight-tools/updates/), then try again";
        if ((int)resp.StatusCode is >= 300 and < 400) return "the update server tried to send us elsewhere, so it was refused";
        if (resp.StatusCode == HttpStatusCode.NotFound) return "no update files on the server yet";
        if (resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.ServiceUnavailable && resp.Headers.Server.ToString().Contains("cloudflare", StringComparison.OrdinalIgnoreCase))
            return "Cloudflare blocked the check. Allow the update folder in Cloudflare (a WAF Skip rule for /dcs-flight-tools/updates/), then try again";
        if (!resp.IsSuccessStatusCode) return $"the update server answered {(int)resp.StatusCode}";
        return null;
    }

    // True when any trusted key made the signature (DER, as openssl dgst -sha256 -sign writes it).
    private static bool SignatureOk(byte[] manifest, byte[] sig)
    {
        if (manifest.Length == 0 || sig.Length == 0) return false;
        foreach (var key in PublicKeys)
        {
            try
            {
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportSubjectPublicKeyInfo(key, out _);
                if (ecdsa.KeySize != 256) continue;
                if (ecdsa.VerifyData(manifest, sig, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)) return true;
            }
            catch (CryptographicException) { }
        }
        return false;
    }

    // The newest version this PC has ever seen offered, so an older signed file can't be replayed later.
    private static string StateFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "update-highest-seen.txt");

    private static string? HighestSeen()
    {
        try { return UpdateCheck.Numbers(File.ReadAllText(StateFile).Trim()); } catch { return null; }
    }

    private static void RememberSeen(string version)
    {
        try
        {
            var old = HighestSeen();
            if (old != null && !UpdateCheck.IsNewer(version, old)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
            File.WriteAllText(StateFile, version);
        }
        catch { }
    }
}
