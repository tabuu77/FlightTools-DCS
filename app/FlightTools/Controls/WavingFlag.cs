using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace FlightTools.Controls;

// A US flag drawn in code and rippled with a slow sine wave, so no image files are needed.
// With Text set, the flag is shown through the letters of that text instead of as a rectangle.
public sealed class WavingFlag : FrameworkElement
{
    private static readonly Brush Red = Frozen(Color.FromRgb(0xB3, 0x1B, 0x33));
    private static readonly Brush Blue = Frozen(Color.FromRgb(0x2E, 0x3A, 0x6E));
    private static readonly Brush White = Frozen(Color.FromRgb(0xF4, 0xF4, 0xF4));
    private static readonly Pen Edge = FrozenPen(Color.FromArgb(0x60, 0, 0, 0), 1);
    private static readonly Pen TextEdge = FrozenPen(Color.FromRgb(0, 0, 0), 0.9);
    private static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private double _phase;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(WavingFlag),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = DependencyProperty.Register(
        nameof(FontSize), typeof(double), typeof(WavingFlag),
        new FrameworkPropertyMetadata(30.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

    public WavingFlag()
    {
        _timer.Tick += (_, _) => { _phase += 0.10; InvalidateVisual(); };
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static Pen FrozenPen(Color c, double w) { var p = new Pen(Frozen(c), w); p.Freeze(); return p; }

    private FormattedText? BuildText()
    {
        if (string.IsNullOrEmpty(Text)) return null;
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        return new FormattedText(Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, FontSize, Brushes.Black, dip);
    }

    protected override Size MeasureOverride(Size available)
    {
        var ft = BuildText();
        if (ft != null) return new Size(Math.Ceiling(ft.WidthIncludingTrailingWhitespace) + 2, Math.Ceiling(ft.Height));
        return new(double.IsInfinity(available.Width) ? 96 : available.Width,
                   double.IsInfinity(available.Height) ? 54 : available.Height);
    }

    // Vertical ripple at x. The hoist (left edge) stays almost still, the fly end moves most.
    private double Wave(double x, double w, double h)
    {
        double amp = h * 0.08;
        double along = x / Math.Max(1, w);
        return amp * Math.Sin(along * Math.PI * 2.2 - _phase) * (0.15 + 0.85 * along);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var ft = BuildText();
        if (ft == null)
        {
            DrawFlag(dc, w, h);
            dc.DrawGeometry(null, Edge, Band(0, h, w, h, 32));
            return;
        }

        var letters = ft.BuildGeometry(new Point(1, 0));
        dc.PushClip(letters);
        // Give the ripple a little room above and below so the wave never leaves a letter blank.
        DrawFlag(dc, w, h, -h * 0.1, h * 1.2);
        dc.Pop();
        dc.DrawGeometry(null, TextEdge, letters);
    }

    private void DrawFlag(DrawingContext dc, double w, double h, double top = 0, double? height = null)
    {
        double fh = height ?? h;
        const int segs = 32;
        double stripe = fh / 13;

        for (int i = 0; i < 13; i++)
            dc.DrawGeometry(i % 2 == 0 ? Red : White, null, Band(top + i * stripe, stripe, w, fh, segs));

        double cw = w * 0.40, ch = stripe * 7;
        dc.DrawGeometry(Blue, null, Band(top, ch, cw, fh, segs));

        // 50 stars: 9 rows alternating 6 and 5.
        double sx = cw / 12, sy = ch / 10, r = Math.Min(sx, sy) * 0.42;
        for (int row = 0; row < 9; row++)
        {
            int n = row % 2 == 0 ? 6 : 5;
            for (int c = 0; c < n; c++)
            {
                double x = sx * (1 + 2 * c + row % 2);
                double y = top + sy * (1 + row);
                dc.DrawGeometry(White, null, Star(x, y + Wave(x, w, fh), r));
            }
        }
    }

    private Geometry Band(double top, double height, double width, double flagHeight, int segs)
    {
        var fig = new PathFigure { StartPoint = new Point(0, top + Wave(0, width, flagHeight)), IsClosed = true };
        for (int i = 1; i <= segs; i++)
        {
            double x = width * i / segs;
            fig.Segments.Add(new LineSegment(new Point(x, top + Wave(x, width, flagHeight)), true));
        }
        for (int i = segs; i >= 0; i--)
        {
            double x = width * i / segs;
            fig.Segments.Add(new LineSegment(new Point(x, top + height + Wave(x, width, flagHeight)), true));
        }
        var g = new PathGeometry();
        g.Figures.Add(fig);
        g.Freeze();
        return g;
    }

    private static Geometry Star(double cx, double cy, double r)
    {
        var fig = new PathFigure { IsClosed = true };
        for (int k = 0; k < 10; k++)
        {
            double a = -Math.PI / 2 + k * Math.PI / 5;
            double rr = k % 2 == 0 ? r : r * 0.42;
            var p = new Point(cx + rr * Math.Cos(a), cy + rr * Math.Sin(a));
            if (k == 0) fig.StartPoint = p; else fig.Segments.Add(new LineSegment(p, true));
        }
        var g = new PathGeometry { FillRule = FillRule.Nonzero };
        g.Figures.Add(fig);
        g.Freeze();
        return g;
    }
}
