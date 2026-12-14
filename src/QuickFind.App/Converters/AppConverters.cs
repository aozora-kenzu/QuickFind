using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using QuickFind.Core.Models;

namespace QuickFind.App.Converters;

/// <summary>
/// Konverter perbandingan enum dengan ConverterParameter string untuk RadioButton kategori.
/// </summary>
public sealed class EnumMatchConverter : IValueConverter
{
    public static readonly EnumMatchConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value == null || parameter == null)
        {
            return false;
        }

        return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true && parameter != null && targetType.IsEnum)
        {
            if (Enum.TryParse(targetType, parameter.ToString(), ignoreCase: true, out object? parsed))
            {
                return parsed;
            }
        }

        return BindingOperations.DoNothing;
    }
}

/// <summary>
/// Konverter ToastSeverity ke warna solid aksen GitHub Dark yang di-cache.
/// </summary>
public sealed class ToastSeverityToBrushConverter : IValueConverter
{
    public static readonly ToastSeverityToBrushConverter Instance = new();

    private static readonly SolidColorBrush InfoBrush = new(Color.Parse("#58a6ff"));
    private static readonly SolidColorBrush SuccessBrush = new(Color.Parse("#3fb950"));
    private static readonly SolidColorBrush WarningBrush = new(Color.Parse("#d29922"));
    private static readonly SolidColorBrush ErrorBrush = new(Color.Parse("#f85149"));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            ToastSeverity.Success => SuccessBrush,
            ToastSeverity.Warning => WarningBrush,
            ToastSeverity.Error => ErrorBrush,
            _ => InfoBrush
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}

/// <summary>
/// Konverter ToastSeverity ke nama ikon Hugeicons yang sesuai.
/// </summary>
public sealed class ToastSeverityToIconNameConverter : IValueConverter
{
    public static readonly ToastSeverityToIconNameConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            ToastSeverity.Success => "check-circle",
            ToastSeverity.Warning => "alert-triangle",
            ToastSeverity.Error => "x-circle",
            _ => "info-circle"
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}

/// <summary>
/// Konverter level log ke warna aksen GitHub Dark yang di-cache.
/// </summary>
public sealed class LogLevelToBrushConverter : IValueConverter
{
    public static readonly LogLevelToBrushConverter Instance = new();

    private static readonly SolidColorBrush OkBrush = new(Color.Parse("#3fb950"));
    private static readonly SolidColorBrush WarnBrush = new(Color.Parse("#e3b341"));
    private static readonly SolidColorBrush ErrorBrush = new(Color.Parse("#f85149"));
    private static readonly SolidColorBrush InfoBrush = new(Color.Parse("#58a6ff"));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return (value as string)?.ToUpperInvariant() switch
        {
            "OK" => OkBrush,
            "WARN" => WarnBrush,
            "ERROR" => ErrorBrush,
            _ => InfoBrush
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}
