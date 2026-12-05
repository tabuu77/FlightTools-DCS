using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace FlightTools.Launcher;

// The Launcher: start DCS in VR or 2D together with the companion programs ticked for that mode.
//
// Safety rules this file follows:
//   * It only starts programs: the ones it found in their usual install folders, or ones you added yourself.
//     It never closes, changes or installs anything, and never touches the DCS install folder beyond starting DCS.exe.
//   * A program that is already open is left alone (no second copy).
//   * Programs start through Windows' normal shell, so one that needs admin shows Windows' own prompt.

public sealed class LaunchApp
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Args { get; set; } = "";
    public string Process { get; set; } = "";     // process name to tell if it is already open (no .exe)
    public bool Vr { get; set; }
    public bool Flat { get; set; }
    public bool Custom { get; set; }               // added by you, so it can be removed

    public bool Found => File.Exists(Path);

    // The program's own version number, read from the file (offline).
    public string Version
    {
        get
        {
            try { return Found ? (FileVersionInfo.GetVersionInfo(Path).ProductVersion ?? "").Split('+')[0].Trim() : ""; }
            catch (Exception) { return ""; }
        }
    }
}

public sealed class LaunchSettings
{
    public string DcsPath { get; set; } = "";
    public string VrArgs { get; set; } = "--force_enable_VR --force_OpenXR";
    public string FlatArgs { get; set; } = "--force_disable_VR";
    public bool StartVrFirst { get; set; } = true;     // start the VR software and wait for it before DCS
    public List<LaunchApp> Apps { get; set; } = new();
}

public static class Launch
{
    private static string File_ => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "launcher.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // ---------------------------------------------------------------- settings

    public static LaunchSettings Load()
    {
        LaunchSettings? s = null;
        try { if (File.Exists(File_)) s = JsonSerializer.Deserialize<LaunchSettings>(File.ReadAllText(File_)); }
        catch (Exception) { }
        s ??= new LaunchSettings();
        // The settings file is just a file, so it is checked like one from a stranger: DCS must be a DCS.exe in a bin
        // folder on this PC, its options plain DCS switches, and every companion a local .exe that exists.
        if (!LooksLikeDcs(s.DcsPath)) s.DcsPath = FindDcs() ?? "";
        var defaults = new LaunchSettings();
        if (!SafeArgs(s.VrArgs)) s.VrArgs = defaults.VrArgs;
        if (!SafeArgs(s.FlatArgs)) s.FlatArgs = defaults.FlatArgs;
        s.Apps = (s.Apps ?? new()).Where(a => a != null && LocalExe(a.Path) && SafeArgs(a.Args)).ToList();
        // Programs installed since last time join the list (unticked, so nothing new starts without you choosing it).
        bool first = s.Apps.Count == 0;
        foreach (var known in Known())
            if (known.Found && !s.Apps.Any(a => a.Name == known.Name))
            {
                if (!first) known.Vr = known.Flat = false;
                s.Apps.Add(known);
            }
        return s;
    }

    // A local program: a full path on a drive of this PC (not a network share or a link to a website), ending .exe.
    // (Not required to exist: a companion on an unplugged drive stays in the list and is simply skipped.)
    public static bool LocalExe(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 260 || path.StartsWith(@"\\")) return false;
        if (!System.Text.RegularExpressions.Regex.IsMatch(path, @"^[A-Za-z]:\\")) return false;
        return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    public static bool LooksLikeDcs(string? path) =>
        LocalExe(path) && File.Exists(path) && System.IO.Path.GetFileName(path!).Equals("DCS.exe", StringComparison.OrdinalIgnoreCase)
        && System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path!) ?? "") is var bin
        && (bin.Equals("bin", StringComparison.OrdinalIgnoreCase) || bin.Equals("bin-mt", StringComparison.OrdinalIgnoreCase));

    // Start options: switches and plain words only (no quotes, pipes, redirects or other command-line tricks).
    public static bool SafeArgs(string? args) =>
        args == null || (args.Length <= 300 && System.Text.RegularExpressions.Regex.IsMatch(args, @"^[A-Za-z0-9 _\-=.:/]*$"));

    public static void Save(LaunchSettings s)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(File_)!);
            File.WriteAllText(File_, JsonSerializer.Serialize(s, Json));
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- finding things
    //
    // Nothing here assumes one particular PC. Each program is looked for in the places installers actually put it:
    // the Windows list of installed programs, its own registry key, Steam libraries on any drive, and the usual
    // Program Files / AppData folders. The first copy found wins.

    private static string Pf => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static string Pf86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    // Install folders from Windows' installed-programs list whose name matches.
    private static IEnumerable<string> InstalledFolders(string displayNamePattern)
    {
        var rx = new System.Text.RegularExpressions.Regex(displayNamePattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var hives = new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser };
        var keys = new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
        foreach (var hive in hives)
            foreach (var key in keys)
            {
                using var root = hive.OpenSubKey(key);
                if (root == null) continue;
                foreach (var sub in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(sub);
                    if (k?.GetValue("DisplayName") is not string name || !rx.IsMatch(name)) continue;
                    if (k.GetValue("InstallLocation") is string loc && loc.Trim() != "") yield return loc.Trim().Trim('"');
                    if (k.GetValue("DisplayIcon") is string icon && icon.Trim() != "")
                    {
                        var exe = icon.Split(',')[0].Trim().Trim('"');
                        var dir = System.IO.Path.GetDirectoryName(exe);
                        if (!string.IsNullOrEmpty(dir)) yield return dir;
                    }
                }
            }
    }

    // Every Steam library folder (steamapps\common) on the PC.
    private static IEnumerable<string> SteamCommon()
    {
        var steam = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
        if (string.IsNullOrEmpty(steam)) yield break;
        steam = steam.Replace('/', '\\');
        yield return System.IO.Path.Combine(steam, "steamapps", "common");
        var vdf = System.IO.Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        string text;
        try { text = File.ReadAllText(vdf); } catch (Exception) { yield break; }
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
            yield return System.IO.Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps", "common");
    }

    private static string? FirstExisting(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            try { if (File.Exists(p)) return p; } catch (Exception) { }
        }
        return null;
    }

    // DCS: its own registry key, the installed-programs list, Steam, then Program Files. In each install the
    // multithreaded bin-mt\DCS.exe is preferred over bin\DCS.exe.
    public static string? FindDcs()
    {
        var roots = new List<string>();
        foreach (var name in new[] { "DCS World", "DCS World OpenBeta" })
            if (Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Eagle Dynamics\" + name)?.GetValue("Path") is string p) roots.Add(p);
        roots.AddRange(InstalledFolders(@"^DCS World"));
        roots.AddRange(SteamCommon().Select(c => System.IO.Path.Combine(c, "DCSWorld")));
        roots.Add(System.IO.Path.Combine(Pf, "Eagle Dynamics", "DCS World"));
        roots.Add(System.IO.Path.Combine(Pf, "Eagle Dynamics", "DCS World OpenBeta"));
        return FirstExisting(roots.SelectMany(r => new[] { System.IO.Path.Combine(r, "bin-mt", "DCS.exe"), System.IO.Path.Combine(r, "bin", "DCS.exe") }));
    }

    // One companion program: where to look and how to start it.
    private static LaunchApp? Find(string name, string exe, string process, bool vr, bool flat, string installedName, string[] subfolders, string args = "")
    {
        var dirs = new List<string>();
        dirs.AddRange(InstalledFolders(installedName));
        foreach (var sub in subfolders)
        {
            dirs.Add(System.IO.Path.Combine(Pf, sub));
            dirs.Add(System.IO.Path.Combine(Pf86, sub));
            dirs.Add(System.IO.Path.Combine(Local, sub));
            dirs.Add(System.IO.Path.Combine(Local, "Programs", sub));
            dirs.AddRange(SteamCommon().Select(c => System.IO.Path.Combine(c, sub)));
        }
        var path = FirstExisting(dirs.SelectMany(d => new[] { System.IO.Path.Combine(d, exe), System.IO.Path.Combine(d, "bin", exe), System.IO.Path.Combine(d, "Client", exe) }));
        return path == null ? null : new LaunchApp { Name = name, Path = path, Args = args, Process = process, Vr = vr, Flat = flat };
    }

    // Companion programs DCS pilots commonly run. Ticks are the starting suggestion; head trackers start in 2D only.
    private static IEnumerable<LaunchApp> Known()
    {
        var list = new[]
        {
            Find("SRS (radio)", "SR-ClientRadio.exe", "SR-ClientRadio", true, true, @"SimpleRadio|DCS-SRS|^SRS", new[] { "DCS-SimpleRadio-Standalone" }),
            Find("VoiceAttack", "VoiceAttack.exe", "VoiceAttack", true, true, @"^VoiceAttack", new[] { "VoiceAttack", "VoiceAttack 2", "VoiceAttack2" }),
            Find("TheWay", "TheWay.exe", "TheWay", true, true, @"^TheWay", new[] { "theway", "TheWay" }),
            Find("TrackIR", "TrackIR5.exe", "TrackIR5", false, true, @"^TrackIR", new[] { "TrackIR5", @"NaturalPoint\TrackIR5" }),
            Find("opentrack", "opentrack.exe", "opentrack", false, true, @"^opentrack", new[] { "opentrack" }),
            Find("Tacview", "Tacview64.exe", "Tacview64", false, false, @"^Tacview", new[] { "Tacview" }),
            Find("OpenKneeboard", "OpenKneeboardApp.exe", "OpenKneeboardApp", false, false, @"^OpenKneeboard", new[] { "OpenKneeboard" }),
            Find("TeamSpeak", "ts3client_win64.exe", "ts3client_win64", false, false, @"^TeamSpeak", new[] { "TeamSpeak 3 Client", "TeamSpeak" }),
            Find("Discord", "Update.exe", "Discord", false, false, @"^Discord$", new[] { "Discord" }, "--processStart Discord.exe"),
        };
        return list.Where(a => a != null)!;
    }

    public static bool IsRunning(string processName) =>
        !string.IsNullOrEmpty(processName) && System.Diagnostics.Process.GetProcessesByName(processName).Length > 0;

    // ---------------------------------------------------------------- VR headset software

    // Whichever VR software is set as the PC's OpenXR runtime (what DCS uses for VR), and the process that is
    // running while it is ready. Process is null when we do not know how to tell.
    // Start is what opens the VR software (a program path or a steam:// link), null when we do not know.
    public sealed record VrRuntime(string Name, string? Process, string? Start = null);

    public static VrRuntime? ActiveVr()
    {
        var json = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Khronos\OpenXR\1")?.GetValue("ActiveRuntime") as string;
        if (string.IsNullOrEmpty(json)) return null;
        var j = json.ToLowerInvariant();
        var dir = System.IO.Path.GetDirectoryName(json) ?? "";
        if (j.Contains("oculus") || j.Contains("meta horizon"))
            return new("Meta Quest Link", "OVRServer_x64", FirstExisting(new[] { System.IO.Path.Combine(dir, @"..\oculus-client\OculusClient.exe") }));
        if (j.Contains("steamvr") || j.Contains("steam")) return new("SteamVR", "vrserver", "steam://rungameid/250820");
        if (j.Contains("virtualdesktop") || j.Contains("virtual desktop") || j.Contains("vdxr"))
            return new("Virtual Desktop", "VirtualDesktop.Streamer", FirstExisting(new[] { System.IO.Path.Combine(dir, "VirtualDesktop.Streamer.exe"),
                System.IO.Path.Combine(Pf, "Virtual Desktop Streamer", "VirtualDesktop.Streamer.exe") }));
        if (j.Contains("mixedreality") || j.Contains("mixed reality")) return new("Windows Mixed Reality", "MixedRealityPortal");
        if (j.Contains("pimax")) return new("Pimax", "PiServiceLauncher");
        if (j.Contains("varjo")) return new("Varjo", "VarjoBase", FirstExisting(new[] { System.IO.Path.Combine(Pf, @"Varjo\varjo-base\VarjoBase.exe") }));
        return new(System.IO.Path.GetFileNameWithoutExtension(json), null);
    }

    // OpenXR add-ons ("API layers") that load into DCS in VR: OpenXR Toolkit, Quad-Views-Foveated, ReShade,
    // OpenKneeboard and so on. Read-only: shown so you know what is hooked into your VR, never changed here.
    public static List<(string Name, bool On)> OpenXrLayers()
    {
        var list = new List<(string, bool)>();
        foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
        {
            using var k = hive.OpenSubKey(@"SOFTWARE\Khronos\OpenXR\1\ApiLayers\Implicit");
            if (k == null) continue;
            foreach (var path in k.GetValueNames())
            {
                bool on = k.GetValue(path) is int v && v == 0;     // 0 = enabled, anything else = disabled
                var file = System.IO.Path.GetFileNameWithoutExtension(path);
                var folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path) ?? "");
                var name = file.Contains("layer", StringComparison.OrdinalIgnoreCase) || file.Length < 4 ? folder : file;
                list.Add((name.Replace("_", " "), on));
            }
        }
        return list;
    }

    // ---------------------------------------------------------------- DCS version and its own updater

    // <install>\bin-mt\DCS.exe -> <install>
    public static string? DcsRoot(string dcsPath) =>
        string.IsNullOrEmpty(dcsPath) ? null : System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(dcsPath));

    // Installed DCS version from DCS's own autoupdate.cfg (read-only), e.g. "2.9.31.29434".
    public static string? DcsVersion(string dcsPath)
    {
        try
        {
            var cfg = System.IO.Path.Combine(DcsRoot(dcsPath) ?? "", "autoupdate.cfg");
            if (!File.Exists(cfg)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(cfg), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
        }
        catch (Exception) { return null; }
    }

    // Runs DCS's own updater ("update" or "repair"). Steam copies update through Steam instead.
    public static string RunDcsUpdater(string dcsPath, string verb)
    {
        if (IsRunning("DCS")) return "Close DCS first.";
        var root = DcsRoot(dcsPath);
        if (root != null && root.Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase))
            return "This is the Steam version of DCS: Steam updates it. To repair it, use Steam's Verify integrity of game files.";
        var updater = FirstExisting(new[] { System.IO.Path.Combine(root ?? "", "bin", "DCS_updater.exe"), System.IO.Path.Combine(root ?? "", "bin-mt", "DCS_updater.exe") });
        if (updater == null) return "DCS's updater (DCS_updater.exe) was not found.";
        var error = Start(updater, verb);
        return error == null
            ? (verb == "repair" ? "DCS's repair tool is starting. It checks every file and fixes broken ones." : "DCS's updater is starting. It shows whether an update is available.")
            : "The updater did not start: " + error;
    }

    // True/false when we can tell whether the VR software is up, null when we cannot.
    public static bool? VrReady(VrRuntime? vr) => vr?.Process == null ? null : IsRunning(vr.Process);

    // ---------------------------------------------------------------- starting

    // Starts the ticked companions for the mode (skipping ones already open), then DCS. Returns what happened.
    public static async Task<string> Fly(LaunchSettings s, bool vr, Action<string> progress)
    {
        if (!File.Exists(s.DcsPath)) return "DCS.exe was not found. Set its location under the list.";
        if (IsRunning("DCS")) return "DCS is already running.";

        var started = new List<string>();
        var problems = new List<string>();

        // VR: open the VR software first and wait (up to 60 s) until it is up, so DCS finds the headset.
        var runtime = vr ? ActiveVr() : null;
        if (vr && s.StartVrFirst && runtime?.Start != null && VrReady(runtime) == false)
        {
            progress($"Starting {runtime.Name}...");
            var error = Start(runtime.Start, "");
            if (error != null) problems.Add($"{runtime.Name}: {error}");
            else
            {
                started.Add(runtime.Name);
                for (int i = 0; i < 60 && VrReady(runtime) != true; i++)
                {
                    progress($"Waiting for {runtime.Name}... {60 - i} s");
                    await Task.Delay(1000);
                }
                if (VrReady(runtime) != true) problems.Add($"{runtime.Name} did not come up within a minute");
                else { progress($"{runtime.Name} is up."); await Task.Delay(3000); }   // let it find the headset
            }
        }

        foreach (var app in s.Apps.Where(a => vr ? a.Vr : a.Flat))
        {
            if (!app.Found) { problems.Add($"{app.Name} not found"); continue; }
            if (IsRunning(app.Process)) continue;
            progress($"Starting {app.Name}...");
            var error = Start(app.Path, app.Args);
            if (error == null) started.Add(app.Name); else problems.Add($"{app.Name}: {error}");
            await Task.Delay(800);
        }

        // Give the companions a moment to open their ports (SRS, VoiceAttack) before DCS looks for them.
        if (started.Count > 0) { progress("Letting the companions settle..."); await Task.Delay(2500); }

        progress(vr ? "Starting DCS in VR..." : "Starting DCS in 2D...");
        var dcsError = Start(s.DcsPath, vr ? s.VrArgs : s.FlatArgs);
        if (dcsError != null) problems.Add("DCS: " + dcsError);

        var text = dcsError == null ? $"DCS is starting in {(vr ? "VR" : "2D")}." : "DCS did not start.";
        if (started.Count > 0) text += " Started " + string.Join(", ", started) + ".";
        if (problems.Count > 0) text += " Problems: " + string.Join("; ", problems) + ".";
        return text;
    }

    public static string? Start(string path, string args)
    {
        if (!(LocalExe(path) || System.Text.RegularExpressions.Regex.IsMatch(path ?? "", @"^steam://rungameid/\d+$")) || !SafeArgs(args))
            return "refused: not a program on this PC";
        try
        {
            var psi = new ProcessStartInfo(path, args) { UseShellExecute = true };
            if (File.Exists(path)) psi.WorkingDirectory = System.IO.Path.GetDirectoryName(path)!;   // not for steam:// links
            System.Diagnostics.Process.Start(psi);
            return null;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return "admin permission was not given";
        }
        catch (Exception ex) { return ex.Message; }
    }
}
