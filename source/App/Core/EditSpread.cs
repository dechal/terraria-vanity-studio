namespace VanityStudio.Core;

public static class EditSpread
{
    private const int W = Sheet.CellW;
    private const int H = Sheet.CellH;
    private const int Margin = 2;
    private const int Reach = 3;
    private const double MaxMismatch = 0.2;
    private const double StepCost = 0.01;
    private const double MaxTone = 180;

    public sealed record Result(Cell Cell, uint[] Pixels, bool Complete);

    public static List<Result> Targets(Poser poser, VanitySet set, Layer layer, Cell from)
    {
        var sheet = set.Sheet(layer);
        var own = sheet.OwnMask(from);
        var groups = Groups(own);
        if (groups.Count == 0 || sheet.IsFrozen(from)) return [];
        var edited = sheet.GetCell(from);
        var source = poser.Auto(set, layer, from);
        var results = new List<Result>();
        foreach (var to in sheet.Cells())
        {
            if (to == from || Poser.IsMaster(layer, to) || !poser.IsUsed(layer, to) || sheet.IsFrozen(to)) continue;
            if (FrameGroups.PartOf(layer, to) != FrameGroups.PartOf(layer, from)) continue;
            var target = poser.Auto(set, layer, to);
            int bob = layer == Layer.Body ? 0 : BodyFrames.Bob(to.Row) - BodyFrames.Bob(from.Row);
            var pixels = sheet.GetCell(to);
            int placed = groups.Count(g => Place(g, edited, source, target, bob, pixels));
            if (placed > 0 && !pixels.AsSpan().SequenceEqual(sheet.GetCell(to))) results.Add(new(to, pixels, placed == groups.Count));
        }
        return results;
    }

    private static bool Place(List<int> group, uint[] edited, uint[] source, uint[] target, int bob, uint[] pixels)
    {
        int x0 = group.Min(i => i % W) - Margin, x1 = group.Max(i => i % W) + Margin;
        int y0 = group.Min(i => i / W) - Margin, y1 = group.Max(i => i / W) + Margin;
        var (best, bestX, bestY) = (double.MaxValue, 0, 0);
        for (int dy = bob - Reach; dy <= bob + Reach; dy++)
            for (int dx = -Reach; dx <= Reach; dx++)
            {
                double sum = 0;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++) sum += Mismatch(At(source, x, y), At(target, x + dx, y + dy));
                double cost = sum / ((x1 - x0 + 1) * (y1 - y0 + 1)) + StepCost * (Math.Abs(dx) + Math.Abs(dy - bob));
                if (cost < best) (best, bestX, bestY) = (cost, dx, dy);
            }
        if (best > MaxMismatch) return false;
        foreach (int i in group)
        {
            int x = i % W + bestX, y = i / W + bestY;
            if (x is >= 0 and < W && y is >= 0 and < H) pixels[y * W + x] = edited[i];
        }
        return true;
    }

    private static uint At(uint[] cell, int x, int y) => x is < 0 or >= W || y is < 0 or >= H ? 0 : cell[y * W + x];

    private static double Mismatch(uint a, uint b)
    {
        if (a == b) return 0;
        if (Argb.A(a) == 0 || Argb.A(b) == 0) return 1;
        int d = 0;
        for (int s = 0; s < 24; s += 8) d += Math.Abs((int)(a >> s & 255) - (int)(b >> s & 255));
        return Math.Min(1, d / MaxTone);
    }

    private static List<List<int>> Groups(bool[] mask)
    {
        var left = (bool[])mask.Clone();
        var groups = new List<List<int>>();
        for (int i = 0; i < left.Length; i++)
        {
            if (!left[i]) continue;
            var group = new List<int>();
            var queue = new Queue<int>([i]);
            left[i] = false;
            while (queue.TryDequeue(out int k))
            {
                group.Add(k);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = k % W + dx, y = k / W + dy, n = y * W + x;
                        if (x is < 0 or >= W || y is < 0 or >= H || !left[n]) continue;
                        left[n] = false;
                        queue.Enqueue(n);
                    }
            }
            groups.Add(group);
        }
        return groups;
    }
}
