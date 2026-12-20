using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;

namespace WavyFi.Localization;

/// <summary>
/// <c>{loc:T some.key}</c> — interface text that follows the language while
/// the window is open: it binds to <see cref="LocSource"/>, which announces
/// every text as changed when the language is switched.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public TExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        // On a style or trigger setter this yields the binding itself, which
        // the setter then applies to each element it styles.
        new Binding($"[{Key}]") { Source = LocSource.Instance, Mode = BindingMode.OneWay }
            .ProvideValue(serviceProvider);
}

/// <summary>Binding source behind <see cref="TExtension"/>.</summary>
public sealed class LocSource : INotifyPropertyChanged
{
    public static LocSource Instance { get; } = new();

    private LocSource() =>
        Loc.LanguageChanged += () =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));

    public string this[string key] => Loc.T(key);

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Shows an engine value ("yes", "push button", "Router") in the
/// interface language. The bound model keeps the English value; rows re-read
/// their cells when the language changes.</summary>
public sealed class LocValueConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string text ? Loc.Value(text) : value;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>Translates only the stand-ins for a missing name ("(unknown
/// vendor)", "(unnamed)"); real names pass through untouched.</summary>
public sealed class LocPlaceholderConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string text ? Loc.Placeholder(text) : value;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// <c>loc:Col.Key="ssid"</c> gives a grid column an identity that does not
/// depend on the language. The header text ("col.ssid") and the header
/// tooltip ("col.ssid.tip") come from the catalogue, and the saved column
/// layout stores the English header, as it did before there were languages.
/// </summary>
public static class Col
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(Col), new PropertyMetadata(null, OnKeyChanged));

    public static string? GetKey(DependencyObject column) => (string?)column.GetValue(KeyProperty);
    public static void SetKey(DependencyObject column, string? key) => column.SetValue(KeyProperty, key);

    private static void OnKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DataGridColumn column && e.NewValue is string key)
            column.Header = Loc.T("col." + key);
    }

    /// <summary>Header text in the current language.</summary>
    public static string Header(DataGridColumn column) =>
        GetKey(column) is { } key ? Loc.T("col." + key) : column.Header?.ToString() ?? "";

    /// <summary>The name a column is saved under: its English header.</summary>
    public static string StableName(DataGridColumn column) =>
        GetKey(column) is { } key ? Loc.English.T("col." + key) : column.Header?.ToString() ?? "";

    /// <summary>Header tooltip in the current language, or null without one.</summary>
    public static string? Description(DataGridColumn column)
    {
        if (GetKey(column) is not { } key) return null;
        string tipKey = "col." + key + ".tip";
        string text = Loc.T(tipKey);
        return text == tipKey ? null : text;
    }

    /// <summary>Re-reads every header of a grid after a language change.</summary>
    public static void Relabel(DataGrid grid)
    {
        foreach (var column in grid.Columns)
            if (GetKey(column) is not null)
                column.Header = Header(column);
    }
}
