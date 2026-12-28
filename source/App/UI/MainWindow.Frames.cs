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
    private void BuildFrames()
    {
        CellPanel.Children.Clear();
        PartPanel.Children.Clear();
        FramePanel.Children.Clear();
        cells.Clear();
        chips.Clear();
        var all = UsedCells().ToList();
        var part = FrameGroups.PartOf(layer, cell);
        var pose = FrameGroups.PoseOf(layer, cell);
        foreach (var group in all.GroupBy(c => FrameGroups.PartOf(layer, c)).OrderBy(g => g.Key))
            AddChip(PartPanel, FrameGroups.Label(group.Key), group.Key == part, [.. group.OrderBy(c => FrameGroups.PoseOf(layer, c) == pose ? 0 : 1)]);
        var inPart = all.Where(c => FrameGroups.PartOf(layer, c) == part).ToList();
        foreach (var group in inPart.GroupBy(c => FrameGroups.PoseOf(layer, c)).OrderBy(g => g.Key))
            AddChip(FramePanel, group.Count() == 1 ? FrameGroups.Label(group.Key) : $"{FrameGroups.Label(group.Key)} {group.Count()}", group.Key == pose, [.. group]);
        PartRow.Visibility = PartPanel.Children.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        FrameRow.Visibility = FramePanel.Children.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var c in inPart.Where(c => FrameGroups.PoseOf(layer, c) == pose)) AddTile(c);
        CellScroll.ScrollToHome();
    }

    private void AddChip(Panel panel, string text, bool selected, List<Cell> members)
    {
        var dot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Shape.FillProperty, "Accent");
        var b = new ToggleButton
        {
            Style = (Style)FindResource("Pick"),
            IsChecked = selected,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = text }, dot } },
        };
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => SelectCell(members[0]);
        chips.Add((b, dot, members));
        panel.Children.Add(b);
    }

    private void AddTile(Cell c)
    {
        var image = new Image { Width = 40, Height = 56 };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        var label = new TextBlock { Text = FrameGroups.Name(layer, c), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
        var b = new ToggleButton { Style = (Style)FindResource("Pick"), Padding = new Thickness(6, 3, 6, 3), MinWidth = 70, Content = new StackPanel { Children = { image, label } } };
        b.Click += (_, _) => SelectCell(c);
        cells[c] = (b, image, label);
        CellPanel.Children.Add(b);
    }

    private void SelectCell(Cell c)
    {
        bool moved = FrameGroups.PartOf(layer, c) != FrameGroups.PartOf(layer, cell) || FrameGroups.PoseOf(layer, c) != FrameGroups.PoseOf(layer, cell);
        cell = c;
        if (moved || !cells.ContainsKey(c)) BuildFrames();
        RefreshAll();
    }

    private string CellName(Cell c) => $"{FrameGroups.Label(FrameGroups.PartOf(layer, c))} {FrameGroups.Name(layer, c)}".Trim();

    private void OnCellWheel(object sender, MouseWheelEventArgs e)
    {
        CellScroll.ScrollToHorizontalOffset(CellScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private IEnumerable<Cell> OwnFrames() => ActiveSheet.Cells().Where(c => ActiveSheet.IsCustom(c) && !Poser.IsMaster(layer, c));

    private IEnumerable<Cell> UsedCells() => ActiveSheet.Cells().Where(c => poser.IsUsed(layer, c));

    private string TileName(Cell c)
    {
        string name = FrameGroups.Name(layer, c);
        return Poser.IsMaster(layer, c) ? $"{name} (หลัก)" : ActiveSheet.IsCustom(c) ? $"{name} (แก้เอง)" : name;
    }

    private void OnAllPoses(object sender, RoutedEventArgs e) => ShowAllPoses(AllButton.IsChecked == true);

    private void ShowAllPoses(bool on)
    {
        if (Canvas.IsDrawing) return;
        AllButton.IsChecked = on;
        AllView.Visibility = Shown(on);
        Canvas.Visibility = Shown(!on);
        if (on) BuildAllPoses();
        else AllPanel.Children.Clear();
        ShowSelection();
    }

    private void BuildAllPoses()
    {
        AllPanel.Children.Clear();
        foreach (var part in UsedCells().GroupBy(c => FrameGroups.PartOf(layer, c)).OrderBy(g => g.Key))
        {
            if (FrameGroups.Label(part.Key) is { Length: > 0 } title)
                AllPanel.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("Label") });
            var row = new WrapPanel();
            foreach (var c in part.OrderBy(c => FrameGroups.PoseOf(layer, c)))
            {
                var b = PoseTile(CharacterIn(c, false), TileName(c), AllTileScale);
                b.IsChecked = c == cell;
                b.Click += (_, _) =>
                {
                    ShowAllPoses(false);
                    SelectCell(c);
                };
                row.Children.Add(b);
            }
            AllPanel.Children.Add(row);
        }
    }

    private ToggleButton PoseTile(uint[] pixels, string name, int scale)
    {
        var image = new Image { Width = Sheet.CellW * scale, Height = Sheet.CellH * scale, Source = Imaging.ToBitmap(pixels, Sheet.CellW, Sheet.CellH) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        var label = new TextBlock { Text = name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
        var tile = new ToggleButton { Style = (Style)FindResource("Pick"), Padding = new Thickness(6, 3, 6, 3), MinWidth = 96, Content = new StackPanel { Children = { image, label } } };
        AutomationProperties.SetName(tile, name);
        return tile;
    }

    private void BuildSpread()
    {
        SpreadPanel.Children.Clear();
        var targets = EditSpread.Targets(poser, Current, layer, cell);
        foreach (var target in targets)
        {
            var b = PoseTile(target.Pixels, FrameGroups.Name(layer, target.Cell), SpreadTileScale);
            (b.Tag, b.IsChecked) = (target, target.Complete);
            b.Click += (_, _) => CountSpread();
            SpreadPanel.Children.Add(b);
        }
        SpreadHint.Text = targets.Count == 0 ? "ไม่มีท่าไหนที่มีตำแหน่งตรงกับจุดที่แก้" : "ภาพคือผลหลังส่ง คลิกเพื่อเลือกหรือไม่เลือกท่านั้น";
        CountSpread();
    }

    private List<EditSpread.Result> ChosenSpread() =>
        [.. SpreadPanel.Children.OfType<ToggleButton>().Where(b => b.IsChecked == true).Select(b => (EditSpread.Result)b.Tag)];

    private void CountSpread()
    {
        int n = ChosenSpread().Count;
        SpreadApply.Content = $"ส่งไป {n} ท่า";
        SpreadApply.IsEnabled = n > 0;
    }

    private void OnSpread(object sender, RoutedEventArgs e)
    {
        var chosen = ChosenSpread();
        SpreadPopup.IsOpen = false;
        Remember();
        foreach (var target in chosen)
        {
            ActiveSheet.SetCell(target.Cell, target.Pixels);
            poser.Keep(Current, layer, target.Cell);
        }
        RefreshAll();
        Say($"ส่งจุดที่แก้ไป {chosen.Count} ท่าแล้ว กดเลิกทำได้");
    }

    private void OnResetPiece(object sender, RoutedEventArgs e)
    {
        Remember();
        foreach (var c in OwnFrames().ToList()) ActiveSheet.Release(c);
        RefreshAll();
    }

    private void OnResetCell(object sender, RoutedEventArgs e)
    {
        Remember();
        ActiveSheet.Release(cell);
        RefreshAll();
    }
}
