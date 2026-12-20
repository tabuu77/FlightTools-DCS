using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlightTools.Setup;

// "Get server log": copies dcs.log from the player's own DCS server (rented or at home) to
// Documents\Flight Tools\Server logs. Three ways in:
//   Folder - a network share or mapped drive (home server on the same network).
//   Ssh    - Windows' own built-in sftp.exe with a key file (VPS, Linux/Wine server). No password is ever typed into it.
//   Ftp    - FTP, encrypted (FTPS) by default, as most rented DCS hosts offer.
// Settings live in %LOCALAPPDATA%\FlightTools\server-log.json. A password is locked with Windows' own
// encryption (DPAPI, this Windows user only) and never leaves this PC except to the server itself.
public static class ServerLog
{
    public enum Kind { Folder, Ssh, Ftp }

    public sealed class Settings
    {
        public Kind Kind { get; set; } = Kind.Folder;
        public string Folder { get; set; } = "";
        public string Host { get; set; } = "";
        public int Port { get; set; }
        public string User { get; set; } = "";
        public string RemotePath { get; set; } = "";
        public string KeyFile { get; set; } = "";
        public bool Ftps { get; set; } = true;
        public string PasswordLocked { get; set; } = "";   // DPAPI, base64
    }

    private static string AppData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools");
    private static string SettingsFile => Path.Combine(AppData, "server-log.json");
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Flight Tools", "Server logs");

    public static Settings Load()
    {
        try { return File.Exists(SettingsFile) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile)) ?? new() : new(); }
        catch (Exception) { return new(); }
    }

    public static void Save(Settings s)
    {
        Directory.CreateDirectory(AppData);
        File.WriteAllText(SettingsFile, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static bool IsSetUp(Settings s) => s.Kind switch
    {
        Kind.Folder => s.Folder.Trim().Length > 0,
        _ => s.Host.Trim().Length > 0 && s.User.Trim().Length > 0 && s.RemotePath.Trim().Length > 0,
    };

    public static string? Newest()
    {
        try
        {
            return Directory.Exists(Folder)
                ? new DirectoryInfo(Folder).GetFiles("dcs-server-*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName
                : null;
        }
        catch (Exception) { return null; }
    }

    // Host names, user names: letters, digits and . - _ only (nothing a command line could misread).
    private static readonly Regex SafeName = new(@"^[A-Za-z0-9._\-]{1,253}$", RegexOptions.Compiled);

    public static async Task<string> FetchAsync(Settings s)
    {
        if (!IsSetUp(s)) return "Set up your server first (press Set up).";
        Directory.CreateDirectory(Folder);
        var target = Path.Combine(Folder, $"dcs-server-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        try
        {
            var err = s.Kind switch
            {
                Kind.Folder => await Task.Run(() => FromFolder(s.Folder.Trim(), target)),
                Kind.Ssh => await FromSshAsync(s, target),
                _ => await Task.Run(() => FromFtp(s, target)),
            };
            if (err != null) { TryDelete(target); return err; }
            var size = new FileInfo(target).Length;
            return $"Got it ({size / 1024.0:0} KB): {Path.GetFileName(target)}. Press Open to read it.";
        }
        catch (Exception ex) { TryDelete(target); return "Couldn't get the server log: " + ex.Message; }
    }

    private static string? FromFolder(string path, string target)
    {
        if (Directory.Exists(path)) path = Path.Combine(path, "dcs.log");
        if (!File.Exists(path)) return "No dcs.log there. Point it at the server's Saved Games\\DCS...\\Logs folder (or the dcs.log file itself).";
        using var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var dst = File.Create(target);
        src.CopyTo(dst);
        return null;
    }

    private static async Task<string?> FromSshAsync(Settings s, string target)
    {
        var sftp = Path.Combine(Environment.SystemDirectory, "OpenSSH", "sftp.exe");
        if (!File.Exists(sftp))
            return "Windows' OpenSSH Client isn't installed. Add it in Windows Settings > System > Optional features > OpenSSH Client.";
        var host = s.Host.Trim(); var user = s.User.Trim(); var remote = s.RemotePath.Trim();
        if (!SafeName.IsMatch(host) || !SafeName.IsMatch(user)) return "The server address and user name may only use letters, numbers, dots, dashes and underscores.";
        if (remote.Contains('"') || remote.Contains('\n') || remote.Contains('\r')) return "The log path can't contain quote marks or line breaks.";
        if (s.KeyFile.Trim().Length > 0 && !File.Exists(s.KeyFile.Trim())) return "The key file wasn't found.";

        // A tiny command file for sftp: get "<remote>" "<target>". sftp handles its own quoting.
        var batch = Path.Combine(Path.GetTempPath(), $"ft-sftp-{Guid.NewGuid():N}.txt");
        File.WriteAllText(batch, $"get \"{remote}\" \"{target}\"\n", new UTF8Encoding(false));
        try
        {
            var psi = new ProcessStartInfo(sftp) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            psi.ArgumentList.Add("-b"); psi.ArgumentList.Add(batch);          // -b also means: never ask for a password
            psi.ArgumentList.Add("-o"); psi.ArgumentList.Add("StrictHostKeyChecking=accept-new");
            psi.ArgumentList.Add("-o"); psi.ArgumentList.Add("ConnectTimeout=15");
            if (s.Port > 0) { psi.ArgumentList.Add("-P"); psi.ArgumentList.Add(s.Port.ToString()); }
            if (s.KeyFile.Trim().Length > 0) { psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(s.KeyFile.Trim()); }
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add($"{user}@{host}");
            using var p = Process.Start(psi)!;
            var errTask = p.StandardError.ReadToEndAsync();
            _ = p.StandardOutput.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await p.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch (Exception) { } return "The server didn't answer within a minute."; }
            if (p.ExitCode == 0 && File.Exists(target)) return null;
            var msg = (await errTask).Trim();
            if (msg.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
                return "The server said no (Permission denied). SSH needs a key file: pick the private key your server accepts.";
            return "SSH didn't work: " + (msg.Length > 300 ? msg[..300] : msg);
        }
        finally { TryDelete(batch); }
    }

#pragma warning disable SYSLIB0014   // FtpWebRequest is old but built in, and still does FTP and FTPS fine
    private static string? FromFtp(Settings s, string target)
    {
        var host = s.Host.Trim(); var user = s.User.Trim(); var remote = s.RemotePath.Trim().Replace('\\', '/');
        if (!SafeName.IsMatch(host)) return "The server address may only use letters, numbers, dots, dashes and underscores.";
        if (!remote.StartsWith('/')) remote = "/" + remote;
        var builder = new UriBuilder("ftp", host, s.Port > 0 ? s.Port : 21) { Path = remote };
        var req = (FtpWebRequest)WebRequest.Create(builder.Uri);
        req.Method = WebRequestMethods.Ftp.DownloadFile;
        req.Credentials = new NetworkCredential(user, Unlock(s.PasswordLocked));
        req.EnableSsl = s.Ftps;
        req.UseBinary = true;
        req.UsePassive = true;
        req.Timeout = 30_000;
        try
        {
            using var resp = (FtpWebResponse)req.GetResponse();
            using var src = resp.GetResponseStream();
            using var dst = File.Create(target);
            src.CopyTo(dst);
            return null;
        }
        catch (WebException ex) when (ex.Response is FtpWebResponse r)
        {
            return r.StatusCode switch
            {
                FtpStatusCode.NotLoggedIn => "The server said the user name or password is wrong.",
                FtpStatusCode.ActionNotTakenFileUnavailable => "No file at that path on the server. Check the log path.",
                _ => "FTP didn't work: " + r.StatusDescription?.Trim(),
            };
        }
        catch (WebException ex) when (s.Ftps && ex.Message.Contains("SSL", StringComparison.OrdinalIgnoreCase))
        {
            return "The server doesn't do encrypted FTP (FTPS). If your host only offers plain FTP, untick Encrypted.";
        }
    }
#pragma warning restore SYSLIB0014

    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { } }

    // ---------------------------------------------------------------- Windows' own encryption (DPAPI, this user only)

    public static string Lock(string password)
    {
        if (string.IsNullOrEmpty(password)) return "";
        var data = Encoding.UTF8.GetBytes(password);
        var input = new DataBlob(data);
        try
        {
            if (!CryptProtectData(ref input.Blob, "Flight Tools server log", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptUiForbidden, out var output))
                return "";
            try { return Convert.ToBase64String(output.ToArray()); }
            finally { LocalFree(output.pbData); }
        }
        finally { input.Dispose(); Array.Clear(data); }
    }

    private static string Unlock(string locked)
    {
        if (string.IsNullOrEmpty(locked)) return "";
        try
        {
            var input = new DataBlob(Convert.FromBase64String(locked));
            try
            {
                if (!CryptUnprotectData(ref input.Blob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptUiForbidden, out var output)) return "";
                try { return Encoding.UTF8.GetString(output.ToArray()); }
                finally { LocalFree(output.pbData); }
            }
            finally { input.Dispose(); }
        }
        catch (FormatException) { return ""; }
    }

    private const int CryptUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int cbData;
        public IntPtr pbData;
        public byte[] ToArray() { var b = new byte[cbData]; Marshal.Copy(pbData, b, 0, cbData); return b; }
    }

    private sealed class DataBlob : IDisposable
    {
        public Blob Blob;
        public DataBlob(byte[] data)
        {
            Blob.cbData = data.Length;
            Blob.pbData = Marshal.AllocHGlobal(Math.Max(1, data.Length));
            Marshal.Copy(data, 0, Blob.pbData, data.Length);
        }
        public void Dispose()
        {
            if (Blob.pbData == IntPtr.Zero) return;
            for (int i = 0; i < Blob.cbData; i++) Marshal.WriteByte(Blob.pbData, i, 0);
            Marshal.FreeHGlobal(Blob.pbData);
            Blob.pbData = IntPtr.Zero;
        }
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref Blob pDataIn, string szDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved,
        IntPtr pPromptStruct, int dwFlags, out Blob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref Blob pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved,
        IntPtr pPromptStruct, int dwFlags, out Blob pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
