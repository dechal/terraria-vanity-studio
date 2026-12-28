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
    private void ChooseTool(Tool value)
    {
        tool = value;
        Canvas.Selecting = value == Tool.Select;
        if (value != Tool.Select)
        {
            selection = null;
            Canvas.Cursor = Cursors.Cross;
        }
        ShowSelection();
    }

    private void BuildSelectActions()
    {
        bool Chosen() => selection is not null;
        selectActions =
        [
            ("ถมสี", "", "ใส่สีปัจจุบันทั้งพื้นที่ที่เลือก", () => Change(s => s.Recolor(_ => color)), Chosen),
            ("เปลี่ยนสี", "", "เปลี่ยนเฉพาะช่องที่วาดไว้แล้วเป็นสีปัจจุบัน", () => Change(s => s.Recolor(p => Argb.A(p) > 0 ? color : p)), Chosen),
            ("สว่างขึ้น", "Q", "ทำให้ส่วนที่เลือกสว่างขึ้น", () => Change(s => s.Recolor(p => Argb.Shade(p, ShadeStep))), Chosen),
            ("เข้มขึ้น", "W", "ทำให้ส่วนที่เลือกเข้มขึ้น", () => Change(s => s.Recolor(p => Argb.Shade(p, -ShadeStep))), Chosen),
            ("พลิกซ้ายขวา", "", "กลับซ้ายเป็นขวา", () => Change(s => s.FlipX()), Chosen),
            ("พลิกบนล่าง", "", "กลับบนเป็นล่าง", () => Change(s => s.FlipY()), Chosen),
            ("หมุน 90°", "", "หมุนตามเข็มนาฬิกา", () => Change(s => s.Rotate()), Chosen),
            ("ลบ", "Delete", "ลบส่วนที่เลือก", () => Change(s => s.Recolor(_ => 0)), Chosen),
            ("คัดลอก", "Ctrl+C", "คัดลอกไปวางในเฟรมหรือชิ้นอื่นได้", CopySelection, Chosen),
            ("วาง", "Ctrl+V", "วางที่ตำแหน่งเดิม แล้วลากย้ายต่อได้", PasteSelection, () => clipboard is not null),
            ("สีเดียวกัน", "", "เลือกทุกช่องในเฟรมนี้ที่ใช้สีเดียวกับที่เลือกอยู่", SelectSameColors, Chosen),
            ("เลือกทั้งหมด", "Ctrl+A", "เลือกทั้งเฟรม", SelectAll, () => true),
        ];
        foreach (var (name, key, tip, run, _) in selectActions)
        {
            var b = new Button { Content = name, Focusable = false, Padding = new Thickness(4, 4, 4, 4), ToolTip = key.Length > 0 ? $"{tip} ({key})" : tip };
            b.Click += (_, _) => run();
            SelectButtons.Children.Add(b);
        }
    }

    private void Select(Selection? value)
    {
        selection = value;
        selectedAt = (Current, layer, cell);
        Canvas.Focus();
        ShowSelection();
    }

    private void ShowSelection()
    {
        if (SetBox.SelectedItem is null) return;
        if (selectedAt != (Current, layer, cell)) selection = null;
        SelectPanel.Visibility = Shown(tool == Tool.Select);
        Canvas.Selected = selection?.CellMask();
        if (tool != Tool.Select) return;
        foreach (var (button, action) in SelectButtons.Children.OfType<Button>().Zip(selectActions)) button.IsEnabled = action.Can();
        SelectHint.Text = selection is { } s ? $"{s.W}×{s.H} พิกเซล ลากในกรอบหรือกดลูกศรเพื่อย้าย"
            : "ลากเพื่อเลือกเป็นกรอบ\nคลิกที่สีเพื่อเลือกส่วนที่ติดกัน\nกด Shift ค้างเพื่อเลือกเพิ่ม";
        SelectColors.Children.Clear();
        foreach (var c in SelectedColors().Take(MaxSwatches))
        {
            var b = Swatches.Make(c, 26, "", FocusColor);
            b.Focusable = false;
            b.Click += (_, _) => SetColor(c);
            b.MouseRightButtonUp += (_, _) => Change(x => x.Recolor(p => p == c ? color : p));
            SelectColors.Children.Add(b);
        }
        SelectColorsHead.Visibility = Shown(SelectColors.Children.Count > 0);
    }

    private List<uint> SelectedColors()
    {
        if (selection is null) return [];
        var mask = selection.CellMask();
        return [.. ActiveSheet.GetCell(cell).Where((p, i) => mask[i] && Argb.A(p) > 0).GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key)];
    }

    private void Change(Func<Selection, Selection> change, bool repeated = false)
    {
        if (selection is null || Canvas.IsDrawing) return;
        if (!repeated) repeatSaved = false;
        if (Put(change(selection.On(ActiveSheet.GetCell(cell))), !repeatSaved)) repeatSaved = true;
        RefreshAll();
    }

    private bool Put(Selection next, bool remember)
    {
        var pixels = next.Compose();
        bool changed = !pixels.AsSpan().SequenceEqual(ActiveSheet.GetCell(cell));
        if (changed && remember) Remember();
        (selection, selectedAt) = (next, (Current, layer, cell));
        if (!changed) return false;
        ActiveSheet.SetCell(cell, pixels);
        poser.Keep(Current, layer, cell);
        return true;
    }

    private void DragSelection(int x, int y)
    {
        if (dragMenu) return;
        if (dragFrom is not { } from)
        {
            dragFrom = (x, y);
            if (!dragAdds && selection?.Contains(x, y) == true) dragged = selection.On(ActiveSheet.GetCell(cell));
            return;
        }
        dragMoved = true;
        if (dragged is { } start)
        {
            if (Put(start.MoveBy(x - from.X, y - from.Y), !dragSaved)) dragSaved = true;
            poser.Derive(Current, layer);
            RefreshCanvas();
            return;
        }
        Canvas.Selected = Adding(Core.Selection.Box(from.X, from.Y, x, y));
        dragTo = (x, y);
    }

    private bool[] Adding(bool[] mask)
    {
        if (!dragAdds || selection is null) return mask;
        var old = selection.CellMask();
        return [.. mask.Select((m, i) => m || old[i])];
    }

    private void EndStroke()
    {
        if (strokeTool == Tool.Select && dragMenu) Dispatcher.BeginInvoke(ShowSelectMenu, DispatcherPriority.Input);
        else if (strokeTool == Tool.Select && (dragged is null || !dragMoved) && dragFrom is { } from)
        {
            var mask = dragMoved ? Core.Selection.Box(from.X, from.Y, dragTo.X, dragTo.Y) : Core.Selection.Connected(ActiveSheet.GetCell(cell), from.X, from.Y);
            Select(Core.Selection.From(Adding(mask)));
        }
        RefreshAll();
    }

    private void ShowSelectMenu()
    {
        var menu = new ContextMenu { PlacementTarget = Canvas, Placement = PlacementMode.MousePoint };
        foreach (var (name, key, _, run, can) in selectActions)
        {
            var item = new MenuItem { Header = name, InputGestureText = key, IsEnabled = can() };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void CopySelection()
    {
        if (selection is null) return;
        clipboard = selection.On(ActiveSheet.GetCell(cell));
        ShowSelection();
        Say("คัดลอกแล้ว ไปที่เฟรมหรือชิ้นอื่นแล้วกด Ctrl+V เพื่อวาง");
    }

    private void PasteSelection()
    {
        if (clipboard is null || Canvas.IsDrawing) return;
        UseSelectTool();
        Put(clipboard with { Under = ActiveSheet.GetCell(cell) }, true);
        Canvas.Focus();
        RefreshAll();
    }

    private void SelectAll()
    {
        if (Canvas.IsDrawing) return;
        UseSelectTool();
        Select(Core.Selection.From(Core.Selection.Box(0, 0, Sheet.CellW - 1, Sheet.CellH - 1)));
    }

    private void SelectSameColors()
    {
        var wanted = SelectedColors();
        if (wanted.Count > 0) Select(Core.Selection.From([.. ActiveSheet.GetCell(cell).Select(wanted.Contains)]));
    }

    private void UseSelectTool()
    {
        ChooseTool(Tool.Select);
        Check(ToolPanel, Tool.Select);
    }

    private bool SelectKey(KeyEventArgs e)
    {
        bool chosen = selection is not null && !Canvas.IsDrawing;
        switch (Keyboard.Modifiers, e.Key)
        {
            case (ModifierKeys.Control, Key.A):
                SelectAll();
                return true;
            case (ModifierKeys.Control, Key.V) when clipboard is not null:
                PasteSelection();
                return true;
            case (ModifierKeys.Control, Key.C) when chosen:
                CopySelection();
                return true;
            case (ModifierKeys.Control, Key.X) when chosen:
                CopySelection();
                Change(s => s.Recolor(_ => 0));
                return true;
            case (ModifierKeys.None, Key.Delete or Key.Back) when chosen:
                Change(s => s.Recolor(_ => 0));
                return true;
            case (ModifierKeys.None, Key.Escape) when chosen:
                Select(null);
                return true;
            default:
                return false;
        }
    }

    private void MoveArrow(int dx, int dy, bool repeated)
    {
        if (selection is null) Nudge(dx, dy);
        else Change(s => s.MoveBy(dx, dy), repeated);
    }

    private void Nudge(int dx, int dy)
    {
        Remember();
        var src = ActiveSheet.GetCell(cell);
        var dst = new uint[src.Length];
        for (int y = 0; y < Sheet.CellH; y++)
            for (int x = 0; x < Sheet.CellW; x++)
                if (x - dx is >= 0 and < Sheet.CellW && y - dy is >= 0 and < Sheet.CellH)
                    dst[y * Sheet.CellW + x] = src[(y - dy) * Sheet.CellW + x - dx];
        ActiveSheet.SetCell(cell, dst);
        poser.Keep(Current, layer, cell);
        RefreshAll();
    }
}
