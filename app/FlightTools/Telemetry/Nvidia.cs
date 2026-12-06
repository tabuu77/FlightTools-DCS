using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace FlightTools.Telemetry;

// Asks NVIDIA's own nvidia-smi tool (installed with the driver in System32) for graphics card readings.
// Read-only; returns null when there is no NVIDIA card, the tool is missing or it does not answer in time.
internal static class Nvidia
{
    public static string[]? Query(string fields)
    {
        try
        {
            var exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (!File.Exists(exe)) return null;
            var psi = new ProcessStartInfo(exe, $"--query-gpu={fields} --format=csv,noheader,nounits")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            using var proc = Process.Start(psi);
            if (proc == null) return null;
            var line = proc.StandardOutput.ReadLine();
            if (!proc.WaitForExit(3000)) { try { proc.Kill(); } catch (Exception) { } return null; }
            if (line == null) return null;
            var f = line.Split(',').Select(x => x.Trim()).ToArray();
            return f.Length == fields.Split(',').Length ? f : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>A number from nvidia-smi, or 0 for "[N/A]" and other text.</summary>
    public static double Num(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
