using System.IO;

namespace VanityStudio.Core;

public static class GifWriter
{
    private const int MaxColors = 255;
    private const int MaxCodes = 4096;
    private const int BlockSize = 255;

    public static byte[] Write(IReadOnlyList<(uint[] Px, int DelayMs)> frames, int w, int h)
    {
        var (index, mask) = BuildPalette(frames);
        int bits = 2;
        while (1 << bits < index.Count + 1) bits++;

        using var ms = new MemoryStream();
        using var o = new BinaryWriter(ms);
        o.Write("GIF89a"u8);
        o.Write((ushort)w);
        o.Write((ushort)h);
        o.Write((byte)(0xF0 | (bits - 1)));
        o.Write((ushort)0);
        var table = new byte[3 << bits];
        foreach (var (c, i) in index) (table[i * 3], table[i * 3 + 1], table[i * 3 + 2]) = (Argb.R(c), Argb.G(c), Argb.B(c));
        o.Write(table);
        if (frames.Count > 1)
        {
            o.Write([0x21, 0xFF, 0x0B]);
            o.Write("NETSCAPE2.0"u8);
            o.Write([0x03, 0x01, 0x00, 0x00, 0x00]);
        }
        foreach (var (px, delay) in frames)
        {
            o.Write([0x21, 0xF9, 0x04, 0x09]);
            o.Write((ushort)Math.Round(delay / 10.0));
            o.Write([0x00, 0x00, 0x2C, 0x00, 0x00, 0x00, 0x00]);
            o.Write((ushort)w);
            o.Write((ushort)h);
            o.Write((byte)0);
            o.Write((byte)bits);
            var data = Compress([.. px.Select(p => IsClear(p) ? (byte)0 : index[p & mask])], bits);
            for (int i = 0; i < data.Count; i += BlockSize)
            {
                var block = data.GetRange(i, Math.Min(BlockSize, data.Count - i)).ToArray();
                o.Write((byte)block.Length);
                o.Write(block);
            }
            o.Write((byte)0);
        }
        o.Write((byte)0x3B);
        o.Flush();
        return ms.ToArray();
    }

    private static bool IsClear(uint p) => Argb.A(p) < 128;

    private static (Dictionary<uint, byte> Index, uint Mask) BuildPalette(IReadOnlyList<(uint[] Px, int DelayMs)> frames)
    {
        var solid = frames.SelectMany(f => f.Px).Where(p => !IsClear(p)).ToHashSet();
        for (int drop = 0; ; drop++)
        {
            uint channel = 0xFFu << drop & 0xFF;
            uint mask = channel << 16 | channel << 8 | channel;
            var colors = solid.Select(p => p & mask).Distinct().ToList();
            if (colors.Count <= MaxColors) return (colors.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => (byte)(x.i + 1)), mask);
        }
    }

    private static List<byte> Compress(byte[] pixels, int bits)
    {
        var output = new List<byte>();
        int buffer = 0, filled = 0, clear = 1 << bits, size = bits + 1, next = clear + 2;
        var codes = new Dictionary<(int Prefix, byte Pixel), int>();
        void Emit(int code)
        {
            buffer |= code << filled;
            for (filled += size; filled >= 8; filled -= 8, buffer >>= 8) output.Add((byte)buffer);
        }

        Emit(clear);
        int prefix = pixels[0];
        foreach (byte p in pixels.Skip(1))
        {
            if (codes.TryGetValue((prefix, p), out int known))
            {
                prefix = known;
                continue;
            }
            Emit(prefix);
            if (next == MaxCodes)
            {
                Emit(clear);
                codes.Clear();
                (size, next) = (bits + 1, clear + 2);
            }
            else
            {
                codes[(prefix, p)] = next;
                if (next == 1 << size) size++;
                next++;
            }
            prefix = p;
        }
        Emit(prefix);
        if (next == 1 << size && size < 12) size++;
        Emit(clear + 1);
        if (filled > 0) output.Add((byte)buffer);
        return output;
    }
}
