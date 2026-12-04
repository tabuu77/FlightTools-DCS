using System.IO;
using System.Reflection;

namespace FlightTools.Kneeboard;

// Kneeboard packs that ship inside FlightTools.exe and can be put into DCS's kneeboard folder.
//
// DCS shows every image in Saved Games\DCS\Kneeboard\<aircraft type>\ on that aircraft's kneeboard. Installing a pack
// copies its pages there; removing it deletes only those page files (by name), nothing else in the folder.
//
// Safety rules this file follows:
//   * Only Saved Games\DCS\Kneeboard\<aircraft>\ is changed. Nothing is downloaded; the pages come from inside the exe.
//   * File names are fixed in code, so no path from outside can steer where a file is written.
public sealed record KneeboardPack(
    string Id,              // resource folder name
    string Name,
    string Aircraft,        // display name
    string AircraftFolder,  // DCS unit type = kneeboard folder name
    string Description,
    string[] Pages);        // file names, in kneeboard order

public enum PackState { NotInstalled, Installed, Outdated }

public static class KneeboardPacks
{
    public static readonly KneeboardPack[] All =
    {
        new("AH-64D_Waypoints", "Apache: Waypoints", "AH-64D Apache", "AH-64D_BLK_II",
            "6 pages: typing points on the Keyboard Unit (with a clear MGRS walkthrough), dropping points on the map, " +
            "fly-over and TADS stores, editing and deleting, flying direct, and adding or removing route points. " +
            "Checked against the official DCS AH-64D Flight Manual.",
            Enumerable.Range(1, 6).Select(i => $"AH64D_Waypoints_{i:00}.png").ToArray()),
    };

    private static string Folder(string dcsDir, KneeboardPack p) => Path.Combine(dcsDir, "Kneeboard", p.AircraftFolder);

    public static byte[] Page(KneeboardPack p, string file)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Kneeboard.{p.Id}.{file}")
                      ?? throw new InvalidOperationException($"{file} is missing from FlightTools.exe");
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    public static PackState StateOf(string dcsDir, KneeboardPack p)
    {
        int present = 0;
        bool same = true;
        foreach (var f in p.Pages)
        {
            var path = Path.Combine(Folder(dcsDir, p), f);
            if (!File.Exists(path)) { same = false; continue; }
            present++;
            try { if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(Page(p, f))) same = false; }
            catch (Exception) { same = false; }
        }
        if (present == 0) return PackState.NotInstalled;
        return same ? PackState.Installed : PackState.Outdated;
    }

    public static string Install(string dcsDir, KneeboardPack p)
    {
        try
        {
            var dir = Folder(dcsDir, p);
            Directory.CreateDirectory(dir);
            foreach (var f in p.Pages) File.WriteAllBytes(Path.Combine(dir, f), Page(p, f));
            return $"\"{p.Name}\" is on the {p.Aircraft} kneeboard ({p.Pages.Length} pages in Kneeboard\\{p.AircraftFolder}). " +
                   "DCS loads kneeboard pages when a mission starts.";
        }
        catch (Exception ex) { return $"Could not install \"{p.Name}\": {ex.Message}"; }
    }

    public static string Remove(string dcsDir, KneeboardPack p)
    {
        try
        {
            var dir = Folder(dcsDir, p);
            int n = 0;
            foreach (var f in p.Pages)
            {
                var path = Path.Combine(dir, f);
                if (File.Exists(path)) { File.Delete(path); n++; }
            }
            return n == 0 ? $"\"{p.Name}\" was not installed." : $"Removed \"{p.Name}\" ({n} pages) from the {p.Aircraft} kneeboard.";
        }
        catch (Exception ex) { return $"Could not remove \"{p.Name}\": {ex.Message}"; }
    }

    public static string FolderPath(string dcsDir, KneeboardPack p) => Folder(dcsDir, p);
}
