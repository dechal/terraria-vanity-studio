using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VanityStudio.Core;

public static class Imaging
{
    public const int GameScale = 2;
    public const int ModIconSize = 80;
    public const int WorkshopIconSize = 512;
    private const int WorkshopIconBytes = 1_000_000;

    public static BitmapSource ToBitmap(uint[] px, int w, int h)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    public static uint[] Upscale(uint[] px, int w, int h, int scale)
    {
        var dst = new uint[w * scale * h * scale];
        for (int y = 0; y < h * scale; y++)
            for (int x = 0; x < w * scale; x++)
                dst[y * w * scale + x] = px[y / scale * w + x / scale];
        return dst;
    }

    public static byte[] Png(uint[] px, int w, int h)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(ToBitmap(px, w, h)));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    public static byte[] SheetPng(Sheet s) => Png(Upscale(s.Pixels, s.Width, s.Height, GameScale), s.Width * GameScale, s.Height * GameScale);

    public static void ImportPng(string path, Sheet sheet)
    {
        using var stream = File.OpenRead(path);
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        int w = frame.PixelWidth, h = frame.PixelHeight;
        int scale = w == sheet.Width ? 1 : w == sheet.Width * GameScale ? GameScale : 0;
        int missing = scale == 0 ? int.MaxValue : sheet.Height * scale - h;
        if (missing is < 0 or > GameScale)
            throw new InvalidDataException($"ขนาดภาพต้องเป็น {sheet.Width * GameScale}×{sheet.Height * GameScale} พิกเซล แต่ไฟล์นี้คือ {w}×{h}");
        var px = new uint[w * h];
        new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(px, w * 4, 0);
        Array.Clear(sheet.Pixels);
        for (int y = 0; y < h / scale; y++)
            for (int x = 0; x < sheet.Width; x++)
                sheet.Pixels[y * sheet.Width + x] = px[y * scale * w + x * scale];
        Array.Fill(sheet.Custom, true);
    }

    public static (uint[] Px, int W, int H) Icon(VanitySet set, Layer layer)
    {
        var canvas = new uint[Sheet.CellW * Sheet.CellH];
        if (layer == Layer.Body)
            foreach (var c in new Cell[] { new(1, 1), new(2, 2), new(0, 0), new(2, 0), new(0, 1) })
                Merge(canvas, set.Body.GetCell(c));
        else
            Merge(canvas, set.Sheet(layer).GetCell(new Cell(0, 0)));
        return Crop(canvas);
    }

    public static (uint[] Px, int W, int H) SetIcon(VanitySet set)
    {
        var canvas = new uint[Sheet.CellW * Sheet.CellH];
        if (set.LegsOn) Merge(canvas, set.Legs.GetCell(new Cell(0, 0)));
        if (set.BodyOn)
        {
            Merge(canvas, set.Body.GetCell(new Cell(0, 0)));
        }
        if (set.HeadOn) Merge(canvas, set.Head.GetCell(new Cell(0, 0)));
        if (set.BodyOn)
        {
            Merge(canvas, set.Body.GetCell(new Cell(2, 0)));
            Merge(canvas, set.Body.GetCell(new Cell(0, 1)));
        }
        return Crop(canvas);
    }

    public static byte[] ProjectIcon(VanityProject project, int size)
    {
        if (project.IconPng is not { } custom) return ModIcon(project.Sets[0], size);
        var bytes = new byte[custom.Length];
        if (!Convert.TryFromBase64String(custom, bytes, out int length)) throw new ExportException("รูป thumbnail ในโปรเจกต์เสีย ลองเลือกรูปใหม่");
        return FitIcon(bytes[..length], size);
    }

    public static byte[] FitIcon(byte[] image, int size)
    {
        BitmapSource source;
        try
        {
            source = BitmapFrame.Create(new MemoryStream(image), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or IOException)
        {
            throw new ExportException("อ่านรูปนี้ไม่ได้ ลองใช้ไฟล์ PNG หรือ JPG");
        }
        for (; ; size = size * 3 / 4)
        {
            var png = Fit(source, size);
            if (png.Length <= WorkshopIconBytes) return png;
        }
    }

    private static byte[] Fit(BitmapSource source, int size)
    {
        double scale = Math.Min((double)size / source.PixelWidth, (double)size / source.PixelHeight);
        bool pixelArt = scale >= 1;
        if (pixelArt) scale = Math.Floor(scale);
        double w = source.PixelWidth * scale, h = source.PixelHeight * scale;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, pixelArt ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen()) dc.DrawImage(source, new Rect(Math.Floor((size - w) / 2), Math.Floor((size - h) / 2), w, h));
        var target = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(target) } };
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static byte[] ModIcon(VanitySet set, int size)
    {
        var (px, w, h) = SetIcon(set);
        int scale = Math.Max(1, Math.Min(size / w, size / h));
        var dst = new uint[size * size];
        int ox = (size - w * scale) / 2, oy = (size - h * scale) / 2;
        for (int y = 0; y < h * scale; y++)
            for (int x = 0; x < w * scale; x++)
                dst[(oy + y) * size + ox + x] = px[y / scale * w + x / scale];
        return Png(dst, size, size);
    }

    private static void Merge(uint[] dst, uint[] src)
    {
        for (int i = 0; i < dst.Length; i++) dst[i] = Argb.Over(src[i], dst[i]);
    }

    private static (uint[] Px, int W, int H) Crop(uint[] src)
    {
        int x0 = Sheet.CellW, y0 = Sheet.CellH, x1 = -1, y1 = -1;
        for (int i = 0; i < src.Length; i++)
        {
            if (Argb.A(src[i]) == 0) continue;
            int x = i % Sheet.CellW, y = i / Sheet.CellW;
            (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
        }
        if (x1 < 0) return (new uint[1], 1, 1);
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        var dst = new uint[w * h];
        for (int y = 0; y < h; y++) Array.Copy(src, (y0 + y) * Sheet.CellW + x0, dst, y * w, w);
        return (dst, w, h);
    }
}
