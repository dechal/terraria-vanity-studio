using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace VanityStudio.Core;

public static partial class PoseMaps
{
    private const int CellSize = Sheet.CellW * Sheet.CellH;
    private const int ArmCols = 7;

    private static readonly Lazy<short[][]> Maps = new(() => Unpack(Data));

    public static short[] Arm(Cell c) => Maps.Value[c.Row * ArmCols + c.Col - 2];

    public static string Pack(IEnumerable<short[]> maps)
    {
        using var output = new MemoryStream();
        using (var zip = new DeflateStream(output, CompressionLevel.SmallestSize))
            foreach (var map in maps) zip.Write(MemoryMarshal.AsBytes(map.Select((s, i) => (short)(s < 0 ? short.MinValue : s - i)).ToArray().AsSpan()));
        return Convert.ToBase64String(output.ToArray());
    }

    private static short[][] Unpack(string data)
    {
        using var zip = new DeflateStream(new MemoryStream(Convert.FromBase64String(data)), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zip.CopyTo(raw);
        return [.. MemoryMarshal.Cast<byte, short>(raw.ToArray()).ToArray().Chunk(CellSize)
            .Select(map => map.Select((d, i) => (short)(d == short.MinValue ? -1 : d + i)).ToArray())];
    }
}
