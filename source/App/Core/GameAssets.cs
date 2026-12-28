using System.Collections.Concurrent;
using System.IO;
using System.Reflection;

namespace VanityStudio.Core;

public sealed record Texture(int Width, int Height, uint[] Pixels)
{
    public uint At(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : Pixels[y * Width + x];
}

public sealed class GameAssets
{
    private readonly GamePaths paths;
    private readonly Type lzxType;
    private readonly MethodInfo decompress;
    private readonly ConcurrentDictionary<string, Texture?> cache = new();

    public GameAssets(GamePaths paths)
    {
        this.paths = paths;
        lzxType = Assembly.LoadFrom(paths.FnaDll).GetType("Microsoft.Xna.Framework.Content.LzxDecoder", true)!;
        decompress = lzxType.GetMethod("Decompress")!;
    }

    public Texture? Load(string name) => cache.GetOrAdd(name, n =>
    {
        var file = Path.Combine(paths.Images, n + ".xnb");
        return File.Exists(file) ? Halve(ReadXnb(File.ReadAllBytes(file))) : null;
    });

    public Texture? Player(int variant, int part) => Load($"Player_{variant}_{part}") ?? Load($"Player_0_{part}");

    private Texture ReadXnb(byte[] raw)
    {
        byte[] data = (raw[5] & 0x80) != 0 ? Unpack(raw) : raw[10..];
        using var r = new BinaryReader(new MemoryStream(data));
        int readers = r.Read7BitEncodedInt();
        for (int i = 0; i < readers; i++)
        {
            r.ReadString();
            r.ReadInt32();
        }
        r.Read7BitEncodedInt();
        r.Read7BitEncodedInt();
        int format = r.ReadInt32(), w = r.ReadInt32(), h = r.ReadInt32();
        if (format != 0) throw new InvalidDataException($"unsupported surface format {format}");
        r.ReadInt32();
        r.ReadInt32();
        var px = new uint[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            byte red = r.ReadByte(), green = r.ReadByte(), blue = r.ReadByte(), alpha = r.ReadByte();
            px[i] = Argb.From(red, green, blue, alpha);
        }
        return new Texture(w, h, px);
    }

    private byte[] Unpack(byte[] raw)
    {
        int size = BitConverter.ToInt32(raw, 10);
        var decoder = Activator.CreateInstance(lzxType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [16], null);
        var input = new MemoryStream(raw);
        var output = new MemoryStream(size);
        int pos = 14;
        while (pos + 1 < raw.Length && output.Length < size)
        {
            int frame = 0x8000, block;
            if (raw[pos] == 0xFF)
            {
                frame = raw[pos + 1] << 8 | raw[pos + 2];
                block = raw[pos + 3] << 8 | raw[pos + 4];
                pos += 5;
            }
            else
            {
                block = raw[pos] << 8 | raw[pos + 1];
                pos += 2;
            }
            if (block == 0 || frame == 0) break;
            input.Position = pos;
            decompress.Invoke(decoder, [input, block, output, frame]);
            pos += block;
        }
        return output.ToArray();
    }

    private static Texture Halve(Texture t)
    {
        int w = t.Width / 2, h = t.Height / 2;
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = t.Pixels[y * 2 * t.Width + x * 2];
        return new Texture(w, h, px);
    }
}
