using System;
using System.Windows;
using Microsoft.Win32;

namespace WinSmoothPro.Services;

/// <summary>Follows the Windows setting "Text size", as far as the screen has room.</summary>
public static class TextScale
{
    private const double Largest = 2.25;

    /// <summary>How much to enlarge a window that needs at least this size at normal text.</summary>
    public static double Factor(double width, double height)
    {
        object? percent = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", null);
        double wanted = percent is int value ? value / 100.0 : 1;
        Rect screen = SystemParameters.WorkArea;
        double room = Math.Min(screen.Width / width, screen.Height / height);
        return Math.Clamp(Math.Min(wanted, room), 1, Largest);
    }
}
