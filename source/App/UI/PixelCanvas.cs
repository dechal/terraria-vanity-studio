using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VanityStudio.Core;

namespace VanityStudio.UI;

public sealed class PixelCanvas : FrameworkElement
{
    private static readonly Pen GridPen = FrozenPen(0x26000000, 1);
    private static readonly Brush Dim = Frozen(0xB0202020);
    private static readonly Pen EdgeShade = FrozenPen(0x90000000, 3);
    private static readonly Pen EdgeLight = FrozenPen(0xD0FFFFFF, 1);
    private static readonly Pen CursorPen = FrozenPen(0xFFF2B84B, 2);

    private static readonly Pen SelectShade = FrozenPen(0xFF101318, 3);
    private static readonly Pen SelectDash = DashedPen(0xFFFFFFFF, 2);

    private const double GhostOpacity = 0.6;
    private const uint GhostDark = 0xFF0E3A44;
    private const uint GhostLight = 0xFFA6E6EA;
    private static readonly Pen GhostEdge = FrozenPen(0xC00E3A44, 1);

    private const uint DarkTile = 0xFFEFEFEF;
    private Brush light = Frozen(AppSettings.DefaultCanvas);
    private Brush dark = Frozen(Argb.Multiply(AppSettings.DefaultCanvas, DarkTile));
    private BitmapSource? under;
    private BitmapSource? art;
    private uint[] pixels = [];
    private uint[] ghost = [];
    private bool[]? selected;
    private uint? highlight;
    private (int X, int Y)? hover;
    private (int X, int Y)? last;

    public bool ShowGrid { get; set; } = true;
    public int BrushSize { get; set; } = 1;
    public bool Selecting { get; set; }
    public (int X, int Y)? Hover => hover;
    public bool IsDrawing => last is not null;

    public event Action<MouseButton>? StrokeStarted;
    public event Action<int, int>? Painted;
    public event Action? StrokeEnded;

    public PixelCanvas()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        ClipToBounds = true;
        Cursor = Cursors.Cross;
    }

    public void SetBackground(uint color)
    {
        (light, dark) = (Frozen(color), Frozen(Argb.Multiply(color, DarkTile)));
        InvalidateVisual();
    }

    public uint? Highlight
    {
        get => highlight;
        set
        {
            highlight = value;
            InvalidateVisual();
        }
    }

    public bool[]? Selected
    {
        get => selected;
        set
        {
            selected = value;
            InvalidateVisual();
        }
    }

    public void Show(uint[]? underlay, uint[] cellPixels)
    {
        ghost = underlay is null ? [] : [.. underlay.Select(Tint)];
        under = underlay is null ? null : Imaging.ToBitmap(ghost, Sheet.CellW, Sheet.CellH);
        pixels = cellPixels;
        art = Imaging.ToBitmap(cellPixels, Sheet.CellW, Sheet.CellH);
        InvalidateVisual();
    }

    private Rect Area()
    {
        double s = Math.Max(1, Math.Floor(Math.Min(ActualWidth / Sheet.CellW, ActualHeight / Sheet.CellH)));
        double w = s * Sheet.CellW, h = s * Sheet.CellH;
        return new Rect(Math.Floor((ActualWidth - w) / 2), Math.Floor((ActualHeight - h) / 2), w, h);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var a = Area();
        double s = a.Width / Sheet.CellW;
        for (int y = 0; y < Sheet.CellH; y++)
            for (int x = 0; x < Sheet.CellW; x++)
                dc.DrawRectangle((x + y) % 2 == 0 ? light : dark, null, new Rect(a.X + x * s, a.Y + y * s, s, s));
        if (under is not null)
        {
            dc.PushOpacity(GhostOpacity);
            dc.DrawImage(under, a);
            dc.Pop();
            Outline(dc, a, s, ghost, p => Argb.A(p) > 0, GhostEdge);
        }
        if (art is not null) dc.DrawImage(art, a);
        if (ShowGrid)
        {
            for (int x = 0; x <= Sheet.CellW; x++) dc.DrawLine(GridPen, new Point(a.X + x * s, a.Y), new Point(a.X + x * s, a.Bottom));
            for (int y = 0; y <= Sheet.CellH; y++) dc.DrawLine(GridPen, new Point(a.X, a.Y + y * s), new Point(a.Right, a.Y + y * s));
        }
        if (highlight is { } wanted)
        {
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i] != wanted) dc.DrawRectangle(Dim, null, new Rect(a.X + i % Sheet.CellW * s, a.Y + i / Sheet.CellW * s, s, s));
            Outline(dc, a, s, pixels, p => p == wanted, EdgeShade, CursorPen);
        }
        else
        {
            Outline(dc, a, s, pixels, p => Argb.A(p) > 0, EdgeShade, EdgeLight);
        }
        if (selected is { } mask) Outline(dc, a, s, [.. mask.Select(m => m ? 1u : 0)], p => p == 1, SelectShade, SelectDash);
        if (hover is { } h)
        {
            int size = Selecting ? 1 : BrushSize, o = (size - 1) / 2;
            dc.DrawRectangle(null, CursorPen, new Rect(a.X + (h.X - o) * s, a.Y + (h.Y - o) * s, s * size, s * size));
        }
    }

    private static uint Tint(uint c)
    {
        uint grey = Argb.R(Argb.Grey(c));
        uint Mix(byte dark, byte light) => (uint)(dark + (light - dark) * (int)grey / 255);
        return (uint)Argb.A(c) << 24 | Mix(Argb.R(GhostDark), Argb.R(GhostLight)) << 16 | Mix(Argb.G(GhostDark), Argb.G(GhostLight)) << 8 | Mix(Argb.B(GhostDark), Argb.B(GhostLight));
    }

    private static void Outline(DrawingContext dc, Rect a, double s, uint[] image, Func<uint, bool> inside, params Pen[] pens)
    {
        bool At(int x, int y) => x is >= 0 and < Sheet.CellW && y is >= 0 and < Sheet.CellH && y * Sheet.CellW + x < image.Length && inside(image[y * Sheet.CellW + x]);
        foreach (var pen in pens)
        {
            for (int y = 0; y <= Sheet.CellH; y++)
                for (int x = 0; x <= Sheet.CellW; x++)
                {
                    var corner = new Point(a.X + x * s, a.Y + y * s);
                    if (At(x, y) != At(x - 1, y)) dc.DrawLine(pen, corner, new Point(corner.X, corner.Y + s));
                    if (At(x, y) != At(x, y - 1)) dc.DrawLine(pen, corner, new Point(corner.X + s, corner.Y));
                }
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (last is not null || e.ChangedButton is not (MouseButton.Left or MouseButton.Right) || Locate(e.GetPosition(this), Selecting) is not { } p) return;
        Focus();
        CaptureMouse();
        last = p;
        StrokeStarted?.Invoke(e.ChangedButton);
        Painted?.Invoke(p.X, p.Y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var at = Locate(e.GetPosition(this), false);
        if (at != hover)
        {
            hover = at;
            InvalidateVisual();
        }
        if (Selecting && Keyboard.Modifiers != ModifierKeys.Alt)
            Cursor = at is { } c && selected is { } mask && mask[c.Y * Sheet.CellW + c.X] ? Cursors.SizeAll : Cursors.Cross;
        var p = Locate(e.GetPosition(this), Selecting);
        if (last is not { } from || p is not { } to || from == to) return;
        int steps = Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y));
        for (int i = 1; i <= steps; i++)
            Painted?.Invoke(from.X + (int)Math.Round((to.X - from.X) * (double)i / steps), from.Y + (int)Math.Round((to.Y - from.Y) * (double)i / steps));
        last = to;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        if (last is null) return;
        last = null;
        StrokeEnded?.Invoke();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        hover = null;
        InvalidateVisual();
    }

    private (int X, int Y)? Locate(Point p, bool outside)
    {
        var a = Area();
        int x = (int)Math.Floor((p.X - a.X) / (a.Width / Sheet.CellW)), y = (int)Math.Floor((p.Y - a.Y) / (a.Height / Sheet.CellH));
        return !outside && (x is < 0 or >= Sheet.CellW || y is < 0 or >= Sheet.CellH) ? null : (x, y);
    }

    private static SolidColorBrush Frozen(uint c)
    {
        var b = new SolidColorBrush(Color.FromArgb(Argb.A(c), Argb.R(c), Argb.G(c), Argb.B(c)));
        b.Freeze();
        return b;
    }

    private static Pen DashedPen(uint c, double t)
    {
        var p = new Pen(Frozen(c), t) { DashStyle = new DashStyle([2, 2], 0), DashCap = PenLineCap.Flat };
        p.Freeze();
        return p;
    }

    private static Pen FrozenPen(uint c, double t)
    {
        var p = new Pen(Frozen(c), t);
        p.Freeze();
        return p;
    }
}
