using System.IO;
using System.Media;

namespace FlightTools.Logbook;

// The logbook's on/off key. Off means nothing is recorded: packets still drive the live gauges, but no sortie is
// started or saved. The position is remembered between runs (a small marker file exists while logging is off).
public static class LogSwitch
{
    private static string OffFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "logging-off.txt");

    public static bool Enabled
    {
        get => !File.Exists(OffFile);
        set
        {
            try
            {
                if (value) { if (File.Exists(OffFile)) File.Delete(OffFile); }
                else { Directory.CreateDirectory(Path.GetDirectoryName(OffFile)!); File.WriteAllText(OffFile, DateTime.Now.ToString("s")); }
            }
            catch (Exception) { }
        }
    }

    // ---------------------------------------------------------------- switch sounds (short clips built into the exe)

    private static readonly SoundPlayer? On = Load("switch-on.wav");
    private static readonly SoundPlayer? Off = Load("switch-off.wav");

    public static void PlayOn() => Play(On);
    public static void PlayOff() => Play(Off);

    private static SoundPlayer? Load(string name)
    {
        var clip = typeof(LogSwitch).Assembly.GetManifestResourceStream(name);
        return clip == null ? null : new SoundPlayer(clip);
    }

    private static void Play(SoundPlayer? sound)
    {
        try { sound?.Play(); }     // plays in the background; no sound device is fine
        catch (Exception) { }
    }
}
