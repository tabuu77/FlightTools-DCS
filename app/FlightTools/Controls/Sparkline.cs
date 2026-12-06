using System.Windows;
using System.Windows.Media;

namespace FlightTools.Controls;

// A small history chart: the last minute of a reading as a filled line. 0 to Maximum, or scaled to the
// biggest value shown (never below Maximum) when AutoScale is on, for readings with no fixed top like MB/s.
public sealed class Sparkline : FrameworkElement
{
    private readonly Queue<double> _values = new();

    public int Capacity { get; set; } = 60;
    public double Maximum { get; set; } = 100;
    public Color Stroke { get; set; } = Color.FromRgb(0x2F, 0x5F, 0xA8);
    public bool AutoScale { get; set; }

    /// <summary>The value at the top of the chart right now.</summary>
    public double Top => AutoScale && _values.Count > 0 ? Math.Max(Maximum, _values.Max() * 1.15) : Maximum;

    public void Add(double value)
    {
        _values.Enqueue(value);
        while (_values.Count > Capacity) _values.Dequeue();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;

        var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), 1);
        foreach (var f in new[] { 0.25, 0.5, 0.75 })
            dc.DrawLine(grid, new Point(0, h * f), new Point(w, h * f));

        var values = _values.ToArray();
        if (values.Length < 2) return;

        double top = Top;
        double step = w / (Capacity - 1);
        double x0 = w - (values.Length - 1) * step;
        Point At(int i) => new(x0 + i * step, h - Math.Clamp(values[i] / top, 0, 1) * (h - 2) - 1);

        var area = new StreamGeometry();
        using (var ctx = area.Open())
        {
            ctx.BeginFigure(new Point(x0, h), true, true);
            for (int i = 0; i < values.Length; i++) ctx.LineTo(At(i), true, false);
            ctx.LineTo(new Point(x0 + (values.Length - 1) * step, h), true, false);
        }
        area.Freeze();
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x55, Stroke.R, Stroke.G, Stroke.B)), null, area);

        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(At(0), false, false);
            for (int i = 1; i < values.Length; i++) ctx.LineTo(At(i), true, false);
        }
        line.Freeze();
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Stroke), 1.6) { LineJoin = PenLineJoin.Round }, line);
    }
}
