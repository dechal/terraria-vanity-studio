namespace VanityStudio.Core;

public enum LegStyle { Pants, Skirt, Robe }

public sealed class Poser
{
    private const int W = Sheet.CellW;
    private const int H = Sheet.CellH;
    private const int SkirtRows = 4;

    private static readonly Cell ArmMaster = new(2, 0);

    private static readonly Dictionary<Cell, (double Ax, double Ay, double Dx, double Dy)> Arms = new()
    {
        [new(2, 0)] = (5.5, 12, 0, 1),
        [new(3, 0)] = (6.5, 17, -0.15, -1),
        [new(4, 0)] = (6.5, 17, 0.7, -0.9),
        [new(5, 0)] = (6, 14.5, 1, 0.25),
        [new(6, 0)] = (7, 13, 0.6, 0.8),
        [new(2, 1)] = (6.5, 17, -0.15, -1),
        [new(3, 1)] = (5, 12, 0, 1),
        [new(4, 1)] = (5, 12, 0, 1),
        [new(5, 1)] = (5.5, 12, 0, 1),
        [new(6, 1)] = (6.5, 12, 0, 1),
        [new(2, 3)] = (13.5, 17, 0, -1),
    };

    private readonly bool[][] armMask = new bool[36][];
    private readonly bool[][] handMask = new bool[36][];
    private readonly bool[][] legMask = new bool[20][];

    public Poser(GameAssets assets)
    {
        var arm = assets.Player(0, 7)!;
        var front = assets.Player(0, 9)!;
        var back = assets.Player(0, 5)!;
        for (int i = 0; i < 36; i++)
        {
            var c = new Cell(i % 9, i / 9);
            handMask[i] = Mask(c, IsBackArm(c) ? back : front);
            var hand = handMask[i];
            armMask[i] = Mask(c, arm, front, back);
            for (int k = 0; k < hand.Length; k++) armMask[i][k] &= !hand[k];
        }
        for (int f = 0; f < 20; f++)
            legMask[f] = Mask(new Cell(0, f), assets.Player(0, 10)!, assets.Player(0, 11)!, assets.Player(0, 12)!);
    }

    public bool[] ArmSleeve(Cell c) => armMask[c.Row * 9 + c.Col];
    public bool[] ArmHand(Cell c) => handMask[c.Row * 9 + c.Col];
    public bool[] Leg(int frame) => legMask[frame];

    public static Cell MasterOf(Layer layer, Cell c)
    {
        if (layer != Layer.Body) return new Cell(0, 0);
        if (c.Col >= 2) return ArmMaster;
        return c.Row % 2 == 0 ? new Cell(0, 0) : new Cell(c.Col, 1);
    }

    public static bool IsMaster(Layer layer, Cell c) => MasterOf(layer, c) == c;

    public static bool IsBackArm(Cell c) => c.Col == 8 || (c.Col is >= 2 and <= 6 && c.Row >= 2);

    public bool IsUsed(Layer layer, Cell c) =>
        layer != Layer.Body || c.Col < 2 || ArmSleeve(c).Any(b => b) || ArmHand(c).Any(b => b);

    public void Derive(Sheet sheet, LegStyle legStyle)
    {
        for (int row = 0; row < sheet.Rows; row++)
            for (int col = 0; col < sheet.Cols; col++)
            {
                var c = new Cell(col, row);
                if (IsMaster(sheet.Layer, c) || sheet.IsCustom(c)) continue;
                var master = sheet.GetCell(MasterOf(sheet.Layer, c));
                sheet.SetCell(c, sheet.Layer switch
                {
                    Layer.Head => Shift(master, BodyFrames.Bob(row)),
                    Layer.Legs => PoseLegs(master, row, legStyle),
                    _ => col < 2 ? master : PoseArm(master, c),
                });
            }
    }

    private static uint[] Shift(uint[] src, int dy)
    {
        var dst = new uint[W * H];
        for (int y = 0; y < H; y++)
        {
            int sy = y - dy;
            if (sy is >= 0 and < H) Array.Copy(src, sy * W, dst, y * W, W);
        }
        return dst;
    }

    private uint[] PoseLegs(uint[] master, int frame, LegStyle style)
    {
        int bob = BodyFrames.Bob(frame);
        if (style == LegStyle.Robe) return Shift(master, bob);
        var dst = new uint[W * H];
        var baseMask = legMask[0];
        var mask = legMask[frame];
        var (srcTop, srcBottom) = Extent(baseMask);
        var (top, bottom) = Extent(mask);
        for (int y = top; y <= bottom; y++)
        {
            int sy = (int)Math.Round(srcTop + (double)(y - top) / (bottom - top) * (srcBottom - srcTop));
            var src = Runs(baseMask, sy);
            foreach (var (a, b) in Runs(mask, y))
                for (int x = a; x <= b; x++)
                    dst[y * W + x] = master[sy * W + MapSpan(x, a, b, src[0].A, src[^1].B)];
        }
        for (int y = 0; y < srcTop + SkirtRows; y++)
            for (int x = 0; x < W; x++)
            {
                int ty = y + bob;
                if ((style == LegStyle.Pants && baseMask[y * W + x]) || master[y * W + x] == 0 || ty < 0) continue;
                dst[ty * W + x] = master[y * W + x];
            }
        return dst;
    }

    private static int MapSpan(int x, int a, int b, int sa, int sb)
    {
        int left = x - a, right = b - x;
        return left <= right ? Math.Min(sa + left, sb) : Math.Max(sb - right, sa);
    }

    private uint[] PoseArm(uint[] master, Cell c)
    {
        var dst = new uint[W * H];
        var pose = Pose(c);
        var from = Pose(ArmMaster);
        Project(master, dst, ArmSleeve(ArmMaster), ArmSleeve(c), from, pose);
        Project(master, dst, ArmHand(ArmMaster), ArmHand(c), from, pose);
        if (IsBackArm(c) && c.Col != 8) return dst;

        var sleeve = ArmSleeve(ArmMaster);
        var hand = ArmHand(ArmMaster);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                if (ArmSleeve(c)[i] || ArmHand(c)[i]) continue;
                var (u, v) = Local(pose, x, y);
                int sx = (int)Math.Round(from.Ax + v), sy = (int)Math.Round(from.Ay + u);
                if (sx is < 0 or >= W || sy is < 0 or >= H) continue;
                int s = sy * W + sx;
                if (!sleeve[s] && !hand[s]) dst[i] = master[s];
            }
        return dst;
    }

    private static (double Ax, double Ay, double Dx, double Dy) Pose(Cell c)
    {
        var p = Arms.TryGetValue(c, out var found) ? found : c.Col == 8 ? (12.5, 13.0, 0.0, 1.0) : IsBackArm(c) ? (14.5, 13.0, 0.0, 1.0) : (5.5, 12.0, 0.0, 1.0);
        double len = Math.Sqrt(p.Item3 * p.Item3 + p.Item4 * p.Item4);
        return (p.Item1, p.Item2, p.Item3 / len, p.Item4 / len);
    }

    private static (double U, double V) Local((double Ax, double Ay, double Dx, double Dy) p, int x, int y)
    {
        double dx = x - p.Ax, dy = y - p.Ay;
        return (dx * p.Dx + dy * p.Dy, dx * p.Dy - dy * p.Dx);
    }

    private static void Project(uint[] master, uint[] dst, bool[] srcMask, bool[] dstMask,
        (double, double, double, double) from, (double, double, double, double) to)
    {
        var src = Normalize(srcMask, from);
        if (src.Count == 0) return;
        foreach (var (i, t, s) in Normalize(dstMask, to))
        {
            var best = src.MinBy(p => (p.T - t) * (p.T - t) * 30 + (p.S - s) * (p.S - s) * 3);
            dst[i] = master[best.I];
        }
    }

    private static List<(int I, double T, double S)> Normalize(bool[] mask, (double, double, double, double) pose)
    {
        var pts = new List<(int I, double U, double V)>();
        for (int i = 0; i < mask.Length; i++)
            if (mask[i])
            {
                var (u, v) = Local(pose, i % W, i / W);
                pts.Add((i, u, v));
            }
        if (pts.Count == 0) return [];
        double u0 = pts.Min(p => p.U), u1 = pts.Max(p => p.U), v0 = pts.Min(p => p.V), v1 = pts.Max(p => p.V);
        double du = Math.Max(u1 - u0, 1e-6), dv = Math.Max(v1 - v0, 1e-6);
        return pts.Select(p => (p.I, (p.U - u0) / du, (p.V - v0) / dv * 2 - 1)).ToList();
    }

    private static bool[] Mask(Cell c, params Texture[] textures)
    {
        var m = new bool[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                m[y * W + x] = textures.Any(t => Argb.A(t.At(c.Col * W + x, c.Row * H + y)) > 0);
        return m;
    }

    private static (int Top, int Bottom) Extent(bool[] mask)
    {
        int first = Array.IndexOf(mask, true), last = Array.LastIndexOf(mask, true);
        return (first / W, last / W);
    }

    private static List<(int A, int B)> Runs(bool[] mask, int y)
    {
        var runs = new List<(int, int)>();
        for (int x = 0; x < W; x++)
        {
            if (!mask[y * W + x]) continue;
            int a = x;
            while (x + 1 < W && mask[y * W + x + 1]) x++;
            runs.Add((a, x));
        }
        return runs;
    }
}
