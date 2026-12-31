using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace WinSmoothPro.Services;

/// <summary>
/// The Delivery Optimization cache, handled by Windows itself through WMI. Its files are never deleted directly,
/// because the service keeps its own records of them.
/// </summary>
public static class DeliveryOptimizationCache
{
    private const string Namespace = @"root\Microsoft\Windows\DeliveryOptimization";
    private const string FileClass = "MSFT_DeliveryOptimizationFile";

    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DeleteTimeout = TimeSpan.FromMinutes(2);

    public static bool IsSelected(CleanupOptions opts)
    {
        ArgumentNullException.ThrowIfNull(opts);
        return opts.CleanProtectedCaches && !AppRuntime.IsStoreEdition && SystemTelemetry.IsAdministrator();
    }

    /// <summary>Returns the size of the cache, or null if Windows does not answer.</summary>
    public static async Task<long?> GetSizeAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(ReadSize, cancellationToken).WaitAsync(QueryTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or TimeoutException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Asks Windows to delete every cached file that is not pinned.</summary>
    /// <returns>Null when Windows did it, otherwise the reason it did not.</returns>
    public static async Task<string?> DeleteAsync()
    {
        try
        {
            // Not cancellable: once Windows started deleting, the result has to be known.
            await Task.Run(Delete).WaitAsync(DeleteTimeout).ConfigureAwait(false);
            return null;
        }
        catch (TimeoutException)
        {
            return "Windows did not finish in time";
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            return ex.Message.Trim();
        }
    }

    /// <summary>Builds the result line from the cache size before and after the delete.</summary>
    public static (string status, string detail) Describe(string? error, long? before, long? after)
    {
        if (error is not null)
        {
            return ("Failed", error);
        }

        if (before is not long start || after is not long end)
        {
            return ("Succeeded", "cleared, but the size could not be read");
        }

        return ("Succeeded", $"{SystemTelemetry.FormatBytes(Math.Max(0, start - end))} removed, {SystemTelemetry.FormatBytes(end)} left");
    }

    private static long? ReadSize()
    {
        dynamic service = Wmi.Connect(Namespace);
        foreach (dynamic status in service.ExecQuery("SELECT CacheSizeBytes FROM MSFT_DOCurrentStatus"))
        {
            // WMI scripting hands 64-bit numbers over as text.
            object? value = status.Properties_.Item("CacheSizeBytes").Value;
            return value is null or DBNull ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }

        return null;
    }

    private static void Delete()
    {
        dynamic service = Wmi.Connect(Namespace);
        dynamic parameters = service.Get(FileClass).Methods_.Item("Delete").InParameters.SpawnInstance_();

        // Without a file ID, Windows deletes all eligible files, like Delete-DeliveryOptimizationCache does.
        parameters.Properties_.Item("deletePinned").Value = false;
        service.ExecMethod(FileClass, "Delete", parameters);
    }
}
