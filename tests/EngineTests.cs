using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using WinSmoothPro.Services;
using Xunit;

namespace WinSmoothPro.Tests;

public sealed class EngineTests
{
    // Runs on the reporting thread, so a test can cancel at an exact step.
    private sealed class OnProgress(Action<string> report) : IProgress<(int pct, string msg)>
    {
        public void Report((int pct, string msg) value) => report(value.msg);
    }

    // Stops the current user from listing a folder, and allows it again when disposed.
    private sealed class BlockedFolder : IDisposable
    {
        private readonly DirectoryInfo _folder;
        private readonly FileSystemAccessRule _rule;

        public BlockedFolder(string path)
        {
            _folder = new DirectoryInfo(path);
            using var identity = WindowsIdentity.GetCurrent();
            _rule = new FileSystemAccessRule(identity.User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
            DirectorySecurity security = _folder.GetAccessControl();
            security.AddAccessRule(_rule);
            _folder.SetAccessControl(security);
        }

        public void Dispose()
        {
            DirectorySecurity security = _folder.GetAccessControl();
            security.RemoveAccessRule(_rule);
            _folder.SetAccessControl(security);
        }
    }

    private static CleanupOptions BrowserOnly(string root, bool flushDns = false) =>
        new(false, false, true, false, false, flushDns, false, false, false, [new BrowserProfileInfo { BasePath = root }]);

    private static string AddCache(DirectoryInfo root, string profile, int bytes)
    {
        string cache = root.CreateSubdirectory(Path.Combine(profile, "Cache")).FullName;
        File.WriteAllBytes(Path.Combine(cache, "data.bin"), new byte[bytes]);
        return cache;
    }

    [Theory]
    [InlineData("msiexec", true)]
    [InlineData("VSCodeSetup-x64", true)]
    [InlineData("unins000", true)]
    [InlineData("TrustedInstaller", false)]
    [InlineData("notepad", false)]
    public void OnlyAppInstallersKeepRecentTempFiles(string process, bool isInstaller) =>
        Assert.Equal(isInstaller, ProcessManager.IsInstaller(process));

    [Fact]
    public void WindowsLibrariesAreLoadedFromSystem32Only()
    {
        var attribute = typeof(CleanupEngine).Assembly.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>();

        Assert.Equal(DllImportSearchPath.System32, attribute?.Paths);
    }

    [Theory]
    [InlineData(true, null, false)]
    [InlineData(true, 0, false)]
    [InlineData(false, null, false)]
    [InlineData(false, 0, false)]
    public void DnsFlushThatNeedsAdministratorIsSkipped(bool accepted, int? before, bool isAdministrator)
    {
        var (status, detail) = CleanupEngine.DescribeDnsFlush(accepted, before, before, isAdministrator);

        Assert.Equal("Skipped", status);
        Assert.Equal("Needs Administrator", detail);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RefusedDnsFlushIsAFailureWhenRightsAreNotTheReason(bool isAdministrator) =>
        Assert.Equal("Failed", CleanupEngine.DescribeDnsFlush(false, 5, 5, isAdministrator).status);

    [Fact]
    public void FolderThatCannotBeReadIsReportedAsBlocked()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(root.FullName, "open.bin"), [1, 2]);
            string closed = root.CreateSubdirectory("closed").FullName;
            File.WriteAllBytes(Path.Combine(closed, "hidden.bin"), [3, 4, 5]);
            var token = TestContext.Current.CancellationToken;

            Assert.Equal(new FolderSize(5, false), CleanupEngine.MeasureFolder(root.FullName, null, token));
            using (new BlockedFolder(closed))
            {
                Assert.Equal(new FolderSize(2, true), CleanupEngine.MeasureFolder(root.FullName, null, token));
                Assert.Equal(new FolderSize(0, true), CleanupEngine.MeasureFolder(closed, null, token));
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void MissingFolderIsEmptyAndNotBlocked()
    {
        string missing = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "gone");

        Assert.Equal(new FolderSize(0, false), CleanupEngine.MeasureFolder(missing, null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ABlockedFolderMakesAStepPartialOnlyWithoutAdministratorRights()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string cache = AddCache(root, "Default", 4);
            using (new BlockedFolder(cache))
            {
                CleanReport report = await CleanupEngine.ExecuteCleanAsync(BrowserOnly(root.FullName), cancellationToken: TestContext.Current.CancellationToken);

                CleanupOperationResult step = Assert.Single(report.Operations);
                // An Administrator cannot do more about such a folder; anyone else can, by restarting as one.
                bool isAdministrator = SystemTelemetry.IsAdministrator();
                Assert.Equal(isAdministrator ? "Succeeded" : "Partial", step.Status);
                Assert.Equal(
                    isAdministrator ? "0 deleted; 0 skipped; 1 protected by Windows" : "0 deleted; 0 skipped; 1 need Administrator rights",
                    step.Detail);
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task CancelledCleanupKeepsWhatWasAlreadyDone()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string cache = AddCache(root, "Default", 7);
            using var cancellation = new CancellationTokenSource();
            var progress = new OnProgress(message =>
            {
                if (message.Contains("DNS", StringComparison.Ordinal))
                {
                    cancellation.Cancel();
                }
            });

            var error = await Assert.ThrowsAsync<CleanupCancelledException>(() =>
                CleanupEngine.ExecuteCleanAsync(BrowserOnly(root.FullName, flushDns: true), progress, cancellationToken: cancellation.Token));

            Assert.Equal(7, error.PartialReport.TotalBytesFreed);
            Assert.Equal(1, error.PartialReport.FilesDeleted);
            Assert.Equal("Browser Cache", Assert.Single(error.PartialReport.Operations).Operation);
            Assert.False(File.Exists(Path.Combine(cache, "data.bin")));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task CleanupCancelledBeforeItStartsHasNoPartialResult()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var options = new CleanupOptions(false, false, false, false, false, true, false, false, false, []);

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CleanupEngine.ExecuteCleanAsync(options, cancellationToken: cancellation.Token));

        Assert.IsNotType<CleanupCancelledException>(error);
    }

    [Fact]
    public async Task ScanAddsUpManyFoldersAndCanBeCancelledWhileMeasuring()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            AddCache(root, "Default", 1);
            for (int profile = 1; profile <= 30; profile++)
            {
                AddCache(root, $"Profile {profile}", profile + 1);
            }

            ScanReport report = await CleanupEngine.ScanAsync(BrowserOnly(root.FullName), cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(Enumerable.Range(1, 31).Sum(), report.BrowserCacheBytes);
            Assert.Equal(report.BrowserCacheBytes, report.TotalBytes);

            using var cancellation = new CancellationTokenSource();
            var progress = new OnProgress(message =>
            {
                if (message.StartsWith("Measured", StringComparison.Ordinal))
                {
                    cancellation.Cancel();
                }
            });
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                CleanupEngine.ScanAsync(BrowserOnly(root.FullName), progress, cancellation.Token));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void FileThatIsOpenIsKeptAndAFileWithASecondNameFreesNothing()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string open = Path.Combine(root.FullName, "open.bin");
            File.WriteAllBytes(open, new byte[100]);
            string final = SafeDelete.ResolveFolder(root.FullName)!;

            using (new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                Assert.Throws<IOException>(() => SafeDelete.TryDelete(open, final, out _));
                Assert.True(File.Exists(open));
            }

            string other = Path.Combine(root.FullName, "other.bin");
            Assert.True(CreateHardLink(other, open, IntPtr.Zero));
            Assert.True(SafeDelete.TryDelete(other, final, out long freed));
            Assert.Equal(0, freed);
            Assert.True(SafeDelete.TryDelete(open, final, out freed));
            Assert.Equal(100, freed);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void FolderReachedThroughALinkIsNotCleaned()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string outside = root.CreateSubdirectory(Path.Combine("outside", "cache")).FullName;
            string keep = Path.Combine(outside, "keep.txt");
            File.WriteAllText(keep, "keep");
            string junction = Path.Combine(root.FullName, "link");
            using (var mklink = System.Diagnostics.Process.Start("cmd.exe", $"/c mklink /J \"{junction}\" \"{Path.Combine(root.FullName, "outside")}\""))
            {
                mklink.WaitForExit();
                Assert.Equal(0, mklink.ExitCode);
            }

            try
            {
                var result = CleanupEngine.CleanDirectoryContents(Path.Combine(junction, "cache"), null, CancellationToken.None);

                Assert.Equal(0, result.filesDeleted);
                Assert.True(File.Exists(keep));
                Assert.False(SafeDelete.IsRedirected(outside));
            }
            finally
            {
                Directory.Delete(junction);
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void RestartListIsReadAsPlainPaths() =>
        Assert.Equal(
            [@"C:\Temp\a.dll", @"C:\Windows\b.dll"],
            CleanupEngine.ParseRestartList([@"\??\C:\Temp\a.dll", "", @"!\??\C:\Windows\b.dll", @"*1\??\c:\temp\A.DLL"]).Order());

    [Fact]
    public void OnlyClosedUpdateLogsAreListed()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            foreach (string name in new[] { "CBS.log", "CbsPersist_1.log", "CbsPersist_2.cab", "CbsPersist_3.txt" })
            {
                File.WriteAllText(Path.Combine(root.FullName, name), "x");
            }

            Assert.Equal(["CbsPersist_1.log", "CbsPersist_2.cab"], CleanupEngine.GetOldUpdateLogs(root.FullName).Select(Path.GetFileName).Order());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void PageFileTaskRunsAsWindowsAndRemovesItself()
    {
        string xml = System.Xml.Linq.XDocument.Parse(PageFileReset.TaskXml()).ToString();

        Assert.Contains("S-1-5-18", xml, StringComparison.Ordinal);
        Assert.Contains("/d 0 /f", xml, StringComparison.Ordinal);
        Assert.Contains("/delete /tn", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void PageFileResetStaysOffUntilChosen()
    {
        var selection = new WinSmoothPro.ViewModels.CleanupSelectionViewModel { IsAdvancedMode = true };
        selection.SelectAll();
        Assert.False(selection.BuildOptions([]).ResetPageFile);

        selection.PageFile = true;
        Assert.True(selection.BuildOptions([]).ResetPageFile);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string name, string existing, IntPtr security);

    [Fact]
    public void RecycleBinSizeCountsInTheScanTotal()
    {
        var report = new ScanReport(1, 2, 3, 4, [], 5, 6);

        Assert.Equal(21, report.TotalBytes);
        Assert.True(RecycleBin.GetSize([]) >= 0);
    }

    [Fact]
    public void RecycleBinThatHoldsMovedLeftoversIsNotEmptied()
    {
        Assert.Equal([@"D:\"], RecycleBin.DrivesToEmpty([@"C:\", @"D:\"], [@"c:\"]));
        Assert.Equal(("Succeeded", "Recycle Bin emptied"), RecycleBin.Describe(true, []));
        Assert.Equal(("Failed", "Recycle Bin could not be emptied"), RecycleBin.Describe(false, [@"C:\"]));
        Assert.Equal(("Skipped", @"Kept on C:\ because it holds the leftovers you moved"), RecycleBin.Describe(true, [@"C:\"]));
    }

    [Fact]
    public void ReadOnlyFileIsDeleted()
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory();
        var file = new FileInfo(Path.Combine(root.FullName, "old.log"));
        try
        {
            File.WriteAllText(file.FullName, "x");
            file.IsReadOnly = true;

            Assert.True(SafeDelete.TryDelete(file.FullName, SafeDelete.ResolveFolder(root.FullName)!));
            Assert.False(File.Exists(file.FullName));
        }
        finally
        {
            if (File.Exists(file.FullName))
            {
                file.IsReadOnly = false;
            }

            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void FileThatMayBeDeletedButNotChangedIsDeleted()
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory();
        using WindowsIdentity me = WindowsIdentity.GetCurrent();
        DirectorySecurity before = root.GetAccessControl();
        try
        {
            var file = new FileInfo(Path.Combine(root.FullName, "update.etl"));
            File.WriteAllBytes(file.FullName, new byte[100]);
            string final = SafeDelete.ResolveFolder(root.FullName)!;

            // The rights Windows gives administrators on its own update logs.
            var fileRights = new FileSecurity();
            fileRights.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            fileRights.AddAccessRule(new FileSystemAccessRule(me.User!, FileSystemRights.ReadAndExecute | FileSystemRights.Delete, AccessControlType.Allow));
            file.SetAccessControl(fileRights);
            var folderRights = new DirectorySecurity();
            folderRights.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            folderRights.AddAccessRule(new FileSystemAccessRule(me.User!, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            root.SetAccessControl(folderRights);

            Assert.True(SafeDelete.TryDelete(file.FullName, final, out long freed));
            Assert.Equal(100, freed);
            Assert.False(File.Exists(file.FullName));
        }
        finally
        {
            root.SetAccessControl(before);
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void AnotherAccountsFoldersAreLeftOut()
    {
        var options = new CleanupOptions(false, true, false, true, false, false, false, false, false, [], SkipUserFolders: true);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + Path.DirectorySeparatorChar;
        string userTemp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());

        var temp = CleanupEngine.GetTempFolders(options).ToList();
        var system = CleanupEngine.GetSystemCacheFolders(options).ToList();

        Assert.Contains(temp, folder => folder.EndsWith(@"Windows\Temp", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(userTemp, temp, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(system, folder => folder.EndsWith(@"Windows\WER\ReportArchive", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(system, folder => folder.StartsWith(profile, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(userTemp, CleanupEngine.GetTempFolders(options with { SkipUserFolders = false }), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AnotherAccountsCachesAreNotMeasuredOrCleaned()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string cache = AddCache(root, "Default", 3);
            var token = TestContext.Current.CancellationToken;
            CleanupOptions options = BrowserOnly(root.FullName) with { SkipUserFolders = true };

            // Scanning changes nothing, so every per-account option can be on here.
            ScanReport scan = await CleanupEngine.ScanAsync(
                options with { CleanShaderAndThumbnails = true, CleanAppCaches = true, EmptyRecycleBin = true },
                cancellationToken: token);
            CleanReport report = await CleanupEngine.ExecuteCleanAsync(options, cancellationToken: token);

            Assert.Equal(0, scan.TotalBytes);
            Assert.Empty(report.Operations);
            Assert.True(File.Exists(Path.Combine(cache, "data.bin")));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void DeliveryOptimizationIsPartOfTheProtectedCachesOnly()
    {
        var options = new CleanupOptions(false, false, false, true, false, false, false, false, false, []);

        Assert.False(DeliveryOptimizationCache.IsSelected(options));
    }

    [Theory]
    [InlineData(null, 3072L, 1024L, "Succeeded", "2 KB removed, 1 KB left")]
    [InlineData(null, null, 1024L, "Succeeded", "cleared, but the size could not be read")]
    [InlineData("Access denied", 3072L, 3072L, "Failed", "Access denied")]
    public void DeliveryOptimizationResultComesFromWhatWindowsReports(string? error, long? before, long? after, string status, string detail) =>
        Assert.Equal((status, detail), DeliveryOptimizationCache.Describe(error, before, after));
}
