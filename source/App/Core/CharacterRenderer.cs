namespace VanityStudio.Core;

public enum HairMode { Hidden, HatHair, FullHair, HideHead }

public sealed class CharacterLook
{
    public bool Male { get; set; } = true;
    public int Hair { get; set; } = 1;
    public uint Skin { get; set; } = 0xFFFF7D5A;
    public uint HairColor { get; set; } = 0xFFD75A37;
    public uint Eye { get; set; } = 0xFF695A4B;
    public uint Shirt { get; set; } = 0xFFAFA58C;
    public uint UnderShirt { get; set; } = 0xFFA0B4D7;
    public uint Pants { get; set; } = 0xFFFFE6AF;
    public uint Shoe { get; set; } = 0xFFA0693C;

    public void CopyFrom(CharacterLook other) =>
        (Male, Hair, Skin, HairColor, Eye, Shirt, UnderShirt, Pants, Shoe) =
        (other.Male, other.Hair, other.Skin, other.HairColor, other.Eye, other.Shirt, other.UnderShirt, other.Pants, other.Shoe);
}

public sealed class CharacterRenderer(GameAssets assets)
{
    private const int W = Sheet.CellW;
    private const int H = Sheet.CellH;

    public int HairCount { get; } = Enumerable.Range(1, 400).TakeWhile(i => assets.Load($"Player_Hair_{i}") is not null || i < 2).Count();

    public uint[] Render(VanitySet? set, CharacterLook look, int bodyFrame, int legFrame, bool hideLegSkin = false, bool allSkin = false)
    {
        var dst = new uint[W * H];
        var pose = BodyFrames.Get(bodyFrame, look.Male);
        int variant = look.Male ? 0 : 4;
        int bob = pose.Bob;
        bool hasBody = set is { BodyOn: true }, hasLegs = set is { LegsOn: true }, hasHead = set is { HeadOn: true };
        bool topSkin = allSkin || !(hasBody && set!.HideTopSkin);
        bool hands = allSkin || topSkin && !(hasBody && !set!.ShowHands);
        var legCell = new Cell(0, legFrame);

        void Skin(int part, Cell c, uint tint, int dy) => Blit(dst, assets.Player(variant, part), c, tint, dy);
        void Armor(Layer layer, Cell c, int dy)
        {
            BlitSheet(dst, set!.Sheet(layer), c, dy);
        }

        if (topSkin) Skin(3, pose.Torso, look.Skin, bob);
        if (allSkin || !(hasLegs && (hideLegSkin || set!.HideLegSkin))) Skin(10, legCell, look.Skin, 0);

        if (topSkin) Skin(7, pose.BackArm, look.Skin, bob);
        if (hands) Skin(5, pose.BackArm, look.Skin, bob);
        if (hasBody)
        {
            if (!pose.HideShoulders) Armor(Layer.Body, BodyFrames.BackShoulder(look.Male), bob);
            Armor(Layer.Body, pose.BackArm, bob);
        }
        else
        {
            Skin(8, pose.BackArm, look.UnderShirt, bob);
            Skin(13, pose.BackArm, look.Shirt, bob);
        }

        if (hasLegs)
        {
            Armor(Layer.Legs, legCell, 0);
        }
        else
        {
            Skin(11, legCell, look.Pants, 0);
            Skin(12, legCell, look.Shoe, 0);
        }

        if (hasBody)
        {
            Armor(Layer.Body, pose.Torso, bob);
        }
        else
        {
            Skin(4, pose.Torso, look.UnderShirt, bob);
            Skin(6, pose.Torso, look.Shirt, bob);
        }

        DrawHead(dst, set, hasHead, look, variant, bodyFrame, allSkin);

        if (topSkin) Skin(7, pose.FrontArm, look.Skin, bob);
        if (hands) Skin(9, pose.FrontArm, look.Skin, bob);
        if (hasBody)
        {
            if (!pose.HideShoulders && !pose.ShoulderOverArm) Armor(Layer.Body, BodyFrames.FrontShoulder(look.Male), bob);
            Armor(Layer.Body, pose.FrontArm, bob);
            if (!pose.HideShoulders && pose.ShoulderOverArm) Armor(Layer.Body, BodyFrames.FrontShoulder(look.Male), bob);
        }
        else
        {
            Skin(8, pose.FrontArm, look.UnderShirt, bob);
            Skin(13, pose.FrontArm, look.Shirt, bob);
        }
        return dst;
    }

    private void DrawHead(uint[] dst, VanitySet? set, bool hasHead, CharacterLook look, int variant, int frame, bool allSkin)
    {
        var mode = hasHead ? set!.Hair : HairMode.FullHair;
        var c = new Cell(0, frame);
        if (allSkin || mode != HairMode.HideHead)
        {
            Blit(dst, assets.Player(variant, 0), c, look.Skin, 0);
            Blit(dst, assets.Player(variant, 1), c, 0xFFFFFFFF, 0);
            Blit(dst, assets.Player(variant, 2), c, look.Eye, 0);
            string? hair = mode switch
            {
                HairMode.FullHair => $"Player_Hair_{look.Hair}",
                HairMode.HatHair => $"Player_HairAlt_{look.Hair}",
                _ => null,
            };
            if (hair is not null) Blit(dst, assets.Load(hair), new Cell(0, Math.Max(0, frame - 6)), look.HairColor, 0);
        }
        if (hasHead) BlitSheet(dst, set!.Head, c, 0);
    }

    private static void Blit(uint[] dst, Texture? t, Cell c, uint tint, int dy)
    {
        if (t is null) return;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                Put(dst, x, y + dy, Argb.Multiply(t.At(c.Col * W + x, c.Row * H + y), tint));
    }

    private static void BlitSheet(uint[] dst, Sheet s, Cell c, int dy)
    {
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                Put(dst, x, y + dy, s.Get(c, x, y));
    }

    private static void Put(uint[] dst, int x, int y, uint px)
    {
        if (y is < 0 or >= H || Argb.A(px) == 0) return;
        dst[y * W + x] = Argb.Over(px, dst[y * W + x]);
    }
}
