using System.IO;
using VanityStudio.Core;

string outDir = Path.GetFullPath(args[0]);
Directory.CreateDirectory(outDir);
int failed = 0;
void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
    if (!ok) failed++;
}

var paths = TerrariaLocator.Find() ?? throw new InvalidOperationException("Terraria / tModLoader not found");
var assets = new GameAssets(paths);
var poser = new Poser(assets);
var renderer = new CharacterRenderer(assets);
var look = new CharacterLook();

var project = new VanityProject { ModName = "StudioCheckMod", DisplayName = "Studio Check", Description = "check" };
var combos = new[] { (0, 0, 0, 0xFF5B5F97u), (1, 2, 3, 0xFF7A3B69u), (2, 1, 1, 0xFF2A9D8Fu), (3, 2, 2, 0xFFB23A48u), (4, 1, 2, 0xFFE76F9Bu), (5, 3, 4, 0xFF9AA5B1u) };
foreach (var (h, b, l, color) in combos)
{
    var set = new VanitySet { Name = "Set" + project.Sets.Count, HeadTooltip = "He said \"hi\"\nline \\ two" };
    var pal = new Palette(color, 0xFFF4F1EA, 0xFFF2C14E);
    Templates.For(Layer.Head).ElementAt(h).Apply(set, pal);
    Templates.For(Layer.Body).ElementAt(b).Apply(set, pal);
    Templates.For(Layer.Legs).ElementAt(l).Apply(set, pal);
    foreach (var layer in Enum.GetValues<Layer>()) poser.Derive(set.Sheet(layer), set.LegStyle);
    project.Sets.Add(set);
}

int[] frames = [0, 1, 2, 3, 4, 5, 6, 7, 9, 11, 13, 14, 16, 18];
const int Zoom = 5;
int gw = frames.Length * Sheet.CellW, gh = (project.Sets.Count + 1) * Sheet.CellH;
foreach (bool male in new[] { true, false })
{
    look.Male = male;
    var grid = new uint[gw * gh];
    Array.Fill(grid, 0xFF6FA8DC);
    for (int s = 0; s <= project.Sets.Count; s++)
        for (int f = 0; f < frames.Length; f++)
        {
            int frame = frames[f];
            var px = renderer.Render(s == 0 ? null : project.Sets[s - 1], look, frame, frame is >= 1 and <= 4 ? 0 : frame);
            for (int i = 0; i < px.Length; i++)
            {
                int k = (s * Sheet.CellH + i / Sheet.CellW) * gw + f * Sheet.CellW + i % Sheet.CellW;
                grid[k] = Argb.Over(px[i], grid[k]);
            }
        }
    File.WriteAllBytes(Path.Combine(outDir, male ? "poses-male.png" : "poses-female.png"), Imaging.Png(Imaging.Upscale(grid, gw, gh, Zoom), gw * Zoom, gh * Zoom));
}

var first = project.Sets[0];
Check("arm auto-pose fills every sleeve pixel", Enumerable.Range(0, 36).Select(i => new Cell(i % 9, i / 9)).Where(c => c.Col >= 2)
    .All(c => poser.ArmSleeve(c).Select((m, i) => !m || Argb.A(first.Body.Get(c, i % 20, i / 20)) > 0).All(v => v)));
Check("leg auto-pose fills every leg pixel", Enumerable.Range(0, 20)
    .All(f => poser.Leg(f).Select((m, i) => !m || Argb.A(first.Legs.Get(new Cell(0, f), i % 20, i / 20)) > 0).All(v => v)));

var custom = first.Head.Clone();
var probe = new Cell(0, 7);
custom.SetCustom(probe, true);
custom.Set(probe, 0, 0, 0xFF123456);
poser.Derive(custom, LegStyle.Pants);
Check("custom frame survives auto-pose", custom.Get(probe, 0, 0) == 0xFF123456);

var restored = VanityProject.FromJson(project.ToJson());
Check("project round-trips", restored.ToJson() == project.ToJson() && restored.Sets[3].Body.Pixels.SequenceEqual(project.Sets[3].Body.Pixels));

var png = Path.Combine(outDir, "sheet.png");
File.WriteAllBytes(png, Imaging.SheetPng(first.Body));
var imported = new Sheet(Layer.Body);
Imaging.ImportPng(png, imported);
Check("png sheet round-trips", imported.Pixels.SequenceEqual(first.Body.Pixels));

var src = Path.Combine(outDir, "src", project.ModName);
ModExporter.Write(project, src);
Check("re-export into own folder works", !ModExporter.IsForeign(src) && ModExporter.EditedByHand(src).Count == 0);
var code = Path.Combine(src, project.ModName + ".cs");
File.AppendAllText(code, " ");
Check("hand edits are detected", ModExporter.EditedByHand(src).SequenceEqual([project.ModName + ".cs"]));
ModExporter.Write(project, src);

var foreign = Path.Combine(outDir, "foreign");
Directory.CreateDirectory(foreign);
File.WriteAllText(Path.Combine(foreign, "keep.cs"), "x");
bool refused = false;
try { ModExporter.Write(project, foreign); } catch (ExportException) { refused = true; }
Check("refuses to overwrite another mod", refused && File.ReadAllText(Path.Combine(foreign, "keep.cs")) == "x" && Directory.GetFiles(foreign).Length == 1);

var save = Path.Combine(outDir, "save");
Directory.CreateDirectory(save);
var watch = System.Diagnostics.Stopwatch.StartNew();
var result = await ModBuilder.Build(paths, src, save, l => Console.WriteLine("   | " + l));
Check($"tModLoader builds the mod ({watch.Elapsed.TotalSeconds:F0}s) {result.TmodPath}", result.Ok);

File.WriteAllText(code, "broken");
var broken = await ModBuilder.Build(paths, src, save, _ => { });
Check("broken source is reported as a failed build", !broken.Ok && broken.Log.Length > 0);
ModExporter.Write(project, src);
return failed;
