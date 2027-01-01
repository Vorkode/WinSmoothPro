using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinSmoothPro.Services;

namespace WinSmoothPro.ViewModels;

/// <summary>Runs the scan, the cleanup and the memory cleaner, and holds everything the main window shows.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private const int MaxLoggedItems = 20;

    private readonly IWindowService _window;
    private readonly List<BrowserProfileInfo> _browsers;
    private CancellationTokenSource? _cancellation;
    private ScanReport? _lastScan;

    public MainViewModel(IWindowService window)
    {
        _window = window;
        _browsers = CleanupEngine.DetectInstalledBrowsers();
        Update = new UpdateViewModel(window, Operation, Log);
#if !STORE_EDITION
        HasOldWindows = WindowsUpdateLeftovers.HasOldWindows;
#endif
        Selection.IsProtectedCachesAllowed = Edition.IsProtectedCachesAllowed;
        Selection.PropertyChanged += (_, _) =>
        {
            UpdateCommands();
            OnPropertyChanged(nameof(ShowElevateNotice));
            // The old total does not match the new selection.
            if (_lastScan is not null && Operation.IsFree)
            {
                ShowSelectionChanged();
            }
        };
        Operation.PropertyChanged += (_, _) => UpdateCommands();
        RefreshTelemetry();
        if (AppRestart.Received is RestartState state)
        {
            Restore(state, AppRestart.CurrentUserSid);
        }
    }

    public string WindowTitle { get; } = $"{AppInfo.DisplayName} — Windows 10 & 11 Optimizer";

    public string VersionTag { get; } = AppInfo.VersionTag;

    public string BrowsersText => !Selection.IsUserItemsAllowed
        ? "Off, because the app runs as another account."
        : _browsers.Count == 0
            ? "No supported browser was found."
            : $"{string.Join(", ", _browsers.Select(browser => browser.Name))}. Passwords and bookmarks stay.";

    public EditionViewModel Edition { get; } = new(AppRuntime.IsStoreEdition, SystemTelemetry.IsAdministrator());

    public TelemetryViewModel Telemetry { get; } = new();

    public CleanupSelectionViewModel Selection { get; } = new();

    public OperationViewModel Operation { get; } = new();

    public PreviewViewModel Preview { get; } = new();

    public RunLogViewModel Log { get; } = new();

    public LayoutViewModel Layout { get; } = new();

    public UpdateViewModel Update { get; }

    public ScanSizes Sizes { get; } = new();

    /// <summary>True when something that is switched on needs Administrator and the app can still get it.</summary>
    public bool ShowElevateNotice => Edition.CanElevate && Selection.HasAdministratorItems;

    /// <summary>The option for the previous Windows version shows only when there is one.</summary>
    [ObservableProperty]
    public partial bool HasOldWindows { get; private set; }

    private bool IsFree => Operation.IsFree;

    private bool CanRun => IsFree && Selection.SelectedCount > 0;

    // Under another account the list would show that account's folders.
    private bool CanShowLeftovers => IsFree && Edition.IsProtectedCachesAllowed && Selection.IsUserItemsAllowed;

    private bool CanCancel => Operation.CanCancel;

    private bool CanElevate => IsFree && Edition.CanElevate;

    public void RefreshTelemetry() => Telemetry.Update(SystemTelemetry.Capture());

    /// <summary>Stops a running operation because the window is closing.</summary>
    public void Stop() => _cancellation?.Cancel();

    /// <summary>Takes over the mode and switches of the copy that restarted the app as Administrator.</summary>
    public void Restore(RestartState state, string currentUserSid)
    {
        ArgumentNullException.ThrowIfNull(state);
        Selection.Restore(state.IsAdvancedMode, state.Switches);
        if (state.UserSid == currentUserSid)
        {
            return;
        }

        const string title = "Running as another account";
        const string explanation =
            "Windows opened this copy with a different administrator account. Cleaning your own items here would " +
            "clean that account's files instead, so these are switched off: close apps, browser caches, app and " +
            "developer caches, graphics shader cache and Recycle Bin.\n\nTo clean them, open WinSmooth Pro normally.";
        Selection.IsUserItemsAllowed = false;
        OnPropertyChanged(nameof(BrowsersText));
        Preview.Show(title, explanation, PreviewViewModel.FirstSteps);
        Log.Add("Running as another account: your own items are switched off.");
        _window.ShowWarning(title, explanation);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ScanAsync() => RunAsync(
        "Scan",
        "Scanning",
        "Starting the scan...",
        "Only measuring. Nothing is deleted.",
        hasPercent: true,
        async token =>
        {
            Log.Add($"Scan started: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            CleanupOptions options = Selection.BuildOptions(_browsers);
            ScanReport scan = await CleanupEngine.ScanAsync(options, ShowProgress(), token);
            ScanSummary summary = ScanSummary.From(scan, options);
            Log.Add(summary.LogMessage);
            if (options != Selection.BuildOptions(_browsers))
            {
                ShowSelectionChanged();
                return;
            }

            _lastScan = scan;
            Sizes.Show(scan, options, Edition.CanElevate);
            Preview.Show(summary.Title, summary.Description, summary.Rows);
        },
        whenCancelled: _ => Preview.Show(
            "Scan cancelled",
            "The scan was stopped before the end. Nothing was deleted.",
            [new ResultRow("Press Scan to measure again.")]));

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task CleanAsync() => await ReviewAndCleanAsync();

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task CleanAndRestartAsync()
    {
        if (await ReviewAndCleanAsync() && Ask(Dialogs.RestartNow()))
        {
            _window.Restart();
        }
    }

    [RelayCommand(CanExecute = nameof(CanShowLeftovers))]
    private void ShowLeftovers()
    {
        foreach (string folder in _window.ShowLeftovers())
        {
            Log.Add($"Moved to the Recycle Bin: {folder}");
            Selection.KeepRecycleBinOf(folder);
        }
    }

    /// <summary>
    /// Remembers which apps are installed, so that the next start can say what a removed app left behind.
    /// </summary>
    public async Task CheckRemovedAppsAsync()
    {
        if (!Edition.IsDesktopEdition || !Selection.IsUserItemsAllowed)
        {
            return;
        }

        var (names, folders) = await Task.Run(() =>
        {
            LeftoverRoots roots = LeftoverRoots.ForThisUser();
            AppInventory apps = AppInventory.Read();
            List<RememberedApp> before = Leftovers.Load(Leftovers.MemoryFile);
            // The same check as the list, so that the notice never names a folder the list leaves out.
            var left = Leftovers.OfRemovedApps(roots, apps, before, CancellationToken.None);
            Leftovers.Save(Leftovers.MemoryFile, Leftovers.Remember(roots, apps, before));
            return (left.Select(item => item.App).Distinct().ToList(), left.Count);
        });

        if (folders > 0 && IsFree && _lastScan is null)
        {
            ShowRemovedApps(names, folders);
        }
    }

    public void ShowRemovedApps(IReadOnlyList<string> names, int folders)
    {
        ArgumentNullException.ThrowIfNull(names);
        string title = names.Count == 1 ? $"{names[0]} was removed" : $"{names.Count} apps were removed";
        string left = folders == 1 ? "1 folder is left behind." : $"{folders} folders are left behind.";
        Preview.Show(
            title,
            $"{left} Open Advanced{(Edition.CanElevate ? " as Administrator" : "")} and choose Leftovers from removed apps.",
            PreviewViewModel.FirstSteps);
        Log.Add($"{title}: {left}");
    }

    // True when the cleanup ran to the end.
    private async Task<bool> ReviewAndCleanAsync()
    {
        CleanupOptions options = Selection.BuildOptions(_browsers);
        if (options.TouchesWindowsUpdate && await IsWindowsUpdatingAsync())
        {
            Ask(Dialogs.WindowsIsUpdating());
            return false;
        }

        if (!Ask(Dialogs.Clean(options, Sizes)))
        {
            return false;
        }

        bool finished = false;
        long estimate = _lastScan?.TotalBytes ?? 0;
        await RunAsync(
            "Cleanup",
            "Cleaning",
            "Starting the cleanup...",
            options.HasUnknownSize
                ? "You can cancel, but a step that Windows does itself is always finished first."
                : "You can cancel at any time.",
            hasPercent: true,
            async token =>
            {
                Log.Add($"Cleanup started: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                CleanReport report = await CleanupEngine.ExecuteCleanAsync(
                    options, ShowProgress(), estimate, ConfirmForceCloseAsync, token);
                ShowCleanResult(report, isCancelled: false);
                finished = true;
            },
            whenCancelled: ShowCancelledCleanup);
#if !STORE_EDITION

        // Windows.old is gone after a cleanup that removed it, and so is its option.
        HasOldWindows = WindowsUpdateLeftovers.HasOldWindows;
        Selection.OldWindows &= HasOldWindows;
#endif

        return finished;
    }

    // Buttons stay off while Windows answers, so nothing else can start.
    private async Task<bool> IsWindowsUpdatingAsync()
    {
        Operation.IsConfirming = true;
        try
        {
            return await CleanupEngine.CheckWindowsUpdateAsync();
        }
        finally
        {
            Operation.IsConfirming = false;
        }
    }

    /// <summary>Shows what a cancelled cleanup had already done.</summary>
    public void ShowCancelledCleanup(OperationCanceledException cancelled)
    {
        if (cancelled is CleanupCancelledException partial)
        {
            ShowCleanResult(partial.PartialReport, isCancelled: true);
            return;
        }

        Preview.Show(
            "Cleanup stopped",
            "It was stopped before any files were deleted. Apps that already closed stay closed.",
            [new ResultRow("Press Scan to see what can be cleaned.")]);
    }

    [RelayCommand(CanExecute = nameof(IsFree))]
    private Task QuickMemoryAsync() => RunAsync(
        "Memory cleanup",
        "Freeing memory",
        Edition.QuickMemoryStep,
        "This takes a few seconds.",
        hasPercent: false,
        async token =>
        {
            MemoryCleanResult result = await NativeMemoryEngine.CleanMemoryAsync(Edition.IsDesktopEdition, token);
            QuickStandbySummary summary = QuickStandbySummary.From(result, !Edition.IsDesktopEdition, Edition.CanElevate);
            Preview.Show(summary.Title, summary.Description, summary.Rows);
            Log.Add(summary.LogMessage);
        },
        whenCancelled: _ => Preview.Show(
            "Memory cleanup stopped",
            "Memory that was already freed stays free. No files were changed.",
            [new ResultRow("Press Scan to measure files.")]));

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        _cancellation?.Cancel();
        Operation.ShowCancelling();
    }

    [RelayCommand(CanExecute = nameof(IsFree))]
    private void ShowAdvanced() => Selection.IsAdvancedMode = true;

    [RelayCommand(CanExecute = nameof(CanElevate))]
    private void Elevate()
    {
        var state = new RestartState(AppRestart.CurrentUserSid, Selection.IsAdvancedMode, Selection.SwitchesOn);
        if (AppRestart.TryStartAsAdministrator(state))
        {
            _window.CloseApp();
        }
    }

    [RelayCommand]
    private void SelectAll() => Selection.SelectAll();

    [RelayCommand]
    private void ClearAll() => Selection.ClearAll();

    [RelayCommand]
    private void ResetDefaults() => Selection.ResetDefaults();

    /// <summary>Runs one operation at a time, and handles cancelling and unexpected errors the same way for all.</summary>
    private async Task RunAsync(string name, string status, string firstStep, string description, bool hasPercent, Func<CancellationToken, Task> work, Action<OperationCanceledException> whenCancelled)
    {
        if (!IsFree)
        {
            return;
        }

        Exception? error = null;
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        ForgetScan();
        Operation.Begin(status, firstStep, hasPercent, canCancel: true);
        Preview.Show(status, description, [new ResultRow("The result appears here when it is finished.")]);
        try
        {
            await work(cancellation.Token);
        }
        catch (OperationCanceledException ex)
        {
            whenCancelled(ex);
            Log.Add($"{name} cancelled.");
        }
        catch (Exception ex)
        {
            error = ex;
            Preview.Show($"{name} did not finish", "An unexpected error stopped it.", [new ResultRow("The run log has the details.")]);
            Log.Add($"{name} failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            _cancellation = null;
            Operation.End();
            RefreshTelemetry();
        }

        if (error is not null)
        {
            _window.ShowWarning(AppInfo.DisplayName, App.FormatUnexpectedErrorMessage(error));
        }
    }

    private Progress<(int pct, string msg)> ShowProgress() => new(step =>
    {
        // A late report must not overwrite "Cancelling..." or the finished state.
        if (Operation.CanCancel)
        {
            Operation.Report(step.pct, step.msg);
        }
    });

    private bool Ask(DialogSpec dialog)
    {
        Operation.IsConfirming = true;
        try
        {
            return _window.Ask(dialog);
        }
        finally
        {
            Operation.IsConfirming = false;
        }
    }

    private Task<bool> ConfirmForceCloseAsync(IReadOnlyList<string> openApps) => _window.AskFromBackgroundAsync(() =>
    {
        Log.Add($"Still open after being asked to close: {string.Join(", ", openApps)}");
        return _window.Ask(Dialogs.AppsStillOpen(openApps));
    });

    private void ForgetScan()
    {
        _lastScan = null;
        Sizes.Clear();
    }

    private void ShowSelectionChanged()
    {
        ForgetScan();
        Preview.Show("Selection changed", "Scan again to see the new total.", PreviewViewModel.FirstSteps);
    }

    private void ShowCleanResult(CleanReport report, bool isCancelled)
    {
        CleanSummary summary = CleanSummary.From(report, isCancelled);
        Preview.Show(summary.Title, summary.Description, summary.Rows);
        AddToLog(report);
    }

    private void AddToLog(CleanReport report)
    {
        foreach (CleanupOperationResult operation in report.Operations)
        {
            bool isDns = operation.Operation == "DNS Flush";
            Log.Add($"{operation.Operation}: {operation.Status} — {operation.Detail}", operation.FinishedAt);
            Log.Add($"{operation.Operation} duration: {operation.Duration.TotalMilliseconds:0} ms", operation.FinishedAt);
            Log.AddDiagnostic(
                operation.Operation,
                operation.Status,
                operation.Detail,
                operation.Duration,
                retryCount: isDns ? Math.Max(0, report.DnsAttempts - 1) : 0,
                remediation: isDns && operation.Status == "Failed"
                    ? "Check that the Windows DNS Client service is running and try again."
                    : null);
        }

        foreach (SkippedCleanupItem item in report.SkippedItems.Take(MaxLoggedItems))
        {
            Log.AddDiagnostic("Skipped item", "Skipped", $"{item.Path} — reason: {item.Reason}");
        }

        int notListed = report.FilesSkipped + report.FilesBlocked - MaxLoggedItems;
        if (notListed > 0)
        {
            Log.AddDiagnostic("Skipped items", "Skipped", $"{notListed} more not listed");
        }

        Log.Add($"Space freed: {SystemTelemetry.FormatBytes(report.TotalBytesFreed)}");

        Log.Add($"Cleanup ran for {report.Duration.TotalSeconds:0.0} seconds.");
    }

    private void UpdateCommands()
    {
        ScanCommand.NotifyCanExecuteChanged();
        CleanCommand.NotifyCanExecuteChanged();
        CleanAndRestartCommand.NotifyCanExecuteChanged();
        ShowLeftoversCommand.NotifyCanExecuteChanged();
        QuickMemoryCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        ShowAdvancedCommand.NotifyCanExecuteChanged();
        ElevateCommand.NotifyCanExecuteChanged();
        Update.UpdateCommand.NotifyCanExecuteChanged();
    }
}
