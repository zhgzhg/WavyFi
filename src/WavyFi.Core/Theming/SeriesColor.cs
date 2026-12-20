namespace WavyFi.Theming;

/// <summary>
/// The color a network or device is drawn in on the graphs. Its hue comes
/// from the address, so one network looks the same on every graph, in every
/// session and in both themes. Saturation and brightness come from the
/// theme; where that color would be too close to the surface behind it to
/// read (a yellow on white), the brightness gives way until it stands out.
/// </summary>
public static class SeriesColor
{
    /// <summary>The hue of an address, 0..359.</summary>
    public static int HueOf(string address)
    {
        int hash = 17;
        foreach (char c in address) hash = unchecked(hash * 31 + c);
        return (int)(Math.Abs((long)hash) % 360);
    }

    public static Rgb For(string address, double saturation, double brightness, Rgb surface, double minContrast) =>
        ForHue(HueOf(address), saturation, brightness, surface, minContrast);

    /// <summary>The theme's color for a hue, moved away from the surface
    /// just far enough to reach <paramref name="minContrast"/>.</summary>
    public static Rgb ForHue(int hue, double saturation, double brightness, Rgb surface, double minContrast)
    {
        const double Step = 0.01;
        var color = Rgb.FromHsv(hue, saturation, brightness);
        if (Rgb.Contrast(color, surface) >= minContrast) return color;

        if (surface.Luminance > color.Luminance)
        {
            // Light surface: darken.
            for (double v = brightness - Step; v > 0; v -= Step)
            {
                color = Rgb.FromHsv(hue, saturation, v);
                if (Rgb.Contrast(color, surface) >= minContrast) return color;
            }
            return new Rgb(0, 0, 0);
        }

        // Dark surface: brighten, then wash out towards white.
        for (double v = brightness + Step; v < 1; v += Step)
        {
            color = Rgb.FromHsv(hue, saturation, v);
            if (Rgb.Contrast(color, surface) >= minContrast) return color;
        }
        for (double s = saturation; s > 0; s -= Step)
        {
            color = Rgb.FromHsv(hue, s, 1);
            if (Rgb.Contrast(color, surface) >= minContrast) return color;
        }
        return new Rgb(255, 255, 255);
    }
}
