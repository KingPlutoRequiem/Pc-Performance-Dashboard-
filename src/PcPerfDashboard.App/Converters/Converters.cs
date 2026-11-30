using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.App.Converters;

public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is null || parameter is null) return false;
        return value.ToString()?.Equals(parameter.ToString(), StringComparison.OrdinalIgnoreCase) ?? false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b && b && parameter is not null)
        {
            return Enum.Parse(targetType, parameter.ToString()!, true);
        }
        return Binding.DoNothing;
    }
}

public sealed class TempLevelToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush NormalBrush = Freeze(Color.FromRgb(34, 197, 94));
    private static readonly SolidColorBrush WarmBrush = Freeze(Color.FromRgb(245, 158, 11));
    private static readonly SolidColorBrush HighBrush = Freeze(Color.FromRgb(249, 115, 22));
    private static readonly SolidColorBrush CriticalBrush = Freeze(Color.FromRgb(239, 68, 68));
    private static readonly SolidColorBrush UnavailBrush = Freeze(Color.FromRgb(100, 116, 139));

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is TemperatureLevel lvl ? lvl switch
        {
            TemperatureLevel.Normal => NormalBrush,
            TemperatureLevel.Warm => WarmBrush,
            TemperatureLevel.High => HighBrush,
            TemperatureLevel.Critical => CriticalBrush,
            _ => UnavailBrush
        } : UnavailBrush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class HealthStatusToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush HealthyBrush = Freeze(Color.FromRgb(34, 197, 94));
    private static readonly SolidColorBrush NormalBrush = Freeze(Color.FromRgb(56, 189, 248));
    private static readonly SolidColorBrush WarningBrush = Freeze(Color.FromRgb(245, 158, 11));
    private static readonly SolidColorBrush CriticalBrush = Freeze(Color.FromRgb(239, 68, 68));
    private static readonly SolidColorBrush PartialBrush = Freeze(Color.FromRgb(167, 139, 250));
    private static readonly SolidColorBrush UnavailBrush = Freeze(Color.FromRgb(100, 116, 139));

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is HealthStatus hs ? hs switch
        {
            HealthStatus.Healthy => HealthyBrush,
            HealthStatus.Normal => NormalBrush,
            HealthStatus.Warning => WarningBrush,
            HealthStatus.Critical => CriticalBrush,
            HealthStatus.PartialData => PartialBrush,
            _ => UnavailBrush
        } : UnavailBrush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b ? !b : false;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool isEmpty = value is int c && c == 0;
        bool invert = parameter?.ToString() == "Invert";
        if (invert) isEmpty = !isEmpty;
        return isEmpty ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
