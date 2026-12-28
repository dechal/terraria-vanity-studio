using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using VanityStudio.Core;

namespace VanityStudio.UI;

public static class Swatches
{
    public static readonly Brush Transparent = Checkerboard();

    public static Brush BrushOf(uint c) => Argb.A(c) == 0 ? Transparent : new SolidColorBrush(ColorPicker.ToColor(c));

    public static Button Make(uint c, double size, string note = "", Action<uint?>? hovered = null)
    {
        var b = new Button { Width = size, Height = 24, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4), Background = BrushOf(c) };
        b.ToolTip = note.Length > 0 ? $"{Argb.Hex(c)}\n{note}" : Argb.Hex(c);
        AutomationProperties.SetName(b, (string)b.ToolTip);
        ToolTipService.SetInitialShowDelay(b, 0);
        ToolTipService.SetBetweenShowDelay(b, 0);
        if (hovered is null) return b;
        b.MouseEnter += (_, _) => hovered(c);
        b.MouseLeave += (_, _) => hovered(null);
        return b;
    }

    private static DrawingBrush Checkerboard()
    {
        var squares = new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 1, 1)), new RectangleGeometry(new Rect(1, 1, 1, 1)) } };
        var drawing = new DrawingGroup
        {
            Children =
            {
                new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 2, 2))),
                new GeometryDrawing(Brushes.Silver, null, squares),
            },
        };
        var brush = new DrawingBrush(drawing) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 12, 12), ViewportUnits = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }
}
