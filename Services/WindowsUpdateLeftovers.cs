#if !STORE_EDITION
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace WinSmoothPro.Services;

/// <summary>
/// What Windows Update leaves behind. Only the logs are deleted by this app. Replaced update files and the previous
/// Windows version are removed by Windows' own tools, because deleting those by hand can stop Windows from starting.
/// </summary>
public static class WindowsUpdateLeftovers
{
    private const string CleanupHandlers = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches";
    private const string OldWindowsHandler = "Previous Installations";
    private const int RestartNeeded = 3010;
    private const int UpdatesPending = unchecked((int)0x800F0806);

    private static string Windows => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    public static string OldWindowsFolder => Path.Combine(Path.GetPathRoot(Windows)!, "Windows.old");

    public static bool HasOldWindows => Directory.Exists(OldWindowsFolder);

    /// <summary>Folders with update and setup logs. Only files older than a day are deleted from them.</summary>
    public static IReadOnlyList<string> LogFolders =>
    [
        Path.Combine(Windows, @"Logs\WindowsUpdate"),
        Path.Combine(Windows, @"Logs\MoSetup"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"USOShared\Logs"),
    ];

    /// <summary>Lets Windows remove update files that newer ones replaced. Installed updates can still be uninstalled.</summary>
    public static async Task<(string status, string detail, long freed)> RemoveReplacedFilesAsync()
    {
        long before = FreeSpace();
        int exitCode;
        try
        {
            exitCode = await RunAsync("Dism.exe", "/Online", "/Cleanup-Image", "/StartComponentCleanup", "/NoRestart", "/Quiet").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or Win32Exception)
        {
            return ("Failed", ex.Message, 0);
        }

        long freed = Math.Max(0, FreeSpace() - before);
        (string status, string detail) = Describe(exitCode, freed);
        return (status, detail, status == "Succeeded" ? freed : 0);
    }

    public static (string status, string detail) Describe(int exitCode, long freed) => exitCode switch
    {
        0 => ("Succeeded", $"{SystemTelemetry.FormatBytes(freed)} freed"),
        RestartNeeded => ("Succeeded", $"{SystemTelemetry.FormatBytes(freed)} freed; restart to finish"),
        UpdatesPending => ("Skipped", "Restart first, because an update is waiting for it"),
        _ => ("Failed", $"Windows reported error 0x{exitCode:X8}"),
    };

    /// <summary>Runs Disk Cleanup for the previous Windows version only.</summary>
    public static async Task<(string status, string detail, long freed)> RemoveOldWindowsAsync()
    {
        if (!HasOldWindows)
        {
            return ("Succeeded", "No previous Windows version found", 0);
        }

        long before = FreeSpace();
        try
        {
            using RegistryKey? handlers = Registry.LocalMachine.OpenSubKey(CleanupHandlers);
            using RegistryKey? handler = handlers?.OpenSubKey(OldWindowsHandler, writable: true);
            if (handlers is null || handler is null)
            {
                return ("Failed", "Disk Cleanup cannot remove it on this PC", 0);
            }

            int profile = FreeProfile(handlers);
            string flag = FlagName(profile);
            handler.SetValue(flag, 2, RegistryValueKind.DWord);
            try
            {
                _ = await RunAsync("cleanmgr.exe", $"/sagerun:{profile}").ConfigureAwait(false);
            }
            finally
            {
                handler.DeleteValue(flag, throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or Win32Exception)
        {
            return ("Failed", ex.Message, 0);
        }

        long freed = Math.Max(0, FreeSpace() - before);
        return HasOldWindows
            ? ("Partial", "Windows kept some of it. Restart and try again", freed)
            : ("Succeeded", $"{SystemTelemetry.FormatBytes(freed)} freed", freed);
    }

    // Disk Cleanup runs every group marked with the number, so it must be one that nobody has used.
    private static int FreeProfile(RegistryKey handlers)
    {
        string[] names = handlers.GetSubKeyNames();
        return Enumerable.Range(4100, 1000).First(profile => names.All(name =>
        {
            using RegistryKey? handler = handlers.OpenSubKey(name);
            return handler?.GetValue(FlagName(profile)) is null;
        }));
    }

    public static string FlagName(int profile) => "StateFlags" + profile.ToString("0000", CultureInfo.InvariantCulture);

    private static long FreeSpace() => SystemTelemetry.Capture().FreeDiskBytes;

    // Never stopped halfway: Windows is changing its own files while it runs.
    private static async Task<int> RunAsync(string tool, params string[] arguments)
    {
        string path = Path.Combine(Environment.SystemDirectory, tool);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"{tool} is not part of this Windows version.");
        }

        var start = new ProcessStartInfo(path, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process process = Process.Start(start) ?? throw new IOException($"{tool} did not start.");
        await process.WaitForExitAsync().ConfigureAwait(false);
        return process.ExitCode;
    }
}
#endif
