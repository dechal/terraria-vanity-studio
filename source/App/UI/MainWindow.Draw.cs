using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using VanityStudio.Core;
using Path = System.IO.Path;

namespace VanityStudio.UI;

public partial class MainWindow
{
    private void RefreshUsedColors()
    {
        UsedColors.Children.Clear();
        foreach (var c in ColorsInPiece())
        {
            var b = Swatches.Make(c, 26, "", FocusColor);
            b.Click += (_, _) => SetColor(c);
            b.MouseRightButtonUp += (_, _) => ReplaceColor(c);
            UsedColors.Children.Add(b);
        }
    }

    private List<uint> ColorsInPiece() =>
        [.. ActiveSheet.Pixels.Where(p => Argb.A(p) > 0).GroupBy(p => p).OrderByDescending(g => g.Count()).Take(MaxSwatches).Select(g => g.Key)];

    private void FocusColor(uint? wanted)
    {
        if (wanted == Canvas.Highlight) return;
        Canvas.Highlight = wanted;
        foreach (var (c, view) in cells)
            view.Image.Opacity = wanted is not { } w || ActiveSheet.GetCell(c).Contains(w) ? 1 : FadedCell;
        foreach (var (chip, _, members) in chips)
            chip.Opacity = wanted is not { } w || members.Any(c => ActiveSheet.GetCell(c).Contains(w)) ? 1 : FadedCell;
        if (wanted is not { } shown)
        {
            if (statusBeforeFocus is { } text) Say(text);
            statusBeforeFocus = null;
            return;
        }
        statusBeforeFocus ??= Status.Text;
        var places = Enum.GetValues<Layer>().Where(l => Current.Sheet(l).Pixels.Contains(shown)).Select(l => LayerNames[l]).ToList();
        int here = ActiveSheet.GetCell(cell).Count(p => p == shown);
        Say(places.Count == 0 ? $"{Hex(shown)} ยังไม่ได้ใช้ในชุดนี้" : $"{Hex(shown)} ใช้ใน{string.Join(", ", places)} เฟรมนี้ {here} พิกเซล");
    }

    private void ShowColorPlace()
    {
        var places = library.WhereIs(color).ToList();
        ColorPlace.Text = string.Join("\n", places.Select(p => $"อยู่ใน {p.Set.Name} / {p.Group.Name}{(p.Group.NoteOf(color) is { Length: > 0 } note ? $": {note}" : "")}"));
        ColorPlace.Visibility = Shown(places.Count > 0);
    }

    private void OnSaveColor(object sender, RoutedEventArgs e) => Library.SaveCurrent();

    private void OnSavePiece(object sender, RoutedEventArgs e) => Library.SavePiece([.. ColorsInPiece().Select(c => c | 0xFF000000).Distinct()]);

    private void ReplaceColor(uint old)
    {
        Remember();
        var px = ActiveSheet.Pixels;
        for (int i = 0; i < px.Length; i++)
            if (px[i] == old) px[i] = color;
        RefreshAll();
    }

    private bool HasSolidColor()
    {
        if (Argb.A(color) > 0) return true;
        Say("สีปัจจุบันเป็นโปร่งใส เลือกสีก่อน");
        return false;
    }

    private static string Hex(uint c) => Argb.Hex(c);

    private void SetColor(uint c, bool movePicker = true)
    {
        bool clear = Argb.A(c) == 0;
        color = clear ? 0 : c | 0xFF000000;
        if (movePicker && !clear) Picker.Value = color;
        CurrentColor.Background = Swatches.BrushOf(color);
        HexBox.Text = clear ? TransparentText : Hex(color);
        ShowColorPlace();
    }

    private void OnHexKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnHexCommit(sender, e);
    }

    private void OnHexCommit(object sender, RoutedEventArgs e)
    {
        if (Argb.TryParseHex(HexBox.Text, out var c)) SetColor(c);
        else HexBox.Text = Argb.A(color) == 0 ? TransparentText : Hex(color);
    }

    private void OnStrokeStarted(MouseButton button)
    {
        strokeTool = button == MouseButton.Right && tool != Tool.Select ? Tool.Eraser : Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) ? Tool.Pick : tool;
        touched.Clear();
        if (strokeTool == Tool.Select)
        {
            (dragFrom, dragged, dragMoved, dragSaved) = (null, null, false, false);
            (dragAdds, dragMenu) = (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), button == MouseButton.Right);
            return;
        }
        if (strokeTool != Tool.Pick) Remember();
    }

    private void OnPainted(int x, int y)
    {
        if (strokeTool == Tool.Select)
        {
            DragSelection(x, y);
            return;
        }
        var sheet = ActiveSheet;
        if (strokeTool == Tool.Pick)
        {
            SetColor(sheet.Get(cell, x, y));
            return;
        }
        if (strokeTool == Tool.Fill)
        {
            Fill(sheet, x, y);
        }
        else
        {
            foreach (var (px, py) in UnderBrush(x, y)) PaintPixel(sheet, px, py);
        }
        poser.Keep(Current, layer, cell);
        poser.Derive(Current, layer);
        RefreshCanvas();
    }

    private IEnumerable<(int X, int Y)> UnderBrush(int x, int y)
    {
        int size = Canvas.BrushSize, o = (size - 1) / 2;
        for (int dy = 0; dy < size; dy++)
            for (int dx = 0; dx < size; dx++)
                yield return (x + dx - o, y + dy - o);
    }

    private void ShadeHovered(double amount, bool repeated)
    {
        if (Picker.IsMouseOver || CurrentColor.IsMouseOver)
        {
            SetColor(Argb.Shade(color, amount));
            return;
        }
        if (tool == Tool.Select && selection is not null)
        {
            Change(s => s.Recolor(p => Argb.Shade(p, amount)), repeated);
            return;
        }
        if (Canvas.IsDrawing || Canvas.Hover is not { } h) return;
        var sheet = ActiveSheet;
        var solid = UnderBrush(h.X, h.Y).Where(p => Argb.A(sheet.Get(cell, p.X, p.Y)) > 0).ToList();
        if (solid.Count == 0) return;
        if (!repeated) shadeRemembered = false;
        if (!shadeRemembered) Remember();
        shadeRemembered = true;
        foreach (var (x, y) in solid) sheet.Set(cell, x, y, Argb.Shade(sheet.Get(cell, x, y), amount));
        poser.Keep(Current, layer, cell);
        RefreshAll();
    }

    private void PaintPixel(Sheet sheet, int x, int y)
    {
        switch (strokeTool)
        {
            case Tool.Pencil:
                sheet.Set(cell, x, y, color);
                break;
            case Tool.Eraser:
                sheet.Set(cell, x, y, 0);
                break;
            default:
                if (touched.Add(y * 1000 + x)) sheet.Set(cell, x, y, Argb.Shade(sheet.Get(cell, x, y), strokeTool == Tool.Lighten ? ShadeStep : -ShadeStep));
                break;
        }
    }

    private void Fill(Sheet sheet, int x, int y)
    {
        uint target = sheet.Get(cell, x, y);
        if (target == color) return;
        var queue = new Queue<(int X, int Y)>([(x, y)]);
        while (queue.TryDequeue(out var p))
        {
            if (p.X is < 0 or >= Sheet.CellW || p.Y is < 0 or >= Sheet.CellH || sheet.Get(cell, p.X, p.Y) != target) continue;
            sheet.Set(cell, p.X, p.Y, color);
            queue.Enqueue((p.X + 1, p.Y));
            queue.Enqueue((p.X - 1, p.Y));
            queue.Enqueue((p.X, p.Y + 1));
            queue.Enqueue((p.X, p.Y - 1));
        }
    }

    private static bool IsAlt(KeyEventArgs e) => (e.Key == Key.System ? e.SystemKey : e.Key) is Key.LeftAlt or Key.RightAlt;

    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Q or Key.W) shadeRemembered = false;
        if (!IsAlt(e)) return;
        Canvas.Cursor = Cursors.Cross;
        e.Handled = true;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (IsAlt(e))
        {
            Canvas.Cursor = Cursors.Hand;
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && new[] { LookPopup, ViewPopup, TemplatePopup, SpreadPopup }.FirstOrDefault(p => p.IsOpen) is { } open)
        {
            open.IsOpen = false;
            e.Handled = true;
            return;
        }
        bool typing = Keyboard.FocusedElement is TextBox;
        if (!typing && DrawPage.IsVisible && SelectKey(e))
        {
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.S: OnSave(this, e); break;
                case Key.O: OnOpen(this, e); break;
                case Key.N: OnNew(this, e); break;
                case Key.Z when !typing: OnUndo(this, e); break;
                case Key.Y when !typing: OnRedo(this, e); break;
                default: return;
            }
            e.Handled = true;
            return;
        }
        if (typing || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key is Key.Q or Key.W)
        {
            ShadeHovered(e.Key == Key.Q ? ShadeStep : -ShadeStep, e.IsRepeat);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.A && DrawPage.IsVisible)
        {
            ShowAllPoses(AllButton.IsChecked != true);
            e.Handled = true;
            return;
        }
        Tool? picked = e.Key switch
        {
            Key.M => Tool.Select,
            Key.B => Tool.Pencil,
            Key.E => Tool.Eraser,
            Key.G => Tool.Fill,
            Key.I => Tool.Pick,
            Key.L => Tool.Lighten,
            Key.D => Tool.Darken,
            _ => null,
        };
        if (picked is { } t)
        {
            ChooseTool(t);
            Check(ToolPanel, t);
            e.Handled = true;
        }
        else if (Canvas.IsKeyboardFocused && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            MoveArrow(e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0, e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0, e.IsRepeat);
            e.Handled = true;
        }
    }
}
