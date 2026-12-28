namespace VanityStudio.Core;

public static class PantsWalk
{
    private const int W = Sheet.CellW;
    private const int H = Sheet.CellH;
    private const int TopRow = 21;
    private const int ShoeRow = 25;
    private const int SoleRow = 26;
    private const int CoreLeft = 7;
    private const int CoreRight = 13;
    private const int GameSplit = 11;
    private const int DefaultSplit = 10;
    private const int FirstSplit = 9;
    private const int LastSplit = 12;
    private const int MaxFlare = 3;
    private const double MaxContrast = 60;

    private enum Part { Left, Right, Whole, Toe }

    private readonly record struct Piece(Part Part, int Y, int A, int B, int From);

    private static Piece L(int y, int a, int b, int from) => new(Part.Left, y, a, b, from);

    private static Piece R(int y, int a, int b, int from) => new(Part.Right, y, a, b, from);

    private static Piece All(int y, int a, int b, int from) => new(Part.Whole, y, a, b, from);

    private static Piece Toe(int y, int a, int b, int from) => new(Part.Toe, y, a, b, from);

    private static readonly Piece[] Passing =
    [
        All(21, 7, 13, 21), L(22, 8, 12, 22), L(23, 7, 12, 23), L(24, 7, 12, 24), L(25, 7, 13, 25), L(26, 7, 13, 26),
    ];

    private static readonly Piece[] Apart =
    [
        L(21, 7, 8, 21), R(21, 9, 13, 21), L(22, 7, 8, 22), R(22, 9, 13, 22), L(23, 6, 8, 23), R(23, 9, 13, 23),
        L(24, 5, 8, 24), R(24, 9, 14, 24), L(25, 5, 9, 25), R(25, 10, 15, 25), L(26, 5, 9, 26), R(26, 10, 15, 26),
    ];

    private static readonly Dictionary<int, Piece[]> Steps = new()
    {
        [2] =
        [
            L(21, 7, 10, 21), R(21, 11, 14, 21), L(22, 7, 10, 22), R(22, 11, 13, 22), L(23, 6, 10, 23), R(23, 11, 13, 23),
            L(24, 6, 10, 24), R(24, 11, 13, 24), L(25, 6, 10, 25), R(25, 11, 14, 25), L(26, 6, 10, 26), R(26, 11, 14, 26),
        ],
        [5] =
        [
            All(21, 5, 14, 21), L(22, 4, 9, 22), R(22, 11, 15, 22), L(23, 4, 8, 23), R(23, 12, 15, 23), Toe(23, 16, 17, 26),
            L(24, 4, 7, 24), R(24, 12, 14, 24), Toe(24, 14, 17, 25), L(25, 4, 8, 25), R(25, 12, 16, 25), L(26, 5, 8, 26), R(26, 13, 15, 26),
        ],
        [6] = Passing,
        [7] =
        [
            L(20, 7, 10, 21), R(20, 11, 13, 21), L(21, 7, 10, 22), R(21, 11, 13, 22), L(22, 6, 10, 22), R(22, 11, 13, 22),
            L(23, 6, 10, 23), R(23, 11, 14, 25), L(24, 5, 10, 24), R(24, 11, 14, 26), L(25, 5, 11, 25), L(26, 5, 11, 26),
        ],
        [8] =
        [
            L(20, 7, 10, 21), R(20, 11, 13, 21), L(21, 7, 10, 22), R(21, 11, 13, 22), L(22, 6, 10, 22), R(22, 11, 13, 22),
            L(23, 6, 9, 23), R(23, 10, 14, 23), L(24, 5, 9, 24), R(24, 10, 15, 25), L(25, 5, 9, 25), R(25, 10, 15, 26), L(26, 6, 10, 26),
        ],
        [9] =
        [
            L(20, 7, 10, 21), R(20, 11, 13, 21), L(21, 7, 10, 22), R(21, 11, 13, 22), L(22, 6, 10, 22), R(22, 11, 13, 22),
            L(23, 6, 9, 23), R(23, 10, 14, 23), L(24, 5, 9, 24), R(24, 10, 14, 24), L(25, 5, 9, 25), R(25, 10, 15, 25), L(26, 6, 9, 26), R(26, 10, 15, 26),
        ],
        [10] =
        [
            L(21, 7, 10, 21), R(21, 11, 12, 21), L(22, 7, 10, 22), R(22, 11, 12, 22), L(23, 6, 9, 23), R(23, 10, 13, 23),
            L(24, 5, 9, 24), R(24, 10, 13, 24), L(25, 5, 9, 25), R(25, 10, 14, 25), L(26, 5, 9, 26), R(26, 10, 14, 26),
        ],
        [12] = Passing,
        [13] =
        [
            L(21, 7, 8, 21), R(21, 9, 13, 21), L(22, 7, 8, 22), R(22, 9, 13, 22), L(23, 6, 7, 23), R(23, 8, 13, 23),
            L(24, 6, 7, 24), R(24, 8, 14, 24), L(25, 6, 7, 25), R(25, 8, 14, 25), L(26, 6, 7, 26), R(26, 8, 13, 26),
        ],
        [14] =
        [
            L(20, 7, 8, 21), R(20, 9, 13, 21), L(21, 7, 8, 22), R(21, 9, 14, 22), L(22, 6, 8, 22), R(22, 9, 14, 22),
            L(23, 6, 9, 23), R(23, 10, 13, 23), Toe(23, 14, 15, 26), L(24, 5, 9, 24), R(24, 10, 15, 25), L(25, 5, 9, 25), R(25, 10, 14, 26), L(26, 5, 9, 26),
        ],
        [15] =
        [
            L(20, 7, 9, 21), R(20, 10, 13, 21), L(21, 7, 9, 22), R(21, 10, 13, 22), L(22, 6, 9, 22), R(22, 10, 13, 22),
            L(23, 6, 9, 23), R(23, 10, 14, 23), L(24, 5, 9, 24), R(24, 10, 15, 25), L(25, 5, 9, 25), R(25, 10, 15, 26), L(26, 6, 10, 26),
        ],
        [16] =
        [
            L(20, 7, 9, 21), R(20, 10, 13, 21), L(21, 7, 9, 22), R(21, 10, 13, 22), L(22, 6, 9, 22), R(22, 10, 13, 22),
            L(23, 6, 9, 23), R(23, 10, 13, 23), L(24, 5, 9, 24), R(24, 10, 14, 24), L(25, 5, 9, 25), R(25, 10, 15, 25), L(26, 6, 9, 26), R(26, 10, 15, 26),
        ],
        [17] = Apart,
        [18] = Apart,
        [19] =
        [
            L(21, 7, 8, 21), R(21, 9, 13, 21), L(22, 7, 8, 22), R(22, 9, 13, 22), L(23, 6, 7, 23), R(23, 8, 13, 23),
            L(24, 6, 7, 24), R(24, 8, 13, 24), L(25, 6, 7, 25), R(25, 8, 14, 25), L(26, 6, 7, 26), R(26, 8, 14, 26),
        ],
    };

    public static uint[] Pose(uint[] master, int frame)
    {
        if (!Steps.TryGetValue(frame, out var pieces)) return (uint[])master.Clone();
        int split = FindSplit(master), bob = BodyFrames.Bob(frame);
        var dst = new uint[W * H];
        foreach (var p in pieces.Where(p => p.Part != Part.Toe)) Draw(master, dst, p, pieces, split);
        foreach (var p in pieces.Where(p => p.Part == Part.Toe)) DrawToe(master, dst, p, split);
        KeepExtras(master, dst, bob);
        return dst;
    }

    public static int FindSplit(uint[] master)
    {
        int best = DefaultSplit;
        double score = 0;
        for (int s = FirstSplit; s <= LastSplit; s++)
        {
            double sum = 0;
            for (int y = TopRow; y <= SoleRow; y++)
            {
                double here = Light(master[y * W + s]), after = Light(master[y * W + s + 1]);
                double before = Math.Max(Light(master[y * W + s - 1]), Light(master[y * W + s - 2]));
                sum += Math.Clamp(Math.Min(before, after) - here, 0, MaxContrast);
            }
            if (sum > score) (best, score) = (s, sum);
        }
        return best;
    }

    private static void Draw(uint[] master, uint[] dst, Piece p, Piece[] pieces, int split)
    {
        var (left, right) = Run(master, p.From);
        if (left < 0) return;
        int growLeft = StandLeft(p.From) - left, growRight = right - StandRight(p.From);
        int a = p.A, b = p.B;
        bool joined = pieces.Any(o => o.Y == p.Y && (o.A == b + 1 || o.B == a - 1));
        if (joined && p.Part == Part.Left && b == GameSplit - 1) b = split - 1;
        if (joined && p.Part == Part.Right && a == GameSplit) a = split;
        if (p.Part != Part.Right) a -= growLeft;
        if (p.Part != Part.Left || Alone(p, pieces)) b += growRight;
        var src = Source(master, p, split, left, right, joined);
        if (src.Count == 0) return;
        if (p.Part == Part.Right && b - a + 1 > src.Count) src = Uncover(src, Leg(master, p.From, Part.Left, split));
        for (int x = Math.Max(a, 0); x <= Math.Min(b, W - 1); x++)
            dst[p.Y * W + x] = Pick(src, x - a, b - a + 1, joined && p.Part == Part.Left);
    }

    private static void DrawToe(uint[] master, uint[] dst, Piece p, int split)
    {
        var src = Leg(master, p.From, Part.Right, split);
        int width = p.B - p.A + 1;
        if (src.Count < width) return;
        for (int x = p.A; x <= p.B; x++) dst[p.Y * W + x] = src[src.Count - width + x - p.A];
    }

    private static List<uint> Source(uint[] master, Piece p, int split, int left, int right, bool joined)
    {
        if (p.Part == Part.Whole) return [.. Enumerable.Range(left, right - left + 1).Select(x => master[p.From * W + x])];
        var src = Leg(master, p.From, p.Part, split);
        if (joined || src.Count == 0) return src;
        uint edge = InnerEdge(master, p.From, split);
        if (edge == 0) return src;
        bool hasEdge = p.Part == Part.Left ? src[^1] == edge : src[0] == edge;
        if (hasEdge) return src;
        if (p.Part == Part.Left) src.Add(edge);
        else src.Insert(0, edge);
        return src;
    }

    private static List<uint> Uncover(List<uint> hidden, List<uint> front) =>
        front.Count > hidden.Count ? [.. front[..^1], hidden[^1]] : hidden;

    private static uint InnerEdge(uint[] master, int row, int split)
    {
        int last = row < ShoeRow ? Math.Min(row + 2, ShoeRow - 1) : row;
        return Enumerable.Range(row, last - row + 1)
            .SelectMany(y => new[] { master[y * W + split - 1], master[y * W + split] })
            .Where(px => px != 0).DefaultIfEmpty(0u).MinBy(Light);
    }

    private static List<uint> Leg(uint[] master, int row, Part part, int split)
    {
        var (left, right) = Run(master, row);
        if (left < 0) return [];
        var (a, b) = part == Part.Left ? (left, split - 1) : (split, right);
        return [.. Enumerable.Range(a, Math.Max(0, b - a + 1)).Select(x => master[row * W + x]).Where(px => px != 0)];
    }

    private static uint Pick(List<uint> src, int at, int width, bool behind)
    {
        int n = src.Count, spare = n - width;
        if (spare > 0) return behind ? src[at] : src[at < (width + 1) / 2 ? at : at + spare];
        int keep = (n + 1) / 2;
        return at < keep ? src[at] : at < keep - spare ? src[n / 2] : src[at + spare];
    }

    private static bool Alone(Piece p, Piece[] pieces) => pieces.Count(o => o.Y == p.Y) == 1;

    private static void KeepExtras(uint[] master, uint[] dst, int bob)
    {
        for (int y = 0; y < H; y++)
        {
            var (left, right) = y < TopRow || y > SoleRow ? (W, -1) : Run(master, y);
            if (left < 0) (left, right) = (W, -1);
            int ty = y > SoleRow ? y : y + bob;
            if (ty < 0) continue;
            for (int x = 0; x < W; x++)
                if ((x < left || x > right) && master[y * W + x] != 0 && dst[ty * W + x] == 0) dst[ty * W + x] = master[y * W + x];
        }
    }

    private static (int Left, int Right) Run(uint[] cell, int y)
    {
        int left = -1, right = -1;
        for (int x = CoreLeft; x <= CoreRight; x++)
        {
            if (cell[y * W + x] == 0) continue;
            if (left < 0) left = x;
            right = x;
        }
        if (left < 0) return (-1, -1);
        while (left > StandLeft(y) - MaxFlare && cell[y * W + left - 1] != 0) left--;
        while (right < StandRight(y) + MaxFlare && cell[y * W + right + 1] != 0) right++;
        return (left, right);
    }

    private static int StandLeft(int row) => row < 23 ? 7 : 6;

    private static int StandRight(int row) => row < 25 ? 13 : 14;

    private static double Light(uint p) => p == 0 ? 0 : 1 + (p >> 16 & 255) * 0.3 + (p >> 8 & 255) * 0.59 + (p & 255) * 0.11;
}
