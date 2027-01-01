using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace WinSmoothPro.Services;

public sealed class BrowserProfileInfo
{
    public string Name { get; set; } = string.Empty;
    public string BasePath { get; set; } = string.Empty;
    public bool IsFirefox { get; set; }
    public bool Enabled { get; set; } = true;
}

public sealed record CleanupOptions(
    bool KillBackgroundApps,
    bool CleanNormalTemp,
    bool CleanBrowsers,
    bool CleanDetailedSystem,
    bool CleanShaderAndThumbnails,
    bool FlushDns,
    bool EmptyRecycleBin,
    bool RunStandbyMemoryCleaner,
    bool QuickRamTrimOnly,
    List<BrowserProfileInfo> Browsers,
    bool CleanProtectedCaches = false,
    bool CleanAppCaches = false,
    bool ResetPageFile = false,
    bool CleanUpdateLeftovers = false,
    bool RemoveOldWindows = false,
    // Set when the app runs under another account than the person's own, for example elevated with a different
    // administrator. That account's folders and Recycle Bin are then left out.
    bool SkipUserFolders = false)
{
    /// <summary>Drives whose Recycle Bin is not emptied.</summary>
    public IReadOnlyList<string> KeptRecycleBins { get; init; } = [];

    /// <summary>True when something selected must not run while Windows installs an update.</summary>
    public bool TouchesWindowsUpdate => CleanProtectedCaches || CleanUpdateLeftovers || RemoveOldWindows;

    /// <summary>True when Windows' own tools do part of the work, because only they know how much they free.</summary>
    public bool HasUnknownSize => CleanUpdateLeftovers || RemoveOldWindows;
}

public sealed record ScanReport(
    long NormalTempBytes,
    long BrowserCacheBytes,
    long DetailedSystemBytes,
    long ShaderThumbBytes,
    List<string> RunningUserApps,
    long AppCacheBytes = 0,
    long RecycleBinBytes = 0,
    bool NormalTempBlocked = false,
    bool DetailedSystemBlocked = false,
    long UpdateLogBytes = 0,
    long ProtectedCacheBytes = 0,
    bool ProtectedCacheBlocked = false)
{
    public long TotalBytes =>
        NormalTempBytes + BrowserCacheBytes + DetailedSystemBytes + ShaderThumbBytes + AppCacheBytes + RecycleBinBytes +
        UpdateLogBytes + ProtectedCacheBytes;
}

public sealed record CleanReport(
    long TotalBytesFreed,
    int FilesDeleted,
    int FilesSkipped,
    int AppsClosed,
    IReadOnlyList<string> AppsNotClosed,
    IReadOnlyList<SkippedCleanupItem> SkippedItems,
    bool DnsFlushed,
    int DnsAttempts,
    bool RecycleBinEmptied,
    MemoryCleanResult? MemoryResult,
    long EstimatedBytes,
    TimeSpan Duration,
    IReadOnlyList<CleanupOperationResult> Operations,
    long FreeDiskBefore = 0,
    long FreeDiskAfter = 0,
    bool NeedsAdministrator = false,
    int FilesBlocked = 0);

public sealed record CleanupOperationResult(string Operation, string Status, string Detail, TimeSpan Duration)
{
    public DateTime FinishedAt { get; init; } = DateTime.Now;
}

public sealed record SkippedCleanupItem(string Path, string Reason);
public sealed record FolderSize(long Bytes, bool Blocked);

/// <summary>A cleanup that was cancelled after it started. It carries what was already done.</summary>
public sealed class CleanupCancelledException(CleanReport partialReport, CancellationToken token) : OperationCanceledException(token)
{
    public CleanReport PartialReport { get; } = partialReport;
}

public static partial class CleanupEngine
{
    [LibraryImport("dnsapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DnsFlushResolverCache();

    // Newer temp files may belong to a running installer or an unfinished task.
    private static readonly TimeSpan TempMinimumAge = TimeSpan.FromHours(24);

    // Once every app is closed, only very recent files in the user's own Temp folder can still be needed.
    private static readonly TimeSpan ClosedAppsTempAge = TimeSpan.FromHours(1);

    // The Portable edition runs from files that .NET unpacks here.
    private static readonly string UnpackedAppFolder = Path.Combine(Path.GetTempPath(), ".net");

    private static readonly string[] FirefoxCacheSubdirs = ["cache2", "startupCache", "thumbnails"];

    // A folder that Windows blocks must be reported, so inaccessible folders are not skipped silently.
    private static readonly EnumerationOptions StrictEnumOpts = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false
    };

    private const string InUseReason = "In use by a program";
    private const string BlockedReason = "Protected by Windows";
    private const string RedirectedReason = "Left alone, because a link leads it somewhere else";
    private const string RestartReason = "Needed at the next restart";
    private static readonly string[] RestartListValues = ["PendingFileRenameOperations", "PendingFileRenameOperations2"];

    private readonly record struct CleanTarget(string Path, DateTime? CutoffUtc = null);

    private enum ScanGroup { Temp, Browser, App, System, Shader, UpdateLogs, ProtectedCache }

    private sealed class CleanTally
    {
        public long Freed;
        public int Deleted;
        public int Skipped;
        public int Blocked;
        public List<SkippedCleanupItem> SkippedItems { get; } = [];
        public IReadOnlySet<string>? NeededAtRestart { get; init; }

        public bool IsNeededAtRestart(string path) => NeededAtRestart?.Contains(path) == true;

        public void Skip(string path, string reason)
        {
            Skipped++;
            Note(path, reason);
        }

        /// <summary>Counts a folder or file that Windows does not let this account read or delete.</summary>
        public void Block(string path)
        {
            Blocked++;
            Note(path, BlockedReason);
        }

        private void Note(string path, string reason)
        {
            if (SkippedItems.Count < 100)
            {
                SkippedItems.Add(new(path, reason));
            }
        }
    }

    public static List<BrowserProfileInfo> DetectInstalledBrowsers()
    {
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        List<BrowserProfileInfo> candidates =
        [
            new() { Name = "Google Chrome", BasePath = Path.Combine(localApp, @"Google\Chrome\User Data") },
            new() { Name = "Microsoft Edge", BasePath = Path.Combine(localApp, @"Microsoft\Edge\User Data") },
            new() { Name = "Brave Browser", BasePath = Path.Combine(localApp, @"BraveSoftware\Brave-Browser\User Data") },
            new() { Name = "Vivaldi", BasePath = Path.Combine(localApp, @"Vivaldi\User Data") },
            new() { Name = "Opera", BasePath = Path.Combine(localApp, @"Opera Software\Opera Stable") },
            new() { Name = "Opera GX", BasePath = Path.Combine(localApp, @"Opera Software\Opera GX Stable") },
            new() { Name = "Mozilla Firefox", BasePath = Path.Combine(localApp, @"Mozilla\Firefox\Profiles"), IsFirefox = true }
        ];

        return [.. candidates.Where(b => Directory.Exists(b.BasePath))];
    }

    private static IEnumerable<CleanTarget> ToTargets(IEnumerable<string> folders) => folders.Select(folder => new CleanTarget(folder));

    public static IEnumerable<string> UniqueFolders(IEnumerable<string> folders) =>
        folders.Select(folder => Path.TrimEndingDirectorySeparator(folder))
               .Distinct(StringComparer.OrdinalIgnoreCase);

    internal static bool FlushDnsCacheNative()
    {
        try
        {
            return DnsFlushResolverCache();
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Counts the Windows DNS cache entries, or returns null if Windows does not answer.</summary>
    private static async Task<int?> CountDnsEntriesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(CountDnsEntries, cancellationToken).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The count is only extra information, so a problem with it must not stop the cleanup.
            return null;
        }
    }

    // Reads the same Windows list as the PowerShell command Get-DnsClientCache.
    private static int? CountDnsEntries()
    {
        dynamic service = Wmi.Connect(@"root\StandardCimv2");
        return (int)service.ExecQuery("SELECT * FROM MSFT_DNSClientCache").Count;
    }

    /// <summary>
    /// Decides whether a DNS flush can be trusted. Newer Windows versions report success to a normal user without
    /// flushing anything, and show that user an empty list. A few entries always remain, even after a real flush.
    /// </summary>
    public static (string status, string detail) DescribeDnsFlush(bool accepted, int? before, int? after, bool isAdministrator)
    {
        if (!isAdministrator && (before is null or 0))
        {
            return ("Skipped", "Needs Administrator");
        }

        if (!accepted)
        {
            return ("Failed", "Windows did not clear the DNS cache");
        }

        return ("Succeeded", before is null || after is null ? "flushed, but the entries could not be counted" : $"{before} entries before, {after} after");
    }

    /// <summary>Lists the temp folders: the two of Windows, and the account's own unless it is left out.</summary>
    public static IEnumerable<string> GetTempFolders(CleanupOptions opts)
    {
        ArgumentNullException.ThrowIfNull(opts);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        List<string> folders = [Path.Combine(windows, "Temp"), Path.Combine(windows, "SystemTemp")];
        if (!opts.SkipUserFolders)
        {
            folders.Add(Path.GetTempPath());
        }

        return UniqueFolders(folders);
    }

    private static IEnumerable<CleanTarget> GetTempTargets(CleanupOptions opts, TimeSpan userTempAge)
    {
        DateTime now = DateTime.UtcNow;
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + Path.DirectorySeparatorChar;

        // Services keep running, so the shared folders always use the longer limit.
        return GetTempFolders(opts).Select(folder => new CleanTarget(
            folder,
            now - (folder.StartsWith(windows, StringComparison.OrdinalIgnoreCase) ? TempMinimumAge : userTempAge)));
    }

    private static TimeSpan GetUserTempAge(bool appsClosed) =>
        appsClosed && !ProcessManager.IsInstallerRunning() && !IsTempNeededAfterRestart() ? ClosedAppsTempAge : TempMinimumAge;

    // Installers can leave files in Temp that Windows moves into place at the next restart.
    private static bool IsTempNeededAfterRestart() =>
        ReadRestartList() is not { } files || files.Any(file => file.Contains(@"\Temp\", StringComparison.OrdinalIgnoreCase));

    /// <summary>The files Windows will move or delete at the next restart, or null if the list cannot be read.</summary>
    private static IReadOnlySet<string>? ReadRestartList()
    {
        try
        {
            using RegistryKey? session = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
            return ParseRestartList(RestartListValues.SelectMany(name => session?.GetValue(name) as string[] ?? []));
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>Turns the registry entries, such as <c>*1\??\C:\file</c>, into plain paths.</summary>
    public static IReadOnlySet<string> ParseRestartList(IEnumerable<string> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string entry in entries)
        {
            int start = entry.IndexOf(@"\??\", StringComparison.Ordinal);
            if (start >= 0)
            {
                paths.Add(Path.TrimEndingDirectorySeparator(entry[(start + 4)..]));
            }
        }

        return paths;
    }

    /// <summary>Asks Windows Update whether an installation is running. True if it cannot be told.</summary>
    public static bool IsWindowsUpdateInstalling()
    {
        const int serviceDisabled = unchecked((int)0x80070422);
        try
        {
            if (Type.GetTypeFromProgID("Microsoft.Update.Installer") is not Type type || Activator.CreateInstance(type) is not object instance)
            {
                return true;
            }

            dynamic installer = instance;
            return (bool)installer.IsBusy;
        }
        catch (COMException ex)
        {
            // With the Windows Update service turned off, nothing can be installing.
            return ex.HResult != serviceDisabled;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Runs <see cref="IsWindowsUpdateInstalling"/> off the caller's thread. True if Windows does not answer.</summary>
    public static async Task<bool> CheckWindowsUpdateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await Task.Run(IsWindowsUpdateInstalling, cancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return true;
        }
    }

    public static IEnumerable<string> GetSystemCacheFolders(CleanupOptions opts)
    {
        ArgumentNullException.ThrowIfNull(opts);
        return opts.CleanDetailedSystem ? GetDetailedSystemFolders(!opts.SkipUserFolders) : [];
    }

    private static IEnumerable<string> GetDetailedSystemFolders(bool includeUserFolders)
    {
        if (includeUserFolders)
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            yield return Path.Combine(localApp, "CrashDumps");
            yield return Path.Combine(localApp, @"Microsoft\Windows\WER");
        }

        string shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER");
        yield return Path.Combine(shared, "ReportArchive");
        yield return Path.Combine(shared, "ReportQueue");
        yield return Path.Combine(shared, "Temp");

        if (!AppRuntime.IsStoreEdition)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            yield return Path.Combine(windows, "Minidump");
            yield return Path.Combine(windows, "LiveKernelReports");
            yield return Path.Combine(windows, "MEMORY.DMP");
            if (SystemTelemetry.IsAdministrator())
            {
                foreach (string log in GetOldUpdateLogs(Path.Combine(windows, @"Logs\CBS")))
                {
                    yield return log;
                }
            }
        }
    }

#if !STORE_EDITION
    // Newer logs can still be needed to find out why an update failed.
    private static IEnumerable<CleanTarget> GetUpdateLogTargets()
    {
        DateTime cutoff = DateTime.UtcNow.AddDays(-1);
        return WindowsUpdateLeftovers.LogFolders.Select(folder => new CleanTarget(folder, cutoff));
    }
#endif

    /// <summary>The closed Windows update logs. CBS.log, the one Windows writes to, is never among them.</summary>
    public static IReadOnlyList<string> GetOldUpdateLogs(string folder)
    {
        try
        {
            return [.. Directory.EnumerateFiles(folder, "CbsPersist_*")
                .Where(file => Path.GetExtension(file).ToUpperInvariant() is ".LOG" or ".CAB")];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static IEnumerable<string> GetProtectedCacheFolders()
    {
        if (!AppRuntime.IsStoreEdition && SystemTelemetry.IsAdministrator())
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(winDir))
            {
                yield return Path.Combine(winDir, "Prefetch");
                yield return Path.Combine(winDir, @"SoftwareDistribution\Download");
                yield return Path.Combine(winDir, @"SoftwareDistribution\DeliveryOptimization\Cache");
            }
        }
    }

    private static IEnumerable<string> GetShaderAndThumbFolders()
    {
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return Path.Combine(localApp, "D3DSCache");
        yield return Path.Combine(localApp, @"NVIDIA\DXCache");
        yield return Path.Combine(localApp, @"NVIDIA\GLCache");
        yield return Path.Combine(localApp, @"AMD\DxCache");
        yield return Path.Combine(localApp, @"AMD\DxcCache");
        yield return Path.Combine(localApp, @"AMD\GLCache");
        yield return Path.Combine(localApp, @"AMD\VkCache");

        string localLow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow");
        yield return Path.Combine(localLow, @"NVIDIA\PerDriverVersion\DXCache");
        yield return Path.Combine(localLow, @"Intel\ShaderCache");
    }

    private static IEnumerable<string> GetBrowserCacheFolders(IEnumerable<BrowserProfileInfo> browsers) =>
        UniqueFolders(EnumerateBrowserCacheFolders(browsers));

    private static IEnumerable<string> EnumerateBrowserCacheFolders(IEnumerable<BrowserProfileInfo> browsers)
    {
        foreach (BrowserProfileInfo browser in browsers.Where(x => x.Enabled && Directory.Exists(x.BasePath)))
        {
            if (browser.IsFirefox)
            {
                foreach (string profileDir in SafeGetDirectories(browser.BasePath))
                {
                    foreach (string sub in FirefoxCacheSubdirs)
                    {
                        yield return Path.Combine(profileDir, sub);
                    }
                }
            }
            else
            {
                foreach (string folder in GetBrowserDataFolders(browser).SelectMany(root => AppCacheLocator.GetChromiumCaches(root, includeSiteData: true)))
                {
                    yield return folder;
                }
            }
        }
    }

    // Opera keeps part of its cache in a second folder with the same name under Roaming.
    private static IEnumerable<string> GetBrowserDataFolders(BrowserProfileInfo browser)
    {
        yield return browser.BasePath;

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + Path.DirectorySeparatorChar;
        if (browser.BasePath.StartsWith(local, StringComparison.OrdinalIgnoreCase))
        {
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            yield return Path.Combine(roaming, browser.BasePath[local.Length..]);
        }
    }

    private static AppCacheResult FindAppCaches(CleanupOptions opts, bool appsWillClose, CancellationToken cancellationToken) =>
        AppCacheLocator.Find(opts.Browsers.SelectMany(GetBrowserDataFolders), appsWillClose, cancellationToken);

    private static string[] SafeGetDirectories(string path)
    {
        try
        {
            return Directory.GetDirectories(path);
        }
        catch
        {
            return [];
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            return true;
        }
    }

    // Creation time matters too: unpacked files can keep an old modified time.
    private static bool IsNewerThan(FileSystemInfo item, DateTime? cutoffUtc) =>
        cutoffUtc is DateTime cutoff && (item.CreationTimeUtc > cutoff || item.LastWriteTimeUtc > cutoff);

    public static long MeasureDirectorySize(string dir, DateTime? cutoffUtc, CancellationToken cancellationToken) =>
        MeasureFolder(dir, cutoffUtc, cancellationToken).Bytes;

    /// <summary>Adds up a folder or a single file, and tells whether Windows blocked any part of it.</summary>
    public static FolderSize MeasureFolder(string dir, DateTime? cutoffUtc, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FileSystemInfo root;
        try
        {
            FileAttributes attributes = File.GetAttributes(dir);
            if ((attributes & FileAttributes.Directory) == 0)
            {
                return new FolderSize(SafeDelete.SizeOnDisk(new FileInfo(dir)), false);
            }

            if ((attributes & FileAttributes.ReparsePoint) != 0 || SafeDelete.IsRedirected(dir))
            {
                return new FolderSize(0, false);
            }

            root = new DirectoryInfo(dir);
        }
        catch (UnauthorizedAccessException)
        {
            return new FolderSize(0, true);
        }
        catch (IOException)
        {
            // Missing, or removed just now.
            return new FolderSize(0, false);
        }

        long total = 0;
        bool blocked = false;
        var stack = new Stack<(DirectoryInfo folder, int depth)>();
        stack.Push(((DirectoryInfo)root, 0));

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (current, depth) = stack.Pop();
            if (depth > 32)
            {
                continue;
            }

            try
            {
                // Size, dates and attributes come with the listing, and links are left out of it.
                foreach (FileSystemInfo item in current.EnumerateFileSystemInfos("*", StrictEnumOpts))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (item is DirectoryInfo sub)
                    {
                        if (!sub.FullName.Equals(UnpackedAppFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            stack.Push((sub, depth + 1));
                        }
                    }
                    else if (item is FileInfo file && !IsNewerThan(file, cutoffUtc))
                    {
                        total += SafeDelete.SizeOnDisk(file);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                blocked = true;
            }
            catch (IOException)
            {
                // The folder changed while it was read.
            }
        }

        return new FolderSize(total, blocked);
    }

    // Cleans one file that has a fixed place, such as the full Windows memory dump.
    private static void CleanFile(string path, CleanTally tally)
    {
        try
        {
            if (Path.GetDirectoryName(path) is not string folder)
            {
                return;
            }

            if (SafeDelete.IsRedirected(folder))
            {
                tally.Skip(path, RedirectedReason);
                return;
            }

            if (tally.IsNeededAtRestart(path))
            {
                tally.Skip(path, RestartReason);
                return;
            }

            if (SafeDelete.ResolveFolder(folder) is string finalRoot && SafeDelete.TryDelete(path, finalRoot, out long freed))
            {
                tally.Freed += freed;
                tally.Deleted++;
            }
        }
        catch (UnauthorizedAccessException)
        {
            tally.Block(path);
        }
        catch (IOException)
        {
            tally.Skip(path, InUseReason);
        }
    }

    public static (long bytesFreed, int filesDeleted, int filesSkipped, List<SkippedCleanupItem> skippedItems, int blocked) CleanDirectoryContents(string rootDir, DateTime? cutoffUtc, CancellationToken cancellationToken)
    {
        var tally = new CleanTally { NeededAtRestart = ReadRestartList() };
        CleanInto(tally, rootDir, cutoffUtc, cancellationToken);
        return (tally.Freed, tally.Deleted, tally.Skipped, tally.SkippedItems, tally.Blocked);
    }

    // The tally is filled as files are deleted, so it stays correct when the cleanup is cancelled.
    private static void CleanInto(CleanTally tally, string rootDir, DateTime? cutoffUtc, CancellationToken cancellationToken)
    {
        FileAttributes rootAttributes;
        try
        {
            rootAttributes = File.GetAttributes(rootDir);
        }
        catch (UnauthorizedAccessException)
        {
            tally.Block(rootDir);
            return;
        }
        catch (IOException)
        {
            return;
        }

        if ((rootAttributes & FileAttributes.Directory) == 0)
        {
            CleanFile(rootDir, tally);
            return;
        }

        if ((rootAttributes & FileAttributes.ReparsePoint) != 0)
        {
            return;
        }

        if (SafeDelete.IsRedirected(rootDir))
        {
            tally.Skip(rootDir, RedirectedReason);
            return;
        }

        if (SafeDelete.ResolveFolder(rootDir) is not { } finalRoot)
        {
            tally.Block(rootDir);
            return;
        }

        var walk = new Stack<(string path, int depth)>();
        var dirsToRemove = new Stack<string>();
        walk.Push((rootDir, 0));

        while (walk.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (current, depth) = walk.Pop();
            if (depth > 32 || IsReparsePoint(current))
            {
                continue;
            }

            try
            {
                foreach (string file in Directory.EnumerateFiles(current, "*", StrictEnumOpts))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        FileAttributes attrs = File.GetAttributes(file);
                        if ((attrs & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        var info = new FileInfo(file);
                        if (IsNewerThan(info, cutoffUtc))
                        {
                            continue;
                        }

                        if (tally.IsNeededAtRestart(file))
                        {
                            tally.Skip(file, RestartReason);
                            continue;
                        }

                        if (SafeDelete.TryDelete(file, finalRoot, out long freed))
                        {
                            tally.Freed += freed;
                            tally.Deleted++;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        tally.Skip(file, "Access denied or locked");
                    }
                    catch (IOException)
                    {
                        tally.Skip(file, InUseReason);
                    }
                    catch
                    {
                        tally.Skip(file, "Delete failed");
                    }
                }

                foreach (string sub in Directory.EnumerateDirectories(current, "*", StrictEnumOpts))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (IsReparsePoint(sub) || sub.Equals(UnpackedAppFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    walk.Push((sub, depth + 1));

                    // Read the age now: deleting files inside changes the folder's modified time.
                    if (!IsNewerThan(new DirectoryInfo(sub), cutoffUtc))
                    {
                        dirsToRemove.Push(sub);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (UnauthorizedAccessException)
            {
                tally.Block(current);
            }
            catch
            {
                tally.Skip(current, "Directory could not be enumerated");
            }
        }

        while (dirsToRemove.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string sub = dirsToRemove.Pop();
            if (tally.IsNeededAtRestart(sub))
            {
                continue;
            }

            try
            {
                SafeDelete.TryDelete(sub, finalRoot);
            }
            catch
            {
                // Leave non-empty or locked subdirectories intact.
            }
        }
    }

    public static Task<ScanReport> ScanAsync(CleanupOptions opts, IProgress<(int pct, string msg)>? progress = null, CancellationToken cancellationToken = default)
    {
        return Task.Run(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report((5, "Checking running user & startup apps..."));
            List<string> runningApps = [];
            if (opts.KillBackgroundApps)
            {
                UserAppList apps = ProcessManager.GetUserApps();
                runningApps = [.. apps.Open, .. apps.Background];
            }

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report((10, "Finding the folders to measure..."));
            List<(ScanGroup group, CleanTarget target)> jobs = [];
            void Add(ScanGroup group, IEnumerable<CleanTarget> targets) => jobs.AddRange(targets.Select(target => (group, target)));

            if (opts.CleanNormalTemp)
            {
                Add(ScanGroup.Temp, GetTempTargets(opts, GetUserTempAge(appsClosed: opts.KillBackgroundApps)));
            }

            if (opts.CleanBrowsers && !opts.SkipUserFolders)
            {
                Add(ScanGroup.Browser, ToTargets(GetBrowserCacheFolders(opts.Browsers)));
            }

            if (opts.CleanAppCaches && !opts.SkipUserFolders)
            {
                Add(ScanGroup.App, ToTargets(UniqueFolders(FindAppCaches(opts, appsWillClose: opts.KillBackgroundApps, cancellationToken).Folders)));
            }

            if (opts.CleanDetailedSystem)
            {
                Add(ScanGroup.System, ToTargets(GetSystemCacheFolders(opts)));
            }

            if (opts.CleanProtectedCaches)
            {
                Add(ScanGroup.ProtectedCache, ToTargets(GetProtectedCacheFolders()));
            }

            if (opts.CleanShaderAndThumbnails && !opts.SkipUserFolders)
            {
                Add(ScanGroup.Shader, ToTargets(GetShaderAndThumbFolders()));
            }

#if !STORE_EDITION
            if (opts.CleanUpdateLeftovers)
            {
                Add(ScanGroup.UpdateLogs, GetUpdateLogTargets());
            }
#endif

            Task<long?> deliverySize = DeliveryOptimizationCache.IsSelected(opts)
                ? DeliveryOptimizationCache.GetSizeAsync(cancellationToken)
                : Task.FromResult<long?>(0);
            Task<long> recycleSize = opts.EmptyRecycleBin && !opts.SkipUserFolders
                ? Task.Run(() => RecycleBin.GetSize(opts.KeptRecycleBins), cancellationToken)
                : Task.FromResult(0L);

            var sizes = new FolderSize[jobs.Count];
            int measured = 0;
            Lock progressLock = new();
            var parallel = new ParallelOptions
            {
                CancellationToken = cancellationToken,
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8)
            };

            // One folder at a time per worker, because a few folders are much larger than the rest.
            Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, jobs.Count), EnumerablePartitionerOptions.NoBuffering), parallel, index =>
            {
                CleanTarget target = jobs[index].target;
                sizes[index] = MeasureFolder(target.Path, target.CutoffUtc, cancellationToken);
                lock (progressLock)
                {
                    measured++;
                    progress?.Report((15 + (80 * measured / jobs.Count), $"Measured {measured} of {jobs.Count} folders..."));
                }
            });

            long? delivery = await deliverySize.ConfigureAwait(false);
            long recycle = await recycleSize.ConfigureAwait(false);

            long Total(ScanGroup group) => jobs.Select((job, index) => job.group == group ? sizes[index].Bytes : 0).Sum();
            // What Windows keeps even from an Administrator cannot be cleaned, so the size is not missing anything.
            bool isAdministrator = SystemTelemetry.IsAdministrator();
            bool IsBlocked(ScanGroup group) =>
                !isAdministrator && jobs.Select((job, index) => job.group == group && sizes[index].Blocked).Any(blocked => blocked);

            progress?.Report((100, "Scan complete."));
            return new ScanReport(
                Total(ScanGroup.Temp),
                Total(ScanGroup.Browser),
                Total(ScanGroup.System),
                Total(ScanGroup.Shader),
                runningApps,
                Total(ScanGroup.App),
                recycle,
                NormalTempBlocked: IsBlocked(ScanGroup.Temp),
                DetailedSystemBlocked: IsBlocked(ScanGroup.System),
                UpdateLogBytes: Total(ScanGroup.UpdateLogs),
                ProtectedCacheBytes: Total(ScanGroup.ProtectedCache) + (delivery ?? 0),
                ProtectedCacheBlocked: IsBlocked(ScanGroup.ProtectedCache) || delivery is null);
        }, cancellationToken);
    }

    public static async Task<CleanReport> ExecuteCleanAsync(CleanupOptions opts, IProgress<(int pct, string msg)>? progress = null, long estimatedBytes = 0, Func<IReadOnlyList<string>, Task<bool>>? confirmForceClose = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var timer = Stopwatch.StartNew();
        var operations = new List<CleanupOperationResult>();

        int appsClosed = 0;
        var appsNotClosed = new List<string>();
        long totalFreed = 0;
        int totalFiles = 0;
        int totalSkipped = 0;
        int totalBlocked = 0;
        var skippedItems = new List<SkippedCleanupItem>();
        bool dnsFlushed = false;
        int dnsAttempts = 0;
        bool recycleEmptied = false;
        MemoryCleanResult? memRes = null;
        long freeBefore = SystemTelemetry.Capture().FreeDiskBytes;
        bool needsAdministrator = false;

        CleanReport BuildReport() => new(
            totalFreed,
            totalFiles,
            totalSkipped,
            appsClosed,
            appsNotClosed,
            [.. skippedItems.Take(100)],
            dnsFlushed,
            dnsAttempts,
            recycleEmptied,
            memRes,
            estimatedBytes,
            timer.Elapsed,
            operations,
            freeBefore,
            SystemTelemetry.Capture().FreeDiskBytes,
            needsAdministrator,
            totalBlocked);

        void AddAppsResult(ProcessCloseReport closeReport, TimeSpan duration, string note)
        {
            appsClosed = closeReport.Closed.Count;
            appsNotClosed.AddRange(closeReport.NotClosed);
            operations.Add(new CleanupOperationResult(
                "Background Applications",
                appsNotClosed.Count == 0 && note.Length == 0 ? "Completed" : "Partial",
                $"{DescribeApps(closeReport.Closed)} closed; {DescribeApps(appsNotClosed)} still running{note}",
                duration));
        }

        try
        {
            if (opts.KillBackgroundApps)
            {
                var appTimer = Stopwatch.StartNew();
                progress?.Report((15, "Closing open and background apps..."));
                try
                {
                    ProcessCloseReport closeReport = await ProcessManager.CloseUserAppsAsync(confirmForceClose, cancellationToken).ConfigureAwait(false);
                    AddAppsResult(closeReport, appTimer.Elapsed, "");
                }
                catch (AppCloseCancelledException ex)
                {
                    AddAppsResult(ex.PartialReport, appTimer.Elapsed, "; cancelled");
                    throw;
                }
            }

            // Asked again here, because an update can start while the question is open or while apps close.
            if (opts.TouchesWindowsUpdate && !AppRuntime.IsStoreEdition && SystemTelemetry.IsAdministrator() &&
                await CheckWindowsUpdateAsync(cancellationToken).ConfigureAwait(false))
            {
                opts = opts with { CleanProtectedCaches = false, CleanUpdateLeftovers = false, RemoveOldWindows = false };
                operations.Add(new CleanupOperationResult("Windows Update files", "Skipped", "Windows is installing updates", TimeSpan.Zero));
            }

            await Task.Run(() =>
            {
                void CleanGroup(string name, int percent, string message, IEnumerable<CleanTarget> targets, IReadOnlyList<SkippedCleanupItem>? leftAlone = null, string note = "", Stopwatch? timer = null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Stopwatch operationTimer = timer ?? Stopwatch.StartNew();
                    var tally = new CleanTally { NeededAtRestart = ReadRestartList() };
                    bool finished = false;
                    progress?.Report((percent, message));
                    try
                    {
                        foreach (CleanTarget target in targets)
                        {
                            CleanInto(tally, target.Path, target.CutoffUtc, cancellationToken);
                        }

                        finished = true;
                    }
                    finally
                    {
                        if (finished && leftAlone is not null)
                        {
                            foreach (SkippedCleanupItem item in leftAlone)
                            {
                                tally.Skip(item.Path, item.Reason);
                            }
                        }

                        totalFreed += tally.Freed;
                        totalFiles += tally.Deleted;
                        totalSkipped += tally.Skipped;
                        totalBlocked += tally.Blocked;
                        skippedItems.AddRange(tally.SkippedItems);

                        string detail = $"{tally.Deleted} deleted; {tally.Skipped} skipped{note}";
                        if (tally.Blocked > 0)
                        {
                            needsAdministrator |= !SystemTelemetry.IsAdministrator();
                            detail += SystemTelemetry.IsAdministrator() ? $"; {tally.Blocked} protected by Windows" : $"; {tally.Blocked} need Administrator rights";
                        }

                        if (!finished)
                        {
                            detail += "; cancelled";
                        }

                        // An Administrator cannot do more about a folder that Windows keeps for itself.
                        bool complete = tally.Skipped == 0 && (tally.Blocked == 0 || SystemTelemetry.IsAdministrator());
                        string status = finished && complete ? "Succeeded" : "Partial";
                        operations.Add(new CleanupOperationResult(name, status, detail, operationTimer.Elapsed));
                    }
                }

                if (opts.CleanNormalTemp)
                {
                    TimeSpan userTempAge = GetUserTempAge(appsClosed: opts.KillBackgroundApps && appsNotClosed.Count == 0);
                    string kept = opts.SkipUserFolders
                        ? "; left your own temp folder alone"
                        : $"; kept your files from the last {userTempAge.TotalHours:0} h";
                    CleanGroup("Windows Temp", 35, "Cleaning %TEMP% & Windows\\Temp...", GetTempTargets(opts, userTempAge), note: kept);
                }

                if (opts.CleanBrowsers && !opts.SkipUserFolders)
                {
                    CleanGroup("Browser Cache", 55, "Cleaning all internet browser caches...", ToTargets(GetBrowserCacheFolders(opts.Browsers)));
                }

                if (opts.CleanAppCaches && !opts.SkipUserFolders)
                {
                    // Finding the caches takes longer than deleting them, so it counts as part of the step.
                    var timer = Stopwatch.StartNew();
                    AppCacheResult caches = FindAppCaches(opts, appsWillClose: false, cancellationToken);
                    CleanGroup("App Caches", 64, "Cleaning app and developer tool caches...", ToTargets(UniqueFolders(caches.Folders)), leftAlone: caches.LeftAlone, timer: timer);
                }

                if (opts.CleanDetailedSystem)
                {
                    CleanGroup("Error reports and crash dumps", 70, "Cleaning error reports and crash dumps...", ToTargets(GetSystemCacheFolders(opts)));
                }

                if (opts.CleanProtectedCaches)
                {
                    CleanGroup("Prefetch and Windows Update cache", 73, "Cleaning Prefetch and the Windows Update cache...", ToTargets(GetProtectedCacheFolders()));
                }

#if !STORE_EDITION
                if (opts.CleanUpdateLeftovers && SystemTelemetry.IsAdministrator())
                {
                    CleanGroup("Windows update logs", 76, "Cleaning old Windows update logs...", GetUpdateLogTargets());
                }

#endif
                if (opts.CleanShaderAndThumbnails && !opts.SkipUserFolders)
                {
                    CleanGroup("Shader Cache", 80, "Cleaning graphics shader caches...", ToTargets(GetShaderAndThumbFolders()));
                }
            }, cancellationToken).ConfigureAwait(false);

#if !STORE_EDITION
            async Task RunWindowsToolAsync(string name, string message, Func<Task<(string status, string detail, long freed)>> tool)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var toolTimer = Stopwatch.StartNew();
                progress?.Report((82, message));
                var (status, detail, freed) = SystemTelemetry.IsAdministrator()
                    ? await tool().ConfigureAwait(false)
                    : ("Skipped", "Needs Administrator", 0);
                totalFreed += freed;
                operations.Add(new CleanupOperationResult(name, status, detail, toolTimer.Elapsed));
            }

            if (opts.CleanUpdateLeftovers)
            {
                await RunWindowsToolAsync("Windows Update Cleanup", "Windows is removing replaced update files. This can take several minutes...",
                    WindowsUpdateLeftovers.RemoveReplacedFilesAsync).ConfigureAwait(false);
            }

            if (opts.RemoveOldWindows)
            {
                await RunWindowsToolAsync("Previous Windows installation(s)", "Windows is removing the previous Windows version...",
                    WindowsUpdateLeftovers.RemoveOldWindowsAsync).ConfigureAwait(false);
            }

#endif
            if (DeliveryOptimizationCache.IsSelected(opts))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var operationTimer = Stopwatch.StartNew();
                progress?.Report((84, "Clearing the Delivery Optimization cache..."));
                long? before = await DeliveryOptimizationCache.GetSizeAsync(cancellationToken).ConfigureAwait(false);
                string? error = await DeliveryOptimizationCache.DeleteAsync().ConfigureAwait(false);
                long? after = await DeliveryOptimizationCache.GetSizeAsync(CancellationToken.None).ConfigureAwait(false);
                (string status, string detail) = DeliveryOptimizationCache.Describe(error, before, after);
                if (error is null && before is long start && after is long end)
                {
                    totalFreed += Math.Max(0, start - end);
                }

                operations.Add(new CleanupOperationResult("Delivery Optimization", status, detail, operationTimer.Elapsed));
            }

            if (opts.FlushDns)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var operationTimer = Stopwatch.StartNew();
                progress?.Report((86, "Flushing Windows DNS resolver cache..."));
                int? entriesBefore = await CountDnsEntriesAsync(cancellationToken).ConfigureAwait(false);
                (bool accepted, dnsAttempts) = await FlushDnsCacheAsync(cancellationToken).ConfigureAwait(false);
                int? entriesAfter = await CountDnsEntriesAsync(cancellationToken).ConfigureAwait(false);
                (string status, string detail) = DescribeDnsFlush(accepted, entriesBefore, entriesAfter, SystemTelemetry.IsAdministrator());
                dnsFlushed = status == "Succeeded";
                operationTimer.Stop();
                operations.Add(new CleanupOperationResult(
                    "DNS Flush",
                    status,
                    detail,
                    operationTimer.Elapsed));
            }

            if (opts.EmptyRecycleBin && !opts.SkipUserFolders)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var operationTimer = Stopwatch.StartNew();
                progress?.Report((90, "Emptying Windows Recycle Bin..."));
                (recycleEmptied, long recycleBytes) = await Task.Run(() =>
                {
                    long size = RecycleBin.GetSize(opts.KeptRecycleBins);
                    return (RecycleBin.Empty(opts.KeptRecycleBins), size);
                }, cancellationToken).ConfigureAwait(false);
                if (recycleEmptied)
                {
                    totalFreed += recycleBytes;
                }

                operationTimer.Stop();
                (string status, string detail) = RecycleBin.Describe(recycleEmptied, opts.KeptRecycleBins);
                operations.Add(new CleanupOperationResult("Recycle Bin", status, detail, operationTimer.Elapsed));
            }

#if !STORE_EDITION
            if (opts.ResetPageFile)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pageTimer = Stopwatch.StartNew();
                var (pageStatus, pageDetail) = SystemTelemetry.IsAdministrator()
                    ? PageFileReset.Schedule()
                    : ("Skipped", "Needs Administrator");
                operations.Add(new CleanupOperationResult("Page file reset", pageStatus, pageDetail, pageTimer.Elapsed));
            }

#endif
            if (opts.RunStandbyMemoryCleaner || opts.QuickRamTrimOnly)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var operationTimer = Stopwatch.StartNew();
                bool wantKernelStandby = opts.RunStandbyMemoryCleaner && !AppRuntime.IsStoreEdition;
                progress?.Report((95, wantKernelStandby ? "Running Standby Memory Cleaner..." : "Trimming idle working sets..."));
                memRes = await NativeMemoryEngine.CleanMemoryAsync(includeStandbyPurge: wantKernelStandby, cancellationToken: cancellationToken).ConfigureAwait(false);
                operationTimer.Stop();
                string memStatus = (!wantKernelStandby || memRes.KernelStandbyPurged) ? "Succeeded" : "Partial";
                operations.Add(new CleanupOperationResult("Memory Cleanup", memStatus, memStatus == "Succeeded"
                    ? $"{memRes.ProcessesTrimmed} processes trimmed"
                    : $"{memRes.ProcessesTrimmed} processes trimmed; standby list not cleared"
                        + (SystemTelemetry.IsAdministrator() ? "" : ", needs Administrator"), operationTimer.Elapsed));
            }
        }
        catch (OperationCanceledException)
        {
            throw new CleanupCancelledException(BuildReport(), cancellationToken);
        }

        progress?.Report((100, "Optimization finished."));
        return BuildReport();
    }

    private static string DescribeApps(IReadOnlyList<string> names) =>
        names.Count == 0 ? "0" : $"{names.Count} ({string.Join(", ", names)})";

    private static async Task<(bool success, int attempts)> FlushDnsCacheAsync(CancellationToken cancellationToken)
    {
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool success = await Task.Run(FlushDnsCacheNative, cancellationToken).ConfigureAwait(false);
            if (success)
            {
                return (true, attempt);
            }

            if (attempt < 2)
            {
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }

        return (false, 2);
    }
}
