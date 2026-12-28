namespace VanityStudio.Core;

public static class RobeWalk
{
    private const int W = Sheet.CellW;
    private const int H = Sheet.CellH;
    private const int PlantedRow = 25;

    private readonly record struct Sway(int Top, int Left, int Right);

    private static readonly Sway Still = new(H, 0, 0);

    private static readonly Dictionary<int, Sway> Steps = new()
    {
        [5] = new(23, -1, 2),
        [6] = new(25, 0, -1),
        [7] = new(25, 0, -1),
        [10] = new(25, 1, 0),
        [12] = new(25, 0, -1),
        [14] = new(25, 0, -1),
        [16] = new(25, 1, 0),
    };

    public static uint[] Pose(uint[] master, int frame)
    {
        var sway = Steps.GetValueOrDefault(frame, Still);
        int bob = BodyFrames.Bob(frame);
        var dst = new uint[W * H];
        for (int y = 0; y < H; y++)
        {
            int from = y >= PlantedRow ? y : y - bob;
            var row = LegShape.Row(master, from);
            if (row.Count == 0) continue;
            var (left, right) = from >= sway.Top && row.Solid ? (row.Left + sway.Left, row.Right + sway.Right) : (row.Left, row.Right);
            for (int x = Math.Max(left, 0); x <= Math.Min(right, W - 1); x++)
                dst[y * W + x] = master[from * W + Poser.MapSpan(x, left, right, row.Left, row.Right)];
        }
        return dst;
    }
}
