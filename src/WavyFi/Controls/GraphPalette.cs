using System.Windows;
using System.Windows.Media;
using WavyFi.Theming;

namespace WavyFi.Controls;

/// <summary>Stable per-network colors derived from the BSSID, shared by
/// all graphs so a network looks the same everywhere. The hue belongs to
/// the network; how saturated and bright it is drawn, and how far it has to
/// stand out from the graph's background, belongs to the theme
/// (the Theme.Graph.* values).</summary>
public static class GraphPalette
{
    private sealed record Settings(double Saturation, double Brightness, double MinContrast, Rgb Surface);

    private static Settings? _settings;

    /// <summary>Takes the graph settings of a theme: its resource
    /// dictionary, before it replaces the previous theme's.</summary>
    public static void Use(ResourceDictionary theme) => _settings = Read(theme);

    public static Color ColorFor(string bssid)
    {
        // Until a theme was put in place explicitly: the one App.xaml merges.
        var s = _settings ??= Read(Application.Current.Resources);
        var color = SeriesColor.For(bssid, s.Saturation, s.Brightness, s.Surface, s.MinContrast);
        return Color.FromRgb(color.R, color.G, color.B);
    }

    private static Settings Read(ResourceDictionary theme)
    {
        var surface = ((SolidColorBrush)theme["Theme.Surface"]).Color;
        return new Settings(
            (double)theme["Theme.Graph.Saturation"],
            (double)theme["Theme.Graph.Brightness"],
            (double)theme["Theme.Graph.MinContrast"],
            new Rgb(surface.R, surface.G, surface.B));
    }
}
