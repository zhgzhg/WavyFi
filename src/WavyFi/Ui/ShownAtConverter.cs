using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace WavyFi.Ui;

/// <summary>Shows an element only while a number equals the converter
/// parameter. At any other value the element is hidden but keeps its place,
/// so alternatives stacked on one spot reserve the room of the widest.</summary>
public sealed class ShownAtConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double at = System.Convert.ToDouble(parameter, CultureInfo.InvariantCulture);
        return value is double number && Math.Abs(number - at) < 0.5
            ? Visibility.Visible
            : Visibility.Hidden;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
