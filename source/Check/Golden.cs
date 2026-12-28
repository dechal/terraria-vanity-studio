using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VanityStudio.Core;

internal static class Golden
{
    private const int Zoom = 4;
    private const uint Changed = 0xFFFF00FF;

    public static (bool Changed, string Note) Compare(Poser poser, Layer layer, string outDir, bool accept)
    {
        var names = Templates.For(layer).Select(t => t.Name).ToList();
        var sheets = Templates.For(layer).Select(t => Posed(poser, layer, t)).ToList();
        int one = sheets[0].Width, w = one * sheets.Count, h = sheets[0].Height;
        var now = new uint[w * h];
        for (int i = 0; i < now.Length; i++) now[i] = sheets[i % w / one].Pixels[i / w * one + i % w % one];

        string file = Path.Combine(Folder(), $"{layer}.png".ToLowerInvariant());
        if (accept)
        {
            Directory.CreateDirectory(Folder());
            File.WriteAllBytes(file, Imaging.Png(now, w, h));
        }
        if (!File.Exists(file)) return (true, ": no approved picture, run with --accept");
        var approved = Read(file);
        if (approved.AsSpan().SequenceEqual(now)) return (false, "");

        var wrong = approved.Length == now.Length ? Enumerable.Range(0, now.Length).Where(i => approved[i] != now[i]).ToList() : [];
        var marked = (uint[])now.Clone();
        foreach (int i in wrong) marked[i] = Changed;
        string picture = Path.Combine(outDir, $"changed-{layer}.png".ToLowerInvariant());
        File.WriteAllBytes(picture, Imaging.Png(Imaging.Upscale(marked, w, h, Zoom), w * Zoom, h * Zoom));
        var where = wrong.GroupBy(i => i % w / one).Select(g => $"{names[g.Key]} {g.Count()} px");
        return (true, $": {string.Join(", ", where)}, see {picture}");
    }

    private static Sheet Posed(Poser poser, Layer layer, Template template)
    {
        var set = new VanitySet();
        template.Apply(set, new Palette(0xFFB23A48, 0xFFF4F1EA, 0xFFF2C14E));
        poser.Derive(set, layer);
        return set.Sheet(layer);
    }

    private static uint[] Read(string file)
    {
        using var stream = File.OpenRead(file);
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var pixels = new uint[frame.PixelWidth * frame.PixelHeight];
        new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, frame.PixelWidth * 4, 0);
        return pixels;
    }

    private static string Folder([CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "golden");
}
