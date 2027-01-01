using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinSmoothPro.ViewModels;

namespace WinSmoothPro;

/// <summary>Visible only when every bound value is true.</summary>
public sealed class AllTrueToVisibility : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.All(value => value is true) ? Visibility.Visible : Visibility.Collapsed;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>One cleanup option: icon, name, short explanation, measured size and a switch.</summary>
[TemplatePart(Name = KnobName, Type = typeof(UIElement))]
public sealed class OptionRow : CheckBox
{
    private const string KnobName = "Knob";
    private const double KnobTravel = 20;
    private static readonly CubicEase Easing = new() { EasingMode = EasingMode.EaseOut };
    private TranslateTransform _knobPosition = new();

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(string), typeof(OptionRow));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(OptionRow));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(OptionRow));

    public static readonly DependencyProperty AmountProperty = DependencyProperty.Register(
        nameof(Amount), typeof(ItemSize), typeof(OptionRow));

    public static readonly DependencyProperty IsDimmedProperty = DependencyProperty.Register(
        nameof(IsDimmed), typeof(bool), typeof(OptionRow));

    public string? Icon { get => (string?)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string? Description { get => (string?)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    public ItemSize? Amount { get => (ItemSize?)GetValue(AmountProperty); set => SetValue(AmountProperty, value); }

    /// <summary>Greys the row out when this option cannot be used at all.</summary>
    public bool IsDimmed { get => (bool)GetValue(IsDimmedProperty); set => SetValue(IsDimmedProperty, value); }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _knobPosition = new TranslateTransform(IsChecked == true ? KnobTravel : 0, 0);
        if (GetTemplateChild(KnobName) is UIElement knob)
        {
            knob.RenderTransform = _knobPosition;
        }
    }

    protected override void OnChecked(RoutedEventArgs e)
    {
        base.OnChecked(e);
        MoveKnob(KnobTravel);
    }

    protected override void OnUnchecked(RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        MoveKnob(0);
    }

    // The knob jumps when animations are turned off in Windows.
    private void MoveKnob(double x)
    {
        var duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 150 : 0);
        _knobPosition.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, duration) { EasingFunction = Easing });
    }
}

/// <summary>A row that opens something: "More options" and the links in About.</summary>
public sealed class NavRow : Button
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(string), typeof(NavRow));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(NavRow));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(NavRow));

    public static readonly DependencyProperty TrailingIconProperty = DependencyProperty.Register(
        nameof(TrailingIcon), typeof(string), typeof(NavRow));

    public string? Icon { get => (string?)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string? Description { get => (string?)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    public string? TrailingIcon { get => (string?)GetValue(TrailingIconProperty); set => SetValue(TrailingIconProperty, value); }
}

/// <summary>One line of the scan result, with the colour it has in the size bar.</summary>
public sealed class ShareRow : Control
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(ShareRow));

    public static readonly DependencyProperty AmountProperty = DependencyProperty.Register(
        nameof(Amount), typeof(ItemSize), typeof(ShareRow));

    public static readonly DependencyProperty DotProperty = DependencyProperty.Register(
        nameof(Dot), typeof(Brush), typeof(ShareRow));

    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public ItemSize? Amount { get => (ItemSize?)GetValue(AmountProperty); set => SetValue(AmountProperty, value); }

    public Brush? Dot { get => (Brush?)GetValue(DotProperty); set => SetValue(DotProperty, value); }
}
