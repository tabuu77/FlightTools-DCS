using System.IO;
using System.Text.Json;

namespace FlightTools.Logbook;

// One JSON file per sortie under %LOCALAPPDATA%\FlightTools\sorties. Plain files, no database,
// so a pilot can read, back up or delete their own history with Explorer.
public sealed class Store
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Directory { get; }

    public Store(string? directory = null)
    {
        Directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "sorties");
        System.IO.Directory.CreateDirectory(Directory);
    }

    public bool Save(Sortie s)
    {
        if (s.IsTrivial) return false;
        var name = $"{s.StartedAt:yyyyMMdd-HHmmss}-{s.Id}.json";
        var tmp = Path.Combine(Directory, name + ".tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json));
        File.Move(tmp, Path.Combine(Directory, name), overwrite: true);
        return true;
    }

    // Rewrites an existing sortie (for example after it is starred). Unlike Save it never skips a sortie as trivial.
    public void Update(Sortie s)
    {
        var name = $"{s.StartedAt:yyyyMMdd-HHmmss}-{s.Id}.json";
        var tmp = Path.Combine(Directory, name + ".tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json));
        File.Move(tmp, Path.Combine(Directory, name), overwrite: true);
    }

    // "Deleting" moves the file to a sibling folder named "deleted", so a mistake can be undone by moving it back.
    public bool Delete(Sortie s)
    {
        var trash = Path.Combine(Path.GetDirectoryName(Directory.TrimEnd('\\'))!, "deleted");
        System.IO.Directory.CreateDirectory(trash);
        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, $"*-{s.Id}.json"))
        {
            File.Move(file, Path.Combine(trash, Path.GetFileName(file)), overwrite: true);
            return true;
        }
        return false;
    }

    public List<Sortie> LoadAll()
    {
        var list = new List<Sortie>();
        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "*.json"))
        {
            try
            {
                var s = JsonSerializer.Deserialize<Sortie>(File.ReadAllText(file), Json);
                if (s != null) list.Add(s);
            }
            catch (JsonException) { /* skip a damaged file rather than fail to open */ }
        }
        return list.OrderByDescending(s => s.StartedAt).ToList();
    }
}
