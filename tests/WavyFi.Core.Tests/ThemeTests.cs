using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WavyFi.Theming;

namespace WavyFi.Core.Tests;

public class ThemeChoiceTests
{
    [Fact]
    public void AFirstStartIsDark()
    {
        Assert.Equal(ThemeChoice.Dark, ThemeChoices.Default);
        Assert.Equal(ThemeChoice.Dark, ThemeChoices.FromSetting(null));
        Assert.Equal(ThemeChoice.Dark, ThemeChoices.FromSetting(""));
        Assert.Equal(ThemeChoice.Dark, ThemeChoices.FromSetting("sepia"));
    }

    [Theory]
    [InlineData(ThemeChoice.Dark, "dark")]
    [InlineData(ThemeChoice.Automatic, "auto")]
    [InlineData(ThemeChoice.Light, "light")]
    public void AChoiceIsSavedAsAWordAndReadBack(ThemeChoice choice, string word)
    {
        Assert.Equal(word, ThemeChoices.ToSetting(choice));
        Assert.Equal(choice, ThemeChoices.FromSetting(word));
        Assert.Equal(choice, ThemeChoices.FromSetting(" " + word.ToUpperInvariant() + " "));
    }

    [Fact]
    public void TheSwitchReadsDarkAutomaticLightFromLeftToRight()
    {
        Assert.Equal(ThemeChoice.Dark, ThemeChoices.FromPosition(0));
        Assert.Equal(ThemeChoice.Automatic, ThemeChoices.FromPosition(1));
        Assert.Equal(ThemeChoice.Light, ThemeChoices.FromPosition(2));
        Assert.Equal(ThemeChoice.Automatic, ThemeChoices.FromPosition(1.2));
        foreach (var choice in Enum.GetValues<ThemeChoice>())
            Assert.Equal(choice, ThemeChoices.FromPosition((int)choice));
    }

    [Theory]
    [InlineData(ThemeChoice.Dark, false, false)]
    [InlineData(ThemeChoice.Dark, true, false)]
    [InlineData(ThemeChoice.Light, false, true)]
    [InlineData(ThemeChoice.Light, true, true)]
    [InlineData(ThemeChoice.Automatic, false, false)]
    [InlineData(ThemeChoice.Automatic, true, true)]
    public void OnlyAutomaticFollowsWindows(ThemeChoice choice, bool windowsUsesLight, bool light)
    {
        Assert.Equal(light, ThemeChoices.IsLight(choice, windowsUsesLight));
    }
}

public class ColorMathTests
{
    [Fact]
    public void ReadsAndWritesHexColors()
    {
        Assert.Equal(new Rgb(0x1E, 0x1E, 0x24), Rgb.Parse("#1E1E24"));
        Assert.Equal(new Rgb(0xE8, 0xE8, 0xEC), Rgb.Parse("#e8e8ec"));
        Assert.Equal("#3A5A8C", new Rgb(0x3A, 0x5A, 0x8C).ToString());
        Assert.False(Rgb.TryParse("3A5A8C", out _));
        Assert.False(Rgb.TryParse("#3A5A8", out _));
        Assert.False(Rgb.TryParse("#FF3A5A8C", out _));
        Assert.False(Rgb.TryParse(null, out _));
        Assert.Throws<FormatException>(() => Rgb.Parse("red"));
    }

    [Fact]
    public void ContrastRunsFromOneToTwentyOne()
    {
        var black = new Rgb(0, 0, 0);
        var white = new Rgb(255, 255, 255);
        Assert.Equal(21.0, Rgb.Contrast(black, white), 6);
        Assert.Equal(21.0, Rgb.Contrast(white, black), 6);
        Assert.Equal(1.0, Rgb.Contrast(white, white), 6);
        // The textbook value: #767676 is the lightest grey that passes 4.5 on white.
        Assert.InRange(Rgb.Contrast(Rgb.Parse("#767676"), white), 4.5, 4.6);
    }

    [Fact]
    public void BuildsColorsFromHueSaturationAndBrightness()
    {
        Assert.Equal(new Rgb(255, 0, 0), Rgb.FromHsv(0, 1, 1));
        Assert.Equal(new Rgb(0, 255, 0), Rgb.FromHsv(120, 1, 1));
        Assert.Equal(new Rgb(0, 0, 255), Rgb.FromHsv(240, 1, 1));
        Assert.Equal(new Rgb(255, 255, 0), Rgb.FromHsv(60, 1, 1));
        Assert.Equal(new Rgb(255, 255, 255), Rgb.FromHsv(200, 0, 1));
        Assert.Equal(new Rgb(0, 0, 0), Rgb.FromHsv(200, 1, 0));
    }

    [Theory]
    [InlineData("A4:2B:B0:5C:11:38", 157)]
    [InlineData("3C:A6:2F:8E:04:D1", 248)]
    [InlineData("94:EB:2C:31:5D:E0", 20)]
    [InlineData("", 17)]
    public void ANetworkKeepsTheHueItAlwaysHad(string address, int hue)
    {
        Assert.Equal(hue, SeriesColor.HueOf(address));
    }

    [Fact]
    public void AColorThatAlreadyStandsOutIsLeftAlone()
    {
        var dark = Rgb.Parse("#26262E");
        Assert.Equal(Rgb.FromHsv(157, 0.6, 0.95), SeriesColor.ForHue(157, 0.6, 0.95, dark, 3));
    }

    [Fact]
    public void AColorTooCloseToTheSurfaceMovesAwayFromIt()
    {
        var white = new Rgb(255, 255, 255);
        var yellow = Rgb.FromHsv(60, 0.75, 0.8);
        Assert.True(Rgb.Contrast(yellow, white) < 3);

        var onWhite = SeriesColor.ForHue(60, 0.75, 0.8, white, 4.5);
        Assert.True(Rgb.Contrast(onWhite, white) >= 4.5);
        Assert.True(onWhite.Luminance < yellow.Luminance);            // darker on a light surface
        Assert.True(Rgb.Contrast(onWhite, white) < 5.0);              // and no further than needed

        var black = new Rgb(0, 0, 0);
        var navy = Rgb.FromHsv(240, 1, 0.3);
        var onBlack = SeriesColor.ForHue(240, 1, 0.3, black, 4.5);
        Assert.True(Rgb.Contrast(onBlack, black) >= 4.5);
        Assert.True(onBlack.Luminance > navy.Luminance);              // lighter on a dark surface
    }
}

/// <summary>Reads the app's theme files (linked into this assembly as
/// text) and holds the two themes to the same rules: the same names, colors
/// that can be read on each other, and no color written past them.</summary>
public class ThemeFileTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static IEnumerable<object[]> Themes => new[] { new object[] { "Dark" }, new object[] { "Light" } };

    private static string Read(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppXaml." + name)
            ?? throw new InvalidOperationException($"'{name}' is not linked into the test assembly.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>The markup that uses the themes: styles and window, without
    /// their comments.</summary>
    private static IEnumerable<(string Name, string Markup)> Users() =>
        new[] { "Themes.Controls.xaml", "MainWindow.xaml" }.Select(name =>
            (name, Regex.Replace(Read(name), "<!--.*?-->", "", RegexOptions.Singleline)));

    private sealed record Palette(Dictionary<string, Rgb> Colors, Dictionary<string, double> Numbers)
    {
        public Rgb this[string name] => Colors["Theme." + name];
        public double Number(string name) => Numbers["Theme." + name];
    }

    private static Palette Load(string theme)
    {
        var colors = new Dictionary<string, Rgb>();
        var numbers = new Dictionary<string, double>();
        foreach (var element in XDocument.Parse(Read($"Themes.{theme}.xaml")).Root!.Elements())
        {
            string key = element.Attribute(X + "Key")?.Value
                ?? throw new InvalidOperationException($"{theme}: an entry has no x:Key.");
            switch (element.Name.LocalName)
            {
                case "SolidColorBrush":
                    string hex = element.Attribute("Color")!.Value;
                    Assert.True(Rgb.TryParse(hex, out var color), $"{theme}: {key} is '{hex}', not #RRGGBB.");
                    colors.Add(key, color);
                    break;
                case "Double":
                    numbers.Add(key, double.Parse(element.Value, CultureInfo.InvariantCulture));
                    break;
                default:
                    Assert.Fail($"{theme}: {key} is a {element.Name.LocalName}; a theme holds brushes and numbers.");
                    break;
            }
        }
        return new Palette(colors, numbers);
    }

    [Fact]
    public void BothThemesDefineTheSameNames()
    {
        var dark = Load("Dark");
        var light = Load("Light");
        Assert.Equal(dark.Colors.Keys.Order(), light.Colors.Keys.Order());
        Assert.Equal(dark.Numbers.Keys.Order(), light.Numbers.Keys.Order());
        Assert.All(dark.Colors.Keys.Concat(dark.Numbers.Keys), key => Assert.StartsWith("Theme.", key));
    }

    [Fact]
    public void TheDarkThemeIsDarkAndTheLightThemeIsLight()
    {
        Assert.True(Load("Dark")["Surface"].Luminance < 0.1);
        Assert.True(Load("Light")["Surface"].Luminance > 0.8);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void TextCanBeReadOnEveryBackgroundItIsWrittenOn(string theme)
    {
        var p = Load(theme);
        void Readable(string text, double atLeast, params string[] backgrounds)
        {
            foreach (var background in backgrounds)
            {
                double contrast = Rgb.Contrast(p[text], p[background]);
                Assert.True(contrast >= atLeast,
                    $"{theme}: {text} on {background} has contrast {contrast:0.00}, below {atLeast}.");
            }
        }

        Readable("Text", 4.5, "Window", "Surface", "SurfaceAlt", "Highlight",
            "Row.Selected", "Row.Connected", "Row.Sibling", "Row.ConnectedSibling");
        Readable("AccentText", 4.5, "Window", "Surface", "SurfaceAlt");
        Readable("AccentTextHover", 4.5, "Window", "Surface");
        // Labels, the status bar and the graph axes: quieter by intent.
        Readable("TextMuted", 4.0, "Window", "Surface", "SurfaceAlt");
        // A thumb or a check mark on the accent, and the accent as an outline.
        Readable("OnAccent", 3.0, "Accent");
        Readable("Accent", 2.0, "Window", "Surface");
        Readable("Scroll.Thumb", 2.0, "Surface");
        Readable("Scroll.ThumbHover", 3.0, "Surface");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void RowStatesCanBeToldApart(string theme)
    {
        var p = Load(theme);
        var states = new[] { "Surface", "SurfaceAlt", "Row.Selected", "Row.Connected", "Row.Sibling", "Row.ConnectedSibling" };
        Assert.Equal(states.Length, states.Select(s => p[s]).Distinct().Count());
        // The selected row is the strongest of them: furthest from the plain row.
        double selected = Rgb.Contrast(p["Row.Selected"], p["Surface"]);
        foreach (var other in new[] { "Row.Connected", "Row.Sibling", "Row.ConnectedSibling" })
            Assert.True(selected > Rgb.Contrast(p[other], p["Surface"]), $"{theme}: {other} outweighs the selection.");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void EveryGraphLineStandsOutFromTheGraphBackground(string theme)
    {
        var p = Load(theme);
        double required = p.Number("Graph.MinContrast");
        Assert.True(required >= 3, $"{theme}: a graph line needs a contrast of 3 at least.");
        for (int hue = 0; hue < 360; hue++)
        {
            var line = SeriesColor.ForHue(hue, p.Number("Graph.Saturation"), p.Number("Graph.Brightness"),
                p["Surface"], required);
            double contrast = Rgb.Contrast(line, p["Surface"]);
            Assert.True(contrast >= required, $"{theme}: hue {hue} is {line}, contrast {contrast:0.00}.");
        }
    }

    [Fact]
    public void TheDarkGraphColorsAreTheOnesTheAppAlwaysDrew()
    {
        // Saturation 0.6 and brightness 0.95 on the dark surface need no
        // correction for any hue, so a network keeps its exact color.
        var p = Load("Dark");
        Assert.Equal(0.6, p.Number("Graph.Saturation"));
        Assert.Equal(0.95, p.Number("Graph.Brightness"));
        for (int hue = 0; hue < 360; hue++)
            Assert.Equal(Rgb.FromHsv(hue, 0.6, 0.95),
                SeriesColor.ForHue(hue, 0.6, 0.95, p["Surface"], p.Number("Graph.MinContrast")));
    }

    [Fact]
    public void NoColorIsWrittenOutsideTheThemes()
    {
        foreach (var (name, markup) in Users())
        {
            var literal = Regex.Match(markup, @"#[0-9A-Fa-f]{3,8}\b");
            Assert.False(literal.Success,
                $"{name} writes the color {literal.Value}: give it a name in Themes/Dark.xaml and Themes/Light.xaml.");
        }
    }

    [Fact]
    public void EveryThemeNameInUseExists()
    {
        // A misspelt DynamicResource fails silently at run time: the element
        // just keeps its default color.
        var defined = Load("Dark").Colors.Keys.ToHashSet();
        int uses = 0;
        foreach (var (name, markup) in Users())
        {
            foreach (Match use in Regex.Matches(markup, @"\{DynamicResource\s+([^}\s]+)\s*\}"))
            {
                uses++;
                if (!defined.Contains(use.Groups[1].Value))
                    Assert.Fail($"{name} uses {use.Groups[1].Value}, which the themes do not define.");
            }
            Assert.DoesNotMatch(@"\{StaticResource\s+Theme\.", markup); // would not follow a theme switch
        }
        Assert.True(uses > 50, "The markup should take its colors from the theme.");
    }

    [Fact]
    public void EveryThemeColorIsUsed()
    {
        // Names the code reads rather than the markup (Controls/ThemedGraph.cs).
        var used = new HashSet<string> { "Theme.Surface", "Theme.Border", "Theme.TextMuted" };
        foreach (var (_, markup) in Users())
            foreach (Match use in Regex.Matches(markup, @"\{DynamicResource\s+([^}\s]+)\s*\}"))
                used.Add(use.Groups[1].Value);
        Assert.Equal(Load("Dark").Colors.Keys.Order(), used.Order());
    }
}
