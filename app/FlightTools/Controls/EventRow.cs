using System.Windows.Media;
using FlightTools.Logbook;

namespace FlightTools.Controls;

// One line of the flight timeline: a time, a colour-coded marker and the words.
public sealed class EventRow
{
    private static readonly Brush Green = Solid(0x2E, 0x8B, 0x57);
    private static readonly Brush Blue = Solid(0x2F, 0x5F, 0xA8);
    private static readonly Brush Amber = Solid(0xD0, 0x8A, 0x10);
    private static readonly Brush Red = Solid(0xB3, 0x1B, 0x33);
    private static readonly Brush DarkRed = Solid(0x6E, 0x0F, 0x1E);
    private static readonly Brush Grey = Solid(0x6A, 0x6A, 0x6A);
    private static readonly Brush Light = Solid(0xF2, 0xF2, 0xF2);

    public string Time { get; init; } = "";
    public string Text { get; init; } = "";
    public Brush Dot { get; init; } = Grey;
    public string Badge { get; init; } = "";
    public Brush BadgeBrush { get; init; } = Grey;
    public bool HasBadge => Badge.Length > 0;

    private static Brush Solid(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }

    public static EventRow From(Sortie s, SortieEvent e)
    {
        var rel = TimeSpan.FromSeconds(Math.Max(0, e.T - s.StartT));
        var time = $"{(int)rel.TotalMinutes:00}:{rel.Seconds:00}";

        switch (e.Kind)
        {
            case EventKind.Takeoff:
            case EventKind.Landing:
            {
                // The grade drives the colour. Older sorties kept the landing grade in brackets at the end of the text.
                var text = e.Text.Replace("Landing: ", "");
                var grade = e.Grade ?? "";
                if (grade.Length == 0 && text.EndsWith(')') && text.LastIndexOf('(') is int open and >= 0)
                {
                    grade = text[(open + 1)..^1];
                    text = text[..open].Trim();
                }
                var brush = grade switch
                {
                    Grades.Perfect or Grades.Ok or "smooth" or "good" => Green,
                    Grades.Fair or "firm" => Amber,
                    Grades.NoGrade or Grades.Cut or "hard" => Red,
                    _ => Blue,
                };
                var badge = e.Kind == EventKind.Takeoff ? "TAKEOFF" : "LANDING";
                return new EventRow { Time = time, Text = grade.Length > 0 ? $"{grade.ToUpperInvariant()}: {text}" : text, Dot = brush, Badge = badge, BadgeBrush = brush };
            }
            case EventKind.Kill:
                return new EventRow { Time = time, Text = e.Text, Dot = Red, Badge = e.Name == "air" ? "A-A KILL" : "A-G KILL", BadgeBrush = Red };
            case EventKind.Crash:
                return new EventRow { Time = time, Text = e.Text, Dot = DarkRed, Badge = "CRASH", BadgeBrush = DarkRed };
            default:
                return new EventRow { Time = time, Text = e.Text, Dot = Light };
        }
    }
}
