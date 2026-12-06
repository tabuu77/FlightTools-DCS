using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace FlightTools.Controls;

// One reading from a saved performance log, drawn over the whole recording, with a cursor line for replay.
// Long logs are thinned to the chart's width (the highest value in each pixel is kept, so spikes never vanish).
// Click or drag on the chart to move the cursor.
public sealed class TimelineChart : FrameworkElement
{
    private double?[] _values = Array.Empty<double?>();
    private double _top = 100;
    private int _cursor = -1;

    public string Title { get; set; } = "";
    public string Unit { get; set; } = "";
    public Color Stroke { get; set; } = Color.FromRgb(0x2F, 0x5F, 0xA8);

    /// <summary>Raised when the user clicks or drags: the sample index under the mouse.</summary>
    public event Action<int>? Seek;

    public void SetData(double?[] values, double fixedTop = 0)
    {
        _values = values;
        double max = values.Where(v => v.HasValue).Select(v => v!.Value).DefaultIfEmpty(0).Max();
        _top = fixedTop > 0 ? Math.Max(fixedTop, max) : Math.Max(1, max * 1.1);
        InvalidateVisual();
    }

    public int Position
    {
        get => _cursor;
        set { if (_cursor != value) { _cursor = value; InvalidateVisual(); } }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Jump(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Jump(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    private void Jump(MouseEventArgs e)
    {
        if (_values.Length < 2 || ActualWidth < 10) return;
        double x = Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1);
        Seek?.Invoke((int)Math.Round(x * (_values.Length - 1)));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 20 || h < 20) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // so clicks land anywhere on the chart

        var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)), 1);
        foreach (var f in new[] { 0.25, 0.5, 0.75 })
            dc.DrawLine(grid, new Point(0, h * f), new Point(w, h * f));
        dc.DrawLine(new Pen(Brushes.Black, 1), new Point(0, h - 0.5), new Point(w, h - 0.5));

        var label = $"{Title}   (top {Fmt(_top)} {Unit})";
        dc.DrawText(Text(label, 11, Brushes.Black, FontWeights.SemiBold), new Point(4, 2));

        int n = _values.Length;
        if (n >= 2)
        {
            int buckets = Math.Max(2, Math.Min(n, (int)w));
            var line = new StreamGeometry();
            using (var ctx = line.Open())
            {
                bool open = false;
                for (int b = 0; b < buckets; b++)
                {
                    int from = (int)((long)b * n / buckets), to = Math.Max(from + 1, (int)((long)(b + 1) * n / buckets));
                    double? peak = null;
                    for (int i = from; i < to && i < n; i++)
                        if (_values[i] is double v && (peak == null || v > peak)) peak = v;
                    if (peak is not double p) { open = false; continue; }   // a gap (for example no DCS frames)
                    var pt = new Point(w * b / (buckets - 1), h - Math.Clamp(p / _top, 0, 1) * (h - 18) - 1);
                    if (!open) { ctx.BeginFigure(pt, false, false); open = true; }
                    else ctx.LineTo(pt, true, false);
                }
            }
            line.Freeze();
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Stroke), 1.4) { LineJoin = PenLineJoin.Round }, line);
        }

        if (_cursor >= 0 && _cursor < n && n > 1)
        {
            double x = w * _cursor / (n - 1);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0x6A, 0x14)), 1.5), new Point(x, 0), new Point(x, h));
            var value = _values[_cursor] is double v ? $"{Fmt(v)} {Unit}" : "-";
            var t = Text(value, 11, Brushes.Black, FontWeights.Bold);
            double tx = x + 5 + t.Width > w ? x - 5 - t.Width : x + 5;
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xC0, 0xE6, 0xE6, 0xE6)), null, new Rect(tx - 2, 16, t.Width + 4, t.Height));
            dc.DrawText(t, new Point(tx, 16));
        }
    }

    public static string Fmt(double v) => v >= 100 ? v.ToString("0", CultureInfo.CurrentCulture) : v.ToString("0.#", CultureInfo.CurrentCulture);

    private FormattedText Text(string s, double size, Brush brush, FontWeight weight) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
