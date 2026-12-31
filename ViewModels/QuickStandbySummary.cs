using System.Collections.Generic;
using System.Globalization;
using WinSmoothPro.Services;

namespace WinSmoothPro.ViewModels;

public sealed record QuickStandbySummary(string Title, string Description, IReadOnlyList<ResultRow> Rows, string LogMessage)
{
    public static QuickStandbySummary From(MemoryCleanResult result, bool isStoreEdition, bool canElevate)
    {
        string freed = SystemTelemetry.FormatBytes(result.BytesReclaimed);
        string description = result.KernelStandbyPurged
            ? "of memory freed. App memory was trimmed and the Windows standby list cleared."
            : isStoreEdition
                ? "of memory freed by trimming app memory."
                : canElevate
                    ? "of memory freed by trimming app memory. Clearing the Windows standby list needs Administrator."
                    : "of memory freed by trimming app memory. The Windows standby list was not cleared.";
        ResultRow[] rows =
        [
            new("Processes trimmed", result.ProcessesTrimmed.ToString("N0", CultureInfo.CurrentCulture)),
            new("Memory in use", $"{result.RamLoadBefore}% -> {result.RamLoadAfter}%"),
            new("Free memory after", SystemTelemetry.FormatBytes(result.AvailableRamAfter)),
        ];
        string logMessage = $"Memory cleanup finished: {result.ProcessesTrimmed} processes trimmed, {freed} freed.";

        return new QuickStandbySummary(freed, description, rows, logMessage);
    }
}
