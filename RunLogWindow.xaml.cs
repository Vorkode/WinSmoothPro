using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using WinSmoothPro.Services;
using WinSmoothPro.ViewModels;

namespace WinSmoothPro;

public partial class RunLogWindow : Window
{
    private readonly RunLogViewModel _log;

    public RunLogWindow(RunLogViewModel log)
    {
        InitializeComponent();
        _log = log;

        double scale = TextScale.Factor(MinWidth, MinHeight);
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        MinWidth *= scale;
        MinHeight *= scale;
        Width = Math.Min(Width * scale, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height * scale, SystemParameters.WorkArea.Height);

        DataContext = log;
        SourceInitialized += (_, _) => WindowHelper.ApplyWindowTheme(this);
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_log.ExportText);
            BtnCopy.Content = "Copied";
        }
        catch (ExternalException)
        {
            ThemedDialog.ShowWarning(this, AppInfo.DisplayName, "Could not copy the log to the clipboard. Another app may be using it.");
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*", FileName = "winsmooth-run-log.txt" };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, _log.ExportText);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ThemedDialog.ShowWarning(this, AppInfo.DisplayName, "Could not save the log file. Please choose another location and try again.");
        }
    }

    // The newest line stays in view.
    private void Rows_Updated(object? sender, DataTransferEventArgs e) => Scroll.ScrollToEnd();
}

public sealed record LogRow(string Time, string Message);

/// <summary>Splits the log text, one "[HH:mm:ss] message" per line, into rows.</summary>
public sealed class LogRows : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var rows = new List<LogRow>();
        foreach (string line in ((string)value).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.Length > 11 && line[0] == '[' && line[9] == ']')
            {
                rows.Add(new(line[1..9], line[11..]));
            }
        }

        return rows;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
