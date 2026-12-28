namespace VanityStudio.Core;

public enum Layer { Head, Body, Legs }

public readonly record struct Cell(int Col, int Row);

public sealed class Sheet
{
    public const int CellW = 20;
    public const int CellH = 28;

    public Layer Layer { get; }
    public int Cols { get; }
    public int Rows { get; }
    public int Width => Cols * CellW;
    public int Height => Rows * CellH;
    public uint[] Pixels { get; private set; }
    public bool[] Custom { get; private set; }

    public Sheet(Layer layer)
    {
        Layer = layer;
        (Cols, Rows) = layer == Layer.Body ? (9, 4) : (1, 20);
        Pixels = new uint[Width * Height];
        Custom = new bool[Cols * Rows];
    }

    public uint Get(Cell c, int x, int y) =>
        x is < 0 or >= CellW || y is < 0 or >= CellH ? 0 : Pixels[Offset(c, x, y)];

    public void Set(Cell c, int x, int y, uint argb)
    {
        if (x is < 0 or >= CellW || y is < 0 or >= CellH) return;
        Pixels[Offset(c, x, y)] = argb;
    }

    public uint[] GetCell(Cell c)
    {
        var result = new uint[CellW * CellH];
        for (int y = 0; y < CellH; y++)
            Array.Copy(Pixels, Offset(c, 0, y), result, y * CellW, CellW);
        return result;
    }

    public void SetCell(Cell c, uint[] src)
    {
        for (int y = 0; y < CellH; y++)
            Array.Copy(src, y * CellW, Pixels, Offset(c, 0, y), CellW);
    }

    public bool IsCustom(Cell c) => Custom[c.Row * Cols + c.Col];

    public void SetCustom(Cell c, bool value) => Custom[c.Row * Cols + c.Col] = value;

    public Sheet Clone()
    {
        return new Sheet(Layer) { Pixels = (uint[])Pixels.Clone(), Custom = (bool[])Custom.Clone() };
    }

    public void CopyFrom(Sheet other)
    {
        Array.Copy(other.Pixels, Pixels, Pixels.Length);
        Array.Copy(other.Custom, Custom, Custom.Length);
    }

    private int Offset(Cell c, int x, int y) => (c.Row * CellH + y) * Width + c.Col * CellW + x;
}
