using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WinSmoothPro.Services;

internal static partial class WindowHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmwcpRound = 2;
    private const int DwmwaColorDefault = -1;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    /// <summary>Gives the title bar and border the colours of the current theme.</summary>
    public static void ApplyWindowTheme(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        // Older Windows versions reject some of these and keep their normal title bar.
        SetDwmAttribute(hwnd, DwmwaUseImmersiveDarkMode, ThemeManager.IsDark ? 1 : 0);
        SetDwmAttribute(hwnd, DwmwaWindowCornerPreference, DwmwcpRound);
        SetDwmAttribute(hwnd, DwmwaCaptionColor, ColorRef(window, "TitleBarBrush"));
        SetDwmAttribute(hwnd, DwmwaBorderColor, ColorRef(window, "CardBorderBrush"));
        SetDwmAttribute(hwnd, DwmwaTextColor, ColorRef(window, "TextPrimaryBrush"));
    }

    // Windows wants 0x00BBGGRR. In high contrast Windows picks the colours itself.
    private static int ColorRef(Window window, string brushKey)
    {
        if (SystemParameters.HighContrast || window.TryFindResource(brushKey) is not SolidColorBrush { Color: Color color })
        {
            return DwmwaColorDefault;
        }

        return color.R | (color.G << 8) | (color.B << 16);
    }

    private static void SetDwmAttribute(IntPtr hwnd, int attribute, int value) =>
        _ = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
}
