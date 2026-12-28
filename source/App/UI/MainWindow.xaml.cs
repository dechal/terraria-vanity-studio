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

    private static readonly Dictionary<LegStyle, string> LegNames = new()
    {
        [LegStyle.Pants] = "กางเกง",
        [LegStyle.Skirt] = "กระโปรง",
        [LegStyle.Robe] = "ชุดคลุมยาว",
    };

    private static readonly Dictionary<LegStyle, string> LegHints = new()
    {
        [LegStyle.Pants] = "ขยับทีละขา",
        [LegStyle.Skirt] = "ผืนกระโปรงนิ่ง ขาและเท้าขยับ",
        [LegStyle.Robe] = "ทั้งผืนนิ่ง ชายผ้าขยับตามก้าว",
    };

    private sealed record Memento(VanitySet Set, Sheet Head, Sheet Body, Sheet Legs, HairMode Hair, bool Hands, bool TopSkin, bool LegSkin, LegStyle Style, Selection? Selection, (VanitySet, Layer, Cell) SelectedAt);

    private const int UndoLimit = 100;
    private const int MaxSwatches = 32;
    private const int AllTileScale = 4;
    private const int SpreadTileScale = 3;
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
        PopupToggle(SpreadButton, SpreadPopup);
        SpreadPopup.Opened += (_, _) => BuildSpread();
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
        AddPicks(LegPanel, LegStyle.Auto, SetLegStyle, (LegStyle.Auto, "อัตโนมัติ"), (LegStyle.Pants, LegNames[LegStyle.Pants]), (LegStyle.Skirt, LegNames[LegStyle.Skirt]), (LegStyle.Robe, LegNames[LegStyle.Robe]));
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
        foreach (var set in p.Sets)
        {
            poser.Adopt(set);
            DeriveSet(set);
        }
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
        foreach (var piece in Enum.GetValues<Layer>()) poser.Derive(set, piece);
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
            view.Label.Text = TileName(c);
        }
        foreach (var (chip, dot, members) in chips)
        {
            int edited = members.Count(c => ActiveSheet.IsCustom(c) && !Poser.IsMaster(layer, c));
            dot.Visibility = Shown(edited > 0);
            chip.ToolTip = edited > 0 ? $"แก้เอง {edited} เฟรม" : null;
        }
        foreach (var (thumb, l) in new[] { (HeadThumb, Layer.Head), (BodyThumb, Layer.Body), (LegsThumb, Layer.Legs) })
            thumb.Source = Imaging.ToBitmap(Current.Sheet(l).GetCell(default), Sheet.CellW, Sheet.CellH);
        bool master = Poser.IsMaster(layer, cell), custom = ActiveSheet.IsCustom(cell), frozen = ActiveSheet.IsFrozen(cell);
        int ownFrames = OwnFrames().Count();
        AutoButton.Visibility = custom && !master ? Visibility.Visible : Visibility.Collapsed;
        AutoAllButton.Visibility = Shown(ownFrames > 1);
        SpreadButton.Visibility = Shown(custom && !master && !frozen);
        if (AllButton.IsChecked == true) BuildAllPoses();
        Check(LegPanel, Current.LegChoice);
        var found = poser.ShapeOf(Current).Style;
        LegFound.Text = (Current.LegChoice == LegStyle.Auto ? $"ดูจากที่วาดแล้วเป็น{LegNames[found]} " : "") + LegHints[found];
        CellInfo.Text = master ? $"{CellName(cell)}: เฟรมหลัก วาดที่นี่แล้วเฟรมอื่นเปลี่ยนตาม"
            : frozen ? $"{CellName(cell)}: วาดเองทั้งเฟรม ไม่เปลี่ยนตามเฟรมหลัก"
            : custom ? $"{CellName(cell)}: แก้เอง {ActiveSheet.OwnCount(cell)} จุด ที่เหลือยังเปลี่ยนตามเฟรมหลัก"
            : $"{CellName(cell)}: อัตโนมัติ ถ้าวาดทับ เฉพาะจุดที่วาดจะคงไว้";
        RefreshUsedColors();
        UndoButton.IsEnabled = undo.Count > 0;
        RedoButton.IsEnabled = redo.Count > 0;
    }

    private void RefreshCanvas()
    {
        uint[]? under = null;
        if (BodyCheck.IsChecked == true)
        {
            under = CharacterIn(cell, settings.GhostHiddenSkin);
            if (layer == Layer.Body && BodyFrames.Bob(BodyFrames.FrameShowing(cell)) != 0)
                under = [.. new uint[Sheet.CellW], .. under[..^Sheet.CellW]];
        }
        Canvas.Show(under, ActiveSheet.GetCell(cell));
        ShowSelection();
    }

    private uint[] CharacterIn(Cell c, bool allSkin)
    {
        int frame = layer == Layer.Body ? BodyFrames.FrameShowing(c) : c.Row;
        bool male = look.Male;
        if (layer == Layer.Body && c.Col < 2) look.Male = c.Row < 2;
        var pixels = renderer.Render(Current, look, frame, frame is >= 1 and <= 4 && layer != Layer.Legs ? 0 : frame, allSkin: allSkin);
        look.Male = male;
        return pixels;
    }

    private void RefreshPreview()
    {
        var (body, legs) = motion.At(tick);
        Preview.Source = Imaging.ToBitmap(renderer.Render(Current, look, body, legs), Sheet.CellW, Sheet.CellH);
        HairLabel.Text = $"ทรงผม {look.Hair}";
    }

    private Memento Capture() => new(Current, Current.Head.Clone(), Current.Body.Clone(), Current.Legs.Clone(),
        Current.Hair, Current.ShowHands, Current.HideTopSkin, Current.HideLegSkin, Current.LegChoice, selection, selectedAt);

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
        (m.Set.Hair, m.Set.ShowHands, m.Set.HideTopSkin, m.Set.HideLegSkin, m.Set.LegChoice) = (m.Hair, m.Hands, m.TopSkin, m.LegSkin, m.Style);
        loading = true;
        ItemPanel.DataContext = null;
        ItemPanel.DataContext = Current;
        loading = false;
        (selection, selectedAt) = (m.Selection, m.SelectedAt);
        RefreshAll();
    }

    private void OnUndo(object sender, RoutedEventArgs e) => Restore(undo, redo);

    private void OnRedo(object sender, RoutedEventArgs e) => Restore(redo, undo);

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
