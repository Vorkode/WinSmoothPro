using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using WinSmoothPro.Services;
using WinSmoothPro.ViewModels;

namespace WinSmoothPro;

public partial class LeftoversWindow : Window
{
    public LeftoversWindow()
    {
        InitializeComponent();

        double scale = TextScale.Factor(MinWidth, MinHeight);
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        MinWidth *= scale;
        MinHeight *= scale;
        Width = Math.Min(Width * scale, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height * scale, SystemParameters.WorkArea.Height);

        var viewModel = new LeftoversViewModel(new WindowService(this));
        DataContext = viewModel;
        var cancellation = new CancellationTokenSource();
        SourceInitialized += (_, _) => WindowHelper.ApplyWindowTheme(this);
        Closed += (_, _) => cancellation.Cancel();
        ContentRendered += async (_, _) =>
        {
            try
            {
                await viewModel.LoadAsync(cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                // The window closed while it was still looking.
            }
        };
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
