using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using WavyFi.Localization;

namespace WavyFi.Ui;

/// <summary>
/// Per-grid header dressing: a column-chooser context menu built from the
/// grid's own columns, plus a descriptive tooltip per header. Compact grids
/// get tighter header padding. Run again after a language change: headers,
/// tooltips and the menu are rebuilt in the new language, and columns are
/// widened where a translated header would otherwise be cut off.
/// </summary>
public static class GridChrome
{
    // Header texts and descriptions live in the language files, as
    // col.<key> and col.<key>.tip (see Localization.Col).

    public static void Setup(DataGrid grid, bool compact)
    {
        Col.Relabel(grid);
        var menu = BuildColumnChooserMenu(grid);
        var baseStyle = (Style)grid.FindResource(typeof(DataGridColumnHeader));
        foreach (var col in grid.Columns)
        {
            var style = new Style(typeof(DataGridColumnHeader), baseStyle);
            style.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, menu));
            if (compact)
                style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
            if (Col.Description(col) is { } description)
                style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, description));
            col.HeaderStyle = style;
        }
        FitHeaders(grid, compact);
    }

    /// <summary>What <see cref="FitHeaders"/> last did to a column: the
    /// width it had of its own, and the width it was given.</summary>
    private sealed class Fit
    {
        public double Own;
        public double Given;
    }

    private static readonly ConditionalWeakTable<DataGridColumn, Fit> Fits = new();

    /// <summary>Makes every header readable in full: a column narrower than
    /// its header text (a longer word in another language, a larger font)
    /// grows to fit it, and returns to its own width once the header is
    /// short again. A width the user dragged counts as the column's own.</summary>
    public static void FitHeaders(DataGrid grid, bool compact)
    {
        var typeface = new Typeface(grid.FontFamily, grid.FontStyle, FontWeights.SemiBold, grid.FontStretch);
        double pixelsPerDip = VisualTreeHelper.GetDpi(grid).PixelsPerDip;
        // Header padding left and right (see Setup and Themes/Controls.xaml),
        // plus the cell border and a pixel against rounding.
        double chrome = (compact ? 12 : 16) + 2;

        foreach (var column in grid.Columns)
        {
            if (!column.Width.IsAbsolute) continue;
            double current = column.Width.Value;
            var fit = Fits.GetValue(column, _ => new Fit { Own = current, Given = current });
            if (Math.Abs(current - fit.Given) > 0.5)
                fit.Own = current; // resized by hand since the last fit

            var text = new FormattedText(Col.Header(column), CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, typeface, grid.FontSize, Brushes.Black, pixelsPerDip);
            fit.Given = Math.Max(fit.Own, Math.Ceiling(text.WidthIncludingTrailingWhitespace + chrome));
            if (Math.Abs(current - fit.Given) > 0.5)
                column.Width = new DataGridLength(fit.Given);
        }
    }

    private static ContextMenu BuildColumnChooserMenu(DataGrid grid)
    {
        var menu = new ContextMenu();
        // The networks grid has more columns than fit a screen one below the
        // other: flow the list into side-by-side columns.
        var panel = new FrameworkElementFactory(typeof(WrapPanel));
        panel.SetValue(WrapPanel.OrientationProperty, Orientation.Vertical);
        panel.SetValue(FrameworkElement.MaxHeightProperty, 400.0);
        menu.ItemsPanel = new ItemsPanelTemplate(panel);
        foreach (var column in grid.Columns)
        {
            var col = column;
            var item = new MenuItem
            {
                Header = Col.Header(col),
                IsCheckable = true,
                IsChecked = col.Visibility == Visibility.Visible,
                StaysOpenOnClick = true,
            };
            item.Checked += (_, _) => col.Visibility = Visibility.Visible;
            item.Unchecked += (_, _) => col.Visibility = Visibility.Collapsed;
            menu.Items.Add(item);
        }
        return menu;
    }
}
