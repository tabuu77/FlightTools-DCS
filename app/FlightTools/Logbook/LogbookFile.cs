using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlightTools.Logbook;

// Export and import of the whole logbook.
//   .json  every sortie with all its events, wrapped with a format name and version. Flight Tools imports it again,
//          and any program that reads JSON can read it.
//   .csv   one row per sortie with the summary columns, for Excel, Google Sheets and the like. Export only.
//
// Import never trusts the file: it caps the size, checks the format name, gives any sortie with an odd id a new one
// (the id becomes part of a file name), and only ever adds sorties. It never overwrites or deletes anything.
public static class LogbookFile
{
    public const string FormatName = "FlightTools.Logbook";
    public const int FormatVersion = 1;
    private const long MaxImportBytes = 200L * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly Regex SafeId = new("^[A-Za-z0-9]{1,32}$");

    public sealed class Export
    {
        public string Format { get; set; } = FormatName;
        public int Version { get; set; } = FormatVersion;
        public DateTime Exported { get; set; }
        public int Count { get; set; }
        public List<Sortie> Sorties { get; set; } = new();
    }

    public static void ExportJson(string path, IReadOnlyList<Sortie> sorties)
    {
        var doc = new Export { Exported = DateTime.Now, Count = sorties.Count, Sorties = sorties.ToList() };
        WriteAtomically(path, JsonSerializer.Serialize(doc, Json));
    }

    public static void ExportCsv(string path, IReadOnlyList<Sortie> sorties)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("Date,Aircraft,Mission,Map,Pilot,FlightTime,FlightMinutes,AirKills,GroundKills,Takeoffs,TakeoffGrades,Landings,LandingGrades,Crashed,Starred,Id");
        foreach (var s in sorties)
        {
            var cells = new[]
            {
                s.StartedAt.ToString("yyyy-MM-dd HH:mm:ss", inv),
                s.AircraftName,
                s.MissionText,
                s.MapText,
                s.Pilot ?? "",
                Format.Duration(s.DurationSec),
                (s.DurationSec / 60.0).ToString("0.0", inv),
                s.AirKills.ToString(inv),
                s.GroundKills.ToString(inv),
                s.Takeoffs.ToString(inv),
                string.Join("; ", s.TakeoffGrades),
                s.Landings.ToString(inv),
                string.Join("; ", s.LandingGrades),
                s.Crashed ? "yes" : "no",
                s.Important ? "yes" : "no",
                s.Id,
            };
            sb.AppendLine(string.Join(",", cells.Select(Cell)));
        }
        // UTF-8 with a byte-order mark so Excel shows names with accents correctly.
        WriteAtomically(path, sb.ToString(), new UTF8Encoding(true));
    }

    // Quotes a CSV cell when needed. A leading = + - @ is prefixed with ' so a spreadsheet never runs it as a formula.
    private static string Cell(string v)
    {
        if (v.Length > 0 && "=+-@\t\r".Contains(v[0]) && !double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            v = "'" + v;
        return v.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }

    public static (List<Sortie> Added, int Skipped) Import(string path, Store store, ISet<string> existingIds)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxImportBytes) throw new InvalidDataException("the file is too large to be a logbook.");

        Export? doc;
        try { doc = JsonSerializer.Deserialize<Export>(File.ReadAllText(path), Json); }
        catch (JsonException) { throw new InvalidDataException("it is not a Flight Tools logbook file."); }
        if (doc == null || doc.Format != FormatName || doc.Sorties == null)
            throw new InvalidDataException("it is not a Flight Tools logbook file.");
        if (doc.Version > FormatVersion)
            throw new InvalidDataException("it was made by a newer Flight Tools. Update Flight Tools, then try again.");

        var added = new List<Sortie>();
        int skipped = 0;
        foreach (var s in doc.Sorties)
        {
            if (s == null) continue;
            if (!SafeId.IsMatch(s.Id ?? "")) s.Id = Guid.NewGuid().ToString("N")[..8];
            if (!existingIds.Add(s.Id!)) { skipped++; continue; }
            s.Events ??= new();
            s.TakeoffGrades ??= new();
            s.LandingGrades ??= new();
            store.Update(s);
            added.Add(s);
        }
        return (added, skipped);
    }

    private static void WriteAtomically(string path, string text, Encoding? encoding = null)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text, encoding ?? new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }
}
