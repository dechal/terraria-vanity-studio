using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using VanityStudio.Core;

namespace VanityStudio.UI;

public partial class SettingsWindow : Window
{
    private static readonly (uint, string)[] Canvases = [(AppSettings.DefaultCanvas, "เทากลาง"), (0xFF3A3D44, "เข้ม"), (0xFFD4D6DA, "สว่าง")];
    private static readonly (int, string)[] Autosaves = [(0, "ปิด"), (1, "ทุก 1 นาที"), (5, "ทุก 5 นาที"), (10, "ทุก 10 นาที")];

    private readonly AppSettings settings;
    private readonly GamePaths paths;
    private readonly Func<uint?> canvas;
    private readonly Func<uint?> background;

    public SettingsWindow(AppSettings settings, GamePaths paths, string projectFolder, bool driveOn)
    {
        InitializeComponent();
        (this.settings, this.paths) = (settings, paths);
        AuthorBox.Text = settings.AuthorOrUser;
        ProjectBox.Text = projectFolder;
        ExportBox.Text = settings.ExportFolder ?? "";
        TerrariaBox.Text = settings.Terraria ?? paths.Terraria;
        TModLoaderBox.Text = settings.TModLoader ?? paths.TModLoader;
        (GifEach.IsChecked, GifAll.IsChecked, PngEach.IsChecked, PngAll.IsChecked) = (settings.GifEach, settings.GifAll, settings.PngEach, settings.PngAll);
        GapBox.Text = ActionWindow.GapText(settings.ExportGap);
        HideLegSkin.IsChecked = settings.ExportHideLegSkin;
        DriveCheck.IsChecked = driveOn;
        canvas = ColorChoice(CanvasPanel, settings.Canvas, Canvases);
        background = ColorChoice(BackgroundPanel, settings.ExportBackground, ActionWindow.Backgrounds);
        Picks(AutosavePanel, settings.AutosaveMinutes, Autosaves);
        Picks(ScalePanel, settings.Scale, [.. ActionWindow.Scales.Select(s => (s, ActionWindow.SizeText(s)))]);
    }

    public bool DriveOn => DriveCheck.IsChecked == true;

    public string? Apply()
    {
        if (canvas() is not { } canvasColor || background() is not { } backgroundColor) return "โค้ดสีไม่ถูกต้อง ต้องเป็นแบบ #7FB2E5";
        if (!ActionWindow.TryGap(GapBox.Text, out int gap)) return ActionWindow.GapError;
        foreach (var box in new[] { ProjectBox, ExportBox })
            if (box.Text.Trim() is { Length: > 0 } folder && !Path.IsPathFullyQualified(folder)) return $"โฟลเดอร์ต้องเป็น path เต็ม เช่น D:\\Vanity: {folder}";
        string terraria = TerrariaBox.Text.Trim(), loader = TModLoaderBox.Text.Trim();
        if (!TerrariaLocator.IsTerraria(terraria)) return "ไม่พบไฟล์เกม Terraria ในโฟลเดอร์ที่เลือก";
        if (!TerrariaLocator.IsTModLoader(loader)) return "ไม่พบ tModLoader ในโฟลเดอร์ที่เลือก";
        settings.Author = AuthorBox.Text.Trim();
        settings.ProjectFolder = Filled(ProjectBox);
        settings.ExportFolder = Filled(ExportBox);
        if (terraria != paths.Terraria || loader != paths.TModLoader || settings.Terraria is not null) (settings.Terraria, settings.TModLoader) = (terraria, loader);
        (settings.GifEach, settings.GifAll, settings.PngEach, settings.PngAll) = (GifEach.IsChecked == true, GifAll.IsChecked == true, PngEach.IsChecked == true, PngAll.IsChecked == true);
        (settings.Canvas, settings.ExportBackground) = (canvasColor, backgroundColor);
        settings.AutosaveMinutes = Picked(AutosavePanel);
        settings.ExportGap = gap;
        settings.ExportHideLegSkin = HideLegSkin.IsChecked == true;
        settings.Scale = Picked(ScalePanel);
        return null;
    }

    private static string? Filled(TextBox box) => box.Text.Trim() is { Length: > 0 } text ? text : null;

    private static int Picked(Panel panel) => (int)panel.Children.OfType<ToggleButton>().First(b => b.IsChecked == true).Tag;

    private void Picks(Panel panel, int selected, (int Value, string Text)[] items)
    {
        if (items.All(i => i.Value != selected)) selected = items[0].Value;
        foreach (var (value, text) in items) AddPick(panel, value, text, value == selected, null);
    }

    private ToggleButton AddPick(Panel panel, object value, string text, bool selected, Action? chosen)
    {
        var b = new ToggleButton { Content = text, Tag = value, Style = (Style)FindResource("Pick"), IsChecked = selected };
        b.Click += (_, _) =>
        {
            foreach (ToggleButton other in panel.Children) other.IsChecked = other == b;
            chosen?.Invoke();
        };
        panel.Children.Add(b);
        return b;
    }

    private Func<uint?> ColorChoice(Panel host, uint value, (uint Color, string Text)[] presets)
    {
        var picks = new WrapPanel();
        var hex = new TextBox { Width = 110, FontFamily = new FontFamily("Consolas"), Text = Argb.Hex(value) };
        var chip = new Border { Width = 40, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 8, 0), Background = Swatches.BrushOf(value) };
        var custom = new StackPanel { Orientation = Orientation.Horizontal, Children = { chip, hex } };
        bool isPreset = presets.Any(p => p.Color == value);
        foreach (var (color, text) in presets) AddPick(picks, color, text, color == value, () => custom.Visibility = Visibility.Collapsed);
        var own = AddPick(picks, value, "กำหนดเอง", !isPreset, () => custom.Visibility = Visibility.Visible);
        custom.Visibility = isPreset ? Visibility.Collapsed : Visibility.Visible;
        hex.TextChanged += (_, _) => chip.Background = Argb.TryParseHex(hex.Text, out var c) ? Swatches.BrushOf(c) : Brushes.Transparent;
        host.Children.Add(picks);
        host.Children.Add(custom);
        return () => own.IsChecked != true ? (uint)picks.Children.OfType<ToggleButton>().First(b => b.IsChecked == true).Tag
            : Argb.TryParseHex(hex.Text, out var typed) ? typed : null;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var box = (TextBox)FindName((string)((Button)sender).Tag);
        var dialog = new OpenFolderDialog { InitialDirectory = Directory.Exists(box.Text) ? box.Text : null };
        if (dialog.ShowDialog(this) == true) box.Text = dialog.FolderName;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Problem.Text = Apply() ?? "";
        if (Problem.Text.Length == 0) DialogResult = true;
    }
}
