using System.Collections.Generic;
using System.Globalization;
using WinSmoothPro.Services;

namespace WinSmoothPro.ViewModels;

public sealed record ScanSummary(string Title, string Description, IReadOnlyList<ResultRow> Rows, string LogMessage)
{
    public static ScanSummary From(ScanReport scan, CleanupOptions options)
    {
        var rows = new List<ResultRow>();
        void Add(bool isSelected, string name, long bytes)
        {
            if (isSelected)
            {
                rows.Add(new ResultRow(name, SystemTelemetry.FormatBytes(bytes)));
            }
        }

        Add(options.CleanNormalTemp, "Windows temporary files", scan.NormalTempBytes);
        Add(options.CleanBrowsers, "Browser caches", scan.BrowserCacheBytes);
        Add(options.CleanAppCaches, "App and developer caches", scan.AppCacheBytes);
        Add(options.CleanDetailedSystem || options.CleanShaderAndThumbnails,
            "System files", scan.DetailedSystemBytes + scan.ShaderThumbBytes);
        Add(options.CleanProtectedCaches, "Prefetch and Windows Update cache", scan.ProtectedCacheBytes);
        Add(options.CleanUpdateLeftovers, "Old Windows update logs", scan.UpdateLogBytes);
        Add(options.EmptyRecycleBin, "Recycle Bin", scan.RecycleBinBytes);
        if (options.KillBackgroundApps)
        {
            rows.Add(new ResultRow("Apps to close", scan.RunningUserApps.Count.ToString(CultureInfo.CurrentCulture)));
        }

        string total = SystemTelemetry.FormatBytes(scan.TotalBytes);
        bool isIncomplete = scan.NormalTempBlocked || scan.DetailedSystemBlocked || scan.ProtectedCacheBlocked || options.HasUnknownSize;
        string description = isIncomplete
            ? "or more can be freed. Nothing has been deleted yet."
            : "can be freed. Nothing has been deleted yet.";

        return new ScanSummary(total, description, rows, $"Scan finished: {total} {(isIncomplete ? "or more " : "")}can be freed.");
    }
}
