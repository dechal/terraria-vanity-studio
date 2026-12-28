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
    public bool[] Own { get; private set; }
    public bool[] Custom => [.. Cells().Select(IsCustom)];

    public Sheet(Layer layer)
    {
        Layer = layer;
        (Cols, Rows) = layer == Layer.Body ? (9, 4) : (1, 20);
        Pixels = new uint[Width * Height];
        Own = new bool[Pixels.Length];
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

    public IEnumerable<Cell> Cells() => Enumerable.Range(0, Cols * Rows).Select(i => new Cell(i % Cols, i / Cols));

    public bool[] OwnMask(Cell c)
    {
        var mask = new bool[CellW * CellH];
        for (int y = 0; y < CellH; y++) Array.Copy(Own, Offset(c, 0, y), mask, y * CellW, CellW);
        return mask;
    }

    public void SetOwn(Cell c, bool[] mask)
    {
        for (int y = 0; y < CellH; y++) Array.Copy(mask, y * CellW, Own, Offset(c, 0, y), CellW);
    }

    public int OwnCount(Cell c) => OwnMask(c).Count(own => own);

    public bool IsCustom(Cell c) => OwnCount(c) > 0;

    public bool IsFrozen(Cell c) => OwnCount(c) == CellW * CellH;

    public void Release(Cell c) => SetOwn(c, new bool[CellW * CellH]);

    public void Freeze(Cell c) => SetOwn(c, [.. Enumerable.Repeat(true, CellW * CellH)]);

    public Sheet Clone()
    {
        return new Sheet(Layer) { Pixels = (uint[])Pixels.Clone(), Own = (bool[])Own.Clone() };
    }

    public void CopyFrom(Sheet other)
    {
        Array.Copy(other.Pixels, Pixels, Pixels.Length);
        Array.Copy(other.Own, Own, Own.Length);
    }

    private int Offset(Cell c, int x, int y) => (c.Row * CellH + y) * Width + c.Col * CellW + x;
}
