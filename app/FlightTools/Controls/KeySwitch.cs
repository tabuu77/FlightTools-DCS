using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FlightTools.Controls;

// A machinery-style key switch drawn in code: a brushed metal plate with a raised, extruded lock cylinder and a key
// in it. Straight up = OFF, turned to the right = ON. Clicking turns the key (animated) and raises Toggled.
public sealed class KeySwitch : FrameworkElement
{
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(
        nameof(IsOn), typeof(bool), typeof(KeySwitch), new PropertyMetadata(false, (d, e) => ((KeySwitch)d).TurnTo((bool)e.NewValue)));

    // Key angle in degrees: 0 = up (off), 90 = right (on). Animated between the two.
    private static readonly DependencyProperty AngleProperty = DependencyProperty.Register(
        "Angle", typeof(double), typeof(KeySwitch), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool IsOn { get => (bool)GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    private double Angle => (double)GetValue(AngleProperty);

    public event Action<bool>? Toggled;

    public KeySwitch()
    {
        Width = 54; Height = 54;
        Cursor = Cursors.Hand;
        Focusable = true;
    }

    // Sets the position without animation (for the remembered state at start-up).
    public void SetInstant(bool on)
    {
        BeginAnimation(AngleProperty, null);
        SetValue(AngleProperty, on ? 90.0 : 0.0);
        SetCurrentValue(IsOnProperty, on);
    }

    private void TurnTo(bool on)
    {
        var anim = new DoubleAnimation(on ? 90 : 0, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut },   // a small overshoot as it seats
        };
        BeginAnimation(AngleProperty, anim);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        IsOn = !IsOn;
        Toggled?.Invoke(IsOn);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Space or Key.Enter) { IsOn = !IsOn; Toggled?.Invoke(IsOn); e.Handled = true; }
    }

    private static Brush Lin(Point a, Point b, params (Color c, double o)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = a, EndPoint = b };
        foreach (var (c, o) in stops) g.GradientStops.Add(new GradientStop(c, o));
        g.Freeze();
        return g;
    }

    private static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        var center = new Point(w / 2, h / 2);

        // Plate: brushed steel with a dark edge and four screws.
        var plate = new Rect(1, 1, w - 2, h - 2);
        dc.DrawRoundedRectangle(Lin(new Point(0, 0), new Point(1, 1), (C(0xE4E4E4), 0), (C(0xB8B8B8), 0.45), (C(0x8E8E8E), 1)),
            new Pen(new SolidColorBrush(C(0x2A2A2A)), 1.2), plate, 5, 5);
        foreach (var (sx, sy) in new[] { (6.0, 6.0), (w - 6, 6.0), (6.0, h - 6), (w - 6, h - 6) })
        {
            dc.DrawEllipse(Lin(new Point(0, 0), new Point(1, 1), (C(0xF0F0F0), 0), (C(0x6A6A6A), 1)), new Pen(new SolidColorBrush(C(0x444444)), 0.6), new Point(sx, sy), 2.2, 2.2);
            dc.DrawLine(new Pen(new SolidColorBrush(C(0x4A4A4A)), 0.7), new Point(sx - 1.4, sy + 1.4), new Point(sx + 1.4, sy - 1.4));
        }

        // Position marks: OFF at twelve o'clock, ON at three o'clock (the lit one glows green).
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var offColor = IsOn ? C(0x3A3A3A) : C(0x101010);
        var onColor = IsOn ? C(0x0B7A2A) : C(0x3A3A3A);
        var off = new FormattedText("OFF", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 6.5, new SolidColorBrush(offColor), dpi);
        var on = new FormattedText("ON", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 6.5, new SolidColorBrush(onColor), dpi);
        dc.DrawText(off, new Point(center.X - off.Width / 2, 2.5));
        dc.DrawText(on, new Point(w - on.Width - 2.5, center.Y - on.Height / 2));

        // Extruded cylinder: a shadow, the outer barrel (lit from the top left), a bevel ring and the darker face.
        double r = 15.5;
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), null, new Point(center.X + 1.6, center.Y + 2.0), r + 0.6, r + 0.6);
        dc.DrawEllipse(Lin(new Point(0.15, 0), new Point(0.85, 1), (C(0xF7F7F7), 0), (C(0xA9A9A9), 0.5), (C(0x5C5C5C), 1)),
            new Pen(new SolidColorBrush(C(0x303030)), 1), center, r, r);
        dc.DrawEllipse(Lin(new Point(0.85, 1), new Point(0.15, 0), (C(0xE0E0E0), 0), (C(0x7A7A7A), 1)), null, center, r - 2.6, r - 2.6);
        dc.DrawEllipse(Lin(new Point(0.2, 0), new Point(0.8, 1), (C(0x9C9C9C), 0), (C(0x5E5E5E), 1)),
            new Pen(new SolidColorBrush(C(0x3A3A3A)), 0.6), center, r - 4.2, r - 4.2);

        // The key, turned to Angle: a dark keyway under it, then the flat bow with a highlight and a ring hole.
        dc.PushTransform(new RotateTransform(Angle, center.X, center.Y));
        dc.DrawRectangle(new SolidColorBrush(C(0x141414)), null, new Rect(center.X - 1.6, center.Y - 9, 3.2, 18));
        var bow = new Rect(center.X - 4.6, center.Y - 22, 9.2, 30);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), null, new Rect(bow.X + 1.4, bow.Y + 1.6, bow.Width, bow.Height), 3.5, 3.5);
        dc.DrawRoundedRectangle(Lin(new Point(0, 0), new Point(1, 0), (C(0x8A6A1C), 0), (C(0xF3D27A), 0.35), (C(0xC79A2E), 0.65), (C(0x7A5A14), 1)),
            new Pen(new SolidColorBrush(C(0x4A360A)), 0.9), bow, 3.5, 3.5);
        dc.DrawEllipse(new SolidColorBrush(C(0x2A2A2A)), new Pen(new SolidColorBrush(C(0x5A420E)), 0.6), new Point(center.X, bow.Y + 4.6), 1.9, 1.9);
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xF4, 0xD0)), 0.8), new Point(center.X - 2.6, bow.Y + 9), new Point(center.X - 2.6, bow.Bottom - 4));
        dc.Pop();

        // A thin focus ring for keyboard use.
        if (IsKeyboardFocused)
            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(C(0xF6C566)), 1.2), new Rect(0.5, 0.5, w - 1, h - 1), 5.5, 5.5);
    }
}
