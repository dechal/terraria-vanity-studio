using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using VanityStudio.Core;

namespace VanityStudio.UI;

public partial class ActionWindow : Window
{
    private const uint Sky = 0xFF7FB2E5;
    public static readonly (uint, string)[] Backgrounds = [(0, "โปร่งใส"), (Sky, "สีฟ้า"), (0xFFFFFFFF, "สีขาว")];
    public static readonly int[] Scales = [2, 4, 8, 16];

    private static uint? lastCustom;
    private readonly ToggleButton customPick;
    private bool hexValid = true;

    public static readonly int[] Gaps = [0, 8, 16, 32, 64];
    public static readonly string GapError = $"ระยะเว้นขอบต้องเป็นตัวเลข 0 ถึง {ActionExporter.MaxGap}";

    public static bool TryGap(string text, out int gap) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out gap) && gap <= ActionExporter.MaxGap;

    public static string GapText(int gap) => Math.Clamp(gap, 0, ActionExporter.MaxGap).ToString(CultureInfo.InvariantCulture);

    public static string SizeText(int scale) => $"{Sheet.CellW * scale}×{Sheet.CellH * scale}";

    public ActionWindow(uint suggested, AppSettings defaults)
    {
        InitializeComponent();
        foreach (var m in Motion.All)
        {
            var check = new CheckBox { Content = m.Name, Tag = m, IsChecked = true, Margin = new Thickness(0, 4, 18, 4) };
            check.Click += OnChanged;
            MotionPanel.Children.Add(check);
        }
        foreach (int s in Scales) AddPick(ScalePanel, s, SizeText(s), s == defaults.Scale);
        foreach (var (color, text) in Backgrounds) AddPick(BackgroundPanel, color, text, color == defaults.ExportBackground);
        bool ownDefault = Backgrounds.All(b => b.Item1 != defaults.ExportBackground);
        uint custom = lastCustom ?? (ownDefault ? defaults.ExportBackground : Argb.A(suggested) > 0 ? suggested : Sky);
        customPick = AddPick(BackgroundPanel, custom, "กำหนดเอง", ownDefault);
        CustomPanel.Visibility = ownDefault ? Visibility.Visible : Visibility.Collapsed;
        (GifEach.IsChecked, GifAll.IsChecked, PngEach.IsChecked, PngAll.IsChecked) = (defaults.GifEach, defaults.GifAll, defaults.PngEach, defaults.PngAll);
        foreach (int gap in Gaps)
        {
            var b = new Button { Content = GapText(gap) };
            b.Click += (_, _) => GapBox.Text = GapText(gap);
            GapPanel.Children.Add(b);
        }
        GapBox.Text = GapText(defaults.ExportGap);
        HideLegSkin.IsChecked = defaults.ExportHideLegSkin;
        Picker.Value = custom;
        Picker.Changed += c => HexBox.Text = Argb.Hex(c);
        HexBox.Text = Argb.Hex(custom);
    }

    public ActionOptions Options => new(
        [.. MotionPanel.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (Motion)c.Tag)],
        GifEach.IsChecked == true, GifAll.IsChecked == true, PngEach.IsChecked == true, PngAll.IsChecked == true,
        (int)Picked(ScalePanel), (uint)Picked(BackgroundPanel), TryGap(GapBox.Text, out int gap) ? gap : 0, HideLegSkin.IsChecked == true);

    private static object Picked(Panel panel) => panel.Children.OfType<ToggleButton>().First(b => b.IsChecked == true).Tag;

    private ToggleButton AddPick(Panel panel, object value, string text, bool selected)
    {
        var b = new ToggleButton { Content = text, Tag = value, Style = (Style)FindResource("Pick"), IsChecked = selected };
        b.Click += (_, _) =>
        {
            foreach (ToggleButton other in panel.Children) other.IsChecked = other == b;
            CustomPanel.Visibility = customPick.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            Validate();
        };
        panel.Children.Add(b);
        return b;
    }

    private void OnHexChanged(object sender, TextChangedEventArgs e)
    {
        hexValid = Argb.TryParseHex(HexBox.Text, out uint c);
        if (hexValid)
        {
            customPick.Tag = c;
            CustomChip.Background = new SolidColorBrush(ColorPicker.ToColor(c));
            if (Picker.Value != c) Picker.Value = c;
        }
        Validate();
    }

    private void OnGapChanged(object sender, TextChangedEventArgs e) => Validate();

    private void OnChanged(object sender, RoutedEventArgs e) => Validate();

    private void Validate()
    {
        if (customPick is null) return;
        var o = Options;
        bool gapValid = TryGap(GapBox.Text, out _);
        GapNote.Text = gapValid ? $"เว้นเท่ากันทั้ง 4 ด้าน ได้ภาพ {Sheet.CellW * o.Scale + o.Gap * 2}×{Sheet.CellH * o.Scale + o.Gap * 2} px ต่อเฟรม" : GapError;
        OkButton.IsEnabled = gapValid && o.Motions.Count > 0 && (o.GifEach || o.GifAll || o.PngEach || o.PngAll) && (hexValid || customPick.IsChecked != true);
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (customPick.IsChecked == true) lastCustom = (uint)customPick.Tag;
        DialogResult = true;
    }
}
