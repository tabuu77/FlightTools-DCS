using System.Windows;
using System.Windows.Media;

namespace FlightTools.Controls;

// One vertical bar per logical processor, split into two groups (a Ryzen 9 has two chiplets), so a lopsided load shows up.
public sealed class CoreBars : FrameworkElement
{
    private double[] _values = Array.Empty<double>();

    private static readonly Brush Track = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)));
    private static readonly Brush Low = Freeze(new SolidColorBrush(Color.FromRgb(0x2F, 0x5F, 0xA8)));
    private static readonly Brush Mid = Freeze(new SolidColorBrush(Color.FromRgb(0xD0, 0x8A, 0x10)));
    private static readonly Brush High = Freeze(new SolidColorBrush(Color.FromRgb(0xB3, 0x1B, 0x33)));
    private static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static Brush Freeze(Brush b) { b.Freeze(); return b; }

    public void Set(double[] values)
    {
        _values = values;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        int n = _values.Length;
        double w = ActualWidth, h = ActualHeight;
        if (n == 0 || w < 40 || h < 40) return;

        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        const double labelH = 16, groupGap = 18;
        bool split = n >= 8 && n % 2 == 0;
        double usableW = w - (split ? groupGap : 0);
        double slot = usableW / n;
        double barW = Math.Max(4, slot - 4);
        double barH = h - labelH;

        for (int i = 0; i < n; i++)
        {
            double x = i * slot + 2 + (split && i >= n / 2 ? groupGap : 0);
            double v = Math.Clamp(_values[i], 0, 100);

            dc.DrawRoundedRectangle(Track, null, new Rect(x, 0, barW, barH), 2, 2);
            double fill = barH * v / 100;
            if (fill > 0.5)
                dc.DrawRoundedRectangle(v >= 85 ? High : v >= 55 ? Mid : Low, null, new Rect(x, barH - fill, barW, fill), 2, 2);

            if (n <= 32 && (i % 2 == 0 || n <= 16))
            {
                var t = new FormattedText(i.ToString(), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, 9, Brushes.Black, dip);
                dc.DrawText(t, new Point(x + barW / 2 - t.Width / 2, barH + 2));
            }
        }
    }
}
