using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace FlightTools.Controls;

// A small 240 degree dial: a dark track, a coloured arc for the current value and the number in the middle.
public sealed class ArcGauge : FrameworkElement
{
    private static readonly Pen TrackPen = MakePen(Color.FromRgb(0x85, 0x85, 0x85), 9);
    private static readonly Pen ValuePen = MakePen(Color.FromRgb(0x2F, 0x5F, 0xA8), 9);
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface Regular = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private double _value;
    private string _text = "-";

    public double Maximum { get; set; } = 100;
    public string Caption { get; set; } = "";

    public void Set(double value, string text)
    {
        _value = value;
        _text = text;
        InvalidateVisual();
    }

    private static Pen MakePen(Color c, double thickness)
    {
        var p = new Pen(new SolidColorBrush(c), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }

    private static Point OnCircle(Point c, double r, double degrees)
    {
        double a = degrees * Math.PI / 180;
        return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
    }

    private static Geometry Arc(Point c, double r, double startDeg, double sweepDeg)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(OnCircle(c, r, startDeg), false, false);
            ctx.ArcTo(OnCircle(c, r, startDeg + sweepDeg), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 20 || h < 20) return;

        var center = new Point(w / 2, h * 0.52);
        double r = Math.Min(w / 2, h * 0.52) - 8;
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.DrawGeometry(null, TrackPen, Arc(center, r, 150, 240));

        double f = Maximum <= 0 ? 0 : Math.Clamp(_value / Maximum, 0, 1);
        if (f > 0.005) dc.DrawGeometry(null, ValuePen, Arc(center, r, 150, 240 * f));

        var num = new FormattedText(_text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Bold, 22, Brushes.Black, dip);
        dc.DrawText(num, new Point(center.X - num.Width / 2, center.Y - num.Height / 2 - 4));

        var cap = new FormattedText(Caption, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Regular, 11, new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)), dip);
        dc.DrawText(cap, new Point(center.X - cap.Width / 2, center.Y + r * 0.62));
    }
}
