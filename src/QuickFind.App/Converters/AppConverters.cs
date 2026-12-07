using System.Globalization;
using Avalonia;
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
/// Konverter ToastSeverity ke warna solid aksen tema Zed yang sesuai.
/// </summary>
public sealed class ToastSeverityToBrushConverter : IValueConverter
{
    public static readonly ToastSeverityToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string key = value switch
        {
            ToastSeverity.Success => "ZedSuccessBrush",
            ToastSeverity.Warning => "ZedWarningBrush",
            ToastSeverity.Error => "ZedDangerBrush",
            _ => "ZedAccentBrush"
        };

        if (Application.Current?.TryGetResource(key, Application.Current.ActualThemeVariant, out object? res) == true)
        {
            return res;
        }

        return Brushes.CornflowerBlue;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}

/// <summary>
/// Konverter ToastSeverity ke ikon vektor yang sesuai.
/// </summary>
public sealed class ToastSeverityToIconConverter : IValueConverter
{
    public static readonly ToastSeverityToIconConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string key = value switch
        {
            ToastSeverity.Success => "IconCheckCircle",
            ToastSeverity.Warning => "IconAlertTriangle",
            ToastSeverity.Error => "IconXCircle",
            _ => "IconInfoCircle"
        };

        if (Application.Current?.TryGetResource(key, Application.Current.ActualThemeVariant, out object? res) == true)
        {
            return res;
        }

        return null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}
