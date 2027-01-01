using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinSmoothPro.Services;
using WinSmoothPro.ViewModels;

namespace WinSmoothPro;

/// <summary>Handles only the window itself: size, theme, focus, timer and the other windows. The logic is in the view models.</summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _telemetryTimer;
    private RunLogWindow? _runLogWindow;

    public MainWindow()
    {
        InitializeComponent();

        double scale = TextScale.Factor(MinWidth, MinHeight);
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        Width *= scale;
        Height *= scale;
        MinWidth *= scale;
        MinHeight *= scale;
        FitToScreen();

        _viewModel = new MainViewModel(new WindowService(this));
        DataContext = _viewModel;
        ShowThemeButton();

        _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _telemetryTimer.Tick += (_, _) => _viewModel.RefreshTelemetry();
        _telemetryTimer.Start();

        ThemeManager.ThemeChanged += OnThemeChanged;
        SystemParameters.StaticPropertyChanged += OnWindowsSettingChanged;
        _viewModel.Operation.PropertyChanged += OnOperationChanged;
        SizeChanged += (_, e) => _viewModel.Layout.Update(e.NewSize.Width / scale, e.NewSize.Height / scale);
        SourceInitialized += (_, _) => WindowHelper.ApplyWindowTheme(this);
        ContentRendered += async (_, _) =>
        {
            await _viewModel.CheckRemovedAppsAsync();
            await _viewModel.Update.CheckOnStartupAsync();
        };
    }

    /// <summary>Shown beside an option that only an Administrator can use.</summary>
    public static ItemSize NeedsAdministrator { get; } = new("Needs Administrator", NeedsAdministrator: true);

    public void ShowScrim(bool show) => Scrim.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized)
        {
            _telemetryTimer.Stop();
        }
        else if (!_telemetryTimer.IsEnabled)
        {
            _viewModel.RefreshTelemetry();
            _telemetryTimer.Start();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        ThemeManager.ThemeChanged -= OnThemeChanged;
        SystemParameters.StaticPropertyChanged -= OnWindowsSettingChanged;
        _telemetryTimer.Stop();
        _viewModel.Stop();
        _runLogWindow?.Close();
        base.OnClosed(e);
    }

    // A small or strongly scaled screen can be lower than the normal window, which would hide the buttons.
    private void FitToScreen()
    {
        Rect screen = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, screen.Width);
        MinHeight = Math.Min(MinHeight, screen.Height);
        Width = Math.Min(Width, screen.Width);
        Height = Math.Min(Height, screen.Height);
    }

    private void OnThemeChanged(AppTheme theme) => ShowThemeButton();

    // The button offers the other theme.
    private void ShowThemeButton()
    {
        string other = ThemeManager.IsDark ? "Light" : "Dark";
        Ui.SetIcon(BtnTheme, ThemeManager.IsDark ? "\uE706" : "\uE708");
        BtnTheme.Content = other;
        BtnTheme.ToolTip = $"Switch to {other} theme";
    }

    private void OnWindowsSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
        {
            ThemeManager.ApplyTheme(ThemeManager.CurrentTheme, persist: false);
        }
    }

    // The button that has the keyboard focus hides when work starts or ends, so the focus moves to the next step.
    private void OnOperationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OperationViewModel.IsBusy) || !(Actions.IsKeyboardFocusWithin || BtnCancel.IsKeyboardFocused))
        {
            return;
        }

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_viewModel.Operation.IsBusy)
            {
                _ = BtnCancel.Focus();
            }
            else
            {
                _ = Actions.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }
        });
    }

    private void ResultTitle_Updated(object? sender, DataTransferEventArgs e)
    {
        UIElementAutomationPeer.FromElement(ResultTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        if (SystemParameters.ClientAreaAnimation)
        {
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
            ResultHead.BeginAnimation(OpacityProperty, fade);
            ResultBody.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void About_Click(object sender, RoutedEventArgs e) => ThemedDialog.ShowAbout(this);

    private void Theme_Click(object sender, RoutedEventArgs e) => ThemeManager.ToggleTheme();

    private void Log_Click(object sender, RoutedEventArgs e)
    {
        if (_runLogWindow is not null)
        {
            if (_runLogWindow.WindowState == WindowState.Minimized)
            {
                _runLogWindow.WindowState = WindowState.Normal;
            }

            _runLogWindow.Activate();
            return;
        }

        _runLogWindow = new RunLogWindow(_viewModel.Log) { Owner = this };
        _runLogWindow.Closed += (_, _) => _runLogWindow = null;
        _runLogWindow.Show();
    }
}
