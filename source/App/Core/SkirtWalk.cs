namespace VanityStudio.Core;

public static class SkirtWalk
{
    private const int W = Sheet.CellW;
    private const int H = Sheet.CellH;
    private const int UpperRow = 25;
    private const int SoleRow = 26;
    private const int MaxSlimWidth = 8;

    private sealed record Sock(int X, int Width, int Row);

    private sealed record Limb(bool Front, int ShoeX, int ShoeWidth, int ShoeRow, int SoleX, int SoleWidth, params Sock[] Socks);

    private static Limb Back(int x, params Sock[] socks) => new(false, x, 5, UpperRow, x, 5, socks);

    private static Limb Front(int x, int raise, params Sock[] socks) => new(true, x, 5, UpperRow - raise, x, 5, socks);

    private static readonly Dictionary<int, Limb[]> Steps = new()
    {
        [5] = [new(false, 5, 4, UpperRow, 5, 4, new Sock(5, 2, 24)), new(true, 12, 5, UpperRow, 13, 3, new Sock(14, 3, 24))],
        [6] = [Back(9, new Sock(10, 2, 24))],
        [7] = [Back(6, new Sock(8, 2, 23), new Sock(7, 2, 24)), new(true, 11, 4, 23, 12, 2)],
        [8] = [Back(6, new Sock(8, 2, 23), new Sock(7, 2, 24)), Front(11, 1, new Sock(12, 2, 23))],
        [9] = [Back(6, new Sock(8, 2, 23), new Sock(7, 2, 24)), Front(11, 0, new Sock(12, 2, 23), new Sock(12, 2, 24))],
        [10] = [Back(6, new Sock(7, 2, 24)), Front(10, 0, new Sock(11, 2, 24))],
        [11] = [Front(10, 0, new Sock(11, 2, 24)), Back(8, new Sock(9, 2, 24))],
        [12] = [Back(9, new Sock(10, 2, 24))],
        [13] = [Back(6, new Sock(7, 2, 24)), Front(10, 1)],
        [14] = [Back(6, new Sock(8, 3, 23), new Sock(7, 2, 24)), Front(11, 1, new Sock(12, 2, 23))],
        [15] = [Back(6, new Sock(8, 3, 23), new Sock(7, 2, 24)), Front(11, 1, new Sock(12, 2, 23))],
        [16] = [Back(6, new Sock(8, 2, 23), new Sock(7, 2, 24)), Front(11, 0, new Sock(11, 2, 23), new Sock(12, 2, 24))],
        [17] = [Back(6, new Sock(7, 2, 24)), Front(10, 0, new Sock(11, 2, 24))],
        [18] = [Back(6, new Sock(7, 2, 24)), Front(10, 0, new Sock(11, 2, 24))],
        [19] = [Back(6, new Sock(8, 2, 24)), Front(10, 0, new Sock(11, 2, 24))],
    };

    public static bool IsSlim(uint[] master, int hem)
    {
        var sole = LegShape.Row(master, SoleRow);
        return sole.Count > 0 && sole.Width <= MaxSlimWidth && hem < UpperRow;
    }

    public static uint[] Legs(uint[] master, int hem, int frame)
    {
        if (!Steps.TryGetValue(frame, out var limbs)) return (uint[])master.Clone();
        var dst = new uint[W * H];
        int first = hem + BodyFrames.Bob(frame) + 1;
        foreach (var limb in limbs)
        {
            for (int row = first; row < limb.ShoeRow; row++)
            {
                var sock = limb.Socks.FirstOrDefault(s => s.Row >= row) ?? new Sock(limb.ShoeX + 1, 2, row);
                int from = Math.Max(hem + 1, UpperRow - (limb.ShoeRow - row));
                if (from == UpperRow) DrawAnkle(master, dst, limb, sock, row);
                else Draw(dst, row, sock.X, sock.Width, master, from, LegSpan(master, from, limb.Front));
            }
            Draw(dst, limb.ShoeRow, limb.ShoeX, limb.ShoeWidth, master, UpperRow, ShoeSpan(master, UpperRow, limb.Front));
            Draw(dst, limb.ShoeRow + 1, limb.SoleX, limb.SoleWidth, master, SoleRow, ShoeSpan(master, SoleRow, limb.Front));
        }
        return dst;
    }

    private static void DrawAnkle(uint[] master, uint[] dst, Limb limb, Sock sock, int row)
    {
        var (a, b) = ShoeSpan(master, UpperRow, limb.Front);
        if (b - a >= 2) (a, b) = (a + 1, b - 1);
        Draw(dst, row, sock.X, sock.Width, master, UpperRow, (a, b));
    }

    private static void Draw(uint[] dst, int row, int x, int width, uint[] master, int from, (int A, int B) span)
    {
        if (span.A < 0) return;
        for (int i = x; i < x + width; i++)
        {
            uint px = master[from * W + Poser.MapSpan(i, x, x + width - 1, span.A, span.B)];
            if (px != 0) dst[row * W + i] = px;
        }
    }

    private static (int A, int B) LegSpan(uint[] master, int row, bool front)
    {
        var (left, right, count, width, solid) = LegShape.Row(master, row);
        if (count == 0) return (-1, -1);
        if (solid) return front ? (left + width / 2, right) : (left, left + (width - 1) / 2);
        int step = front ? -1 : 1, start = front ? right : left, end = start;
        while (Argb.A(master[row * W + end + step]) > 0) end += step;
        return front ? (end, start) : (start, end);
    }

    private static (int A, int B) ShoeSpan(uint[] master, int row, bool front)
    {
        var (left, right, count, width, _) = LegShape.Row(master, row);
        if (count == 0) return (-1, -1);
        int foot = (width + 1) / 2;
        return front ? (right - foot + 1, right) : (left, left + foot - 1);
    }
}
