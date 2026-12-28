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

public partial class MainWindow : Window
{
    private enum Page { Draw, Items, Publish }

    private enum Tool { Select, Pencil, Eraser, Fill, Pick, Lighten, Darken }

    private sealed record Memento(VanitySet Set, Sheet Head, Sheet Body, Sheet Legs, HairMode Hair, bool Hands, bool TopSkin, bool LegSkin, LegStyle Style, Selection? Selection, (VanitySet, Layer, Cell) SelectedAt);

    private const int UndoLimit = 100;
    private const int MaxSwatches = 32;
    private const double ShadeStep = 0.08;
    private const double FadedCell = 0.3;
    private const uint IconSky = 0xFF7FB2E5;
    private const string LibraryName = "library.json";
    private const string TransparentText = "โปร่งใส";
    private const string AppTitle = "Terraria Vanity Studio";
    public static string DataFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TerrariaVanityStudio");
    private static string SettingsPath => Path.Combine(DataFolder, "settings.json");
    private static string PalettePath => Path.Combine(DataFolder, "palettes.json");
    private static string LibraryPath => Path.Combine(DataFolder, LibraryName);
    private static string RecoveryPath => Path.Combine(DataFolder, "recovery" + VanityProject.Extension);
    private static string LookPath => Path.Combine(DataFolder, "look.json");
    public static string ProjectFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DriveSync.FolderName);
    public static Func<string?> DriveRoot { get; set; } = DriveSync.FindMyDrive;
    private static readonly Dictionary<Layer, string> LayerNames = new() { [Layer.Head] = "ส่วนหัว", [Layer.Body] = "ลำตัว", [Layer.Legs] = "กางเกง" };
    private static readonly (Tool Tool, string Icon, string Name, string Key)[] Tools =
    [
        (Tool.Select, "\uE8B3", "เลือก", "M"),
        (Tool.Pencil, "\uE70F", "ดินสอ", "B"), (Tool.Eraser, "\uE75C", "ลบ", "E"), (Tool.Fill, "\uE790", "เทสี", "G"),
        (Tool.Pick, "\uEF3C", "ดูดสี", "I"), (Tool.Lighten, "\uE706", "สว่างขึ้น", "L"), (Tool.Darken, "\uE708", "เข้มขึ้น", "D"),
    ];

    private readonly GamePaths paths;
    private readonly Poser poser;
    private readonly CharacterRenderer renderer;
    private readonly CharacterLook look = LookStore.Load(LookPath);
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(Motion.TickMs) };
    private readonly List<Memento> undo = [];
    private readonly List<Memento> redo = [];
    private readonly uint[] templateColors = [0xFF5B5F97, 0xFFF4F1EA, 0xFFFF8FA3];
    private readonly Dictionary<Cell, (ToggleButton Button, Image Image, TextBlock Label)> cells = [];
    private readonly HashSet<int> touched = [];
    private readonly List<(ToggleButton Chip, FrameworkElement Dot, List<Cell> Cells)> chips = [];
    private readonly AppSettings settings = AppSettings.Load(SettingsPath);
    private readonly ColorLibrary library = new(LibraryPath, PalettePath);
    private const string UnnamedExports = "Untitled";
    private readonly DriveSync drive = new(DataFolder, () => DriveRoot());
    private readonly Dictionary<string, string> unsynced = [];
    private readonly DispatcherTimer settingsSync = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer autosave = new();

    private VanityProject project = null!;
    private string? projectPath;
    private string savedJson = "";
    private Layer layer = Layer.Head;
    private Cell cell;
    private Tool tool = Tool.Pencil;
    private Tool strokeTool;
    private Motion motion = Motion.Walk;
    private uint color;
    private Selection? selection;
    private Selection? clipboard;
    private (VanitySet, Layer, Cell) selectedAt;
    private Selection? dragged;
    private (int X, int Y)? dragFrom;
    private (int X, int Y) dragTo;
    private (string Name, string Key, string Tip, Action Run, Func<bool> Can)[] selectActions = [];
    private bool dragMoved;
    private bool repeatSaved;
    private bool dragSaved;
    private bool dragAdds;
    private bool dragMenu;
    private int tick;
    private bool loading;
    private bool shadeRemembered;
    private bool autosaving;
    private string? statusBeforeFocus;

    public MainWindow()
    {
        InitializeComponent();
        paths = LocateGame();
        var assets = new GameAssets(paths);
        poser = new Poser(assets);
        renderer = new CharacterRenderer(assets);
        look.Hair = Math.Clamp(look.Hair, 1, renderer.HairCount);

        BuildChoices();
        PopupToggle(LookButton, LookPopup);
        PopupToggle(ViewButton, ViewPopup);
        PopupToggle(TemplateButton, TemplatePopup);
        Library.Current = () => color;
        Library.Picked += c => SetColor(c);
        Library.Hovered += FocusColor;
        Library.Told += Say;
        Library.Changed += SaveLibrary;
        (GridCheck.IsChecked, BodyCheck.IsChecked, SkinCheck.IsChecked) = (settings.Grid, settings.Ghost, settings.GhostHiddenSkin);
        Canvas.ShowGrid = settings.Grid;
        autosave.Tick += (_, _) => Autosave();
        UseSettings();
        Library.Show(library);
        Picker.Changed += c => SetColor(c, false);
        Canvas.StrokeStarted += OnStrokeStarted;
        Canvas.Painted += OnPainted;
        Canvas.StrokeEnded += EndStroke;
        SetColor(templateColors[0]);
        LoadProject(NewProject(), null);
        timer.Tick += (_, _) =>
        {
            tick++;
            RefreshPreview();
        };
        timer.Start();
        PreviewKeyDown += OnKey;
        PreviewKeyUp += OnKeyUp;
        Deactivated += (_, _) => Canvas.Cursor = Cursors.Cross;
        Closing += (_, e) =>
        {
            e.Cancel = !ConfirmDiscard();
            if (e.Cancel) return;
            autosave.Stop();
            DropRecovery();
            if (settingsSync.IsEnabled) SyncSettings();
        };
        settingsSync.Tick += (_, _) => SyncSettings();
        Loaded += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            SyncSettings();
            OfferRecovery();
        }, DispatcherPriority.ApplicationIdle);
        Say("วาดเฟรมหลักเฟรมเดียว โปรแกรมจัดท่าที่เหลือให้ ส่วนเฟรมไหนอยากแก้เองก็คลิกแล้ววาดทับได้เลย");
        Guarded(() =>
        {
            if (library.Load() is { } broken) Say($"อ่านไฟล์คลังสีไม่ได้ จึงเริ่มใหม่ และเก็บไฟล์เดิมไว้ที่ {broken}");
        });
        Library.Show(library);
        ShowColorPlace();
    }

    private VanitySet Current => (VanitySet)SetBox.SelectedItem;

    private Sheet ActiveSheet => Current.Sheet(layer);

    private static VanityProject NewProject() => new() { Author = "", Sets = [Templates.Starter("MyVanity")] };

    private GamePaths LocateGame()
    {
        if (settings is { Terraria: { } terraria, TModLoader: { } loader } && TerrariaLocator.IsTerraria(terraria) && TerrariaLocator.IsTModLoader(loader))
            return new GamePaths(terraria, loader);
        if (TerrariaLocator.Find() is { } found) return found;
        settings.Terraria = AskFolder("เลือกโฟลเดอร์ Terraria", TerrariaLocator.IsTerraria);
        settings.TModLoader = AskFolder("เลือกโฟลเดอร์ tModLoader", TerrariaLocator.IsTModLoader);
        settings.Save(SettingsPath);
        return new GamePaths(settings.Terraria, settings.TModLoader);
    }

    private static string AskFolder(string title, Func<string, bool> valid)
    {
        while (true)
        {
            var dialog = new OpenFolderDialog { Title = title };
            if (dialog.ShowDialog() != true) throw new InvalidOperationException("ต้องมี Terraria และ tModLoader ในเครื่องจึงจะใช้โปรแกรมนี้ได้");
            if (valid(dialog.FolderName)) return dialog.FolderName;
            MessageBox.Show("ไม่พบไฟล์เกมในโฟลเดอร์นี้ ลองเลือกใหม่", AppTitle);
        }
    }

    private void BuildChoices()
    {
        AddPicks(PageTabs, Page.Draw, ShowPage, (Page.Draw, "1  วาด"), (Page.Items, "2  ไอเทม"), (Page.Publish, "3  เผยแพร่"));
        foreach (ToggleButton tab in PageTabs.Children) tab.Style = (Style)FindResource("PageTab");
        BuildSelectActions();
        AddPicks(ToolPanel, tool, ChooseTool, [.. Tools.Select(t => (t.Tool, t.Name))]);
        foreach (var (button, info) in ToolPanel.Children.OfType<ToggleButton>().Zip(Tools))
        {
            var icon = new TextBlock { Text = info.Icon, FontFamily = (FontFamily)FindResource("Icons"), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center };
            var name = new TextBlock { Text = info.Name, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
            button.Style = (Style)FindResource("Tool");
            button.Content = new StackPanel { Children = { icon, name } };
            button.ToolTip = $"{info.Name} ({info.Key})";
            AutomationProperties.SetName(button, info.Name);
        }
        AddPicks(SizePanel, 1, s => Canvas.BrushSize = s, (1, "1"), (2, "2"), (3, "3"));
        AddPicks(LayerPanel, layer, SelectLayer, (Layer.Head, LayerNames[Layer.Head]), (Layer.Body, LayerNames[Layer.Body]), (Layer.Legs, LayerNames[Layer.Legs]));
        AddPicks(PosePanel, motion, m => motion = m, [.. Motion.All.Select(m => (m, m.Name))]);
        AddPicks(GenderPanel, look.Male, SetGender, (true, "ชาย"), (false, "หญิง"));

        HairBox.ItemsSource = new Dictionary<HairMode, string>
        {
            [HairMode.Hidden] = "ซ่อนผม เห็นหน้า",
            [HairMode.HatHair] = "ผมแบบใส่หมวก",
            [HairMode.FullHair] = "เห็นผมเต็ม",
            [HairMode.HideHead] = "ซ่อนทั้งหัว",
        };
        LegBox.ItemsSource = new Dictionary<LegStyle, string>
        {
            [LegStyle.Pants] = "กางเกง: ขยับตามขา",
            [LegStyle.Skirt] = "กระโปรง: ช่วงบนนิ่ง เท้าขยับ",
            [LegStyle.Robe] = "ชุดคลุมยาว: นิ่งทั้งชิ้น",
        };
        IngredientBox.ItemsSource = ModExporter.Ingredients;
        StationBox.ItemsSource = ModExporter.Stations;
        RarityBox.ItemsSource = ModExporter.Rarities;

        string[] tips = ["สีหลัก", "สีรอง", "สีเน้น"];
        for (int i = 0; i < templateColors.Length; i++)
        {
            int k = i;
            var chip = Swatches.Make(templateColors[i], 40);
            chip.ToolTip = tips[i];
            chip.Click += (_, _) =>
            {
                if (!HasSolidColor()) return;
                templateColors[k] = color;
                chip.Background = Swatches.BrushOf(color);
            };
            TemplateColors.Children.Add(chip);
        }
    }

    private void AddPicks<T>(Panel panel, T initial, Action<T> choose, params (T Value, string Text)[] items) where T : notnull
    {
        foreach (var (value, text) in items)
        {
            var b = new ToggleButton { Content = text, Tag = value, Style = (Style)FindResource("Pick"), IsChecked = value.Equals(initial) };
            b.Click += (_, _) =>
            {
                Check(panel, value);
                choose(value);
            };
            panel.Children.Add(b);
        }
    }

    private static void Check(Panel panel, object value)
    {
        foreach (ToggleButton b in panel.Children) b.IsChecked = b.Tag.Equals(value);
    }

    private void LoadProject(VanityProject p, string? path)
    {
        project = p;
        projectPath = path;
        undo.Clear();
        redo.Clear();
        ModPanel.DataContext = p;
        foreach (var set in p.Sets) DeriveSet(set);
        savedJson = p.ToJson();
        ReloadSets(0);
        ShowIcon();
        Title = $"{(path is null ? "โปรเจกต์ใหม่" : Path.GetFileName(path))} - {AppTitle}";
    }

    private void ReloadSets(int index)
    {
        SetBox.ItemsSource = null;
        SetBox.ItemsSource = project.Sets;
        SetBox.SelectedIndex = index;
    }

    private void OnSetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SetBox.SelectedItem is not null) SelectLayer(layer);
    }

    private void SelectLayer(Layer value)
    {
        layer = value;
        cell = Poser.MasterOf(value, value == Layer.Body ? new Cell(0, 0) : default);
        Check(LayerPanel, value);

        loading = true;
        ItemPanel.DataContext = null;
        ItemPanel.DataContext = Current;
        loading = false;

        TemplatePanel.Children.Clear();
        foreach (var template in Templates.For(value))
        {
            var b = new Button { Content = template.Name };
            b.Click += (_, _) =>
            {
                Remember();
                template.Apply(Current, new Palette(templateColors[0], templateColors[1], templateColors[2]));
                SelectLayer(layer);
            };
            TemplatePanel.Children.Add(b);
        }
        BuildFrames();
        RefreshAll();
    }

    private void BuildFrames()
    {
        CellPanel.Children.Clear();
        PartPanel.Children.Clear();
        FramePanel.Children.Clear();
        cells.Clear();
        chips.Clear();
        var sheet = ActiveSheet;
        var all = Enumerable.Range(0, sheet.Cols * sheet.Rows).Select(i => new Cell(i % sheet.Cols, i / sheet.Cols)).Where(c => poser.IsUsed(layer, c)).ToList();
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

    private void ShowPage(Page page)
    {
        CommitFocus();
        (DrawPage.Visibility, ItemPage.Visibility, PublishPage.Visibility) = (Shown(page == Page.Draw), Shown(page == Page.Items), Shown(page == Page.Publish));
        ColorArea.Visibility = Shown(page == Page.Draw);
    }

    private static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    private static void PopupToggle(ToggleButton button, Popup popup)
    {
        button.Click += (_, _) => popup.IsOpen = button.IsChecked == true;
        popup.Opened += (_, _) => button.IsHitTestVisible = false;
        popup.Closed += (_, _) =>
        {
            button.IsHitTestVisible = true;
            button.IsChecked = false;
        };
    }

    private void OnMenu(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }

    private void DeriveSet(VanitySet set)
    {
        poser.Derive(set.Head, set.LegStyle);
        poser.Derive(set.Body, set.LegStyle);
        poser.Derive(set.Legs, set.LegStyle);
    }

    private void RefreshAll()
    {
        FocusColor(null);
        if (project.IconPng is null) ShowIcon();
        DeriveSet(Current);
        RefreshCanvas();
        RefreshPreview();
        foreach (var (c, view) in cells)
        {
            view.Image.Source = Imaging.ToBitmap(ActiveSheet.GetCell(c), Sheet.CellW, Sheet.CellH);
            view.Button.IsChecked = c == cell;
            bool own = ActiveSheet.IsCustom(c) && !Poser.IsMaster(layer, c);
            view.Label.Text = Poser.IsMaster(layer, c) ? $"{FrameGroups.Name(layer, c)} (หลัก)" : own ? $"{FrameGroups.Name(layer, c)} (แก้เอง)" : FrameGroups.Name(layer, c);
        }
        foreach (var (chip, dot, members) in chips)
        {
            int edited = members.Count(c => ActiveSheet.IsCustom(c) && !Poser.IsMaster(layer, c));
            dot.Visibility = Shown(edited > 0);
            chip.ToolTip = edited > 0 ? $"แก้เอง {edited} เฟรม" : null;
        }
        foreach (var (thumb, l) in new[] { (HeadThumb, Layer.Head), (BodyThumb, Layer.Body), (LegsThumb, Layer.Legs) })
            thumb.Source = Imaging.ToBitmap(Current.Sheet(l).GetCell(default), Sheet.CellW, Sheet.CellH);
        bool master = Poser.IsMaster(layer, cell), custom = ActiveSheet.IsCustom(cell);
        AutoButton.Visibility = custom && !master ? Visibility.Visible : Visibility.Collapsed;
        CellInfo.Text = master ? $"{CellName(cell)}: เฟรมหลัก วาดที่นี่แล้วเฟรมอื่นเปลี่ยนตาม"
            : custom ? $"{CellName(cell)}: วาดเองแล้ว ไม่เปลี่ยนตามเฟรมหลัก"
            : $"{CellName(cell)}: อัตโนมัติ ถ้าวาดทับจะแยกเป็นเฟรมที่วาดเอง";
        RefreshUsedColors();
        UndoButton.IsEnabled = undo.Count > 0;
        RedoButton.IsEnabled = redo.Count > 0;
    }

    private void RefreshCanvas()
    {
        uint[]? under = null;
        if (BodyCheck.IsChecked == true)
        {
            int frame = layer == Layer.Body ? BodyFrames.FrameShowing(cell) : cell.Row;
            bool male = look.Male;
            if (layer == Layer.Body && cell.Col < 2) look.Male = cell.Row < 2;
            under = renderer.Render(Current, look, frame, frame is >= 1 and <= 4 && layer != Layer.Legs ? 0 : frame, allSkin: settings.GhostHiddenSkin);
            look.Male = male;
            if (layer == Layer.Body && BodyFrames.Bob(frame) != 0)
                under = [.. new uint[Sheet.CellW], .. under[..^Sheet.CellW]];
        }
        Canvas.Show(under, ActiveSheet.GetCell(cell));
        ShowSelection();
    }

    private void RefreshPreview()
    {
        var (body, legs) = motion.At(tick);
        Preview.Source = Imaging.ToBitmap(renderer.Render(Current, look, body, legs), Sheet.CellW, Sheet.CellH);
        HairLabel.Text = $"ทรงผม {look.Hair}";
    }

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

    private Memento Capture() => new(Current, Current.Head.Clone(), Current.Body.Clone(), Current.Legs.Clone(),
        Current.Hair, Current.ShowHands, Current.HideTopSkin, Current.HideLegSkin, Current.LegStyle, selection, selectedAt);

    private void Remember()
    {
        undo.Add(Capture());
        if (undo.Count > UndoLimit) undo.RemoveAt(0);
        redo.Clear();
    }

    private void Restore(List<Memento> from, List<Memento> to)
    {
        if (from.Count == 0 || Canvas.IsDrawing) return;
        var m = from[^1];
        from.RemoveAt(from.Count - 1);
        if (Current != m.Set) SetBox.SelectedItem = m.Set;
        to.Add(Capture());
        m.Set.Head.CopyFrom(m.Head);
        m.Set.Body.CopyFrom(m.Body);
        m.Set.Legs.CopyFrom(m.Legs);
        (m.Set.Hair, m.Set.ShowHands, m.Set.HideTopSkin, m.Set.HideLegSkin, m.Set.LegStyle) = (m.Hair, m.Hands, m.TopSkin, m.LegSkin, m.Style);
        loading = true;
        ItemPanel.DataContext = null;
        ItemPanel.DataContext = Current;
        loading = false;
        (selection, selectedAt) = (m.Selection, m.SelectedAt);
        RefreshAll();
    }

    private void OnUndo(object sender, RoutedEventArgs e) => Restore(undo, redo);

    private void OnRedo(object sender, RoutedEventArgs e) => Restore(redo, undo);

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
        if (!Poser.IsMaster(layer, cell)) sheet.SetCustom(cell, true);
        if (strokeTool == Tool.Fill)
        {
            Fill(sheet, x, y);
        }
        else
        {
            foreach (var (px, py) in UnderBrush(x, y)) PaintPixel(sheet, px, py);
        }
        poser.Derive(sheet, Current.LegStyle);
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
        if (!Poser.IsMaster(layer, cell)) sheet.SetCustom(cell, true);
        foreach (var (x, y) in solid) sheet.Set(cell, x, y, Argb.Shade(sheet.Get(cell, x, y), amount));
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
        if (!Poser.IsMaster(layer, cell)) ActiveSheet.SetCustom(cell, true);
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
            poser.Derive(ActiveSheet, Current.LegStyle);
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
        if (!Poser.IsMaster(layer, cell)) ActiveSheet.SetCustom(cell, true);
        RefreshAll();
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
        if (e.Key == Key.Escape && new[] { LookPopup, ViewPopup, TemplatePopup }.FirstOrDefault(p => p.IsOpen) is { } open)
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

    private void OnViewOption(object sender, RoutedEventArgs e)
    {
        (settings.Grid, settings.Ghost, settings.GhostHiddenSkin) = (GridCheck.IsChecked == true, BodyCheck.IsChecked == true, SkinCheck.IsChecked == true);
        Canvas.ShowGrid = settings.Grid;
        Guarded(() => settings.Save(SettingsPath));
        RefreshCanvas();
    }

    private void OnOption(object sender, RoutedEventArgs e)
    {
        if (!loading && SetBox.SelectedItem is not null) RefreshAll();
    }

    private void OnCellWheel(object sender, MouseWheelEventArgs e)
    {
        CellScroll.ScrollToHorizontalOffset(CellScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void OnResetCell(object sender, RoutedEventArgs e)
    {
        Remember();
        ActiveSheet.SetCustom(cell, false);
        RefreshAll();
    }

    private void OnFlip(object sender, RoutedEventArgs e) => PreviewFlip.ScaleX *= -1;

    private void SetGender(bool male)
    {
        look.Male = male;
        KeepLook();
    }

    private void OnPrevHair(object sender, RoutedEventArgs e) => ChangeHair(-1);

    private void OnNextHair(object sender, RoutedEventArgs e) => ChangeHair(1);

    private void ChangeHair(int step)
    {
        look.Hair = (look.Hair - 1 + step + renderer.HairCount) % renderer.HairCount + 1;
        KeepLook();
    }

    private void OnHairColor(object sender, RoutedEventArgs e)
    {
        if (!HasSolidColor()) return;
        look.HairColor = color;
        KeepLook();
    }

    private void OnSkinColor(object sender, RoutedEventArgs e)
    {
        if (!HasSolidColor()) return;
        look.Skin = color;
        KeepLook();
    }

    private void KeepLook()
    {
        RefreshAll();
        Guarded(() => LookStore.Save(LookPath, look));
        QueueSettingsSync();
    }

    private void SaveLibrary()
    {
        Guarded(library.Save);
        ShowColorPlace();
        QueueSettingsSync();
    }

    private void UseSettings()
    {
        Canvas.SetBackground(settings.Canvas);
        autosave.Stop();
        if (settings.AutosaveMinutes > 0)
        {
            autosave.Interval = TimeSpan.FromMinutes(settings.AutosaveMinutes);
            autosave.Start();
        }
        ShowAuthorNote();
    }

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        CommitFocus();
        var window = new SettingsWindow(settings, paths, settings.ProjectFolder ?? ProjectFolder, drive.Enabled) { Owner = this };
        if (window.ShowDialog() != true) return;
        Guarded(() => settings.Save(SettingsPath));
        UseSettings();
        Say("บันทึกการตั้งค่าแล้ว");
        if (window.DriveOn != drive.Enabled) SetDrive(window.DriveOn);
    }

    private void Autosave()
    {
        if (Canvas.IsDrawing || project.ToJson() == savedJson) return;
        try
        {
            if (projectPath is null)
            {
                Directory.CreateDirectory(DataFolder);
                project.Save(RecoveryPath);
                return;
            }
            autosaving = true;
            WriteProject(projectPath, $"บันทึกอัตโนมัติแล้ว {DateTime.Now:HH:mm}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Say($"บันทึกอัตโนมัติไม่สำเร็จ: {ex.Message}");
        }
        finally
        {
            autosaving = false;
        }
    }

    private void OfferRecovery()
    {
        if (!File.Exists(RecoveryPath)) return;
        try
        {
            var found = VanityProject.Load(RecoveryPath);
            if (Ask("พบงานที่ยังไม่ได้บันทึกจากครั้งก่อน เปิดต่อไหม?"))
            {
                LoadProject(found, null);
                savedJson = "";
                return;
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Say($"อ่านงานสำรองไม่ได้: {ex.Message}");
        }
        DropRecovery();
    }

    private static void DropRecovery()
    {
        try
        {
            File.Delete(RecoveryPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex.Message);
        }
    }

    private void ShowAuthorNote()
    {
        var name = AuthorBox.Text.Trim();
        AuthorNote.Text = name.Length > 0 ? "ใช้ชื่อนี้เฉพาะโปรเจกต์นี้" : $"เว้นว่างอยู่ จะใช้ชื่อจากหน้าตั้งค่า: {settings.AuthorOrUser}";
        AuthorDefault.Visibility = Shown(name.Length > 0 && name != settings.AuthorOrUser);
    }

    private void OnAuthorText(object sender, TextChangedEventArgs e) => ShowAuthorNote();

    private void OnAuthorDefault(object sender, RoutedEventArgs e)
    {
        settings.Author = AuthorBox.Text.Trim();
        Guarded(() => settings.Save(SettingsPath));
        ShowAuthorNote();
        Say($"ตั้งชื่อผู้สร้างเริ่มต้นเป็น {settings.Author} แล้ว");
    }

    private void QueueSettingsSync()
    {
        settingsSync.Stop();
        settingsSync.Start();
    }

    private void SyncSettings()
    {
        settingsSync.Stop();
        var colors = SyncFile(LibraryPath, LibraryName, "คลังสี", json => JsonSerializer.Deserialize<List<ColorSet>>(json));
        if (colors == SyncResult.Received)
        {
            Guarded(() => library.Load());
            Library.Show(library);
            ShowColorPlace();
        }
        var character = SyncFile(LookPath, "look.json", "ตัวละคร", json => JsonSerializer.Deserialize<CharacterLook>(json));
        if (character != SyncResult.Received) return;
        look.CopyFrom(LookStore.Load(LookPath));
        look.Hair = Math.Clamp(look.Hair, 1, renderer.HairCount);
        Check(GenderPanel, look.Male);
        RefreshAll();
    }

    private void SyncProject()
    {
        if (projectPath is not { } path) return;
        var name = Path.GetFileName(path);
        if (SyncFile(path, name, $"โปรเจกต์ {name} ", json => VanityProject.FromJson(json)) == SyncResult.Received)
            LoadProject(VanityProject.Load(path), path);
    }

    private SyncResult? SyncFile(string path, string name, string title, Action<string> validate)
    {
        try
        {
            var result = drive.Sync(path, name, conflict => AskSync(title, conflict), validate);
            if (result == SyncResult.Later) unsynced[path] = $"{title.Trim()} ยังไม่ sync";
            else unsynced.Remove(path);
            ShowDriveStatus(result);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            unsynced[path] = DriveStatus.Text = $"{title.Trim()} sync ไม่สำเร็จ";
            Say($"Sync ไม่สำเร็จ งานในเครื่องยังอยู่ครบ: {ex.Message}");
            return null;
        }
    }

    private void ShowDriveStatus(SyncResult result) => DriveStatus.Text = result switch
    {
        SyncResult.Off => "",
        SyncResult.NoDrive => "ไม่พบ Google Drive ในเครื่อง",
        _ when unsynced.Count > 0 => unsynced.Values.First(),
        SyncResult.Nothing => DriveStatus.Text,
        _ => $"ตรงกับโฟลเดอร์ Drive แล้ว {DateTime.Now:HH:mm}",
    };

    private void WriteExports(string title, string folder, IReadOnlyList<(string Name, Func<byte[]> Data)> files)
    {
        foreach (var (name, data) in files) File.WriteAllBytes(Path.Combine(folder, name), data());
        Say($"{title}แล้ว {files.Count} ไฟล์: {folder}{SendExports([.. files.Select(f => Path.Combine(folder, f.Name))])}");
    }

    private string SendExports(IReadOnlyList<string> files)
    {
        var name = projectPath is { } path ? Path.GetFileNameWithoutExtension(path) : project.ModName;
        name = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim('.', ' ');
        var target = Path.Combine(DriveSync.ExportFolder, name.Length > 0 ? name : UnnamedExports);
        try
        {
            var result = files.Select(f => drive.Upload(f, Path.Combine(target, Path.GetFileName(f)))).ToList().Last();
            unsynced.Remove(DriveSync.ExportFolder);
            ShowDriveStatus(result);
            return result switch
            {
                SyncResult.Off => "",
                SyncResult.NoDrive => " แต่ไม่พบ Google Drive จึงยังไม่ได้ส่งขึ้น",
                _ => $" และส่งไปที่ Drive แล้ว: {DriveSync.FolderName}\\{target}",
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unsynced[DriveSync.ExportFolder] = DriveStatus.Text = "ไฟล์ export ส่งขึ้น Drive ไม่สำเร็จ";
            return $" แต่ส่งขึ้น Drive ไม่สำเร็จ: {ex.Message}";
        }
    }

    private SyncChoice AskSync(string title, SyncConflict conflict)
    {
        if (autosaving) return SyncChoice.Later;
        if (Chooser is { } chooser) return chooser(conflict);
        var window = new SyncWindow(title, conflict) { Owner = this };
        window.ShowDialog();
        return window.Choice;
    }

    public static Func<SyncConflict, SyncChoice>? Chooser { get; set; }

    private void SetDrive(bool on)
    {
        Guarded(() => drive.Enabled = on);
        SyncSettings();
        SyncProject();
    }

    private void OnOpenFromDrive(object sender, RoutedEventArgs e)
    {
        if (drive.Folder is not { } folder)
        {
            Say("ไม่พบ Google Drive ในเครื่อง ลองเปิดโปรแกรม Google Drive ก่อน");
            return;
        }
        if (!Directory.Exists(folder))
        {
            Say("ยังไม่มีโปรเจกต์ใน Drive กดบันทึกโปรเจกต์ก่อนหนึ่งครั้ง");
            return;
        }
        PickProject(folder);
    }

    private void PickProject(string? folder)
    {
        if (!ConfirmDiscard()) return;
        var dialog = new OpenFileDialog { Filter = $"Vanity Studio|*{VanityProject.Extension}", InitialDirectory = folder ?? Existing(settings.ProjectFolder) };
        if (dialog.ShowDialog(this) == true) Guarded(() => OpenProject(dialog.FileName));
    }

    private void OpenProject(string path)
    {
        if (drive.Enabled && drive.IsInside(path))
        {
            var name = Path.GetFileName(path);
            var local = drive.LocalCopyOf(name) ?? Path.Combine(settings.ProjectFolder ?? ProjectFolder, name);
            if (!File.Exists(local) && SyncFile(local, name, name, json => VanityProject.FromJson(json)) != SyncResult.Received) return;
            path = local;
        }
        LoadProject(VanityProject.Load(path), path);
        Say($"เปิดแล้ว: {path}");
        SyncProject();
    }

    private void OnAddSet(object sender, RoutedEventArgs e)
    {
        int n = 2;
        while (project.Sets.Any(s => s.Name == $"Vanity{n}")) n++;
        project.Sets.Add(Templates.Starter($"Vanity{n}"));
        ReloadSets(project.Sets.Count - 1);
    }

    private void OnRemoveSet(object sender, RoutedEventArgs e)
    {
        if (project.Sets.Count == 1)
        {
            Say("ต้องมีอย่างน้อยหนึ่งชุด");
            return;
        }
        if (!Ask($"ลบชุด {Current.Name} ออกจากโปรเจกต์? ย้อนกลับไม่ได้")) return;
        var gone = Current;
        undo.RemoveAll(m => m.Set == gone);
        redo.RemoveAll(m => m.Set == gone);
        project.Sets.Remove(gone);
        ReloadSets(0);
    }

    private bool ConfirmDiscard()
    {
        CommitFocus();
        if (project is null || project.ToJson() == savedJson) return true;
        var answer = MessageBox.Show(this, "บันทึกงานที่แก้ไว้ก่อนไหม?", AppTitle, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && SaveProject());
    }

    private void CommitFocus()
    {
        if (Keyboard.FocusedElement is TextBox box) box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    private bool SaveProject()
    {
        CommitFocus();
        if (projectPath is null)
        {
            var dialog = new SaveFileDialog { Filter = $"Vanity Studio|*{VanityProject.Extension}", FileName = project.ModName, InitialDirectory = Existing(settings.ProjectFolder) };
            if (dialog.ShowDialog(this) != true) return false;
            projectPath = dialog.FileName;
        }
        WriteProject(projectPath, $"บันทึกแล้ว: {projectPath}");
        return true;
    }

    private void WriteProject(string path, string message)
    {
        project.Save(path);
        savedJson = project.ToJson();
        DropRecovery();
        Title = $"{Path.GetFileName(path)} - {AppTitle}";
        Say(message);
        SyncProject();
    }

    private static string? Existing(string? folder) => Directory.Exists(folder) ? folder : null;

    private void OnSave(object sender, RoutedEventArgs e) => SaveProject();

    private void OnNew(object sender, RoutedEventArgs e)
    {
        if (ConfirmDiscard()) LoadProject(NewProject(), null);
    }

    private void OnOpen(object sender, RoutedEventArgs e) => PickProject(null);

    private void OnImportPng(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "PNG|*.png", Title = $"นำเข้า sprite sheet {LayerNames[layer]}" };
        if (dialog.ShowDialog(this) != true) return;
        var imported = new Sheet(layer);
        Imaging.ImportPng(dialog.FileName, imported);
        Remember();
        ActiveSheet.CopyFrom(imported);
        RefreshAll();
        Say("นำเข้าแล้ว ทุกเฟรมถูกตั้งเป็นแบบวาดเอง");
    }

    private void OnExportPng(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "เลือกโฟลเดอร์สำหรับ sprite sheet", InitialDirectory = Existing(settings.ExportFolder) };
        if (dialog.ShowDialog(this) != true) return;
        CommitFocus();
        var files = Enum.GetValues<Layer>().Where(Current.IsOn)
            .Select(l => ($"{Current.Name}{l}_{l}.png", (Func<byte[]>)(() => Imaging.SheetPng(Current.Sheet(l))))).ToList();
        if (files.Count == 0)
        {
            Say("ชุดนี้ไม่ได้เปิดใช้ชิ้นไหนเลย จึงไม่มีภาพให้ export");
            return;
        }
        var existing = files.Select(f => f.Item1).Where(n => File.Exists(Path.Combine(dialog.FolderName, n))).ToList();
        if (existing.Count > 0 && !Ask($"มีไฟล์ {string.Join(", ", existing)} อยู่แล้ว เขียนทับไหม?")) return;
        Guarded(() => WriteExports("Export PNG ", dialog.FolderName, files));
    }

    private void OnExportActions(object sender, RoutedEventArgs e)
    {
        CommitFocus();
        var options = new ActionWindow(color, settings) { Owner = this };
        if (options.ShowDialog() != true) return;
        var folder = new OpenFolderDialog { Title = "เลือกโฟลเดอร์สำหรับ GIF / ภาพท่า", InitialDirectory = Existing(settings.ExportFolder) };
        if (folder.ShowDialog(this) != true) return;
        Guarded(() =>
        {
            var files = ActionExporter.Files(renderer, Current, look, PreviewFlip.ScaleX < 0, options.Options);
            var existing = files.Select(f => f.Name).Where(n => File.Exists(Path.Combine(folder.FolderName, n))).ToList();
            if (existing.Count > 0 && !Ask($"มีไฟล์ {string.Join(", ", existing)} อยู่แล้ว เขียนทับไหม?")) return;
            WriteExports("Export ท่าทาง", folder.FolderName, files);
        });
    }

    private void OnExportSource(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "เลือกโฟลเดอร์ที่จะวางซอร์ส mod", InitialDirectory = Directory.Exists(paths.ModSources) ? paths.ModSources : null };
        if (dialog.ShowDialog(this) != true) return;
        CommitFocus();
        Guarded(() =>
        {
            var folder = Path.Combine(dialog.FolderName, project.ModName);
            if (WriteSource(folder)) Say($"Export ซอร์สแล้ว: {folder}");
        });
    }

    private bool WriteSource(string folder)
    {
        ModExporter.Validate(project);
        if (!ModExporter.IsForeign(folder))
        {
            var edited = ModExporter.EditedByHand(folder);
            if (edited.Count > 0 && !Ask($"ไฟล์โค้ดเหล่านี้ถูกแก้เองหลัง export ครั้งก่อน และจะถูกเขียนทับ:\n{string.Join("\n", edited)}\n\nทำต่อไหม?")) return false;
        }
        ModExporter.Write(project, folder, settings.AuthorOrUser);
        return true;
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        CommitFocus();
        await GuardedAsync(async () =>
        {
            ModExporter.Validate(project);
            var folder = Path.Combine(paths.ModSources, project.ModName);
            var target = Path.Combine(paths.Mods, project.ModName + ".tmod");
            if (File.Exists(target) && !File.Exists(Path.Combine(folder, ModExporter.Marker)) && !ModExporter.IsForeign(folder)
                && !Ask($"มี {project.ModName}.tmod ในโฟลเดอร์ Mods อยู่แล้ว และไม่ได้มาจากโปรแกรมนี้ เขียนทับไหม?")) return;
            if (!WriteSource(folder)) return;
            await RunBuild(folder, async tmod =>
            {
                await ModBuilder.Install(tmod, paths.Mods);
                bool enabled = ModBuilder.Enable(paths.Mods, project.ModName);
                Say($"ติดตั้งแล้ว เปิด tModLoader หรือกด Reload Mods ได้เลย{(enabled ? "" : " แต่ต้องเปิดใช้ mod ในเกมเอง")}: {target}");
            });
        });
    }

    private async void OnExportTmod(object sender, RoutedEventArgs e)
    {
        CommitFocus();
        await GuardedAsync(async () =>
        {
            ModExporter.Validate(project);
            var dialog = new OpenFolderDialog { Title = $"เลือกโฟลเดอร์สำหรับ {project.ModName}.tmod", InitialDirectory = Existing(settings.ExportFolder) };
            if (dialog.ShowDialog(this) != true) return;
            var target = Path.Combine(dialog.FolderName, project.ModName + ".tmod");
            if (File.Exists(target) && !Ask($"มี {Path.GetFileName(target)} อยู่แล้ว เขียนทับไหม?")) return;
            var work = Directory.CreateTempSubdirectory("VanityStudio");
            try
            {
                var folder = Path.Combine(work.FullName, "ModSources", project.ModName);
                ModExporter.Write(project, folder, settings.AuthorOrUser);
                await RunBuild(folder, async tmod =>
                {
                    await ModBuilder.Install(tmod, dialog.FolderName);
                    Say($"Export แล้ว: {target}");
                });
            }
            finally
            {
                DeleteWork(work);
            }
        });
    }

    private async Task RunBuild(string folder, Func<string, Task> deliver)
    {
        var work = Directory.CreateTempSubdirectory("VanityStudioBuild");
        LogBox.Clear();
        LogPanel.Visibility = Visibility.Visible;
        Say("กำลัง build ด้วย tModLoader...");
        InstallButton.IsEnabled = BuildButton.IsEnabled = false;
        try
        {
            var result = await ModBuilder.Build(paths, folder, work.FullName, line => Dispatcher.BeginInvoke(() =>
            {
                LogBox.AppendText(line + "\n");
                LogBox.ScrollToEnd();
            }));
            if (result.Ok) await deliver(result.TmodPath!);
            else Say("Build ไม่ผ่าน สาเหตุอยู่ในช่อง log ด้านล่าง ไฟล์ mod เดิมในเกมยังอยู่ครบ");
        }
        finally
        {
            DeleteWork(work);
            InstallButton.IsEnabled = BuildButton.IsEnabled = true;
        }
    }

    private static void DeleteWork(DirectoryInfo work)
    {
        try
        {
            work.Delete(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex.Message);
        }
    }

    private void SetIcon(byte[]? image)
    {
        project.IconPng = image is null ? null : Convert.ToBase64String(Imaging.FitIcon(image, Imaging.WorkshopIconSize));
        ShowIcon();
    }

    private void ShowIcon() => Guarded(() => IconView.Source = BitmapFrame.Create(
        new MemoryStream(Imaging.ProjectIcon(project, Imaging.ModIconSize)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));

    private void OnIconFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "รูปภาพ|*.png;*.jpg;*.jpeg;*.bmp", Title = "เลือกรูป thumbnail" };
        if (dialog.ShowDialog(this) == true) Guarded(() => SetIcon(File.ReadAllBytes(dialog.FileName)));
    }

    private void OnIconCharacter(object sender, RoutedEventArgs e)
    {
        const int side = Sheet.CellH;
        var figure = renderer.Render(Current, look, 0, 0);
        var square = new uint[side * side];
        Array.Fill(square, IconSky);
        for (int i = 0; i < figure.Length; i++)
        {
            int at = i / Sheet.CellW * side + (side - Sheet.CellW) / 2 + i % Sheet.CellW;
            square[at] = Argb.Over(figure[i], IconSky);
        }
        const int scale = Imaging.WorkshopIconSize / side;
        SetIcon(Imaging.Png(Imaging.Upscale(square, side, side, scale), side * scale, side * scale));
    }

    private void OnIconAuto(object sender, RoutedEventArgs e) => SetIcon(null);

    private void OnModText(object sender, TextChangedEventArgs e)
    {
        int letters = ModText.Text.Count(char.IsLetterOrDigit), missing = ModExporter.WorkshopDescriptionLetters - letters;
        ModTextNote.Text = missing > 0 ? $"ถ้าจะลง Steam Workshop ต้องเขียนเพิ่มอีก {missing} ตัวอักษร" : "ยาวพอสำหรับ Steam Workshop แล้ว";
    }

    private void OnCloseLog(object sender, RoutedEventArgs e) => LogPanel.Visibility = Visibility.Collapsed;

    private void Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is ExportException or IOException or UnauthorizedAccessException)
        {
            Fail(ex);
        }
    }

    private async Task GuardedAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is ExportException or IOException or UnauthorizedAccessException)
        {
            Fail(ex);
        }
    }

    private void Fail(Exception ex)
    {
        Say(ex.Message);
        MessageBox.Show(this, ex.Message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private bool Ask(string question) =>
        MessageBox.Show(this, question, AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private void Say(string message) => Status.Text = message;
}
