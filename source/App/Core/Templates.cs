namespace VanityStudio.Core;

public sealed record Palette(uint Main, uint Second, uint Accent);

public sealed record Template(string Name, Layer Layer, Action<VanitySet> Options, params (Cell Cell, int StartY, string[] Rows)[] Art)
{
    public void Apply(VanitySet set, Palette palette)
    {
        var sheet = set.Sheet(Layer);
        Array.Clear(sheet.Pixels);
        Array.Clear(sheet.Own);
        var ramps = new[] { Ramp(palette.Main), Ramp(palette.Second), Ramp(palette.Accent) };
        foreach (var (cell, startY, rows) in Art)
            for (int r = 0; r < rows.Length; r++)
                for (int x = 0; x < rows[r].Length; x++)
                {
                    int k = "12345678abcd".IndexOf(rows[r][x]);
                    if (k >= 0) sheet.Set(cell, x, startY + r, ramps[k / 4][k % 4]);
                }
        Options(set);
    }

    private static uint[] Ramp(uint c) => [Argb.Shade(c, -0.45), Argb.Shade(c, -0.2), c, Argb.Shade(c, 0.14)];
}

public static class Templates
{
    private static readonly Cell Origin = new(0, 0);
    private static readonly Cell Arm = new(2, 0);
    private static readonly Cell Shoulder = new(0, 1);

    private static readonly string[] LongSleeve =
    [
        "......1",
        ".....131",
        "....1331",
        "....1331",
        "....1331",
        "....5775",
    ];

    public static readonly Template[] All =
    [
        new("ฮู้ดหูแมว", Layer.Head, s => s.Hair = HairMode.Hidden, (Origin, 2,
        [
            ".....1......1",
            "....1c1....1c1",
            "....1cc1111cc31",
            "....133444443331",
            "...13344444433331",
            "...13344444333331",
            "...13344332222221",
            "...1334321",
            "...1334321",
            "...1333321",
            "...1233332",
            "....12333322221",
            "....1122222221",
        ])),
        new("หมวกทรงสูง", Layer.Head, s => s.Hair = HairMode.HatHair, (Origin, 0,
        [
            "......11111111",
            "......12334431",
            "......12334431",
            "......12334431",
            "......abbccbba",
            "...11111111111111",
            "...12333444333221",
            "....111111111111",
        ])),
        new("หมวกไหมพรม", Layer.Head, s => s.Hair = HairMode.HatHair, (Origin, 3,
        [
            ".........66",
            "........6776",
            "......11166111",
            ".....1233443321",
            ".....1233443321",
            "....566778877665",
            "....555555555555",
        ])),
        new("มงกุฎ", Layer.Head, s => s.Hair = HairMode.FullHair, (Origin, 3,
        [
            ".....a...a...a",
            ".....ba.aca.ab",
            ".....bcbcdcbcb",
            ".....bc7cd7cdb",
            ".....aabbbbbaa",
        ])),
        new("ผมยาว", Layer.Head, s => s.Hair = HairMode.Hidden, (Origin, 4,
        [
            ".......1111111",
            ".....11334443311",
            "....1233444433321",
            "...12334443333321",
            "...12334333322321",
            "...1233321.2..121",
            "...bcb3321....11",
            "...1bc3321",
            "...bcb3321",
            "...12333321",
            "...12333321",
            "...12333321",
            "....1233321",
            "....123321",
            ".....1221",
            "......11",
        ])),
        new("หมวกอัศวิน", Layer.Head, s => s.Hair = HairMode.HideHead, (Origin, 4,
        [
            ".........aa",
            ".......11bb11",
            ".....1123bc3311",
            ".....1233bc43321",
            ".....1233bc43321",
            ".....12333333321",
            ".....12335555555",
            ".....12333555555",
            ".....12333232321",
            "......1233232321",
            ".......111111111",
        ])),

        new("ฮู้ดดี้", Layer.Body, Sleeves, (Origin, 13,
        [
            "......13.....1",
            "......1331.1331",
            "......133313331",
            "......1335b5331",
            "......1335b5331",
            "......13353331",
            "......12555521",
            "......11111111",
        ]), (Arm, 12, LongSleeve)),
        new("เสื้อยืด", Layer.Body, Sleeves, (Origin, 13,
        [
            "......13.....1",
            "......1331.1331",
            "......133333331",
            "......1bbbbbbb1",
            "......1ccccccc1",
            "......13333331",
            "......12333321",
            "......11111111",
        ]), (Arm, 12,
        [
            "......1",
            ".....131",
            "....1331",
            "....1111",
        ])),
        new("เสื้อคลุม", Layer.Body, Sleeves, (Origin, 13,
        [
            "......13.....1",
            "......13317731",
            "......133177731",
            "......133177331",
            "......133177331",
            "......abbccbba",
            "......13317731",
            "......13317731",
        ]), (Arm, 12,
        [
            ".....111",
            "....1331",
            "...13331",
            "...13331",
            "...13331",
            "...1abb1",
        ])),
        new("เกราะ", Layer.Body, s => { s.ShowHands = false; s.HideTopSkin = false; }, (Origin, 13,
        [
            "......11.....1",
            "......134111431",
            "......1344b4431",
            "......1334b4331",
            "......1233b3321",
            "......56777765",
            "......1a3333a1",
            "......11111111",
        ]), (Arm, 12,
        [
            "......1",
            ".....131",
            "....1331",
            "....1331",
            "....5775",
            "....1331",
            "....13431",
            "....13431",
            "....12331",
            ".....111",
        ]), (Shoulder, 12,
        [
            ".....aaa",
            "....a344a",
            "...a33333a",
            "...aaaaaaa",
        ])),

        new("กางเกงขายาว", Layer.Legs, s => Legs(s, LegStyle.Pants), (Origin, 21,
        [
            ".......1333331",
            ".......1333331",
            "......13321331",
            "......13311331",
            "......567756775",
            "......555555555",
        ])),
        new("กางเกงขาสั้น", Layer.Legs, s => Legs(s, LegStyle.Pants), (Origin, 21,
        [
            ".......1333331",
            ".......1333331",
            "......11111111",
            "",
            "......567756775",
            "......555555555",
        ])),
        new("กระโปรง", Layer.Legs, s => Legs(s, LegStyle.Skirt), (Origin, 20,
        [
            ".......abbbba",
            "......13344331",
            ".....1334343321",
            "....133343433321",
            "....111111111111",
            "......567756775",
            "......555555555",
        ])),
        new("ชายเสื้อคลุมยาว", Layer.Legs, s => Legs(s, LegStyle.Robe), (Origin, 20,
        [
            ".......abbbba",
            "......13334331",
            "......13343331",
            ".....1333433331",
            ".....1334333331",
            "....133343333331",
            "....111111111111",
        ])),
        new("เกราะขา", Layer.Legs, s => Legs(s, LegStyle.Pants), (Origin, 21,
        [
            ".......a77777a",
            ".......1344331",
            "......13441341",
            "......bccbbccb",
            "......133113341",
            "......111111111",
        ])),
    ];

    public static IEnumerable<Template> For(Layer layer) => All.Where(t => t.Layer == layer);

    public static VanitySet Starter(string name)
    {
        var set = new VanitySet { Name = name };
        For(Layer.Head).First().Apply(set, new Palette(0xFF5B5F97, 0xFFF4F1EA, 0xFFFF8FA3));
        For(Layer.Body).First().Apply(set, new Palette(0xFF5B5F97, 0xFFF4F1EA, 0xFFFF8FA3));
        For(Layer.Legs).First().Apply(set, new Palette(0xFF3A3D4F, 0xFFF4F1EA, 0xFFFF8FA3));
        return set;
    }

    private static void Sleeves(VanitySet s)
    {
        s.ShowHands = true;
        s.HideTopSkin = false;
    }

    private static void Legs(VanitySet s, LegStyle style)
    {
        s.LegStyle = style;
        s.LegChoice = LegStyle.Auto;
        s.HideLegSkin = style == LegStyle.Robe;
    }
}
