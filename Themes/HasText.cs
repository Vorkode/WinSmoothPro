using System;
using System.Globalization;
using System.Windows.Data;

namespace WinSmoothPro;

/// <summary>True for a string with something in it, for showing optional parts.</summary>
public sealed class HasText : IValueConverter
{
    public static HasText Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => !string.IsNullOrEmpty(value as string);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
