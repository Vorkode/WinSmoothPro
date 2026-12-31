using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WinSmoothPro.ViewModels;

/// <summary>One line of a result. A line with a <paramref name="Number"/> is a numbered step.</summary>
public sealed record ResultRow(string Name, string Value = "", string Number = "");

/// <summary>The result shown below "Cleanup preview".</summary>
public sealed partial class PreviewViewModel : ObservableObject
{
    public static IReadOnlyList<ResultRow> FirstSteps { get; } =
    [
        new("Choose what to clean on the left.", Number: "1"),
        new("Press Scan to see how much space you can free.", Number: "2"),
        new("Check the list, then clean.", Number: "3"),
    ];

    [ObservableProperty]
    public partial string Title { get; private set; } = "Ready to scan";

    [ObservableProperty]
    public partial string Description { get; private set; } = "A scan only measures. It does not delete files or close apps.";

    [ObservableProperty]
    public partial IReadOnlyList<ResultRow> Rows { get; private set; } = FirstSteps;

    public void Show(string title, string description, IReadOnlyList<ResultRow> rows)
    {
        Title = title;
        Description = description;
        Rows = rows;
    }
}
