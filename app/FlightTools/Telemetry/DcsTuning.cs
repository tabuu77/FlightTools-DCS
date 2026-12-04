using System.Diagnostics;
using System.IO;

namespace FlightTools.Telemetry;

// CPU presets for the running DCS process: its priority and which processor threads it may run on.
// Each preset is a toggle: click to apply it, click the lit one again to put DCS back to Windows' normal settings.
// The last one you clicked on is remembered and put back on each time DCS starts (while Flight Tools is open);
// turning it off forgets it. Changes last until DCS closes.
// Never uses Realtime priority (it can starve Windows itself) and needs no administrator rights.
public sealed record DcsPreset(string Name, string Description, ProcessPriorityClass Priority, ulong Mask);

public static class DcsTuning
{
    private static int Threads => Math.Min(Environment.ProcessorCount, 64);
    private static ulong AllThreads => Threads >= 64 ? ulong.MaxValue : (1UL << Threads) - 1;

    // What a fresh DCS start gets, and what turning a preset off returns to.
    public static DcsPreset Default => new("Windows default", "Normal priority, every thread.", ProcessPriorityClass.Normal, AllThreads);

    public static IReadOnlyList<DcsPreset> Presets()
    {
        int n = Threads;
        ulong all = AllThreads;
        var list = new List<DcsPreset>
        {
            new("High priority", "DCS goes ahead of background programs, on every thread. Click again to turn off.", ProcessPriorityClass.High, all),
        };
        if (n >= 4)
        {
            // Threads 0 and 1 (the first core) carry most of Windows' own interrupts.
            list.Add(new("Skip first core", $"High priority, threads 2-{n - 1}. Leaves core 0 to Windows. Click again to turn off.", ProcessPriorityClass.High, all & ~3UL));
        }
        if (n >= 16 && n % 2 == 0 && TwoChiplets())
        {
            // On a two-chiplet Ryzen (the 7900X is threads 0-11 and 12-23) keeping DCS on one chiplet avoids
            // the slower hops between them. Half the threads, but DCS leans on only a few heavy ones.
            int half = n / 2;
            list.Add(new("First chiplet", $"High priority, threads 0-{half - 1} only. Keeps DCS on one chiplet. Click again to turn off.", ProcessPriorityClass.High, (1UL << half) - 1));
        }
        return list;
    }

    // Desktop Ryzen 9 and Threadripper chips are built from two or more core chiplets, with the threads split evenly
    // between them, so "first chiplet" is the first half. Other CPUs (Ryzen 5/7, X3D single-chiplet parts, Intel) do
    // not have that split, so the preset is not offered there.
    private static bool TwoChiplets()
    {
        var name = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")
            ?.GetValue("ProcessorNameString") as string ?? "";
        // Laptop Ryzen 9 chips ending in H, HS or U are one piece of silicon, so they are left out (HX ones are not).
        return name.Contains("AMD", StringComparison.OrdinalIgnoreCase)
            && (name.Contains("Ryzen 9", StringComparison.OrdinalIgnoreCase) || name.Contains("Threadripper", StringComparison.OrdinalIgnoreCase))
            && !System.Text.RegularExpressions.Regex.IsMatch(name, @"\d{3,4}(HS|H|U)\b");
    }

    // Which preset DCS is running with right now, read from DCS itself: null when DCS is not running or it has
    // Windows' normal settings (or something set by another tool), so the lights always tell the truth.
    public static string? Current()
    {
        try
        {
            using var p = Process.GetProcessesByName("DCS").FirstOrDefault();
            if (p == null) return null;
            var priority = p.PriorityClass;
            var mask = (ulong)(long)p.ProcessorAffinity;
            return Presets().FirstOrDefault(x => x.Priority == priority && x.Mask == mask)?.Name;
        }
        catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------- remembered preset
    private static string SavedFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "cpu-preset.txt");

    // The name of the last preset turned on, or null after it was turned off.
    public static string? Saved
    {
        get { try { var s = File.ReadAllText(SavedFile).Trim(); return s == "" ? null : s; } catch (Exception) { return null; } }
        private set
        {
            try
            {
                if (value == null) { if (File.Exists(SavedFile)) File.Delete(SavedFile); }
                else { Directory.CreateDirectory(Path.GetDirectoryName(SavedFile)!); File.WriteAllText(SavedFile, value); }
            }
            catch (Exception) { }
        }
    }

    private static System.Threading.Timer? _watch;
    private static int _handledPid;

    // Watches for DCS starting and puts the remembered preset on it once, about 10 s after it starts. Called once at
    // app start. A DCS that is already running when Flight Tools opens gets it too.
    public static void StartAutoApply() => _watch ??= new System.Threading.Timer(_ => AutoApply(), null, 3000, 5000);

    private static void AutoApply()
    {
        try
        {
            var name = Saved;
            if (name == null) return;
            using var p = Process.GetProcessesByName("DCS").FirstOrDefault();
            if (p == null || p.Id == _handledPid) return;
            if ((DateTime.Now - p.StartTime).TotalSeconds < 10) return;
            _handledPid = p.Id;
            var preset = Presets().FirstOrDefault(x => x.Name == name);
            if (preset != null) Set(p, preset);
        }
        catch (Exception) { }
    }

    private static void Set(Process p, DcsPreset preset)
    {
        p.PriorityClass = preset.Priority;
        p.ProcessorAffinity = (IntPtr)(long)preset.Mask;
    }

    // Applies a preset to the running DCS (a click on the page) and remembers it for the next start. Returns a
    // sentence for the page saying what happened.
    public static string Apply(DcsPreset preset)
    {
        try
        {
            using var p = Process.GetProcessesByName("DCS").FirstOrDefault();
            if (p == null) return "DCS is not running. Start DCS first; the presets light up when it is.";
            Set(p, preset);
            _handledPid = p.Id;
            Saved = preset == Default ? null : preset.Name;
            return preset == Default
                ? "Turned off: DCS is back to Windows' normal priority on every thread, and it won't come back on next start."
                : $"Applied \"{preset.Name}\" to DCS. It comes back on by itself each time DCS starts. Click it again to turn it off.";
        }
        catch (Exception ex)
        {
            return $"Could not change DCS: {ex.Message}";
        }
    }
}
