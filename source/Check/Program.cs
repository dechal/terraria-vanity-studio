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
    foreach (var layer in Enum.GetValues<Layer>()) poser.Derive(set, layer);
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
Check("back hand is tucked away when standing, walking and swinging", Templates.For(Layer.Body).All(t =>
{
    var gloved = new VanitySet();
    t.Apply(gloved, new Palette(0xFF5B5F97, 0xFFF4F1EA, 0xFFF2C14E));
    for (int x = 5; x < 8; x++) gloved.Body.Set(new Cell(2, 0), x, 20, 0xFFFAFBED);
    poser.Derive(gloved, Layer.Body);
    var hidden = new (Cell Cell, int Row)[] { (new(2, 2), 21), (new(3, 2), 19), (new(4, 2), 21), (new(3, 3), 19), (new(5, 3), 17), (new(6, 3), 18) };
    return hidden.All(h => gloved.Body.GetCell(h.Cell)[(h.Row * Sheet.CellW)..].All(p => p == 0)) && gloved.Body.Get(new Cell(4, 3), 15, 18) != 0;
}));
Check("leg auto-pose fills every leg pixel", Enumerable.Range(0, 20)
    .All(f => poser.Leg(f).Select((m, i) => !m || Argb.A(first.Legs.Get(new Cell(0, f), i % 20, i / 20)) > 0).All(v => v)));

Check("leg pieces are recognised", Templates.For(Layer.Legs).All(t =>
{
    var probeSet = new VanitySet();
    t.Apply(probeSet, new Palette(0xFF5B5F97, 0xFFF4F1EA, 0xFFFF8FA3));
    return poser.ShapeOf(probeSet).Style == probeSet.LegStyle;
}));

var skirt = new VanitySet();
string[] art = [".......abbbbc", "......abbbbbbc", "......dddddddd", "........ss.ss", ".......kwwkwwk", ".......kkkkkkk"];
for (int y = 0; y < art.Length; y++)
    for (int x = 0; x < art[y].Length; x++)
        if (art[y][x] != '.') skirt.Legs.Set(default, x, 21 + y, 0xFF000000u | art[y][x]);
skirt.Legs.Set(default, 14, 22, 0xFF000000u | 'c');
skirt.Legs.Set(default, 14, 23, 0xFF000000u | 'd');
poser.Derive(skirt, Layer.Legs);
var stand = skirt.Legs.GetCell(default);
Check("skirt stays whole while walking", poser.ShapeOf(skirt) is { Style: LegStyle.Skirt, Hem: 23 } && Enumerable.Range(6, 14).All(f =>
{
    var walk = skirt.Legs.GetCell(new Cell(0, f));
    int up = -BodyFrames.Bob(f) * Sheet.CellW;
    return Enumerable.Range(21 * Sheet.CellW, 3 * Sheet.CellW).All(i => walk[i - up] == stand[i]);
}));
Check("each step keeps a full shoe on the ground", Enumerable.Range(6, 14).All(f =>
    LegShape.Row(skirt.Legs.GetCell(new Cell(0, f)), 26) is { Width: >= 5, Solid: true }));

string[] trousers = [".......abbbbba", ".......abbbbba", "......abbaabba", "......abbaabba", "......deeddeeed", "......ddddddddd"];
var pants = new Sheet(Layer.Legs);
for (int y = 0; y < trousers.Length; y++)
    for (int x = 0; x < trousers[y].Length; x++)
        if (trousers[y][x] != '.') pants.Set(default, x, 21 + y, 0xFF000000u | trousers[y][x]);
poser.Derive(pants, new LegShape(LegStyle.Pants, 0));
Check("pants stay clean inside in every pose", Enumerable.Range(5, 15).All(f =>
{
    var pose = pants.GetCell(new Cell(0, f));
    return Enumerable.Range(20, 7).All(y =>
    {
        string row = string.Concat(Enumerable.Range(0, Sheet.CellW).Select(x => pose[y * Sheet.CellW + x] is 0 ? ' ' : (char)(pose[y * Sheet.CellW + x] & 255)));
        return row.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(run => run[0] is 'a' or 'd' && run[^1] is 'a' or 'd' && run.Count(c => c == 'a') <= 4);
    });
}));
Check("pants cover the legs in every pose", Enumerable.Range(5, 15).All(f =>
{
    var pose = pants.GetCell(new Cell(0, f));
    return Enumerable.Range(0, pose.Length).All(i => !poser.Leg(f)[i] || pose[i] != 0);
}));

var custom = first.Head.Clone();
var probe = new Cell(0, 7);
custom.Set(probe, 0, 0, 0xFF123456);
poser.Keep(custom, default, probe);
custom.Set(default, 10, 10, 0xFF654321);
poser.Derive(custom, default);
Check("own pixel survives auto-pose", custom.Get(probe, 0, 0) == 0xFF123456 && custom.OwnCount(probe) == 1);
Check("the rest of an edited frame still follows the master", custom.Get(probe, 10, 9) == 0xFF654321);
custom.Set(probe, 0, 0, 0);
poser.Keep(custom, default, probe);
Check("painting back to the automatic look releases the frame", !custom.IsCustom(probe));

var spread = new VanitySet();
Templates.For(Layer.Head).First().Apply(spread, new Palette(0xFF5B5F97, 0xFFF4F1EA, 0xFFFF8FA3));
poser.Derive(spread, Layer.Head);
int dot = Array.FindIndex(spread.Head.GetCell(probe), p => p != 0);
spread.Head.Set(probe, dot % Sheet.CellW, dot / Sheet.CellW, 0xFF00FF00);
poser.Keep(spread, Layer.Head, probe);
var targets = EditSpread.Targets(poser, spread, Layer.Head, probe);
Check("an edit lands on the same spot in every other head pose", targets.Count == 18 && targets.All(t =>
    t.Complete && t.Pixels[dot + (BodyFrames.Bob(t.Cell.Row) + 1) * Sheet.CellW] == 0xFF00FF00));

var oldJson = System.Text.RegularExpressions.Regex.Replace(new VanityProject { Sets = [spread] }.ToJson(), ",\\s*\"Own\": \"[^\"]*\"", "");
var old = VanityProject.FromJson(oldJson).Sets[0];
poser.Adopt(old);
poser.Derive(old, Layer.Head);
Check("a frame edited in an older version keeps its look and only its edits", !oldJson.Contains("\"Own\"") && old.Head.Pixels.SequenceEqual(spread.Head.Pixels) && old.Head.OwnCount(probe) == 1);

var restored = VanityProject.FromJson(project.ToJson());
Check("project round-trips", restored.ToJson() == project.ToJson() && restored.Sets[3].Body.Pixels.SequenceEqual(project.Sets[3].Body.Pixels) && restored.Sets[3].Body.Own.SequenceEqual(project.Sets[3].Body.Own));

foreach (var layer in Enum.GetValues<Layer>())
{
    var (changed, note) = Golden.Compare(poser, layer, outDir, args.Contains("--accept"));
    Check($"{layer} poses look the same as the approved pictures{note}", !changed);
}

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
