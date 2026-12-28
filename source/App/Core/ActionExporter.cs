using System.IO;

namespace VanityStudio.Core;

public sealed record Motion(string Key, string Name, (int Body, int Legs)[] Frames, int Ticks, int Repeats)
{
    public const int TickMs = 70;

    public static readonly Motion Stand = new("stand", "ยืน", [(0, 0)], 1, 10);
    public static readonly Motion Walk = new("walk", "เดิน", [.. Enumerable.Range(6, 14).Select(f => (f, f))], 1, 2);
    public static readonly Motion Jump = new("jump", "กระโดด", [(BodyFrames.JumpFrame, BodyFrames.JumpFrame)], 1, 10);
    public static readonly Motion Swing = new("swing", "ฟัน", [.. Enumerable.Range(1, 4).Select(f => (f, 0))], 2, 2);
    public static readonly Motion[] All = [Stand, Walk, Jump, Swing];

    public (int Body, int Legs) At(int tick) => Frames[tick / Ticks % Frames.Length];
}

public sealed record ActionOptions(IReadOnlyList<Motion> Motions, bool GifEach, bool GifAll, bool PngEach, bool PngAll, int Scale, uint Background, int Gap = 0, bool HideLegSkin = false);

public static class ActionExporter
{
    public const int MaxGap = 256;
    private const string AllKey = "all";

    public static List<(string Name, Func<byte[]> Data)> Files(CharacterRenderer renderer, VanitySet set, CharacterLook look, bool flip, ActionOptions options)
    {
        int gap = options.Gap, innerW = Sheet.CellW * options.Scale, innerH = Sheet.CellH * options.Scale;
        int w = innerW + gap * 2, h = innerH + gap * 2;
        uint[] Draw((int Body, int Legs) f)
        {
            var px = renderer.Render(set, look, f.Body, f.Legs, options.HideLegSkin);
            if (flip)
                for (int y = 0; y < Sheet.CellH; y++) Array.Reverse(px, y * Sheet.CellW, Sheet.CellW);
            for (int i = 0; i < px.Length; i++) px[i] = Argb.Over(px[i], options.Background);
            var big = Imaging.Upscale(px, Sheet.CellW, Sheet.CellH, options.Scale);
            if (gap == 0) return big;
            var framed = new uint[w * h];
            Array.Fill(framed, options.Background);
            for (int y = 0; y < innerH; y++) Array.Copy(big, y * innerW, framed, (y + gap) * w + gap, innerW);
            return framed;
        }
        IEnumerable<(uint[], int)> Animate(Motion m) => m.Frames.Select(f => (Draw(f), m.Ticks * Motion.TickMs));
        byte[] Grid(IReadOnlyList<Motion> rows)
        {
            int width = rows.Max(m => m.Frames.Length) * w;
            var dst = new uint[width * h * rows.Count];
            Array.Fill(dst, options.Background);
            for (int r = 0; r < rows.Count; r++)
                for (int c = 0; c < rows[r].Frames.Length; c++)
                {
                    var src = Draw(rows[r].Frames[c]);
                    for (int y = 0; y < h; y++) Array.Copy(src, y * w, dst, (r * h + y) * width + c * w, w);
                }
            return Imaging.Png(dst, width, h * rows.Count);
        }

        string name = string.Concat(set.Name.Split(Path.GetInvalidFileNameChars()));
        var files = new List<(string, Func<byte[]>)>();
        foreach (var m in options.Motions)
        {
            if (options.GifEach) files.Add(($"{name}_{m.Key}.gif", () => GifWriter.Write([.. Animate(m)], w, h)));
            if (options.PngEach) files.Add(($"{name}_{m.Key}.png", () => Grid([m])));
        }
        if (options.GifAll)
            files.Add(($"{name}_{AllKey}.gif", () => GifWriter.Write([.. options.Motions.SelectMany(m => Enumerable.Repeat(Animate(m).ToList(), m.Repeats).SelectMany(x => x))], w, h)));
        if (options.PngAll) files.Add(($"{name}_{AllKey}.png", () => Grid(options.Motions)));
        return files;
    }
}
