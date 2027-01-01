using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WinSmoothPro.Services;

namespace WinSmoothPro.ViewModels;

public sealed record CleanSummary(string Title, string Description, IReadOnlyList<ResultRow> Rows)
{
    /// <param name="report">The full result, or what was done before a cancel.</param>
    public static CleanSummary From(CleanReport report, bool isCancelled = false)
    {
        var rows = new List<ResultRow>
        {
            new("Space freed", SystemTelemetry.FormatBytes(report.TotalBytesFreed)),
            new("Files deleted", Count(report.FilesDeleted)),
        };

        if (report.FreeDiskBefore > 0 && report.FreeDiskAfter > 0)
        {
            rows.Add(new ResultRow("Free disk space before", SystemTelemetry.FormatBytes(report.FreeDiskBefore)));
            rows.Add(new ResultRow("Free disk space after", SystemTelemetry.FormatBytes(report.FreeDiskAfter)));
        }

        if (report.FilesSkipped > 0)
        {
            rows.Add(new ResultRow("Files kept (in use or locked)", Count(report.FilesSkipped)));
        }

        if (report.AppsClosed > 0)
        {
            rows.Add(new ResultRow("Apps closed", Count(report.AppsClosed)));
        }

        if (report.AppsNotClosed.Count > 0)
        {
            rows.Add(new ResultRow($"Still running: {string.Join(", ", report.AppsNotClosed)}", Count(report.AppsNotClosed.Count)));
        }

        if (report.MemoryResult is MemoryCleanResult memory)
        {
            rows.Add(new ResultRow("Memory freed", SystemTelemetry.FormatBytes(memory.BytesReclaimed)));
            rows.Add(new ResultRow("Free memory after", SystemTelemetry.FormatBytes(memory.AvailableRamAfter)));
        }

        if (report.EstimatedBytes > 0)
        {
            rows.Add(new ResultRow("Scan estimate", SystemTelemetry.FormatBytes(report.EstimatedBytes)));
        }

        rows.Add(new ResultRow("Time", $"{report.Duration.TotalSeconds:0.0} seconds"));
        rows.AddRange(report.Operations.Select(op => new ResultRow($"{op.Operation}: {op.Detail}", op.Status)));

        if (isCancelled)
        {
            return new CleanSummary("Cleanup stopped",
                "It was stopped before the end. What is listed below was already done and stays done.", rows);
        }

        string title = report.FilesSkipped > 0 ? "Cleanup finished with warnings" : "Cleanup finished";
        string description = report.FilesSkipped > 0
            ? "Some files were in use or locked, so they were kept."
            : report.Operations.Any(op => op.Status is "Failed" or "Partial")
                ? "Some steps were not completed. See the list below."
                : "Everything you selected was done.";

        string[] notDone = [.. report.Operations.Where(op => op.Status == "Skipped").Select(op => $"{op.Operation} ({op.Detail})")];
        if (report.NeedsAdministrator)
        {
            notDone = [.. notDone, "some folders (need Administrator)"];
        }

        if (notDone.Length > 0)
        {
            string line = $"Not done: {string.Join(", ", notDone)}.";
            description = description == "Everything you selected was done." ? line : $"{description} {line}";
        }

        return new CleanSummary(title, description, rows);
    }

    private static string Count(int value) => value.ToString("N0", CultureInfo.CurrentCulture);
}
