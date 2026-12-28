namespace VanityStudio.Core;

public readonly record struct LegShape(LegStyle Style, int Hem, bool Bare = false)
{
    private const int W = Sheet.CellW;
    private const int TopRow = 20;
    private const int LastHem = 25;
    private const int DefaultHem = 23;
    private const int SoleRow = 26;
    private const int MinSkirtWidth = 8;
    private const int MinRobeWidth = 10;
    private const int MinDrop = 3;
    private const int SkirtFlare = 2;
    private const int RobeFlare = 6;

    public static LegShape Detect(uint[] master, bool[] legs)
    {
        int hem = FindHem(master);
        if (hem > 0 && Flare(master, legs, hem) >= SkirtFlare) return new(LegStyle.Skirt, hem);
        bool wide = Row(master, SoleRow) is var sole && sole.Width >= MinRobeWidth && sole.Solid;
        return wide && Flare(master, legs, SoleRow) >= RobeFlare ? new(LegStyle.Robe, SoleRow) : new(LegStyle.Pants, 0);
    }

    public static int HemOrDefault(uint[] master, LegStyle style)
    {
        if (style != LegStyle.Skirt) return 0;
        int hem = FindHem(master);
        return hem > 0 ? hem : DefaultHem;
    }

    public static int FindHem(uint[] master)
    {
        for (int y = LastHem; y > TopRow; y--)
        {
            var row = Row(master, y);
            if (row.Solid && row.Width >= MinSkirtWidth && Row(master, y + 1).Count <= row.Count - MinDrop) return y;
        }
        return 0;
    }

    public static (int Left, int Right, int Count, int Width, bool Solid) Row(uint[] cell, int y)
    {
        int left = -1, right = -1, count = 0;
        for (int x = 0; x < W; x++)
        {
            if (Argb.A(cell[y * W + x]) == 0) continue;
            if (left < 0) left = x;
            right = x;
            count++;
        }
        int width = count == 0 ? 0 : right - left + 1;
        return (left, right, count, width, count > 0 && count == width);
    }

    private static int Flare(uint[] master, bool[] legs, int lastRow)
    {
        int n = 0;
        for (int i = TopRow * W; i < (lastRow + 1) * W; i++)
            if (Argb.A(master[i]) > 0 && !legs[i]) n++;
        return n;
    }
}
