using System.IO;
using VanityStudio.Core;

const int W = Sheet.CellW, H = Sheet.CellH, N = W * H, Candidates = 40, Passes = 4;
const double Distance = 0.0008, Smooth = 0.01, MaxTone = 180;

var paths = TerrariaLocator.Find() ?? throw new InvalidOperationException("Terraria / tModLoader not found");
var assets = new GameAssets(paths);
var bodies = Load(Path.Combine(paths.Images, "Armor"), "Armor_", "Armor/", (180, 112), 9, 4).Where(s => s[2].Any(p => p != 0)).ToList();
Console.WriteLine($"bodies {bodies.Count}");

var maps = new List<short[]>();
for (int row = 0; row < 4; row++)
    for (int col = 2; col < 9; col++) maps.Add(Learn(bodies, 2, row * 9 + col, 12, 10));

var target = Path.GetFullPath(args[0]);
File.WriteAllText(target, $"namespace VanityStudio.Core;\n\npublic static partial class PoseMaps\n{{\n    private const string Data =\n{Quote(PoseMaps.Pack(maps))};\n}}\n");
Console.WriteLine($"wrote {target}");

static string Quote(string data) => string.Join(" +\n", data.Chunk(120).Select(c => $"        \"{new string(c)}\""));

static uint[] CellOf(Texture t, int col, int row)
{
    var cell = new uint[N];
    for (int i = 0; i < N; i++) cell[i] = t.At(col * W + i % W, row * H + i / W);
    return cell;
}

List<uint[][]> Load(string dir, string prefix, string folder, (int W, int H) size, int cols, int rows) =>
    [.. Directory.GetFiles(dir, prefix + "*.xnb").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal)
        .Select(n => assets.Load(folder + n)!).Where(t => (t.Width, t.Height) == size)
        .Select(t => Enumerable.Range(0, cols * rows).Select(k => CellOf(t, k % cols, k / cols)).ToArray())];

static double Cost(uint a, uint b)
{
    bool clearA = Argb.A(a) < 128, clearB = Argb.A(b) < 128;
    if (clearA || clearB) return clearA == clearB ? 0 : 1;
    int d = 0;
    for (int s = 0; s < 24; s += 8) d += Math.Abs((int)(a >> s & 255) - (int)(b >> s & 255));
    return Math.Min(1, d / MaxTone);
}

static short[] Learn(List<uint[][]> sheets, int from, int to, int reachX, int reachY)
{
    var options = new (short Source, double Cost)[N][];
    Parallel.For(0, N, i =>
    {
        double empty = sheets.Average(s => Cost(0, s[to][i]));
        var list = new List<(short, double)> { (-1, empty) };
        if (empty > 0)
            for (int dy = -reachY; dy <= reachY; dy++)
                for (int dx = -reachX; dx <= reachX; dx++)
                {
                    int x = i % W + dx, y = i / W + dy;
                    if (x is < 0 or >= W || y is < 0 or >= H) continue;
                    int k = y * W + x;
                    list.Add(((short)k, sheets.Average(s => Cost(s[from][k], s[to][i])) + Distance * (Math.Abs(dx) + Math.Abs(dy))));
                }
        options[i] = [.. list.OrderBy(o => o.Item2).Take(Candidates)];
    });
    var map = options.Select(o => o[0].Source).ToArray();
    for (int pass = 0; pass < Passes; pass++)
        for (int i = 0; i < N; i++)
            if (options[i].Length > 1) map[i] = options[i].MinBy(o => o.Cost + Smooth * Break(map, i, o.Source)).Source;
    return map;
}

static double Break(short[] map, int i, short source)
{
    if (source < 0) return 0;
    double sum = 0;
    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
    {
        int x = i % W + dx, y = i / W + dy;
        if (x is < 0 or >= W || y is < 0 or >= H) continue;
        int next = map[y * W + x];
        if (next < 0) continue;
        sum += Math.Min(4, Math.Abs(Math.Abs(next % W - source % W) + Math.Abs(next / W - source / W) - 1));
    }
    return sum;
}
