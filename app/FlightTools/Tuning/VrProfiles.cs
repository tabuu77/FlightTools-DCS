using System.IO;
using System.Text.Json;

namespace FlightTools.Tuning;

// Named VR profiles: one click sets the DCS preset, the Link preset and the Quad Views size together.
// A profile only stores preset names (null = leave that part as it is). Saved in %LOCALAPPDATA%\FlightTools\vr\profiles.json.
public static class VrProfiles
{
    public sealed record Profile(string Name, string? Dcs, string? Link, string? QuadViews);

    private static string File_ => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "vr", "profiles.json");

    public static List<Profile> Load()
    {
        try
        {
            return File.Exists(File_) ? JsonSerializer.Deserialize<List<Profile>>(File.ReadAllText(File_)) ?? new() : new();
        }
        catch (Exception) { return new(); }
    }

    private static void Save(List<Profile> list)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
    }

    // Saves what is picked right now on the VR page under this name (replaces a profile with the same name).
    public static string SaveCurrent(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return "Type a name for the profile first, for example \"Quest cable\".";
        if (name.Length > 40) name = name[..40];
        var p = new Profile(name, VrPresets.Chosen(), LinkPresets.Chosen(), QuadViews.Chosen());
        if (p.Dcs == null && p.Link == null && p.QuadViews == null)
            return "Pick at least one preset below first. A profile remembers what you picked.";
        try
        {
            var list = Load();
            list.RemoveAll(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            list.Add(p);
            Save(list);
            return $"Saved \"{name}\": {Describe(p)}.";
        }
        catch (Exception ex) { return "Couldn't save the profile: " + ex.Message; }
    }

    public static string Delete(string name)
    {
        try
        {
            var list = Load();
            list.RemoveAll(x => x.Name == name);
            Save(list);
            return $"Deleted \"{name}\". Your settings weren't changed.";
        }
        catch (Exception ex) { return "Couldn't delete the profile: " + ex.Message; }
    }

    // Applies each part the profile has. DCS must be closed for the DCS part.
    public static string Apply(Profile p)
    {
        if (p.Dcs != null && VrPresets.DcsRunning)
            return "Close DCS first. It rewrites its settings when it exits and would undo this.";
        var done = new List<string>();
        var problems = new List<string>();
        void Run(string? name, string what, Func<string, string?> apply)
        {
            if (name == null) return;
            var err = apply(name);
            if (err == null) done.Add(what); else problems.Add(err);
        }
        Run(p.Dcs, "DCS " + p.Dcs, n =>
        {
            var preset = VrPresets.All.FirstOrDefault(x => x.Name == n);
            if (preset == null) return $"DCS preset {n} no longer exists.";
            var msg = VrPresets.Apply(preset);
            return msg.StartsWith(n + " is set", StringComparison.Ordinal) ? null : msg;
        });
        Run(p.Link, "Link " + p.Link, n =>
        {
            var preset = LinkPresets.All.FirstOrDefault(x => x.Name == n);
            if (preset == null) return $"Link preset {n} no longer exists.";
            var msg = LinkPresets.Apply(preset);
            return msg.StartsWith(n + " is set", StringComparison.Ordinal) ? null : msg;
        });
        Run(p.QuadViews, "Quad Views " + p.QuadViews, n =>
        {
            var preset = QuadViews.All.FirstOrDefault(x => x.Name == n);
            if (preset == null) return $"Quad Views size {n} no longer exists.";
            var msg = QuadViews.Apply(preset);
            return msg.StartsWith(n + " is set", StringComparison.Ordinal) ? null : msg;
        });
        var text = done.Count > 0 ? $"\"{p.Name}\" is on: {string.Join(", ", done)}." : "";
        if (problems.Count > 0) text += (text.Length > 0 ? " " : "") + string.Join(" ", problems);
        return text;
    }

    public static string Describe(Profile p)
    {
        var parts = new List<string>();
        if (p.Dcs != null) parts.Add("DCS " + p.Dcs);
        if (p.Link != null) parts.Add("Link " + p.Link);
        if (p.QuadViews != null) parts.Add("Quad Views " + p.QuadViews);
        return string.Join(", ", parts);
    }
}
