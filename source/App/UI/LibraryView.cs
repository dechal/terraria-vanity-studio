using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using VanityStudio.Core;

namespace VanityStudio.UI;

public sealed class LibraryView : StackPanel
{
    private readonly HashSet<ColorSet> closed = [];
    private readonly StackPanel list = new();
    private readonly TextBox search = new() { ToolTip = "ค้นหาจากชื่อชุด กลุ่ม คำอธิบาย หรือโค้ดสี" };
    private readonly TextBlock hint;
    private ColorLibrary library = null!;
    private ColorSet? lastSet;
    private ColorGroup? lastGroup;

    public event Action<uint>? Picked;
    public event Action<uint?>? Hovered;
    public event Action? Changed;
    public event Action<string>? Told;

    public Func<uint> Current { get; set; } = () => 0;

    public static Func<string, string, string?>? Prompter { get; set; }
    public static Func<string, bool>? Confirmer { get; set; }

    public LibraryView()
    {
        var add = IconButton("\uE710", "เพิ่มชุดใหญ่");
        add.Click += (_, _) => AddSet();
        DockPanel.SetDock(add, Dock.Right);
        var title = new TextBlock { Text = "คลังสี", Style = (Style)Application.Current.FindResource("Head"), Margin = new Thickness(0, 4, 0, 4) };
        Children.Add(new DockPanel { Children = { add, title } });
        hint = new TextBlock { Text = "ค้นหาสี", Style = (Style)Application.Current.FindResource("Label"), Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        search.TextChanged += (_, _) =>
        {
            hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Rebuild();
        };
        Children.Add(new Grid { Margin = new Thickness(0, 0, 0, 8), Children = { search, hint } });
        Children.Add(list);
    }

    public string Search
    {
        get => search.Text;
        set => search.Text = value;
    }

    public Panel List => list;

    public void Show(ColorLibrary shown)
    {
        library = shown;
        closed.Clear();
        (lastSet, lastGroup) = (null, null);
        Rebuild();
    }

    public SaveColorWindow Saver(SaveColorMode mode, uint main, IReadOnlyList<uint> colors, ColorSet? set = null, ColorGroup? group = null)
    {
        if (set is null && lastSet is not null && library.Items.Contains(lastSet))
            (set, group) = (lastSet, lastSet.Groups.Contains(lastGroup!) ? lastGroup : null);
        return new SaveColorWindow(library, mode, main, colors, set, group, mode == SaveColorMode.Edit ? group!.NoteOf(main) : "") { Owner = Window.GetWindow(this) };
    }

    public void SaveCurrent()
    {
        uint c = Current();
        if (Argb.A(c) == 0) Told?.Invoke("สีปัจจุบันเป็นโปร่งใส เลือกสีก่อน");
        else Finish(Saver(SaveColorMode.Tones, c, ColorLibrary.Tones(c)));
    }

    public void SavePiece(IReadOnlyList<uint> colors)
    {
        if (colors.Count == 0) Told?.Invoke("ชิ้นนี้ยังไม่มีสีให้บันทึก");
        else Finish(Saver(SaveColorMode.Piece, colors[0], colors));
    }

    public void Accept(SaveColorWindow saved)
    {
        (lastSet, lastGroup) = (saved.SavedSet, saved.SavedGroup);
        closed.Remove(saved.SavedSet);
        Store();
        Told?.Invoke($"บันทึก {saved.Chosen.Count} สีไว้ที่ {saved.SavedSet.Name} / {saved.SavedGroup.Name} แล้ว");
    }

    public void MoveColor(SaveColorWindow edited, ColorGroup from, uint color)
    {
        if (edited.SavedGroup != from) from.Remove(color);
        Accept(edited);
    }

    public void AddHere(ColorSet set, ColorGroup group)
    {
        uint c = Current();
        if (Argb.A(c) == 0)
        {
            Told?.Invoke("สีปัจจุบันเป็นโปร่งใส เลือกสีก่อน");
            return;
        }
        bool added = group.Put(c, "");
        (lastSet, lastGroup) = (set, group);
        if (added) Store();
        Told?.Invoke(added ? $"เพิ่ม {Argb.Hex(c)} ใน {set.Name} / {group.Name} แล้ว" : $"{Argb.Hex(c)} อยู่ใน {group.Name} อยู่แล้ว");
    }

    public void AddSet()
    {
        if (AskName("ชื่อชุดใหญ่", library.FreeName()) is not { } name) return;
        if (IsTaken(library.Items.Select(s => s.Name), name)) return;
        library.Set(name).Group(ColorLibrary.FirstGroup);
        Store();
    }

    public void AddGroup(ColorSet set)
    {
        if (AskName("ชื่อกลุ่มย่อย", "") is not { } name || IsTaken(set.Groups.Select(g => g.Name), name)) return;
        set.Group(name);
        closed.Remove(set);
        Store();
    }

    public void RenameSet(ColorSet set)
    {
        if (AskName("เปลี่ยนชื่อชุดใหญ่", set.Name) is not { } name || IsTaken(library.Items.Where(s => s != set).Select(s => s.Name), name)) return;
        set.Name = name;
        Store();
    }

    public void RenameGroup(ColorSet set, ColorGroup group)
    {
        if (AskName("เปลี่ยนชื่อกลุ่มย่อย", group.Name) is not { } name || IsTaken(set.Groups.Where(g => g != group).Select(g => g.Name), name)) return;
        group.Name = name;
        Store();
    }

    public void RemoveSet(ColorSet set)
    {
        if (!Confirm($"ลบ {set.Name} และทุกสีในชุดนี้? ย้อนกลับไม่ได้")) return;
        library.Items.Remove(set);
        Store();
    }

    public void RemoveGroup(ColorSet set, ColorGroup group)
    {
        if (group.Colors.Count > 0 && !Confirm($"ลบกลุ่ม {group.Name} และทุกสีในกลุ่ม? ย้อนกลับไม่ได้")) return;
        set.Groups.Remove(group);
        Store();
    }

    public void MoveGroup(ColorSet from, ColorGroup group, ColorSet to)
    {
        var target = to.Groups.FirstOrDefault(g => g.Name.Equals(group.Name, StringComparison.OrdinalIgnoreCase));
        if (target is null) to.Groups.Add(group);
        else
            foreach (var c in group.Colors) target.Put(c, target.NoteOf(c).Length > 0 ? "" : group.NoteOf(c));
        from.Groups.Remove(group);
        Store();
    }

    private void Finish(SaveColorWindow window)
    {
        if (window.ShowDialog() == true) Accept(window);
    }

    private void Store()
    {
        Rebuild();
        Changed?.Invoke();
    }

    private void Rebuild()
    {
        Hovered?.Invoke(null);
        list.Children.Clear();
        if (library is null) return;
        var wanted = search.Text.Trim();
        bool Has(string text) => text.Contains(wanted, StringComparison.OrdinalIgnoreCase);
        foreach (var set in library.Items)
        {
            bool all = wanted.Length == 0 || Has(set.Name);
            var groups = set.Groups.Select(g => (Group: g, Colors: all || Has(g.Name) ? g.Colors : [.. g.Colors.Where(c => Has(Argb.Hex(c)) || Has(g.NoteOf(c)))]))
                .Where(g => all || g.Colors.Count > 0 || Has(g.Group.Name)).ToList();
            if (!all && groups.Count == 0) continue;
            bool open = wanted.Length > 0 || !closed.Contains(set);
            list.Children.Add(SetHeader(set, open));
            if (!open) continue;
            foreach (var (group, colors) in groups)
            {
                list.Children.Add(GroupHeader(set, group));
                list.Children.Add(Colors(set, group, colors));
            }
        }
        if (list.Children.Count > 0) return;
        list.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Label"),
            Text = wanted.Length > 0 ? "ไม่พบสีที่ค้นหา" : "ยังไม่มีสี กด \"บันทึกสี\" เพื่อเก็บสีปัจจุบันไว้ในชุดใหญ่และกลุ่มย่อยที่ต้องการ",
        });
    }

    private DockPanel SetHeader(ColorSet set, bool open)
    {
        var more = IconButton("\uE712", $"จัดการ {set.Name}");
        more.Click += (_, _) => Menu(more, ("เพิ่มกลุ่มย่อย", () => AddGroup(set)), ("เปลี่ยนชื่อ", () => RenameSet(set)), ("ลบชุดนี้", () => RemoveSet(set)));
        DockPanel.SetDock(more, Dock.Right);
        var head = new Button { Style = (Style)FindResource("Row"), FontWeight = FontWeights.Bold };
        var arrow = new TextBlock { Text = open ? "\uE70D" : "\uE76C", FontSize = 10, Width = 18, VerticalAlignment = VerticalAlignment.Center };
        arrow.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        head.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { arrow, new TextBlock { Text = $"{set.Name}  {set.Groups.Sum(g => g.Colors.Count)}" } } };
        AutomationProperties.SetName(head, set.Name);
        head.Click += (_, _) =>
        {
            if (!closed.Remove(set)) closed.Add(set);
            Rebuild();
        };
        return new DockPanel { Tag = set, Margin = new Thickness(0, 2, 0, 0), Children = { more, head } };
    }

    private DockPanel GroupHeader(ColorSet set, ColorGroup group)
    {
        var more = IconButton("\uE712", $"จัดการ {group.Name}");
        more.Click += (_, _) => Menu(more,
        [
            ("เปลี่ยนชื่อ", () => RenameGroup(set, group)),
            ("เรียงจากเข้มไปสว่าง", () =>
            {
                group.SortByLight();
                Store();
            }),
            .. library.Items.Where(s => s != set).Select(s => ($"ย้ายไป {s.Name}", (Action)(() => MoveGroup(set, group, s)))),
            ("ลบกลุ่มนี้", () => RemoveGroup(set, group)),
        ]);
        DockPanel.SetDock(more, Dock.Right);
        return new DockPanel { Tag = group, Margin = new Thickness(18, 0, 0, 0), Children = { more, new TextBlock { Text = group.Name, Style = (Style)FindResource("Label"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center } } };
    }

    private WrapPanel Colors(ColorSet set, ColorGroup group, List<uint> colors)
    {
        var panel = new WrapPanel { Tag = group, Margin = new Thickness(18, 2, 0, 4) };
        foreach (var c in colors)
        {
            var b = Swatches.Make(c, 26, group.NoteOf(c), h => Hovered?.Invoke(h));
            b.Click += (_, _) => Picked?.Invoke(c);
            b.MouseRightButtonUp += (_, _) => Menu(b, ("แก้คำอธิบายหรือย้ายกลุ่ม", () => EditColor(set, group, c)), ("เอาออกจากกลุ่มนี้", () => RemoveColor(group, c)));
            panel.Children.Add(b);
        }
        var add = new Button { Width = 26, Height = 24, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4), Content = "+", ToolTip = $"เพิ่มสีปัจจุบันใน {group.Name}" };
        add.Click += (_, _) => AddHere(set, group);
        panel.Children.Add(add);
        return panel;
    }

    public void RemoveColor(ColorGroup group, uint color)
    {
        group.Remove(color);
        Store();
    }

    private void EditColor(ColorSet set, ColorGroup group, uint color)
    {
        var window = Saver(SaveColorMode.Edit, color, [color], set, group);
        if (window.ShowDialog() == true) MoveColor(window, group, color);
    }

    private bool IsTaken(IEnumerable<string> names, string name)
    {
        bool taken = names.Contains(name, StringComparer.OrdinalIgnoreCase);
        if (taken) Told?.Invoke($"มีชื่อ {name} อยู่แล้ว ลองใช้ชื่ออื่น");
        return taken;
    }

    private string? AskName(string title, string text)
    {
        if (Prompter is { } prompter) return prompter(title, text);
        var window = new PromptWindow(title, text) { Owner = Window.GetWindow(this) };
        return window.ShowDialog() == true ? window.Value : null;
    }

    private bool Confirm(string question) => Confirmer?.Invoke(question)
        ?? MessageBox.Show(Window.GetWindow(this)!, question, "คลังสี", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private static Button IconButton(string glyph, string tip)
    {
        var b = new Button { Content = glyph, ToolTip = tip, Style = (Style)Application.Current.FindResource("IconSmall") };
        AutomationProperties.SetName(b, tip);
        return b;
    }

    private static void Menu(FrameworkElement at, params (string Text, Action Do)[] items)
    {
        var menu = new ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (text, act) in items)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
