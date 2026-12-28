namespace VanityStudio.Core;

public sealed record Selection(int X, int Y, int W, int H, bool[] Mask, uint[]? Pixels = null, uint[]? Under = null)
{
    private const int CellW = Sheet.CellW;
    private const int CellH = Sheet.CellH;

    public static Selection? From(bool[] cellMask)
    {
        var on = Enumerable.Range(0, cellMask.Length).Where(i => cellMask[i]).ToList();
        if (on.Count == 0) return null;
        int x = on.Min(i => i % CellW), y = on.Min(i => i / CellW);
        int w = on.Max(i => i % CellW) - x + 1, h = on.Max(i => i / CellW) - y + 1;
        var mask = new bool[w * h];
        foreach (int i in on) mask[(i / CellW - y) * w + i % CellW - x] = true;
        return new Selection(x, y, w, h, mask);
    }

    public static bool[] Box(int x1, int y1, int x2, int y2)
    {
        var mask = new bool[CellW * CellH];
        for (int y = Math.Max(0, Math.Min(y1, y2)); y <= Math.Min(CellH - 1, Math.Max(y1, y2)); y++)
            for (int x = Math.Max(0, Math.Min(x1, x2)); x <= Math.Min(CellW - 1, Math.Max(x1, x2)); x++)
                mask[y * CellW + x] = true;
        return mask;
    }

    public static bool[] Connected(uint[] cell, int startX, int startY)
    {
        var mask = new bool[cell.Length];
        if (!Inside(startX, startY) || Argb.A(cell[startY * CellW + startX]) == 0) return mask;
        uint target = cell[startY * CellW + startX];
        var queue = new Queue<(int X, int Y)>([(startX, startY)]);
        while (queue.TryDequeue(out var p))
        {
            int i = p.Y * CellW + p.X;
            if (!Inside(p.X, p.Y) || mask[i] || cell[i] != target) continue;
            mask[i] = true;
            queue.Enqueue((p.X + 1, p.Y));
            queue.Enqueue((p.X - 1, p.Y));
            queue.Enqueue((p.X, p.Y + 1));
            queue.Enqueue((p.X, p.Y - 1));
        }
        return mask;
    }

    public bool[] CellMask()
    {
        var mask = new bool[CellW * CellH];
        ForEach((i, x, y) => mask[y * CellW + x] = true);
        return mask;
    }

    public bool Contains(int x, int y) =>
        x >= X && y >= Y && x < X + W && y < Y + H && Mask[(y - Y) * W + x - X];

    public Selection On(uint[] cell)
    {
        if (Pixels is not null && Compose().AsSpan().SequenceEqual(cell)) return this;
        var pixels = new uint[Mask.Length];
        var under = (uint[])cell.Clone();
        ForEach((i, x, y) =>
        {
            pixels[i] = cell[y * CellW + x];
            under[y * CellW + x] = 0;
        });
        return this with { Pixels = pixels, Under = under };
    }

    public uint[] Compose()
    {
        var cell = (uint[])Under!.Clone();
        ForEach((i, x, y) =>
        {
            if (Argb.A(Pixels![i]) > 0) cell[y * CellW + x] = Pixels[i];
        });
        return cell;
    }

    public Selection MoveBy(int dx, int dy) => this with { X = Math.Clamp(X + dx, 1 - W, CellW - 1), Y = Math.Clamp(Y + dy, 1 - H, CellH - 1) };

    public Selection Recolor(Func<uint, uint> change) => this with { Pixels = [.. Pixels!.Select((p, i) => Mask[i] ? change(p) : 0)] };

    public Selection FlipX() => Rearrange(W, H, (x, y) => y * W + W - 1 - x);

    public Selection FlipY() => Rearrange(W, H, (x, y) => (H - 1 - y) * W + x);

    public Selection Rotate() => Rearrange(H, W, (x, y) => (H - 1 - x) * W + y) with { X = X + (W - H) / 2, Y = Y + (H - W) / 2 };

    private Selection Rearrange(int w, int h, Func<int, int, int> source)
    {
        int[] from = [.. Enumerable.Range(0, w * h).Select(i => source(i % w, i / w))];
        return this with { W = w, H = h, Mask = [.. from.Select(i => Mask[i])], Pixels = [.. from.Select(i => Pixels![i])] };
    }

    private void ForEach(Action<int, int, int> visit)
    {
        for (int i = 0; i < Mask.Length; i++)
            if (Mask[i] && Inside(X + i % W, Y + i / W)) visit(i, X + i % W, Y + i / W);
    }

    private static bool Inside(int x, int y) => x is >= 0 and < CellW && y is >= 0 and < CellH;
}
