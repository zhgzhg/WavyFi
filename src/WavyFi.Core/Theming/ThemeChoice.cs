namespace WavyFi.Theming;

/// <summary>What the theme switch is set to. The numbers are the switch
/// positions, left to right.</summary>
public enum ThemeChoice
{
    Dark = 0,

    /// <summary>Whichever of the two Windows uses for apps.</summary>
    Automatic = 1,

    Light = 2,
}

public static class ThemeChoices
{
    /// <summary>The theme of a first start.</summary>
    public const ThemeChoice Default = ThemeChoice.Dark;

    /// <summary>The word a choice is saved under.</summary>
    public static string ToSetting(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Automatic => "auto",
        ThemeChoice.Light => "light",
        _ => "dark",
    };

    /// <summary>The saved choice. Nothing saved, or a word this version
    /// does not know, is the default.</summary>
    public static ThemeChoice FromSetting(string? saved) => saved?.Trim().ToLowerInvariant() switch
    {
        "auto" => ThemeChoice.Automatic,
        "light" => ThemeChoice.Light,
        _ => Default,
    };

    /// <summary>The choice at a position of the switch (0, 1 or 2; a value
    /// in between counts as the nearest).</summary>
    public static ThemeChoice FromPosition(double position) => position switch
    {
        < 0.5 => ThemeChoice.Dark,
        < 1.5 => ThemeChoice.Automatic,
        _ => ThemeChoice.Light,
    };

    /// <summary>Whether a choice comes out as the light theme, given what
    /// Windows uses for apps at the moment.</summary>
    public static bool IsLight(ThemeChoice choice, bool windowsUsesLight) => choice switch
    {
        ThemeChoice.Light => true,
        ThemeChoice.Automatic => windowsUsesLight,
        _ => false,
    };
}
