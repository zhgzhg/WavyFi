using System.Globalization;

namespace WavyFi.Theming;

/// <summary>An opaque color, with the arithmetic a theme needs: how bright
/// it is, and how well two colors stand apart.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Reads "#RRGGBB".</summary>
    public static Rgb Parse(string hex) =>
        TryParse(hex, out var color)
            ? color
            : throw new FormatException($"'{hex}' is not a color of the form #RRGGBB.");

    public static bool TryParse(string? hex, out Rgb color)
    {
        color = default;
        if (hex is null || hex.Length != 7 || hex[0] != '#') return false;
        if (!int.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value))
            return false;
        color = new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>Relative luminance as WCAG 2 defines it: 0 for black, 1 for
    /// white.</summary>
    public double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);

    private static double Linear(byte channel)
    {
        double c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    /// <summary>WCAG 2 contrast ratio of two colors, from 1 (the same
    /// brightness) to 21 (black on white). Text wants 4.5 or more, a line
    /// or a control outline 3.</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        double la = a.Luminance, lb = b.Luminance;
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>A color from hue (degrees, 0 up to 360), saturation and
    /// brightness (both 0..1).</summary>
    public static Rgb FromHsv(double hue, double saturation, double brightness)
    {
        double c = brightness * saturation;
        double x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        double m = brightness - c;
        (double r, double g, double b) = hue switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return new Rgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
