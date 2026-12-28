namespace VanityStudio.Core;

public enum LegStyle { Pants, Skirt, Robe, Auto }

public sealed class Poser
{
    private const int W = Sheet.CellW;
    private const int H = Sheet.CellH;
    private const int JumpTop = 21;
    private const int GloveRow = 20;
    private const double MaxEditShare = 0.5;
    private const double GloveShade = -0.08;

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

    private static readonly Dictionary<Cell, int> BackHandHiddenFrom = new()
    {
        [new(2, 2)] = 21,
        [new(3, 2)] = 19,
        [new(4, 2)] = 21,
        [new(3, 3)] = 19,
        [new(5, 3)] = 17,
        [new(6, 3)] = 18,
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

    public LegShape ShapeOf(VanitySet set)
    {
        var master = set.Legs.GetCell(default);
        var shape = set.LegChoice == LegStyle.Auto ? LegShape.Detect(master, legMask[0]) : new LegShape(set.LegStyle, LegShape.HemOrDefault(master, set.LegStyle));
        return shape with { Bare = !set.HideLegSkin };
    }

    public void Derive(VanitySet set, Layer layer) => Derive(set.Sheet(layer), layer == Layer.Legs ? ShapeOf(set) : default);

    public void Derive(Sheet sheet, LegShape legs)
    {
        foreach (var c in sheet.Cells())
        {
            if (IsMaster(sheet.Layer, c) || sheet.IsFrozen(c)) continue;
            var (auto, own, now) = (Auto(sheet, legs, c), sheet.OwnMask(c), sheet.GetCell(c));
            for (int i = 0; i < auto.Length; i++)
                if (own[i]) auto[i] = now[i];
            sheet.SetCell(c, auto);
        }
    }

    public uint[] Auto(VanitySet set, Layer layer, Cell c) => Auto(set.Sheet(layer), layer == Layer.Legs ? ShapeOf(set) : default, c);

    public void Keep(VanitySet set, Layer layer, Cell c) => Keep(set.Sheet(layer), layer == Layer.Legs ? ShapeOf(set) : default, c);

    public void Keep(Sheet sheet, LegShape legs, Cell c)
    {
        if (IsMaster(sheet.Layer, c) || sheet.IsFrozen(c)) return;
        sheet.SetOwn(c, Edits(sheet, legs, c));
    }

    public void Adopt(VanitySet set)
    {
        foreach (var layer in Enum.GetValues<Layer>())
        {
            var sheet = set.Sheet(layer);
            if (sheet.IsCustom(default)) continue;
            var legs = layer == Layer.Legs ? ShapeOf(set) : default;
            foreach (var c in sheet.Cells().Where(c => sheet.IsCustom(c) && !IsMaster(layer, c)).ToList())
            {
                var (edits, own) = (Edits(sheet, legs, c), sheet.OwnMask(c));
                if (sheet.IsFrozen(c) && edits.Count(e => e) > sheet.GetCell(c).Count(p => p != 0) * MaxEditShare) continue;
                sheet.SetOwn(c, [.. edits.Zip(own, (edit, kept) => edit && kept)]);
            }
        }
    }

    private bool[] Edits(Sheet sheet, LegShape legs, Cell c) => [.. Auto(sheet, legs, c).Zip(sheet.GetCell(c), (auto, now) => auto != now)];

    private uint[] Auto(Sheet sheet, LegShape legs, Cell c)
    {
        var master = sheet.GetCell(MasterOf(sheet.Layer, c));
        return sheet.Layer switch
        {
            Layer.Head => Shift(master, BodyFrames.Bob(c.Row)),
            Layer.Legs => PoseLegs(master, c.Row, legs),
            _ => c.Col < 2 ? master : PoseArm(master, c),
        };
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

    private static uint[] PoseLegs(uint[] master, int frame, LegShape shape) => shape.Style switch
    {
        LegStyle.Pants => PantsWalk.Pose(master, frame),
        LegStyle.Skirt => PoseSkirt(master, frame, shape.Hem, shape.Bare),
        _ => RobeWalk.Pose(master, frame),
    };

    private static uint[] PoseSkirt(uint[] master, int frame, int hem, bool bare)
    {
        int bob = BodyFrames.Bob(frame);
        var below = (uint[])master.Clone();
        Array.Clear(below, 0, (hem + 1) * W);
        uint[] dst;
        if (below.All(p => p == 0)) dst = new uint[W * H];
        else if (SkirtWalk.IsSlim(master, hem)) dst = SkirtWalk.Legs(below, hem, frame);
        else
        {
            for (int y = hem; y > 0 && !bare; y--) Array.Copy(below, (y + 1) * W, below, y * W, W);
            dst = PantsWalk.Pose(below, frame);
        }
        Array.Clear(dst, 0, (hem + bob + 1) * W);
        for (int y = 0; y <= hem; y++)
        {
            var row = LegShape.Row(master, y);
            int ty = y + bob;
            if (row.Count == 0 || ty < 0) continue;
            int grow = frame == BodyFrames.JumpFrame && y >= JumpTop ? 1 : 0;
            int left = Math.Max(0, row.Left - 2 * grow), right = Math.Min(W - 1, row.Right + (y == hem ? 3 : 1) * grow);
            for (int x = left; x <= right; x++)
                if (master[y * W + MapSpan(x, left, right, row.Left, row.Right)] is not 0 and var px) dst[ty * W + x] = px;
        }
        return dst;
    }

    public static int MapSpan(int x, int a, int b, int sa, int sb)
    {
        int left = x - a, right = b - x;
        return left <= right ? Math.Min(sa + left, sb) : Math.Max(sb - right, sa);
    }

    private uint[] PoseArm(uint[] master, Cell c)
    {
        var dst = RotateArm(master, c);
        var (sleeve, hand, map) = (ArmSleeve(c), ArmHand(c), PoseMaps.Arm(c));
        for (int i = 0; i < dst.Length; i++)
        {
            if (map[i] < 0) continue;
            if (sleeve[i] && (master[map[i]] != 0 || ArmSleeve(ArmMaster)[map[i]])) dst[i] = master[map[i]];
        }
        FillWrist(master, dst, hand, map, IsBackArm(c) && c.Col < 7);
        if (IsBackArm(c) && c.Col < 7)
        {
            CoverBackHand(master, dst, hand);
            HideBackHand(dst, hand, c);
            return dst;
        }
        if (c.Col == 7) DropShoulderTrim(dst, c, map);
        if (!HasStray(master, ArmSleeve(ArmMaster)))
            for (int i = 0; i < dst.Length; i++)
                if (IsStray(dst, sleeve, i)) dst[i] = 0;
        if (c.Row == 1 && c.Col is >= 3 and <= 6) ShadeGlove(master, dst, hand);
        return dst;
    }

    private static void FillWrist(uint[] master, uint[] dst, bool[] hand, short[] map, bool behind)
    {
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < dst.Length; i++)
                if (hand[i] && dst[i] == 0 && map[i] >= 0 && Neighbours(dst, i) >= 2)
                    dst[i] = behind && dst[i + 1] != 0 ? dst[i + 1] : master[map[i]];
    }

    private static void CoverBackHand(uint[] master, uint[] dst, bool[] hand)
    {
        uint glove = Enumerable.Range(GloveRow * W, W).Select(i => master[i]).FirstOrDefault(p => p != 0);
        if (glove == 0) return;
        for (int y = 0; y < H; y++)
        {
            int start = Array.IndexOf(hand, true, y * W, W);
            if (start >= 0 && dst.AsSpan(y * W, W).IndexOfAnyExcept(0u) < 0) dst[start] = glove;
        }
    }

    private static void HideBackHand(uint[] dst, bool[] hand, Cell c)
    {
        if (!BackHandHiddenFrom.TryGetValue(c, out int row)) return;
        for (int i = row * W; i < dst.Length; i++)
            if (hand[i]) dst[i] = 0;
    }

    private void DropShoulderTrim(uint[] dst, Cell c, short[] map)
    {
        var (sleeve, hand) = (ArmSleeve(c), ArmHand(c));
        for (int i = 1; i < dst.Length; i++)
        {
            bool inside = sleeve[i] || hand[i], beside = i % W > 0 && sleeve[i - 1];
            if (!inside && beside && map[i] < 0 && (i % W == W - 1 || dst[i + 1] == 0)) dst[i] = 0;
        }
    }

    private static void ShadeGlove(uint[] master, uint[] dst, bool[] hand)
    {
        var glove = Enumerable.Range(GloveRow * W, W).Select(i => master[i]).Where(p => p != 0).Distinct().ToList();
        if (glove.Count != 1) return;
        var tips = Enumerable.Range(0, dst.Length).Where(i => hand[i] && dst[i] == glove[0]).ToList();
        if (tips.Count == 0) return;
        int col = tips.Max(i => i % W), step = 0;
        foreach (int i in tips.Where(i => i % W == col)) dst[i] = Argb.Shade(glove[0], GloveShade * ++step);
    }

    private static int Neighbours(uint[] cell, int i)
    {
        int x = i % W, y = i / W, n = 0;
        if (x > 0 && cell[i - 1] != 0) n++;
        if (x < W - 1 && cell[i + 1] != 0) n++;
        if (y > 0 && cell[i - W] != 0) n++;
        if (y < H - 1 && cell[i + W] != 0) n++;
        return n;
    }

    private static bool IsStray(uint[] cell, bool[] sleeve, int i) => cell[i] != 0 && !sleeve[i] && Neighbours(cell, i) <= 1;

    private static bool HasStray(uint[] cell, bool[] sleeve) => Enumerable.Range(0, cell.Length).Any(i => IsStray(cell, sleeve, i));

    private uint[] RotateArm(uint[] master, Cell c)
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
}
