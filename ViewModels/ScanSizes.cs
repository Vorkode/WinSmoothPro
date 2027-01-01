using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using WinSmoothPro.Services;

namespace WinSmoothPro.ViewModels;

/// <summary>The size shown beside one option. An empty text shows nothing.</summary>
public sealed record ItemSize(string Text, bool NeedsAdministrator = false)
{
    public static ItemSize None { get; } = new(string.Empty);
}

/// <summary>What the last scan found, for each option and for the coloured bar.</summary>
public sealed partial class ScanSizes : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotReady))]
    public partial bool IsReady { get; private set; }

    public bool IsNotReady => !IsReady;

    [ObservableProperty]
    public partial ItemSize Apps { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize Temp { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize Browser { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize App { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize Detailed { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize Shader { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize ProtectedCache { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize UpdateLogs { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize System { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial ItemSize RecycleBin { get; private set; } = ItemSize.None;

    [ObservableProperty]
    public partial GridLength TempShare { get; private set; }

    [ObservableProperty]
    public partial GridLength BrowserShare { get; private set; }

    [ObservableProperty]
    public partial GridLength AppShare { get; private set; }

    [ObservableProperty]
    public partial GridLength SystemShare { get; private set; }

    [ObservableProperty]
    public partial GridLength RecycleShare { get; private set; }

    /// <param name="canElevate">True when restarting as Administrator would let the app read more.</param>
    public void Show(ScanReport scan, CleanupOptions options, bool canElevate)
    {
        long system = scan.DetailedSystemBytes + scan.ShaderThumbBytes + scan.UpdateLogBytes + scan.ProtectedCacheBytes;
        bool hasSystem = options.CleanDetailedSystem || options.CleanShaderAndThumbnails || options.CleanProtectedCaches || options.HasUnknownSize;

        Apps = !options.KillBackgroundApps ? ItemSize.None : new ItemSize(DescribeApps(scan.RunningUserApps.Count));
        Temp = Size(options.CleanNormalTemp, scan.NormalTempBytes, scan.NormalTempBlocked, canElevate);
        Browser = Size(options.CleanBrowsers, scan.BrowserCacheBytes);
        App = Size(options.CleanAppCaches, scan.AppCacheBytes);
        Detailed = Size(options.CleanDetailedSystem, scan.DetailedSystemBytes, scan.DetailedSystemBlocked, canElevate);
        Shader = Size(options.CleanShaderAndThumbnails, scan.ShaderThumbBytes);
        ProtectedCache = Size(options.CleanProtectedCaches, scan.ProtectedCacheBytes, scan.ProtectedCacheBlocked, canElevate);
        UpdateLogs = options.CleanUpdateLeftovers ? AtLeast(scan.UpdateLogBytes) : new ItemSize("Off");
        System = options.HasUnknownSize ? AtLeast(system) : Size(hasSystem, system, scan.DetailedSystemBlocked || scan.ProtectedCacheBlocked, canElevate);
        RecycleBin = Size(options.EmptyRecycleBin, scan.RecycleBinBytes);

        TempShare = Share(scan.NormalTempBytes);
        BrowserShare = Share(scan.BrowserCacheBytes);
        AppShare = Share(scan.AppCacheBytes);
        SystemShare = Share(system);
        RecycleShare = Share(scan.RecycleBinBytes);
        IsReady = true;
    }

    public void Clear()
    {
        IsReady = false;
        Apps = Temp = Browser = App = Detailed = Shader = ProtectedCache = UpdateLogs = System = RecycleBin = ItemSize.None;
        TempShare = BrowserShare = AppShare = SystemShare = RecycleShare = Share(0);
    }

    private static string DescribeApps(int count) => count switch
    {
        0 => "None to close",
        1 => "1 app open",
        _ => $"{count} apps open",
    };

    private static GridLength Share(long bytes) => new(bytes, GridUnitType.Star);

    private static ItemSize AtLeast(long bytes) => new(bytes > 0 ? $"At least {SystemTelemetry.FormatBytes(bytes)}" : "Size unknown");

    // A blocked folder makes the measured size too small, so it is never shown as the full size.
    private static ItemSize Size(bool isSelected, long bytes, bool isBlocked = false, bool canElevate = false)
    {
        if (!isSelected)
        {
            return new ItemSize("Off");
        }

        if (!isBlocked)
        {
            return new ItemSize(SystemTelemetry.FormatBytes(bytes));
        }

        if (bytes > 0)
        {
            return AtLeast(bytes);
        }

        return canElevate ? new ItemSize("Needs Administrator", NeedsAdministrator: true) : new ItemSize("Protected by Windows");
    }
}
