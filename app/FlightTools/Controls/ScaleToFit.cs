using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FlightTools.Controls;

// Holds a page so nothing is ever cut off when the window gets small. Above the comfortable size (DesignWidth x
// DesignHeight) the page simply fills the space and its panels stretch. Below it, the page is laid out at the
// comfortable size and shrunk as a whole (text, buttons and graphs together), so everything stays visible.
public sealed class ScaleToFit : Decorator
{
    public double DesignWidth { get; set; } = 1300;
    public double DesignHeight { get; set; } = 760;

    private double _scale = 1;

    private Size LayoutSize(Size available) => new(
        double.IsInfinity(available.Width) ? DesignWidth : Math.Max(available.Width, DesignWidth),
        double.IsInfinity(available.Height) ? DesignHeight : Math.Max(available.Height, DesignHeight));

    protected override Size MeasureOverride(Size available)
    {
        if (Child == null) return new Size();
        var layout = LayoutSize(available);
        Child.Measure(layout);
        _scale = Math.Min(
            double.IsInfinity(available.Width) ? 1 : available.Width / layout.Width,
            double.IsInfinity(available.Height) ? 1 : available.Height / layout.Height);
        _scale = Math.Clamp(_scale, 0.4, 1);
        return new Size(layout.Width * _scale, layout.Height * _scale);
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (Child == null) return final;
        var layout = LayoutSize(final);
        _scale = Math.Clamp(Math.Min(final.Width / layout.Width, final.Height / layout.Height), 0.4, 1);
        Child.RenderTransform = _scale < 1 ? new ScaleTransform(_scale, _scale) : Transform.Identity;
        Child.Arrange(new Rect(layout));
        return final;
    }
}
