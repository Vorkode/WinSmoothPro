using System;
using System.IO;
using System.Windows;

namespace WinSmoothPro.Services;

public enum AppTheme
{
    Dark,
    Light
}

public static class ThemeManager
{
    public static AppTheme CurrentTheme { get; private set; } = AppTheme.Dark;

    public static bool IsDark => CurrentTheme == AppTheme.Dark;

    public static event Action<AppTheme>? ThemeChanged;

    public static AppTheme ParseTheme(string? value) =>
        string.Equals(value?.Trim(), "Light", StringComparison.OrdinalIgnoreCase)
            ? AppTheme.Light
            : AppTheme.Dark;

    public static AppTheme LoadSavedTheme()
    {
        try
        {
            string path = GetPreferencePath();
            if (File.Exists(path))
            {
                return ParseTheme(File.ReadAllText(path));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The default theme is used when the choice cannot be read.
        }

        return AppTheme.Dark;
    }

    public static void ApplyTheme(AppTheme theme, bool persist = true)
    {
        CurrentTheme = theme;

        if (Application.Current is Application app)
        {
            // Windows high contrast wins over the chosen theme. The palette is the first dictionary in App.xaml.
            string palette = SystemParameters.HighContrast ? "Contrast" : theme.ToString();
            app.Resources.MergedDictionaries[0] = new ResourceDictionary
            {
                Source = new Uri($"/WinSmoothPro;component/Themes/{palette}Theme.xaml", UriKind.Relative)
            };

            foreach (Window window in app.Windows)
            {
                WindowHelper.ApplyWindowTheme(window);
            }
        }

        if (persist)
        {
            SaveThemePreference(theme);
        }

        ThemeChanged?.Invoke(theme);
    }

    public static void ToggleTheme() => ApplyTheme(IsDark ? AppTheme.Light : AppTheme.Dark);

    private static string GetPreferencePath()
    {
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localApp, "WinSmoothPro", "theme.txt");
    }

    private static void SaveThemePreference(AppTheme theme)
    {
        try
        {
            string path = GetPreferencePath();
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, theme.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The choice is then only kept until the app closes.
        }
    }
}
