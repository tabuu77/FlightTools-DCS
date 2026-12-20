using System.IO;
using Microsoft.Win32;

namespace FlightTools.Tuning;

// "Check my VR setup": read-only look at common things that affect DCS in VR. Changes nothing.
public static class VrChecker
{
    public enum Level { Good, Tip, Info }
    public sealed record Finding(Level Level, string Title, string Text);

    public static List<Finding> Run()
    {
        var list = new List<Finding>();
        Runtime(list);
        DcsVr(list);
        GameCapture(list);
        PowerPlan(list);
        Layers(list);
        return list;
    }

    private static void Runtime(List<Finding> list)
    {
        string? path = null;
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(@"SOFTWARE\Khronos\OpenXR\1");
            path = key?.GetValue("ActiveRuntime") as string;
        }
        catch (Exception) { }
        if (string.IsNullOrEmpty(path))
        {
            list.Add(new(Level.Tip, "No OpenXR runtime set",
                "DCS uses OpenXR for VR. Open your headset's PC app (Meta Horizon Link, SteamVR, Virtual Desktop, Pimax Play...) and set it as the OpenXR runtime."));
            return;
        }
        var p = path.ToLowerInvariant();
        var name = p.Contains("oculus") || p.Contains("meta") ? "Meta (Oculus)"
                 : p.Contains("steamxr") || p.Contains("steamvr") ? "SteamVR"
                 : p.Contains("virtualdesktop") || p.Contains("vdxr") ? "Virtual Desktop"
                 : p.Contains("mixedreality") || p.Contains("wmr") ? "Windows Mixed Reality"
                 : p.Contains("pimax") ? "Pimax"
                 : p.Contains("varjo") ? "Varjo"
                 : Path.GetFileNameWithoutExtension(path);
        bool meta = LinkPresets.MetaInstalled();
        if (meta && name == "SteamVR")
            list.Add(new(Level.Tip, "OpenXR runtime: SteamVR",
                "If you fly a Quest over Link or Air Link, setting Meta as the OpenXR runtime (Meta Horizon Link app > Settings > General) skips a step and is usually smoother. If you use Steam Link on purpose, keep it."));
        else
            list.Add(new(Level.Good, $"OpenXR runtime: {name}", "DCS will use this for VR. It should match the app your headset connects through."));
    }

    private static void DcsVr(List<Finding> list)
    {
        var file = VrPresets.OptionsFile();
        if (file == null) { list.Add(new(Level.Info, "DCS settings not found yet", "Start DCS once and press OK in Options.")); return; }
        try
        {
            var now = VrPresets.Read(File.ReadAllText(file));
            if (now.GetValueOrDefault("VR.enable") == "true")
                list.Add(new(Level.Good, "VR is on in DCS", "DCS Options > VR > Enable Virtual Reality Headset is ticked."));
            else
                list.Add(new(Level.Tip, "VR is off in DCS",
                    "Tick Enable Virtual Reality Headset in DCS Options > VR, or start DCS with the VR button in the Launcher."));
        }
        catch (Exception) { }
    }

    private static void GameCapture(List<Finding> list)
    {
        bool dvr = false;
        try
        {
            using var a = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore");
            using var b = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\GameDVR");
            dvr = a?.GetValue("GameDVR_Enabled") is int x && x == 1 || b?.GetValue("AppCaptureEnabled") is int y && y == 1;
        }
        catch (Exception) { }
        list.Add(dvr
            ? new(Level.Tip, "Xbox Game Bar recording is on",
                "Background recording can cost frames in VR. Turn it off in Windows Settings > Gaming > Captures (Record what happened).")
            : new(Level.Good, "Xbox Game Bar recording is off", "Nothing recording in the background."));
    }

    private static void PowerPlan(List<Finding> list)
    {
        string? guid = null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes");
            guid = (key?.GetValue("ActivePowerScheme") as string)?.ToLowerInvariant();
        }
        catch (Exception) { }
        if (guid == "a1841308-3541-4fab-bc81-f71556f20b4a")
            list.Add(new(Level.Tip, "Power plan: Power saver", "Power saver slows the processor down. Pick Balanced or High performance in Control Panel > Power Options."));
        else if (guid != null)
            list.Add(new(Level.Good, "Power plan is fine", "Your power plan doesn't hold the processor back."));
    }

    private static void Layers(List<Finding> list)
    {
        var (qv, qvOn) = QuadViews.State();
        if (qv)
            list.Add(qvOn
                ? new(Level.Info, "Quad Views Foveated is on", "Sharp centre, lighter edges. Pick a size in the Quad Views box.")
                : new(Level.Info, "Quad Views Foveated is installed but switched off", "Turn it back on in its own settings app if you want the boost."));

        bool toolkit = false;
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(@"SOFTWARE\Khronos\OpenXR\1\ApiLayers\Implicit");
            toolkit = key?.GetValueNames().Any(n => n.Contains("XR_APILAYER_MBUCCHIA_toolkit", StringComparison.OrdinalIgnoreCase)
                                                    && key.GetValue(n) is int v && v == 0) == true;
        }
        catch (Exception) { }
        if (toolkit)
            list.Add(new(Level.Info, "OpenXR Toolkit is on",
                "It's no longer being updated. If DCS VR crashes or looks odd after an update, try switching it off in its companion app to rule it out."));
    }
}
