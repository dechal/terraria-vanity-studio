using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VanityStudio.Core;

namespace VanityStudio.UI;

public sealed class ColorPicker : FrameworkElement
{
    private const double HueHeight = 16;
    private const double Gap = 8;
    private double hue = 236, sat = 0.4, val = 0.59;
    private bool draggingHue;

    public event Action<uint>? Changed;

    public uint Value
    {
        get => Argb.FromHsv(hue, sat, val);
        set
        {
            var (h, s, v) = Argb.ToHsv(value);
            if (s > 0 && v > 0) hue = h;
            (sat, val) = (s, v);
            InvalidateVisual();
        }
    }

    public ColorPicker()
    {
        Height = 150;
        Cursor = Cursors.Cross;
    }

    private Rect Square => new(0, 0, ActualWidth, ActualHeight - HueHeight - Gap);

    protected override void OnRender(DrawingContext dc)
    {
        var sq = Square;
        dc.DrawRectangle(new SolidColorBrush(ToColor(Argb.FromHsv(hue, 1, 1))), null, sq);
        dc.DrawRectangle(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0), null, sq);
        dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90), null, sq);
        var stops = new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(ToColor(Argb.FromHsv(i * 60 % 360, 1, 1)), i / 6.0)));
        var bar = new Rect(0, sq.Bottom + Gap, ActualWidth, HueHeight);
        dc.DrawRectangle(new LinearGradientBrush(stops, 0), null, bar);
        var center = new Point(sat * sq.Width, (1 - val) * sq.Height);
        dc.DrawEllipse(null, new Pen(Brushes.Black, 3), center, 6, 6);
        dc.DrawEllipse(null, new Pen(Brushes.White, 1.5), center, 6, 6);
        dc.DrawRectangle(null, new Pen(Brushes.White, 2), new Rect(Math.Clamp(hue / 360 * ActualWidth - 3, 0, Math.Max(0, ActualWidth - 6)), bar.Y, 6, bar.Height));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        draggingHue = e.GetPosition(this).Y > Square.Bottom + Gap / 2;
        CaptureMouse();
        Drag(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured) Drag(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    private void Drag(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        double x = Math.Clamp(p.X / ActualWidth, 0, 1);
        if (draggingHue) hue = Math.Min(x * 360, 359.9);
        else (sat, val) = (x, 1 - Math.Clamp(p.Y / Square.Height, 0, 1));
        InvalidateVisual();
        Changed?.Invoke(Value);
    }

    public static Color ToColor(uint c) => Color.FromArgb(Argb.A(c), Argb.R(c), Argb.G(c), Argb.B(c));
}
