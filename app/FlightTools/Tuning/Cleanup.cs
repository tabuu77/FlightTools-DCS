using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace FlightTools.Tuning;

// Background cleanup: Windows services and startup programs that a DCS PC does not need.
//
// Safety rules this file follows:
//   * Only services on the hand-checked list below can ever be changed. Security, driver and core Windows services
//     are not on it, so they cannot be touched even if a plan file asks for them.
//   * Startup programs are switched off the same way Task Manager does it (the StartupApproved flag), so nothing is
//     deleted and Task Manager shows and can undo the change too. Security tools and drivers are never offered.
//   * The scan is read-only and runs without admin rights. Only Apply and Restore ask for admin, through the normal
//     Windows prompt, and only for that one run.
//   * Before anything changes, the original state of every item is saved, and Restore puts exactly that back.

public enum CleanupKind { Service, Startup }

public sealed class CleanupItem
{
    public CleanupKind Kind { get; set; }
    public string Key { get; set; } = "";          // service name, or startup "location|value name"
    public string Title { get; set; } = "";
    public string Why { get; set; } = "";
    public bool TradeOff { get; set; }              // works, but you give something up (shown in the text)
    public string State { get; set; } = "";         // e.g. "Running, starts automatically"
    public bool Selected { get; set; }

    // Original state, saved for Restore.
    public int? StartType { get; set; }             // services: 2 automatic, 3 manual, 4 disabled
    public bool Delayed { get; set; }
    public bool WasRunning { get; set; }
    public string? ApprovedHex { get; set; }        // startup: the StartupApproved bytes, null when there was no value

    public string KindText => Kind == CleanupKind.Service ? "Service" : "Startup";
}

public static class Cleanup
{
    // Services that are safe to switch off on a gaming PC. Name, title, what you lose, trade-off.
    private static readonly (string Name, string Title, string Why, bool TradeOff)[] Services =
    {
        ("edgeupdate", "Microsoft Edge Update", "Updates Edge in the background. Edge still updates when you open it.", false),
        ("edgeupdatem", "Microsoft Edge Update (on demand)", "Second part of the Edge updater.", false),
        ("brave", "Brave Update", "Updates the Brave browser in the background. Brave still updates when you open it.", false),
        ("bravem", "Brave Update (on demand)", "Second part of the Brave updater.", false),
        ("gupdate", "Google Update", "Updates Chrome in the background. Chrome still updates when you open it.", false),
        ("gupdatem", "Google Update (on demand)", "Second part of the Google updater.", false),
        ("GoogleUpdaterService", "Google Updater", "Newer Google updater. Chrome still updates when you open it.", false),
        ("GoogleUpdaterInternalService", "Google Updater (internal)", "Part of the newer Google updater.", false),
        ("MozillaMaintenance", "Mozilla Maintenance", "Lets Firefox update without a prompt. Firefox still updates when you open it.", false),
        ("AdobeARMservice", "Adobe Acrobat Update", "Updates Acrobat Reader in the background.", false),
        ("lfsvc", "Geolocation", "Tells apps where the PC is. A gaming desktop does not need it.", false),
        ("MapsBroker", "Downloaded Maps Manager", "Updates offline maps for the Windows Maps app.", false),
        ("RetailDemo", "Retail Demo", "Only used on shop display PCs.", false),
        ("Fax", "Fax", "Sends and receives faxes.", false),
        ("DiagTrack", "Telemetry (Connected User Experiences)", "Sends usage data to Microsoft.", false),
        ("dmwappushservice", "WAP Push Routing", "Device management messages, mostly for phones and company PCs.", false),
        ("WerSvc", "Windows Error Reporting", "Sends crash reports to Microsoft.", false),
        ("wisvc", "Windows Insider", "Only needed for Windows Insider preview builds.", false),
        ("PhoneSvc", "Phone Service", "Phone calls through the PC.", false),
        ("RemoteRegistry", "Remote Registry", "Lets other computers change this PC's settings. Safer off.", false),
        ("XblGameSave", "Xbox Live Game Save", "Cloud saves for Xbox PC games. Turn it back on if you play Game Pass games.", true),
        ("XblAuthManager", "Xbox Live Sign-in", "Xbox sign-in for Xbox PC games. Turn it back on if you play Game Pass games.", true),
        ("XboxNetApiSvc", "Xbox Live Networking", "Xbox multiplayer networking. Turn it back on if you play Game Pass games.", true),
        ("TabletInputService", "Touch Keyboard and Handwriting", "For touch screens and pens. Off also disables the emoji panel (Win + .).", true),
        ("WSearch", "Windows Search indexing", "Keeps a file index. Off, Start menu search for files is slower; app search still works.", true),
        ("Spooler", "Print Spooler", "Needed only for printing. Off if you never print.", true),
    };

    // Startup entries that are never offered: security tools, firewalls, audio and graphics drivers.
    private static readonly string[] KeepStartup =
        { "SecurityHealth", "Windows Defender", "simplewall", "PeerBlock", "RtkAud", "Realtek", "NVIDIA", "nvcontainer", "AMDRSServ", "Radeon" };   // whole names: "AMD" alone would match "ProgramData"

    private static readonly (string Text, string Why)[] KnownStartup =
    {
        ("Logitech Download Assistant", "Checks for Logitech driver updates at every start."),
        ("SOLIDWORKS", "Preloads SOLIDWORKS so it opens faster. SOLIDWORKS still works without it."),
        ("3DEXPERIENCE", "Dassault's launcher for SOLIDWORKS cloud features. Starts when you open SOLIDWORKS anyway."),
        ("DSSystemTray", "Dassault's tray icon for SOLIDWORKS cloud features."),
        ("Discord", "Starts Discord with Windows. You can still open it yourself."),
        ("Steam", "Starts Steam with Windows. You can still open it yourself."),
        ("MicrosoftEdgeAutoLaunch", "Preloads Edge at sign-in so it opens faster."),
        ("OneDrive", "Starts OneDrive sync. Off means files do not sync until you open it."),
        ("Spotify", "Starts Spotify with Windows."),
        ("EpicGamesLauncher", "Starts the Epic launcher with Windows."),
    };

    private const string ApprovedRoot = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    // Where startup programs live, and the StartupApproved list that switches each place on and off.
    private static readonly (string Location, RegistryKey Hive, string? RunKey, string Approved)[] StartupPlaces =
    {
        ("HKCU Run", Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run"),
        ("HKLM Run", Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run"),
        ("HKLM Run32", Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32"),
        ("User Startup", Registry.CurrentUser, null, "StartupFolder"),
        ("Common Startup", Registry.LocalMachine, null, "StartupFolder"),
    };

    // ---------------------------------------------------------------- scan (read-only, no admin)

    public static List<CleanupItem> Scan()
    {
        var list = new List<CleanupItem>();
        foreach (var s in Services)
        {
            var info = ReadService(s.Name);
            if (info == null) continue;                                     // not installed
            var (start, delayed, running) = info.Value;
            if (start == 4 && !running) continue;                           // already off
            if (start == 3 && !running) continue;                           // manual and idle: costs nothing
            list.Add(new CleanupItem
            {
                Kind = CleanupKind.Service, Key = s.Name, Title = s.Title, Why = s.Why, TradeOff = s.TradeOff,
                StartType = start, Delayed = delayed, WasRunning = running,
                State = (running ? "Running" : "Not running") + ", " + StartText(start, delayed),
                Selected = !s.TradeOff,
            });
        }

        foreach (var place in StartupPlaces)
            foreach (var (name, command) in StartupEntries(place.Location, place.Hive, place.RunKey))
            {
                if (KeepStartup.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase) || command.Contains(k, StringComparison.OrdinalIgnoreCase))) continue;
                var hex = ReadApproved(place.Hive, place.Approved, name);
                if (hex != null && IsDisabled(hex)) continue;               // already off
                var known = KnownStartup.FirstOrDefault(k => name.Contains(k.Text, StringComparison.OrdinalIgnoreCase));
                list.Add(new CleanupItem
                {
                    Kind = CleanupKind.Startup, Key = place.Location + "|" + name,
                    Title = Path.GetFileNameWithoutExtension(name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? name : name + ".x"),
                    Why = known.Why ?? "Starts with Windows. Switching it off only stops the automatic start; the program still works.",
                    ApprovedHex = hex,
                    State = "Starts with Windows",
                    Selected = known.Why != null && !name.Contains("Discord", StringComparison.OrdinalIgnoreCase) && !name.Contains("Steam", StringComparison.OrdinalIgnoreCase),
                });
            }
        return list;
    }

    private static string StartText(int start, bool delayed) => start switch
    {
        2 => delayed ? "starts automatically (delayed)" : "starts automatically",
        3 => "starts when needed",
        4 => "disabled",
        _ => "starts with Windows",
    };

    private static IEnumerable<(string Name, string Command)> StartupEntries(string location, RegistryKey hive, string? runKey)
    {
        if (runKey != null)
        {
            using var k = hive.OpenSubKey(runKey);
            if (k == null) yield break;
            foreach (var n in k.GetValueNames())
                if (n != "") yield return (n, k.GetValue(n)?.ToString() ?? "");
            yield break;
        }
        var dir = location == "User Startup"
            ? Environment.GetFolderPath(Environment.SpecialFolder.Startup)
            : Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
        if (!Directory.Exists(dir)) yield break;
        foreach (var f in Directory.GetFiles(dir))
        {
            var n = Path.GetFileName(f);
            if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            yield return (n, f);
        }
    }

    private static string? ReadApproved(RegistryKey hive, string list, string name)
    {
        using var k = hive.OpenSubKey(ApprovedRoot + list);
        return k?.GetValue(name) is byte[] b ? Convert.ToHexString(b) : null;
    }

    // Task Manager marks a disabled entry with an odd first byte (03) and an enabled one with an even one (02, 06).
    private static bool IsDisabled(string hex) => hex.Length >= 2 && (Convert.ToByte(hex[..2], 16) & 1) == 1;

    // Start type from the registry (readable without admin) and running state from the service manager.
    private static (int Start, bool Delayed, bool Running)? ReadService(string name)
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name);
        if (k?.GetValue("Start") is not int start) return null;
        bool delayed = k.GetValue("DelayedAutostart") is int d && d == 1;
        return (start, delayed, IsRunning(name));
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManager(string? machine, string? db, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenService(IntPtr scm, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(IntPtr svc, out ServiceStatus status);
    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(IntPtr h);

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus { public uint Type, CurrentState, Controls, Win32Exit, ServiceExit, CheckPoint, WaitHint; }

    private static bool IsRunning(string name)
    {
        var scm = OpenSCManager(null, null, 0x0001);                         // connect only
        if (scm == IntPtr.Zero) return false;
        try
        {
            var svc = OpenService(scm, name, 0x0004);                       // query status only
            if (svc == IntPtr.Zero) return false;
            try { return QueryServiceStatus(svc, out var st) && st.CurrentState != 1; }   // 1 = stopped
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    // ---------------------------------------------------------------- backup and the admin run
    //
    // Trust line: the normal app runs as you; the admin helper runs with full rights. The helper therefore
    //   * takes only a list of item keys from the normal app, and re-checks each against the safe list,
    //   * reads each item's original state from Windows itself before changing it (never from a file),
    //   * keeps that original state, and its results, only in the admin-only AdminStore folder,
    //   * never writes or deletes anything in your user folders.

    // Your user folder for the plan (a request) and the standby switch files. The admin helper only reads here.
    public static string Folder
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "cleanup");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static string PlanPath => Path.Combine(Folder, "plan.json");
    private const string BackupName = "cleanup-original-state.json";
    private const string ResultName = "result.txt";
    private static string LegacyBackupPath => Path.Combine(Folder, "original-state.json");   // before the admin-only folder

    public static List<CleanupItem> LoadBackup()
    {
        var text = AdminStore.Read(BackupName);
        if (text == null && File.Exists(LegacyBackupPath)) { try { text = File.ReadAllText(LegacyBackupPath); } catch (Exception) { } }
        try { return text == null ? new() : JsonSerializer.Deserialize<List<CleanupItem>>(text) ?? new(); }
        catch (Exception) { return new(); }
    }

    public static bool HasBackup => LoadBackup().Count > 0;

    // Turns the given items off. The admin helper saves each item's original state first (an item already saved keeps
    // its first-known state), so Restore always goes back to how the PC was before Flight Tools.
    public static string Apply(IEnumerable<CleanupItem> items)
    {
        var chosen = items.Select(i => new CleanupItem { Kind = i.Kind, Key = i.Key, Title = i.Title }).ToList();
        if (chosen.Count == 0) return "Tick at least one item first.";
        return RunElevated("apply", chosen);
    }

    public static string Restore()
    {
        if (!HasBackup) return "Nothing to restore.";
        return RunElevated("restore", new List<CleanupItem>());
    }

    // Empties Windows' standby list (see StandbyMemory). Needs the same one admin prompt.
    public static string ClearStandby() => RunElevated("standby", new List<CleanupItem>());

    // Force-closes Meta Quest Link: stops Meta's "Oculus VR Runtime Service" (it runs as SYSTEM, hence the admin prompt)
    // and closes Meta's Link programs. Its start setting is left alone, so opening the Meta Horizon Link app (or a
    // restart of Windows) brings it all back.
    public static string StopMetaLink() => RunElevated("stoplink", new List<CleanupItem>());

    // Install-folder mods (see Mods.InstallMods): "modapply" puts the mod's files into the DCS install folder (or puts
    // them back after a DCS update), "modremove" restores DCS's originals. Only the mod's name is passed.
    public static string RunModInstall(string verb, string modName) =>
        RunElevated(verb, new List<CleanupItem> { new() { Key = modName, Title = modName } });

    private static string PlanModName()
    {
        try { return (JsonSerializer.Deserialize<List<CleanupItem>>(File.ReadAllText(PlanPath)) ?? new()).FirstOrDefault()?.Key ?? ""; }
        catch (Exception) { return ""; }
    }

    // The only programs the Meta Link stop may close, and only when they run from Meta's own install folder.
    private static readonly string[] MetaProcesses = { "OVRServer_x64", "OVRServiceLauncher", "OVRRedir", "OVRLibraryService", "OculusClient", "Client", "OculusDash" };

    private static string AdminStopMetaLink()
    {
        Sc("stop", "OVRService");
        Sc("stop", "OVRLibraryService");
        int closed = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            foreach (var name in MetaProcesses)
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        var path = p.MainModule?.FileName ?? "";
                        if (path.Contains(@"\Meta Horizon\", StringComparison.OrdinalIgnoreCase) || path.Contains(@"\Oculus\", StringComparison.OrdinalIgnoreCase))
                        {
                            p.Kill(entireProcessTree: true);
                            p.WaitForExit(5000);
                            closed++;
                        }
                    }
                    catch (Exception) { }
                    finally { p.Dispose(); }
                }
            Thread.Sleep(1000);      // the service launcher can restart a piece once; sweep again
        }
        return closed == 0 ? "Done: Meta Link was not running." : $"Done: Meta Link is closed ({closed} program{(closed == 1 ? "" : "s")}). Open the Meta Horizon Link app (Start menu or your chosen location) to start it again.";
    }

    private static string RunElevated(string verb, List<CleanupItem> items)
    {
        // A fresh random token ties the result to this run, so an old or planted result is never shown.
        var token = Guid.NewGuid().ToString("N");
        File.WriteAllText(PlanPath, JsonSerializer.Serialize(items));
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",                                             // the Windows admin prompt
                ArgumentList = { "--cleanup", verb, token },
            });
            p?.WaitForExit();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "Cancelled: Windows did not get admin permission, so nothing was changed.";
        }
        var result = AdminStore.Read(ResultName);
        if (result == null || !result.StartsWith(token + "\n", StringComparison.Ordinal))
            return "The admin step did not report back; scan again to see the current state.";
        return result[(token.Length + 1)..];
    }

    // ---------------------------------------------------------------- the elevated side (flighttools.exe --cleanup)

    public static void RunAdmin(string verb, string token)
    {
        string report;
        try
        {
            AdminStore.Secure();
            report = verb switch
            {
                "standby" => StandbyMemory.Clear() is string error ? "Could not clear standby memory: " + error : "Done: standby memory cleared.",
                "stoplink" => AdminStopMetaLink(),
                "modapply" => Mods.InstallMods.AdminApply(PlanModName()),
                "modremove" => Mods.InstallMods.AdminRemove(PlanModName()),
                "apply" => AdminApply(),
                "restore" => AdminRestore(),
                _ => "Unknown request.",
            };
        }
        catch (Exception ex) { report = "Could not finish: " + ex.Message; }
        try { AdminStore.Write(ResultName, token + "\n" + report); } catch { }
    }

    private static string AdminApply()
    {
        List<CleanupItem> requested;
        try { requested = JsonSerializer.Deserialize<List<CleanupItem>>(File.ReadAllText(PlanPath)) ?? new(); }
        catch (Exception) { return "The request could not be read; nothing was changed."; }

        var backup = AdminBackup();
        var lines = new List<string>();
        int ok = 0, failed = 0;
        foreach (var req in requested.Take(200))
        {
            // Re-check the request and read the true original state from Windows, not from the request.
            var original = Capture(req);
            if (original == null) { failed++; lines.Add($"{req.Title}: not on Flight Tools' safe list, skipped"); continue; }
            if (!backup.Any(b => b.Kind == original.Kind && b.Key.Equals(original.Key, StringComparison.OrdinalIgnoreCase))) backup.Add(original);
            AdminStore.Write(BackupName, JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));

            string? error = original.Kind == CleanupKind.Service ? ServiceOff(original) : StartupSet(original, disable: true);
            if (error == null) ok++; else { failed++; lines.Add($"{original.Title}: {error}"); }
        }
        var head = failed == 0 ? $"Done: turned off {ok} item{(ok == 1 ? "" : "s")}." : $"Done with problems: {ok} worked, {failed} did not.";
        return string.Join("\n", new[] { head }.Concat(lines));
    }

    private static string AdminRestore()
    {
        var backup = AdminBackup();
        if (backup.Count == 0) return "Nothing to restore.";
        var lines = new List<string>();
        int ok = 0, failed = 0;
        foreach (var it in backup)
        {
            string? error = it.Kind == CleanupKind.Service ? ServiceRestore(it) : StartupSet(it, disable: false);
            if (error == null) ok++; else { failed++; lines.Add($"{it.Title}: {error}"); }
        }
        if (failed == 0)
        {
            AdminStore.Write($"cleanup-restored-{DateTime.Now:yyyyMMdd-HHmmss}.json", JsonSerializer.Serialize(backup));
            AdminStore.Delete(BackupName);
            try { if (File.Exists(LegacyBackupPath)) File.Move(LegacyBackupPath, LegacyBackupPath + ".old", true); } catch { }
        }
        var head = failed == 0 ? $"Done: restored {ok} item{(ok == 1 ? "" : "s")}." : $"Done with problems: {ok} worked, {failed} did not.";
        return string.Join("\n", new[] { head }.Concat(lines));
    }

    // The admin-only backup. A backup from before the admin-only folder existed is taken over once, but only its
    // safe-list items, and a service is never restored to "automatic" from it (only to manual or disabled).
    private static List<CleanupItem> AdminBackup()
    {
        var text = AdminStore.Read(BackupName);
        if (text != null)
        {
            try { return JsonSerializer.Deserialize<List<CleanupItem>>(text) ?? new(); } catch (Exception) { return new(); }
        }
        if (!File.Exists(LegacyBackupPath)) return new();
        List<CleanupItem> legacy;
        try { legacy = JsonSerializer.Deserialize<List<CleanupItem>>(File.ReadAllText(LegacyBackupPath)) ?? new(); }
        catch (Exception) { return new(); }
        var kept = new List<CleanupItem>();
        foreach (var it in legacy.Take(200))
        {
            if (it.Kind == CleanupKind.Service)
            {
                if (!Allowed(it.Key)) continue;
                it.StartType = it.StartType is 3 or 4 ? it.StartType : 3;
                it.Delayed = false;
                it.WasRunning = false;
            }
            else if (!ValidStartupKey(it.Key)) continue;
            kept.Add(it);
        }
        AdminStore.Write(BackupName, JsonSerializer.Serialize(kept, new JsonSerializerOptions { WriteIndented = true }));
        return kept;
    }

    // The current state of a requested item, read from Windows. Null when it is not something we may change.
    private static CleanupItem? Capture(CleanupItem req)
    {
        if (req.Kind == CleanupKind.Service)
        {
            var s = Services.FirstOrDefault(x => x.Name.Equals(req.Key, StringComparison.OrdinalIgnoreCase));
            if (s.Name == null) return null;
            var info = ReadService(s.Name);
            if (info == null) return null;
            return new CleanupItem { Kind = CleanupKind.Service, Key = s.Name, Title = s.Title, StartType = info.Value.Start, Delayed = info.Value.Delayed, WasRunning = info.Value.Running };
        }
        if (!ValidStartupKey(req.Key)) return null;
        var parts = req.Key.Split('|', 2);
        var place = StartupPlaces.First(p => p.Location == parts[0]);
        // Only programs that really are in that startup place, and never one on the keep list.
        var entry = StartupEntries(place.Location, place.Hive, place.RunKey).FirstOrDefault(e => e.Name == parts[1]);
        if (entry.Name == null) return null;
        if (KeepStartup.Any(k => entry.Name.Contains(k, StringComparison.OrdinalIgnoreCase) || entry.Command.Contains(k, StringComparison.OrdinalIgnoreCase))) return null;
        return new CleanupItem { Kind = CleanupKind.Startup, Key = req.Key, Title = parts[1], ApprovedHex = ReadApproved(place.Hive, place.Approved, parts[1]) };
    }

    private static bool ValidStartupKey(string key)
    {
        var parts = key.Split('|', 2);
        return parts.Length == 2 && parts[1].Length is > 0 and < 260 && !parts[1].Contains('\\') && StartupPlaces.Any(p => p.Location == parts[0]);
    }

    private static bool Allowed(string name) => Services.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string? ServiceOff(CleanupItem it)
    {
        if (!Allowed(it.Key)) return "not on Flight Tools' safe list, skipped";
        var e = Sc("config", it.Key, "start=", "disabled");
        if (e != null) return e;
        Sc("stop", it.Key);                                                 // may already be stopped; that is fine
        return null;
    }

    private static string? ServiceRestore(CleanupItem it)
    {
        if (!Allowed(it.Key)) return "not on Flight Tools' safe list, skipped";
        var start = it.StartType switch { 2 => it.Delayed ? "delayed-auto" : "auto", 3 => "demand", 4 => "disabled", _ => "demand" };
        var e = Sc("config", it.Key, "start=", start);
        if (e != null) return e;
        if (it.WasRunning) Sc("start", it.Key);
        return null;
    }

    private static string? Sc(params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe")) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode == 0 ? null : output.Trim().Split('\n').LastOrDefault(l => l.Trim() != "")?.Trim() ?? $"sc.exe exit {p.ExitCode}";
    }

    private static string? StartupSet(CleanupItem it, bool disable)
    {
        var parts = it.Key.Split('|', 2);
        var place = StartupPlaces.FirstOrDefault(p => p.Location == parts[0]);
        if (place.Location == null || parts.Length < 2) return "unknown startup location";
        using var k = place.Hive.CreateSubKey(ApprovedRoot + place.Approved, true);
        if (disable)
        {
            var value = new byte[12];
            value[0] = 0x03;
            BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(value, 4);
            k.SetValue(parts[1], value, RegistryValueKind.Binary);
        }
        else if (it.ApprovedHex == null) k.DeleteValue(parts[1], false);       // there was no flag before: remove ours
        else k.SetValue(parts[1], Convert.FromHexString(it.ApprovedHex), RegistryValueKind.Binary);
        return null;
    }
}
