using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using WinSmoothPro.Services;
using WinSmoothPro.ViewModels;

namespace WinSmoothPro;

public partial class LeftoversWindow : Window
{
    private readonly LeftoversViewModel _viewModel;

    public LeftoversWindow()
    {
        InitializeComponent();

        double scale = TextScale.Factor(MinWidth, MinHeight);
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        MinWidth *= scale;
        MinHeight *= scale;
        Width = Math.Min(Width * scale, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height * scale, SystemParameters.WorkArea.Height);

        _viewModel = new LeftoversViewModel(new WindowService(this));
        DataContext = _viewModel;
        var cancellation = new CancellationTokenSource();
        SourceInitialized += (_, _) => WindowHelper.ApplyWindowTheme(this);
        // Every moved folder must reach the log, so the window stays open until the move is done.
        Closing += (_, e) => e.Cancel = _viewModel.RemoveCommand.IsRunning;
        Closed += (_, _) => cancellation.Cancel();
        ContentRendered += async (_, _) =>
        {
            try
            {
                await _viewModel.LoadAsync(cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                // The window closed while it was still looking.
            }
        };
    }

    public IReadOnlyList<string> Moved => _viewModel.Moved;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
