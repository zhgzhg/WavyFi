using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace WavyFi.Controls;

/// <summary>
/// What the custom-drawn graphs share. Their background, grid lines and
/// axis text are theme colors, held as resource references: when the theme
/// is switched the brushes change by themselves and the graph is drawn
/// again, network colors included (see <see cref="GraphPalette"/>).
/// </summary>
public abstract class ThemedGraph : FrameworkElement
{
    public static readonly DependencyProperty SurfaceProperty = RegisterBrush(nameof(Surface));
    public static readonly DependencyProperty GridLineProperty = RegisterBrush(nameof(GridLine));
    public static readonly DependencyProperty AxisProperty = RegisterBrush(nameof(Axis));

    private static DependencyProperty RegisterBrush(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(ThemedGraph),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Typeface Font = new("Segoe UI");

    protected ThemedGraph()
    {
        SetResourceReference(SurfaceProperty, "Theme.Surface");
        SetResourceReference(GridLineProperty, "Theme.Border");
        SetResourceReference(AxisProperty, "Theme.TextMuted");
        ClipToBounds = true; // never paint outside the graph's own area
    }

    /// <summary>The graph's background.</summary>
    public Brush? Surface
    {
        get => (Brush?)GetValue(SurfaceProperty);
        set => SetValue(SurfaceProperty, value);
    }

    public Brush? GridLine
    {
        get => (Brush?)GetValue(GridLineProperty);
        set => SetValue(GridLineProperty, value);
    }

    /// <summary>Axis numbers and the hint shown while there is nothing to plot.</summary>
    public Brush? Axis
    {
        get => (Brush?)GetValue(AxisProperty);
        set => SetValue(AxisProperty, value);
    }

    private double _fontScale = 1.0;
    public double FontScale
    {
        get => _fontScale;
        set { _fontScale = value; InvalidateVisual(); }
    }

    private bool _showAdapterIndex;
    /// <summary>Suffix labels with "[adapter index]" — only meaningful when
    /// several adapters are scanning at once.</summary>
    public bool ShowAdapterIndex
    {
        get => _showAdapterIndex;
        set { _showAdapterIndex = value; InvalidateVisual(); }
    }

    protected Pen GridPen() => new(GridLine, 1);

    protected static FormattedText Text(string s, double size, Brush? brush, double ppd) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size, brush, ppd);
}
