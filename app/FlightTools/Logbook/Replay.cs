using System.IO;
using System.Text;
using FlightTools.Telemetry;

namespace FlightTools.Logbook;

// Feeds a tools/listen.py capture through the tracker, so sorties can be rebuilt and the detection
// logic tested without flying.
public static class Replay
{
    public static List<Sortie> Import(string path, Store store)
    {
        var fileTime = File.GetLastWriteTime(path);
        var saved = new List<Sortie>();
        var tracker = new SortieTracker(() => fileTime);
        tracker.SortieEnded += s => { if (store.Save(s)) saved.Add(s); };

        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0) continue;
            var p = PacketJson.Parse(Encoding.UTF8.GetBytes(line));
            if (p != null) tracker.Feed(p);
        }
        tracker.Flush();
        return saved;
    }
}
