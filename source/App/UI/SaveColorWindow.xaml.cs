using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using VanityStudio.Core;

namespace VanityStudio.UI;

public enum SaveColorMode { Tones, Piece, Edit }

public partial class SaveColorWindow : Window
{
    private const string AddNew = "+ ใหม่";

    private readonly ColorLibrary library;
    private readonly SaveColorMode mode;
    private readonly uint main;
    private ColorSet? set;
    private ColorGroup? group;

    public SaveColorWindow(ColorLibrary library, SaveColorMode mode, uint main, IReadOnlyList<uint> colors, ColorSet? set, ColorGroup? group, string note)
    {
        InitializeComponent();
        (this.library, this.mode, this.main) = (library, mode, main);
        Title = mode == SaveColorMode.Edit ? "แก้สี" : "บันทึกสี";
        ColorsTitle.Text = mode switch { SaveColorMode.Tones => "สีนี้และโทนใกล้เคียง", SaveColorMode.Piece => "สีในชิ้นนี้", _ => Argb.Hex(main) };
        ColorsHint.Text = mode switch
        {
            SaveColorMode.Tones => "ติ๊กโทนที่อยากเก็บไปพร้อมกัน",
            SaveColorMode.Piece => "คลิกเพื่อเลือกหรือเอาออก แล้วเลือกที่เก็บด้านล่าง",
            _ => "ย้ายไปกลุ่มอื่นหรือแก้คำอธิบายได้",
        };
        NotePanel.Visibility = mode == SaveColorMode.Piece ? Visibility.Collapsed : Visibility.Visible;
        NoteBox.Text = note;
        foreach (var c in colors)
        {
            var b = new ToggleButton
            {
                Style = (Style)FindResource("SwatchPick"),
                Background = Swatches.BrushOf(c),
                Tag = c,
                IsChecked = mode == SaveColorMode.Piece || c == main,
                IsEnabled = mode != SaveColorMode.Edit,
                ToolTip = Argb.Hex(c),
            };
            AutomationProperties.SetName(b, Argb.Hex(c));
            b.Click += (_, _) => Validate();
            ColorPanel.Children.Add(b);
        }
        NewSet.TextChanged += (_, _) => Validate();
        NewGroup.TextChanged += (_, _) => Validate();
        ChooseSet(set ?? library.Items.FirstOrDefault(), group);
    }

    public ColorSet SavedSet { get; private set; } = null!;
    public ColorGroup SavedGroup { get; private set; } = null!;

    public List<uint> Chosen => [.. ColorPanel.Children.OfType<ToggleButton>().Where(b => b.IsChecked == true).Select(b => (uint)b.Tag)];

    public void ChooseSet(ColorSet? wanted, ColorGroup? inside = null)
    {
        set = wanted;
        Fill(SetPanel, library.Items, s => s.Name, set, s => ChooseSet(s));
        ShowNew(NewSet, set is null, library.FreeName());
        ChooseGroup(inside ?? set?.Groups.FirstOrDefault());
    }

    public void ChooseGroup(ColorGroup? wanted)
    {
        group = wanted;
        Fill(GroupPanel, set?.Groups ?? [], g => g.Name, group, ChooseGroup);
        ShowNew(NewGroup, group is null, ColorLibrary.FirstGroup);
        Validate();
    }

    public void Commit()
    {
        SavedSet = set ?? library.Set(NewSet.Text.Trim());
        SavedGroup = group ?? SavedSet.Group(NewGroup.Text.Trim());
        var note = NoteBox.Text.Trim();
        foreach (var c in Chosen) SavedGroup.Put(c, mode != SaveColorMode.Piece && c == main ? note : "");
        if (mode == SaveColorMode.Edit) SavedGroup.Describe(main, note);
    }

    private void Fill<T>(Panel panel, IEnumerable<T> items, Func<T, string> name, T? selected, Action<T?> choose) where T : class
    {
        panel.Children.Clear();
        foreach (var item in items.Cast<T?>().Append(null))
        {
            var b = new ToggleButton { Style = (Style)FindResource("Pick"), Content = item is null ? AddNew : name(item), IsChecked = item == selected };
            b.Click += (_, _) => choose(item);
            panel.Children.Add(b);
        }
    }

    private static void ShowNew(TextBox box, bool show, string suggested)
    {
        box.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show && box.Text.Trim().Length == 0) box.Text = suggested;
    }

    private void Validate() => OkButton.IsEnabled = Chosen.Count > 0
        && (set is not null || NewSet.Text.Trim().Length > 0) && (group is not null || NewGroup.Text.Trim().Length > 0);

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Commit();
        DialogResult = true;
    }
}
