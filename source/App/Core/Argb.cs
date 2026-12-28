namespace VanityStudio.Core;

public static class Argb
{
    public static uint From(byte r, byte g, byte b, byte a = 255) => (uint)(a << 24 | r << 16 | g << 8 | b);
    public static byte A(uint c) => (byte)(c >> 24);
    public static byte R(uint c) => (byte)(c >> 16);
    public static byte G(uint c) => (byte)(c >> 8);
    public static byte B(uint c) => (byte)c;

    public static string Hex(uint c) => $"#{c & 0xFFFFFF:X6}";

    public static bool TryParseHex(string text, out uint color)
    {
        text = text.Trim().TrimStart('#');
        bool ok = uint.TryParse(text, System.Globalization.NumberStyles.AllowHexSpecifier, null, out color) && text.Length == 6;
        color |= 0xFF000000;
        return ok;
    }

    public static uint Multiply(uint pixel, uint tint) =>
        From((byte)(R(pixel) * R(tint) / 255), (byte)(G(pixel) * G(tint) / 255), (byte)(B(pixel) * B(tint) / 255), A(pixel));

    public static uint Over(uint top, uint bottom)
    {
        int a = A(top);
        if (a == 255 || A(bottom) == 0) return a == 0 ? bottom : top;
        if (a == 0) return bottom;
        int ba = A(bottom) * (255 - a) / 255;
        int oa = a + ba;
        byte Mix(byte t, byte b) => (byte)((t * a + b * ba) / oa);
        return From(Mix(R(top), R(bottom)), Mix(G(top), G(bottom)), Mix(B(top), B(bottom)), (byte)oa);
    }

    public static uint Grey(uint c)
    {
        uint g = (uint)(R(c) * 0.299 + G(c) * 0.587 + B(c) * 0.114);
        return (uint)A(c) << 24 | g << 16 | g << 8 | g;
    }

    public static uint Shade(uint c, double amount)
    {
        if (A(c) == 0) return c;
        var (h, s, v) = ToHsv(c);
        double shift = amount < 0 ? -8 : 6;
        return FromHsv((h + shift * Math.Min(1, Math.Abs(amount) * 3) + 360) % 360,
            s == 0 ? 0 : Math.Clamp(s - amount * 0.35, 0, 1), Math.Clamp(v + amount, 0, 1), A(c));
    }

    public static (double H, double S, double V) ToHsv(uint c)
    {
        double r = R(c) / 255.0, g = G(c) / 255.0, b = B(c) / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * (((g - b) / d + 6) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }
        return (h, max == 0 ? 0 : d / max, max);
    }

    public static uint FromHsv(double h, double s, double v, byte a = 255)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = ((int)(h / 60) % 6) switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        byte Q(double n) => (byte)Math.Round((n + m) * 255);
        return From(Q(r), Q(g), Q(b), a);
    }
}
