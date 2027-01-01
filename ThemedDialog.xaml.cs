using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinSmoothPro.Services;
using WinSmoothPro.ViewModels;

namespace WinSmoothPro;

/// <summary>Every pop-up of the app: questions, notices and About.</summary>
public partial class ThemedDialog : Window
{
    private ThemedDialog(Window? owner, DialogSpec spec, bool isAbout)
    {
        InitializeComponent();

        double scale = TextScale.Factor(Width, 420);
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        Width *= scale;
        MaxHeight = Math.Min(MaxHeight * scale, SystemParameters.WorkArea.Height);

        Title = spec.Title;
        TxtHeading.Text = spec.Title;
        TxtBody.Text = spec.Message;
        Items.ItemsSource = spec.Items;
        Details.Visibility = spec.Items is { Count: > 0 } || isAbout ? Visibility.Visible : Visibility.Collapsed;
        ShowButtons(spec);

        if (isAbout)
        {
            TxtHeading.Visibility = Visibility.Collapsed;
            AboutHead.Visibility = Links.Visibility = Visibility.Visible;
            string edition = AppRuntime.IsStoreEdition ? "Microsoft Store edition" : "Desktop edition";
            TxtVersion.Text = $"{AppInfo.VersionTag}, {edition}";
            BodyScroll.Margin = new Thickness(0, 16, 0, 0);
        }

        if (owner is { IsLoaded: true })
        {
            Owner = owner;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        SourceInitialized += (_, _) => WindowHelper.ApplyWindowTheme(this);
        Loaded += (_, _) =>
        {
            _ = (spec.PreferSecondary ? BtnSecondary : BtnPrimary).Focus();
            if (SystemParameters.ClientAreaAnimation)
            {
                Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            }
        };
    }

    /// <summary>Shows the pop-up and returns true when the first button was chosen.</summary>
    public static bool Run(Window? owner, DialogSpec spec) => Show(new ThemedDialog(owner, spec, isAbout: false), owner);

    public static void ShowInfo(Window? owner, string title, string message) => _ = Run(owner, new DialogSpec(title, message, "OK"));

    public static void ShowWarning(Window? owner, string title, string message) => _ = Run(owner, new DialogSpec(title, message, "OK"));

    public static void ShowAbout(Window? owner)
    {
        var spec = new DialogSpec(
            "About WinSmooth Pro",
            "Cleans temporary files and caches on Windows 10 and 11.\n\n\u00A9 2026-2027 Vorkode. Free software under the GNU GPL v3, with no warranty.",
            "Close");
        _ = Show(new ThemedDialog(owner, spec, isAbout: true), owner);
    }

    private static bool Show(ThemedDialog dialog, Window? owner)
    {
        var main = owner as MainWindow;
        main?.ShowScrim(true);
        try
        {
            return dialog.ShowDialog() == true;
        }
        finally
        {
            main?.ShowScrim(false);
        }
    }

    // The highlighted button is always the one that Enter chooses.
    private void ShowButtons(DialogSpec spec)
    {
        BtnPrimary.Content = spec.Primary;
        BtnSecondary.Content = spec.Secondary;
        BtnPrimary.Style = (Style)FindResource(spec.PreferSecondary ? "TonalButton" : "PrimaryButton");
        BtnSecondary.Style = (Style)FindResource(spec.PreferSecondary ? "PrimaryButton" : "TonalButton");
        BtnPrimary.IsDefault = !spec.PreferSecondary;
        BtnSecondary.IsDefault = spec.PreferSecondary;

        if (spec.Secondary is null)
        {
            BtnSecondary.Visibility = Visibility.Collapsed;
            BtnSecondary.IsCancel = false;
            BtnPrimary.IsCancel = true;
            Grid.SetColumn(BtnPrimary, 1);
            BtnPrimary.Margin = new Thickness(4, 0, 0, 0);
        }
    }

    private void Window_Drag(object sender, MouseButtonEventArgs e) => DragMove();

    private void Link_Click(object sender, RoutedEventArgs e) =>
        _ = Process.Start(new ProcessStartInfo((string)((FrameworkElement)sender).Tag) { UseShellExecute = true });

    private void BtnPrimary_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void BtnSecondary_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
