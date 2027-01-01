using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using WinSmoothPro.Services;

namespace WinSmoothPro.ViewModels;

/// <summary>The cleanup options the user has switched on.</summary>
public sealed partial class CleanupSelectionViewModel : ObservableObject
{
    public bool KillApps { get; set => SetProperty(ref field, value && IsUserItemsAllowed); } = true;

    [ObservableProperty]
    public partial bool NormalTemp { get; set; } = true;

    public bool Browsers { get; set => SetProperty(ref field, value && IsUserItemsAllowed); } = true;

    public bool AppCaches { get; set => SetProperty(ref field, value && IsUserItemsAllowed); } = true;

    [ObservableProperty]
    public partial bool QuickDns { get; set; } = true;

    [ObservableProperty]
    public partial bool QuickRam { get; set; }

    [ObservableProperty]
    public partial bool DetailedSystem { get; set; } = true;

    [ObservableProperty]
    public partial bool StandbyMemory { get; set; }

    public bool ShaderThumb { get; set => SetProperty(ref field, value && IsUserItemsAllowed); }

    [ObservableProperty]
    public partial bool DnsFlush { get; set; } = true;

    public bool RecycleBin { get; set => SetProperty(ref field, value && IsUserItemsAllowed); }

    /// <summary>Drives whose Recycle Bin stays as it is, because it holds leftovers moved since the app opened.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> KeptRecycleBins { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStandardMode))]
    public partial bool IsAdvancedMode { get; set; }

    /// <summary>The Standard choice. Clearing it does nothing, because choosing Advanced does that.</summary>
    public bool IsStandardMode
    {
        get => !IsAdvancedMode;
        set
        {
            if (value)
            {
                IsAdvancedMode = false;
            }
        }
    }

    [ObservableProperty]
    public partial bool IsProtectedCachesAllowed { get; set; } = true;

    /// <summary>Stays off while the app does not run as Administrator.</summary>
    public bool ProtectedCaches { get; set => SetProperty(ref field, value && IsProtectedCachesAllowed); }

    /// <summary>Only as Administrator, and never switched on by Select all.</summary>
    public bool PageFile { get; set => SetProperty(ref field, value && IsProtectedCachesAllowed); }

    /// <summary>Only as Administrator, and never switched on by Select all.</summary>
    public bool UpdateLeftovers { get; set => SetProperty(ref field, value && IsProtectedCachesAllowed); }

    /// <summary>Removes the way back to the previous Windows version, so it is never switched on by Select all.</summary>
    public bool OldWindows { get; set => SetProperty(ref field, value && IsProtectedCachesAllowed); }

    /// <summary>False when the app runs as another account, because these items would then clean that account.</summary>
    [ObservableProperty]
    public partial bool IsUserItemsAllowed { get; set; } = true;

    public CleanupSwitches SwitchesOn =>
        (KillApps ? CleanupSwitches.KillApps : 0) |
        (NormalTemp ? CleanupSwitches.NormalTemp : 0) |
        (Browsers ? CleanupSwitches.Browsers : 0) |
        (AppCaches ? CleanupSwitches.AppCaches : 0) |
        (QuickDns ? CleanupSwitches.QuickDns : 0) |
        (QuickRam ? CleanupSwitches.QuickRam : 0) |
        (DetailedSystem ? CleanupSwitches.DetailedSystem : 0) |
        (ProtectedCaches ? CleanupSwitches.ProtectedCaches : 0) |
        (StandbyMemory ? CleanupSwitches.StandbyMemory : 0) |
        (ShaderThumb ? CleanupSwitches.ShaderThumb : 0) |
        (DnsFlush ? CleanupSwitches.DnsFlush : 0) |
        (RecycleBin ? CleanupSwitches.RecycleBin : 0) |
        (PageFile ? CleanupSwitches.PageFile : 0) |
        (UpdateLeftovers ? CleanupSwitches.UpdateLeftovers : 0) |
        (OldWindows ? CleanupSwitches.OldWindows : 0);

    /// <summary>Sets the mode and every switch. Options that are not allowed stay off.</summary>
    public void Restore(bool isAdvancedMode, CleanupSwitches on)
    {
        IsAdvancedMode = isAdvancedMode;
        KillApps = on.HasFlag(CleanupSwitches.KillApps);
        NormalTemp = on.HasFlag(CleanupSwitches.NormalTemp);
        Browsers = on.HasFlag(CleanupSwitches.Browsers);
        AppCaches = on.HasFlag(CleanupSwitches.AppCaches);
        QuickDns = on.HasFlag(CleanupSwitches.QuickDns);
        QuickRam = on.HasFlag(CleanupSwitches.QuickRam);
        DetailedSystem = on.HasFlag(CleanupSwitches.DetailedSystem);
        ProtectedCaches = on.HasFlag(CleanupSwitches.ProtectedCaches);
        StandbyMemory = on.HasFlag(CleanupSwitches.StandbyMemory);
        ShaderThumb = on.HasFlag(CleanupSwitches.ShaderThumb);
        DnsFlush = on.HasFlag(CleanupSwitches.DnsFlush);
        RecycleBin = on.HasFlag(CleanupSwitches.RecycleBin);
        PageFile = on.HasFlag(CleanupSwitches.PageFile);
        UpdateLeftovers = on.HasFlag(CleanupSwitches.UpdateLeftovers);
        OldWindows = on.HasFlag(CleanupSwitches.OldWindows);
    }

    /// <summary>True when a switched-on item is only complete with Administrator rights.</summary>
    public bool HasAdministratorItems => NormalTemp || (IsAdvancedMode ? DetailedSystem || DnsFlush || StandbyMemory : QuickDns);

    public int SelectedCount => new[] { KillApps, NormalTemp, Browsers, AppCaches }
        .Concat(IsAdvancedMode
            ? new[] { DetailedSystem, ProtectedCaches, StandbyMemory, ShaderThumb, DnsFlush, RecycleBin, PageFile, UpdateLeftovers, OldWindows }
            : new[] { QuickDns, QuickRam })
        .Count(selected => selected);

    public string SelectedCountText => $"{SelectedCount} selected";

    public void SelectAll()
    {
        KillApps = true;
        NormalTemp = true;
        Browsers = true;
        AppCaches = true;
        DetailedSystem = true;
        StandbyMemory = true;
        ShaderThumb = true;
        DnsFlush = true;
        RecycleBin = true;
    }

    public void ClearAll()
    {
        KillApps = false;
        NormalTemp = false;
        Browsers = false;
        AppCaches = false;
        DetailedSystem = false;
        ProtectedCaches = false;
        StandbyMemory = false;
        ShaderThumb = false;
        DnsFlush = false;
        RecycleBin = false;
        PageFile = false;
        UpdateLeftovers = false;
        OldWindows = false;
    }

    public void ResetDefaults()
    {
        KillApps = true;
        NormalTemp = true;
        Browsers = true;
        AppCaches = true;
        DetailedSystem = true;
        ProtectedCaches = false;
        StandbyMemory = false;
        ShaderThumb = false;
        DnsFlush = true;
        RecycleBin = false;
        PageFile = false;
        UpdateLeftovers = false;
        OldWindows = false;
    }

    public void KeepRecycleBinOf(string folder)
    {
        string? drive = Path.GetPathRoot(folder);
        if (!string.IsNullOrEmpty(drive) && !KeptRecycleBins.Contains(drive, StringComparer.OrdinalIgnoreCase))
        {
            KeptRecycleBins = [.. KeptRecycleBins, drive];
        }
    }

    public CleanupOptions BuildOptions(List<BrowserProfileInfo> browsers) => new(
        KillBackgroundApps: KillApps,
        CleanNormalTemp: NormalTemp,
        CleanBrowsers: Browsers,
        CleanDetailedSystem: IsAdvancedMode && DetailedSystem,
        CleanShaderAndThumbnails: IsAdvancedMode && ShaderThumb,
        FlushDns: IsAdvancedMode ? DnsFlush : QuickDns,
        EmptyRecycleBin: IsAdvancedMode && RecycleBin,
        RunStandbyMemoryCleaner: IsAdvancedMode && StandbyMemory,
        QuickRamTrimOnly: !IsAdvancedMode && QuickRam,
        Browsers: browsers,
        CleanProtectedCaches: IsAdvancedMode && ProtectedCaches,
        CleanAppCaches: AppCaches,
        ResetPageFile: IsAdvancedMode && PageFile,
        CleanUpdateLeftovers: IsAdvancedMode && UpdateLeftovers,
        RemoveOldWindows: IsAdvancedMode && OldWindows,
        SkipUserFolders: !IsUserItemsAllowed)
    {
        KeptRecycleBins = KeptRecycleBins,
    };

    partial void OnIsProtectedCachesAllowedChanged(bool value)
    {
        if (!value)
        {
            ProtectedCaches = false;
            PageFile = false;
            UpdateLeftovers = false;
            OldWindows = false;
        }
    }

    partial void OnIsUserItemsAllowedChanged(bool value)
    {
        if (!value)
        {
            KillApps = false;
            Browsers = false;
            AppCaches = false;
            ShaderThumb = false;
            RecycleBin = false;
        }
    }

    // Every switch, and the mode, changes how many options are selected.
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not (nameof(SelectedCount) or nameof(SelectedCountText)))
        {
            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(SelectedCountText));
        }
    }
}
