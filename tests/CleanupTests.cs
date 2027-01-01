using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using WinSmoothPro.Services;
using WinSmoothPro.ViewModels;
using Xunit;

namespace WinSmoothPro.Tests;

public sealed class CleanupTests
{
    private static readonly CleanupOptions NothingSelected =
        new(false, false, false, false, false, false, false, false, false, []);

    private static CleanReport Report(long freed = 0, int deleted = 0, int skipped = 0, params CleanupOperationResult[] operations) =>
        new(freed, deleted, skipped, 0, [], [], false, 0, false, null, 0, TimeSpan.FromSeconds(1), operations);

    [Fact]
    public void QuickStandbySummaryReportsKernelPurge()
    {
        var summary = QuickStandbySummary.From(new MemoryCleanResult(12, true, 1024, 70, 60, 2048, 3072), isStoreEdition: false, canElevate: false);

        Assert.Equal("1 KB", summary.Title);
        Assert.Equal("of memory freed. App memory was trimmed and the Windows standby list cleared.", summary.Description);
        Assert.Contains(new ResultRow("Processes trimmed", "12"), summary.Rows);
        Assert.Contains(new ResultRow("Memory in use", "70% -> 60%"), summary.Rows);
        Assert.Contains("12 processes trimmed", summary.LogMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false, "of memory freed by trimming app memory.")]
    [InlineData(false, true, "of memory freed by trimming app memory. Clearing the Windows standby list needs Administrator.")]
    [InlineData(false, false, "of memory freed by trimming app memory. The Windows standby list was not cleared.")]
    public void QuickStandbySummaryWithoutKernelPurgeSaysWhy(bool isStoreEdition, bool canElevate, string expected)
    {
        var summary = QuickStandbySummary.From(new MemoryCleanResult(1, false, 0, 50, 50, 0, 0), isStoreEdition, canElevate);

        Assert.Equal(expected, summary.Description);
    }

    [Fact]
    public void ScanSummaryListsOnlyTheSelectedItems()
    {
        var options = NothingSelected with { KillBackgroundApps = true, CleanNormalTemp = true };

        var summary = ScanSummary.From(new ScanReport(1024, 0, 0, 0, ["Editor", "Browser"]), options);

        Assert.Equal("1 KB", summary.Title);
        Assert.Equal([new ResultRow("Windows temporary files", "1 KB"), new ResultRow("Apps to close", "2")], summary.Rows);
        Assert.Equal("Scan finished: 1 KB can be freed.", summary.LogMessage);
    }

    [Fact]
    public void ScanCountsOldUpdateLogsAndSaysThatMoreCanBeFreed()
    {
        var options = NothingSelected with { CleanUpdateLeftovers = true };
        var scan = new ScanReport(0, 0, 0, 0, [], UpdateLogBytes: 2048);

        var summary = ScanSummary.From(scan, options);
        Assert.Equal("2 KB", summary.Title);
        Assert.StartsWith("or more can be freed.", summary.Description, StringComparison.Ordinal);
        Assert.Equal([new ResultRow("Old Windows update logs", "2 KB")], summary.Rows);
        Assert.Equal("Scan finished: 2 KB or more can be freed.", summary.LogMessage);

        var sizes = new ScanSizes();
        sizes.Show(scan, options, canElevate: false);
        Assert.Equal(new ItemSize("At least 2 KB"), sizes.UpdateLogs);
        Assert.Equal(new ItemSize("At least 2 KB"), sizes.System);
        Assert.Equal("At least 2 KB", Assert.Single(Dialogs.Clean(options, sizes).Items!).Value);

        sizes.Show(scan with { UpdateLogBytes = 0 }, options, canElevate: false);
        Assert.Equal(new ItemSize("Size unknown"), sizes.UpdateLogs);

        sizes.Show(scan, NothingSelected, canElevate: false);
        Assert.Equal(new ItemSize("Off"), sizes.UpdateLogs);
    }

    [Fact]
    public void PrefetchAndUpdateCacheHaveTheirOwnSize()
    {
        var options = NothingSelected with { CleanDetailedSystem = true, CleanProtectedCaches = true };
        var scan = new ScanReport(0, 0, 1024, 0, [], ProtectedCacheBytes: 2048);

        Assert.Equal(3072, scan.TotalBytes);
        Assert.Contains(new ResultRow("Prefetch and Windows Update cache", "2 KB"), ScanSummary.From(scan, options).Rows);

        var sizes = new ScanSizes();
        sizes.Show(scan, options, canElevate: false);
        Assert.Equal(new ItemSize("1 KB"), sizes.Detailed);
        Assert.Equal(new ItemSize("2 KB"), sizes.ProtectedCache);
    }

    [Theory]
    [InlineData(0, "Cleanup finished")]
    [InlineData(3, "Cleanup finished with warnings")]
    public void CleanSummaryTitleDependsOnSkippedFiles(int skipped, string expected)
    {
        var summary = CleanSummary.From(Report(1024, 5, skipped));

        Assert.Equal(expected, summary.Title);
        Assert.Contains(new ResultRow("Space freed", "1 KB"), summary.Rows);
        Assert.Contains(new ResultRow("Files deleted", "5"), summary.Rows);
        Assert.DoesNotContain(summary.Rows, row => row.Name == "Memory freed");
    }

    [Fact]
    public void CleanSummarySaysWhenAStepWasNotDone()
    {
        var step = new CleanupOperationResult("Recycle Bin", "Failed", "Recycle Bin could not be emptied", TimeSpan.Zero);

        var summary = CleanSummary.From(Report(operations: step));

        Assert.Equal("Some steps were not completed. See the list below.", summary.Description);
        Assert.Contains(new ResultRow("Recycle Bin: Recycle Bin could not be emptied", "Failed"), summary.Rows);
        Assert.DoesNotContain(summary.Rows, row => row.Name == "Scan estimate");
    }

    [Fact]
    public void CleanSummaryNamesWhatWasSkipped()
    {
        var dns = new CleanupOperationResult("DNS Flush", "Skipped", "Needs Administrator", TimeSpan.Zero);

        Assert.Equal("Not done: DNS Flush (Needs Administrator).", CleanSummary.From(Report(operations: dns)).Description);
    }

    [Fact]
    public void CleanDialogListsTheRecycleBinRightAfterClosingApps()
    {
        var options = NothingSelected with { KillBackgroundApps = true, CleanNormalTemp = true, EmptyRecycleBin = true };

        DialogSpec dialog = Dialogs.Clean(options, new ScanSizes());

        Assert.Equal(["Save your work first", "Recycle Bin", "Windows temporary files"], dialog.Items!.Select(item => item.Title));
        Assert.Equal("Close apps and clean", dialog.Primary);
        Assert.Equal("Cancel", dialog.Secondary);
    }

    [Fact]
    public void MovedLeftoversAreLoggedAndTheirRecycleBinIsKept()
    {
        var viewModel = new MainViewModel(new WindowStandIn { MovedLeftovers = [@"C:\Data\Old app", @"c:\Data\Other", @"D:\Old"] });

        viewModel.ShowLeftoversCommand.Execute(null);

        Assert.Contains(@"Moved to the Recycle Bin: C:\Data\Old app", viewModel.Log.Text, StringComparison.Ordinal);
        viewModel.Selection.IsAdvancedMode = true;
        viewModel.Selection.RecycleBin = true;
        CleanupOptions options = viewModel.Selection.BuildOptions([]);
        Assert.Equal([@"C:\", @"D:\"], options.KeptRecycleBins);

        DialogItem bin = Dialogs.Clean(options, new ScanSizes()).Items!.Single(item => item.Title == "Recycle Bin");
        Assert.StartsWith(@"Kept on C:\, D:\", bin.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void CleanDialogSetsApartWhatCannotComeBack()
    {
        var options = NothingSelected with { KillBackgroundApps = true, CleanNormalTemp = true, CleanBrowsers = true, EmptyRecycleBin = true, RemoveOldWindows = true };

        IReadOnlyList<DialogItem> items = Dialogs.Clean(options, new ScanSizes()).Items!;

        Assert.Equal(["", "Deleted for good", "", "Also cleaned", ""], items.Select(item => item.Heading));
        Assert.Equal(["Recycle Bin", "Previous Windows installation(s)"], items.Where(item => item.IsWarning).Select(item => item.Title));
    }

    [Fact]
    public void CleanDialogHasNoGroupsWhenNothingIsLostForGood()
    {
        var options = NothingSelected with { KillBackgroundApps = true, CleanNormalTemp = true };

        Assert.All(Dialogs.Clean(options, new ScanSizes()).Items!, item => Assert.True(item.Heading.Length == 0 && !item.IsWarning));
    }

    [Fact]
    public void ForceCloseDialogDefaultsToStopping()
    {
        DialogSpec dialog = Dialogs.AppsStillOpen(["Editor"]);

        Assert.Equal("1 app is still open", dialog.Title);
        Assert.Equal("Stop the cleanup", dialog.Secondary);
        Assert.True(dialog.PreferSecondary);
    }

    [Theory]
    [InlineData("segmdl2.ttf")]
    [InlineData("SegoeIcons.ttf")]
    public void DialogIconsExistInTheWindowsIconFonts(string file)
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), file);
        Assert.SkipUnless(File.Exists(path), $"{file} is not installed.");
        var font = new System.Windows.Media.GlyphTypeface(new Uri(path));
        var options = new CleanupOptions(true, true, true, true, true, true, true, true, false, [], true, true, true, true, true);

        DialogSpec clean = Dialogs.Clean(options, new ScanSizes());

        Assert.Equal(13, clean.Items!.Count);
        Assert.All(clean.Items, item => Assert.True(font.CharacterToGlyphMap.ContainsKey(item.Icon[0]), item.Title));
    }

    [Fact]
    public void ScanSizesNeverShowABlockedFolderAsTheFullSize()
    {
        var options = NothingSelected with { CleanNormalTemp = true, CleanDetailedSystem = true };
        var scan = new ScanReport(2048, 0, 0, 0, [], NormalTempBlocked: true, DetailedSystemBlocked: true);
        var sizes = new ScanSizes();

        sizes.Show(scan, options, canElevate: true);

        Assert.Equal(new ItemSize("At least 2 KB"), sizes.Temp);
        Assert.Equal(new ItemSize("Needs Administrator", NeedsAdministrator: true), sizes.Detailed);
        Assert.Equal(new ItemSize("Off"), sizes.Browser);
        Assert.Equal(new ItemSize("Off"), sizes.RecycleBin);
        Assert.Equal(ItemSize.None, sizes.Apps);

        sizes.Show(scan, options, canElevate: false);
        Assert.Equal(new ItemSize("Protected by Windows"), sizes.Detailed);

        sizes.Clear();
        Assert.True(sizes.IsNotReady);
        Assert.Equal(ItemSize.None, sizes.Temp);
    }

    [Fact]
    public void RestartArgumentsKeepTheModeAndSwitches()
    {
        var state = new RestartState("S-1-5-21-1-2-3-1001", true, CleanupSwitches.KillApps | CleanupSwitches.RecycleBin);

        Assert.Equal(state, RestartState.Parse(state.ToArguments()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("--restart S-1-5-18 advanced")]
    [InlineData("--other S-1-5-18 advanced 1")]
    [InlineData("--restart BA advanced 1")]
    [InlineData("--restart S-1-x advanced 1")]
    [InlineData("--restart S-1-5-18 expert 1")]
    [InlineData("--restart S-1-5-18 advanced -1")]
    [InlineData("--restart S-1-5-18 advanced 32768")]
    [InlineData("--restart S-1-5-18 advanced KillApps")]
    [InlineData("--restart S-1-5-18 advanced 1 extra")]
    public void RestartArgumentsThatTheAppDidNotWriteAreIgnored(string line) =>
        Assert.Null(RestartState.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    [Fact]
    public void RestoreKeepsProtectedCachesOffWithoutAdministratorRights()
    {
        var selection = new CleanupSelectionViewModel { IsProtectedCachesAllowed = false };

        selection.Restore(true, CleanupSwitches.All);

        Assert.True(selection.IsAdvancedMode);
        Assert.Equal(CleanupSwitches.All & ~(CleanupSwitches.ProtectedCaches | CleanupSwitches.PageFile | CleanupSwitches.UpdateLeftovers | CleanupSwitches.OldWindows), selection.SwitchesOn);
    }

    [Fact]
    public void RestoreForTheSameAccountBringsBackEverySwitch()
    {
        var window = new WindowStandIn();
        var viewModel = new MainViewModel(window);
        var on = CleanupSwitches.Browsers | CleanupSwitches.RecycleBin;

        viewModel.Restore(new RestartState("S-1-5-21-1-2-3-1001", true, on), "S-1-5-21-1-2-3-1001");

        Assert.True(viewModel.Selection.IsAdvancedMode);
        Assert.Equal(on, viewModel.Selection.SwitchesOn);
        Assert.Empty(window.Warnings);
    }

    [Fact]
    public void RestoreForAnotherAccountSwitchesOffTheItemsOfThatAccount()
    {
        var window = new WindowStandIn();
        var viewModel = new MainViewModel(window);
        var personal = CleanupSwitches.KillApps | CleanupSwitches.Browsers | CleanupSwitches.AppCaches |
            CleanupSwitches.ShaderThumb | CleanupSwitches.RecycleBin;

        viewModel.Restore(new RestartState("S-1-5-21-1-2-3-1001", true, CleanupSwitches.All), "S-1-5-21-1-2-3-500");

        Assert.Equal((CleanupSwitches)0, viewModel.Selection.SwitchesOn & personal);
        Assert.Single(window.Warnings);
        Assert.Equal("Running as another account", viewModel.Preview.Title);
        Assert.Equal("Off, because the app runs as another account.", viewModel.BrowsersText);

        viewModel.SelectAllCommand.Execute(null);
        Assert.Equal((CleanupSwitches)0, viewModel.Selection.SwitchesOn & personal);
        viewModel.ResetDefaultsCommand.Execute(null);
        Assert.Equal((CleanupSwitches)0, viewModel.Selection.SwitchesOn & personal);

        CleanupOptions options = viewModel.Selection.BuildOptions([]);
        Assert.False(options.KillBackgroundApps || options.CleanBrowsers || options.CleanAppCaches ||
            options.CleanShaderAndThumbnails || options.EmptyRecycleBin);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangingASwitchOrTheModeDropsTheScanResult(bool changeMode)
    {
        var viewModel = new MainViewModel(new WindowStandIn());
        viewModel.Selection.ClearAll(); // Leaves only the DNS option, which has no files to measure.
        await viewModel.ScanCommand.ExecuteAsync(null);
        Assert.True(viewModel.Sizes.IsReady);

        if (changeMode)
        {
            viewModel.ShowAdvancedCommand.Execute(null);
        }
        else
        {
            viewModel.Selection.QuickRam = true;
        }

        Assert.True(viewModel.Sizes.IsNotReady);
        Assert.Equal("Selection changed", viewModel.Preview.Title);
        Assert.Equal(PreviewViewModel.FirstSteps, viewModel.Preview.Rows);
    }

    [Fact]
    public void ChoosingStandardOrAdvancedSwitchesTheMode()
    {
        var selection = new CleanupSelectionViewModel { IsStandardMode = false };
        Assert.False(selection.IsAdvancedMode);

        selection.IsAdvancedMode = true;
        Assert.False(selection.IsStandardMode);

        selection.IsStandardMode = true;
        Assert.False(selection.IsAdvancedMode);
    }

    [Fact]
    public void ACancelledCleanupShowsWhatWasAlreadyDone()
    {
        var viewModel = new MainViewModel(new WindowStandIn());
        var step = new CleanupOperationResult("Windows Temp", "Succeeded", "4 deleted; 0 skipped", TimeSpan.Zero);

        viewModel.ShowCancelledCleanup(new CleanupCancelledException(Report(2048, 4, 0, step), new CancellationToken(true)));

        Assert.Equal("Cleanup stopped", viewModel.Preview.Title);
        Assert.Contains(new ResultRow("Space freed", "2 KB"), viewModel.Preview.Rows);
        Assert.Contains(new ResultRow("Windows Temp: 4 deleted; 0 skipped", "Succeeded"), viewModel.Preview.Rows);
        Assert.Contains("Windows Temp: Succeeded", viewModel.Log.Text, StringComparison.Ordinal);
    }

    private static (byte[] Manifest, string Signature, string PublicKey) SignedUpdate(string version, string fileName)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string hash = new('a', 64);
        byte[] manifest = Encoding.UTF8.GetBytes(
            $$$$"""{"version":"{{{{version}}}}","files":{"lite":{"name":"{{{{fileName}}}}","sha256":"{{{{hash}}}}","size":10}}}""");
        string signature = Convert.ToBase64String(key.SignData(manifest, HashAlgorithmName.SHA256));
        return (manifest, signature, key.ExportSubjectPublicKeyInfoPem());
    }

    [Fact]
    public void UpdateManifestOffersOnlyNewerSignedVersions()
    {
        var signed = SignedUpdate("1.3.0", "WinSmoothPro-v1.3.0-win-x64-lite.exe");

        UpdateInfo? update = UpdateManifest.Read(signed.Manifest, signed.Signature, [signed.PublicKey], "lite", new Version(1, 2, 2));

        Assert.Equal(new Version(1, 3, 0), update?.Version);
        Assert.Null(UpdateManifest.Read(signed.Manifest, signed.Signature, [signed.PublicKey], "lite", new Version(1, 3, 0)));
    }

    [Theory]
    [InlineData("WinSmooth-Lite.exe", true)]
    [InlineData("WinSmoothPro-v1.5.0-win-x64-lite.exe", true)]
    [InlineData("WinSmooth-Portable.exe", false)]
    public void UpdateManifestAcceptsShortAndLongNamesOfTheSameEdition(string fileName, bool accepted)
    {
        var signed = SignedUpdate("1.5.0", fileName);
        UpdateInfo? Read() => UpdateManifest.Read(signed.Manifest, signed.Signature, [signed.PublicKey], "lite", new Version(1, 4, 0));

        if (accepted)
        {
            Assert.Equal(fileName, Read()?.FileName);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => Read());
        }
    }

    [Fact]
    public void UpdateManifestRejectsChangedContentAndWrongFileName()
    {
        var signed = SignedUpdate("1.3.0", "WinSmoothPro-v1.3.0-win-x64-lite.exe");
        byte[] changed = [.. signed.Manifest, (byte)' '];
        var wrongName = SignedUpdate("1.3.0", "other.exe");

        Assert.Throws<CryptographicException>(() =>
            UpdateManifest.Read(changed, signed.Signature, [signed.PublicKey], "lite", new Version(1, 2, 2)));
        Assert.Throws<InvalidDataException>(() =>
            UpdateManifest.Read(wrongName.Manifest, wrongName.Signature, [wrongName.PublicKey], "lite", new Version(1, 2, 2)));
    }

    [Fact]
    public void UpdateManifestAcceptsEitherTrustedKey()
    {
        var current = SignedUpdate("1.5.0", "WinSmooth-Lite.exe");
        var spare = SignedUpdate("1.5.0", "WinSmooth-Lite.exe");
        string[] trusted = [current.PublicKey, spare.PublicKey];

        Assert.NotNull(UpdateManifest.Read(spare.Manifest, spare.Signature, trusted, "lite", new Version(1, 4, 0)));
        Assert.Throws<CryptographicException>(() =>
            UpdateManifest.Read(spare.Manifest, spare.Signature, [current.PublicKey], "lite", new Version(1, 4, 0)));
    }

    [Fact]
    public async Task UpdateReplacesFileOnlyWhenItMatches()
    {
        string folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string current = Path.Combine(folder, "app.exe");
            string next = Path.Combine(folder, "app.exe.new");
            File.WriteAllText(current, "old");
            File.WriteAllText(next, "new");
            var wrong = new UpdateInfo(new Version(1, 3, 0), "app.exe", new string('a', 64), 3);

            await Assert.ThrowsAsync<InvalidDataException>(() => UpdateService.VerifyFileAsync(wrong, next, TestContext.Current.CancellationToken));

            UpdateService.Replace(current, next);
            Assert.Equal("new", File.ReadAllText(current));
            Assert.Equal("old", File.ReadAllText(current + ".old"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void AppCacheLocatorFindsOnlyKnownCacheLayouts()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string app = root.CreateSubdirectory("Vendor/App").FullName;
            Directory.CreateDirectory(Path.Combine(app, "Code Cache"));
            Directory.CreateDirectory(Path.Combine(app, "Partitions", "web"));
            File.WriteAllText(Path.Combine(app, "Local State"), "{}");
            root.CreateSubdirectory("Chat/LocalCache");
            string browser = root.CreateSubdirectory("Browser/User Data").FullName;
            Directory.CreateDirectory(Path.Combine(browser, "Default"));
            File.WriteAllText(Path.Combine(browser, "Local State"), "{}");
            var excluded = new HashSet<string>([browser], StringComparer.OrdinalIgnoreCase);

            string found = Assert.Single(AppCacheLocator.FindChromiumFolders(root.FullName, 6, excluded, TestContext.Current.CancellationToken));
            var caches = AppCacheLocator.GetChromiumCaches(found, includeSiteData: false).ToList();

            Assert.Equal(app, found);
            Assert.Contains(Path.Combine(app, "Code Cache"), caches);
            Assert.Contains(Path.Combine(app, "Partitions", "web", "Cache"), caches);
            Assert.DoesNotContain(caches, folder => folder.Contains("Local Storage", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(caches, folder => folder.Contains("Service Worker", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void UvIndexIsCleanedBeforeItsPackages()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            foreach (string name in new[] { "archive-v0", "wheels-v5", "environments-v2" })
            {
                root.CreateSubdirectory(name);
            }

            var folders = AppCacheLocator.GetUvFolders(root.FullName);

            Assert.Equal(3, folders.Count);
            Assert.Equal("archive-v0", Path.GetFileName(folders[^1]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("Spotify", @"C:\Program Files\WindowsApps\Spotify_1\Spotify.exe", false, true)]
    [InlineData("WindowsTerminal", @"C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1\WindowsTerminal.exe", true, true)]
    [InlineData("WINWORD", @"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE", true, true)]
    [InlineData("notepad", @"C:\Windows\System32\notepad.exe", true, true)]
    [InlineData("backgroundtool", @"C:\Windows\System32\backgroundtool.exe", false, false)]
    [InlineData("explorer", @"C:\Windows\explorer.exe", true, false)]
    [InlineData("AvastUI", @"C:\Program Files\Avast Software\Avast\AvastUI.exe", true, false)]
    [InlineData("nvcontainer", @"C:\Program Files\NVIDIA Corporation\NvContainer\nvcontainer.exe", false, false)]
    [InlineData("tposd", @"C:\Windows\System32\DriverStore\FileRepository\hotkey\tposd.exe", true, false)]
    [InlineData("driverpanel", @"C:\Windows\System32\DriverStore\FileRepository\audio\driverpanel.exe", true, false)]
    [InlineData("WidgetService", @"C:\Program Files\WindowsApps\Microsoft.WidgetsPlatformRuntime_1\WidgetService.exe", false, false)]
    [InlineData("Discord", @"C:\Users\HP\AppData\Local\Discord\Discord.exe", true, true)]
    [InlineData("HPSystemEventUtility", @"C:\Program Files\HP\HP System Event\HPSystemEventUtility.exe", false, false)]
    [InlineData("WinSmooth-Lite", @"C:\Users\Me\Downloads\WinSmooth-Lite.exe", true, false)]
    [InlineData("FileCoAuth", @"C:\Users\Me\AppData\Local\Microsoft\OneDrive\25.1\FileCoAuth.exe", false, false)]
    [InlineData("TabTip", @"C:\Program Files\Common Files\microsoft shared\ink\TabTip.exe", true, false)]
    [InlineData("nvda", @"C:\Program Files (x86)\NVDA\nvda.exe", false, false)]
    [InlineData("AppSetup", @"C:\Users\Me\Downloads\AppSetup.exe", true, false)]
    [InlineData("unknown", null, false, false)]
    public void OnlyUserAppsAreClosed(string name, string? path, bool hasWindow, bool expected) =>
        Assert.Equal(expected, ProcessManager.IsUserApp(name, path, hasWindow, @"C:\Windows"));

    [Fact]
    public void SingleDumpFileIsMeasuredAndDeletedWithoutItsNeighbours()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string dump = Path.Combine(root.FullName, "MEMORY.DMP");
            string neighbour = Path.Combine(root.FullName, "keep.txt");
            File.WriteAllBytes(dump, [1, 2, 3]);
            File.WriteAllBytes(neighbour, [4]);

            Assert.Equal(3L, CleanupEngine.MeasureDirectorySize(dump, null, CancellationToken.None));
            var result = CleanupEngine.CleanDirectoryContents(dump, null, CancellationToken.None);

            Assert.Equal(3L, result.bytesFreed);
            Assert.False(File.Exists(dump));
            Assert.True(File.Exists(neighbour));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(true, 23, 3, true, "Succeeded")]
    [InlineData(true, 3, 3, true, "Succeeded")]
    [InlineData(true, 0, 0, true, "Succeeded")]
    [InlineData(true, null, null, true, "Succeeded")]
    [InlineData(true, 23, 3, false, "Succeeded")]
    [InlineData(true, 0, 0, false, "Skipped")]
    [InlineData(true, null, null, false, "Skipped")]
    [InlineData(false, 23, 23, true, "Failed")]
    public void DnsFlushIsTrustedOnlyWhenWindowsAllowsIt(bool accepted, int? before, int? after, bool isAdministrator, string expected) =>
        Assert.Equal(expected, CleanupEngine.DescribeDnsFlush(accepted, before, after, isAdministrator).status);

    [Theory]
    [InlineData("Calculator", "Calculator")]
    [InlineData("me@example.com \u200E- Mail", "Mail")]
    [InlineData("My - secret - plan.txt - Viewer", "Viewer")]
    [InlineData("", "Store app")]
    public void StoreAppNameLeavesOutPrivateTitleParts(string title, string expected) =>
        Assert.Equal(expected, ProcessManager.GetStoreAppName(title));

    [Fact]
    public void RepeatedTempFolderCountsOnce()
    {
        var folders = CleanupEngine.UniqueFolders([@"C:\Windows\Temp\", @"C:\WINDOWS\Temp", @"D:\Temp"]);
        Assert.Equal(new[] { @"C:\Windows\Temp", @"D:\Temp" }, folders);
    }

    [Fact]
    public async Task ShutdownCanBeCancelledBeforeProcessEnumeration()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ProcessManager.CloseUserAppsAsync(cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task ScanCountsEachCacheOnceAndLeavesTheFilesAlone()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string cache = root.CreateSubdirectory("Default/Cache").FullName;
            string sample = Path.Combine(cache, "sample.bin");
            File.WriteAllBytes(sample, [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(root.FullName, "Default", "Cookies"), [4, 5]);
            var browser = new BrowserProfileInfo { BasePath = root.FullName };
            var options = new CleanupOptions(false, false, true, false, false, false, false, false, false,
                [browser, browser]);

            var report = await CleanupEngine.ScanAsync(options, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(3L, report.BrowserCacheBytes);
            Assert.Equal(3L, report.TotalBytes);
            Assert.True(File.Exists(sample));

            browser.Enabled = false;
            Assert.Equal(0L, (await CleanupEngine.ScanAsync(options, cancellationToken: TestContext.Current.CancellationToken)).TotalBytes);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void CleanReportExposesSkippedFileCount()
    {
        var report = new CleanReport(12, 2, 3, 1, [], [], true, 1, false, null, 100, TimeSpan.FromSeconds(2),
            [new CleanupOperationResult("Windows Temp", "Partial", "2 deleted; 3 skipped", TimeSpan.FromMilliseconds(25))]);

        Assert.Equal(12, report.TotalBytesFreed);
        Assert.Equal(2, report.FilesDeleted);
        Assert.Equal(3, report.FilesSkipped);
        Assert.Equal(100, report.EstimatedBytes);
        Assert.Equal(2, report.Duration.TotalSeconds);
        Assert.Single(report.Operations);
        Assert.Equal("Partial", report.Operations[0].Status);
        Assert.Equal(25, report.Operations[0].Duration.TotalMilliseconds);
    }

    [Fact]
    public void SkippedCleanupItemKeepsADeveloperSafeReason()
    {
        var item = new SkippedCleanupItem(@"C:\Users\Alice\AppData\Local\Temp\locked.tmp", "Access denied or locked");

        Assert.Equal("Access denied or locked", item.Reason);
        Assert.EndsWith("locked.tmp", item.Path);
    }

    [Fact]
    public void MemoryResultKeepsCleanupMeasurementSeparateFromLiveTelemetry()
    {
        var result = new MemoryCleanResult(4, true, 512, 46, 43, 8_000, 8_512);

        Assert.Equal((ulong)512, result.BytesReclaimed);
        Assert.Equal((ulong)8_512, result.AvailableRamAfter);
        Assert.Equal((uint)43, result.RamLoadAfter);
    }

    [Fact]
    public void EnglishCultureIsSupportedOutsideInvariantGlobalizationMode()
    {
        var culture = CultureInfo.GetCultureInfo("en");
        Assert.Equal("en", culture.TwoLetterISOLanguageName);
    }

    [Fact]
    public void UnexpectedErrorFormatterHandlesNullAndNestedExceptions()
    {
        var fallback = App.FormatUnexpectedErrorMessage(null);
        Assert.Contains("unknown error", fallback, StringComparison.OrdinalIgnoreCase);

        var nested = new InvalidOperationException("Outer", new IOException("Inner disk error"));
        var formatted = App.FormatUnexpectedErrorMessage(nested);
        Assert.Contains("Inner disk error", formatted, StringComparison.Ordinal);
    }

    [Fact]
    public void SystemTelemetryFormatsByteUnitsCorrectly()
    {
        Assert.Equal("0 B", SystemTelemetry.FormatBytes(0));
        Assert.Equal("512 B", SystemTelemetry.FormatBytes(512));
        Assert.Equal("1 KB", SystemTelemetry.FormatBytes(1024));
        Assert.Equal("1.5 MB", SystemTelemetry.FormatBytes(1.5 * 1024 * 1024));
        Assert.Equal("2 GB", SystemTelemetry.FormatBytes(2.0 * 1024 * 1024 * 1024));
    }

    [Fact]
    public void SystemTelemetryCaptureReturnsValidRanges()
    {
        var snapshot = SystemTelemetry.Capture();
        Assert.True(snapshot.TotalRamBytes > 0);
        Assert.InRange(snapshot.RamLoadPercent, 0u, 100u);
        Assert.InRange(snapshot.DiskUsedPercent, 0.0, 100.0);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.DriveLabel));
        Assert.EndsWith(":", snapshot.DriveLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScanAsyncHonorsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var options = new CleanupOptions(false, true, false, false, false, false, false, false, false, []);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CleanupEngine.ScanAsync(options, cancellationToken: cts.Token));
    }

    [Fact]
    public void DetailedCleanupAloneLeavesProtectedCachesOut()
    {
        var options = new CleanupOptions(false, false, false, true, false, false, false, false, false, []);

        var folders = CleanupEngine.GetSystemCacheFolders(options).ToList();

        Assert.False(options.CleanProtectedCaches);
        Assert.Contains(folders, f => f.EndsWith(@"Windows\WER\ReportArchive", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(folders, f => f.EndsWith("Minidump", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(folders, f => f.Contains("Prefetch", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(folders, f => f.Contains("SoftwareDistribution", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TelemetryViewModelFlagsHighUsage()
    {
        var viewModel = new TelemetryViewModel();

        viewModel.Update(new TelemetrySnapshot(100, 10, 90, 100, 50, 50.0));

        Assert.Equal("90%", viewModel.RamPercentText);
        Assert.True(viewModel.IsRamHigh);
        Assert.False(viewModel.IsDiskHigh);
    }

    [Fact]
    public void SelectionViewModelKeepsRiskyOptionsOptIn()
    {
        var selection = new CleanupSelectionViewModel { IsAdvancedMode = true };

        selection.SelectAll();
        Assert.False(selection.ProtectedCaches);

        selection.ClearAll();
        Assert.Equal(0, selection.SelectedCount);
    }

    [Fact]
    public void SelectionViewModelUpdatesTheCountWhenASwitchChanges()
    {
        var selection = new CleanupSelectionViewModel();
        var changed = new List<string?>();
        selection.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        selection.KillApps = false;

        Assert.Equal("4 selected", selection.SelectedCountText);
        Assert.Equal([nameof(selection.KillApps), nameof(selection.SelectedCount), nameof(selection.SelectedCountText)], changed);
    }

    [Fact]
    public void ProtectedCachesNeedAdministratorRights()
    {
        var selection = new CleanupSelectionViewModel { ProtectedCaches = true };
        Assert.True(selection.ProtectedCaches);

        selection.IsProtectedCachesAllowed = false;
        Assert.False(selection.ProtectedCaches);

        selection.ProtectedCaches = true;
        Assert.False(selection.ProtectedCaches);
    }

    [Theory]
    [InlineData(1280, 686, true, false)] // Full HD laptop at 150%, maximized
    [InlineData(1140, 745, false, false)] // Normal window
    [InlineData(940, 560, true, true)] // Smallest window
    [InlineData(3440, 1400, false, false)] // Ultrawide monitor
    public void LayoutAdaptsToTheWindowSize(double width, double height, bool isLow, bool isNarrow)
    {
        var layout = new LayoutViewModel();

        layout.Update(width, height);

        Assert.Equal(isLow, layout.IsLow);
        Assert.Equal(isNarrow, layout.IsNarrow);
    }

    // Answers No to every question, so a test can never close apps or delete files.
    private sealed class WindowStandIn : IWindowService
    {
        public int Shown { get; private set; }

        public List<string> Warnings { get; } = [];

        public bool Ask(DialogSpec dialog)
        {
            Shown++;
            return false;
        }

        public void ShowInfo(string title, string message) => Shown++;

        public void ShowWarning(string title, string message)
        {
            Shown++;
            Warnings.Add(message);
        }

        public Task<bool> AskFromBackgroundAsync(Func<bool> question) => Task.FromResult(question());

        public void CloseApp() => throw new InvalidOperationException("Tests must not close the app.");

        public IReadOnlyList<string> MovedLeftovers { get; init; } = [];

        public IReadOnlyList<string> ShowLeftovers() => MovedLeftovers;

        public void Restart() => throw new InvalidOperationException("Tests must not restart the PC.");
    }

    [Fact]
    public async Task MainViewModelShowsTheScanResult()
    {
        var viewModel = new MainViewModel(new WindowStandIn());
        viewModel.Selection.ClearAll(); // Leaves only the DNS option, which has no files to measure.
        Assert.Equal("Ready", viewModel.Operation.StatusText);
        var titles = new List<string>();
        viewModel.Preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(viewModel.Preview.Title))
            {
                titles.Add(viewModel.Preview.Title);
            }
        };

        await viewModel.ScanCommand.ExecuteAsync(null);

        Assert.Equal(["Scanning", "0 B"], titles);
        Assert.Equal("Ready", viewModel.Operation.StatusText);
        Assert.True(viewModel.Operation.IsFree);
        Assert.False(viewModel.CancelCommand.CanExecute(null));
        Assert.Contains("Scan finished", viewModel.Log.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CleanupDoesNotStartWhenTheQuestionIsAnsweredWithNo()
    {
        var window = new WindowStandIn();
        var viewModel = new MainViewModel(window);
        viewModel.Selection.IsAdvancedMode = true;
        viewModel.Selection.ClearAll();
        viewModel.Selection.IsProtectedCachesAllowed = true;
        viewModel.Selection.ProtectedCaches = true;

        await viewModel.CleanCommand.ExecuteAsync(null);

        Assert.Equal(1, window.Shown);
        Assert.Equal("Ready to scan", viewModel.Preview.Title);
        Assert.Equal("Ready", viewModel.Operation.StatusText);
    }

    [Fact]
    public void ButtonsAreOffWhenNothingIsSelectedOrSomethingRuns()
    {
        var viewModel = new MainViewModel(new WindowStandIn());
        Assert.True(viewModel.ScanCommand.CanExecute(null));

        viewModel.Operation.Begin("Working", "Step", hasPercent: true, canCancel: true);
        Assert.False(viewModel.ScanCommand.CanExecute(null));
        Assert.False(viewModel.ShowAdvancedCommand.CanExecute(null));
        Assert.False(viewModel.Update.UpdateCommand.CanExecute(null));
        Assert.True(viewModel.CancelCommand.CanExecute(null));

        viewModel.Operation.End();
        viewModel.ShowAdvancedCommand.Execute(null);
        Assert.True(viewModel.Selection.IsAdvancedMode);
        Assert.True(viewModel.ScanCommand.CanExecute(null));

        viewModel.ClearAllCommand.Execute(null);
        Assert.False(viewModel.ScanCommand.CanExecute(null));
        Assert.False(viewModel.CleanCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, false, true)]
    [InlineData(true, true, false, false)]
    public void EditionDecidesWhatIsOffered(bool isStore, bool isAdministrator, bool canElevate, bool protectedCaches)
    {
        var edition = new EditionViewModel(isStore, isAdministrator);

        Assert.Equal(canElevate, edition.CanElevate);
        Assert.Equal(protectedCaches, edition.IsProtectedCachesAllowed);
    }

    [Fact]
    public void RunLogKeepsTheTimeWhenAStepFinished()
    {
        var log = new RunLogViewModel();
        log.Add("Step one", new DateTime(2026, 1, 1, 5, 28, 9));
        Assert.Equal("[05:28:09] Step one", log.Text);
    }

    [Fact]
    public void RunLogHidesTheAccountNameAndCanBeCleared()
    {
        var log = new RunLogViewModel();

        log.Add(@"Access denied: C:\Users\Secret\file.txt");
        Assert.DoesNotContain("Secret", log.ExportText, StringComparison.Ordinal);

        log.ClearCommand.Execute(null);
        Assert.Contains("No run activity recorded yet.", log.ExportText, StringComparison.Ordinal);
    }

    [Fact]
    public void OperationViewModelReportsProgress()
    {
        var operation = new OperationViewModel();

        operation.Report(55, "Cleaning");

        Assert.Equal(55, operation.ProgressValue);
        Assert.Equal("55%", operation.PercentText);
        Assert.Equal("Cleaning", operation.StepText);
    }

    [Fact]
    public void CleanupNeverDeletesThroughAJunction()
    {
        var temp = Directory.CreateTempSubdirectory("wsjunction");
        string root = Directory.CreateDirectory(Path.Combine(temp.FullName, "root")).FullName;
        string outside = Directory.CreateDirectory(Path.Combine(temp.FullName, "outside")).FullName;
        string keep = Path.Combine(outside, "keep.txt");
        File.WriteAllText(keep, "keep");
        string junction = Path.Combine(root, "link");
        using (var mklink = System.Diagnostics.Process.Start("cmd.exe", $"/c mklink /J \"{junction}\" \"{outside}\""))
        {
            mklink.WaitForExit();
            Assert.Equal(0, mklink.ExitCode);
        }

        try
        {
            string finalRoot = SafeDelete.ResolveFolder(root)!;

            // Same path a delete would use if a folder were swapped after enumeration.
            Assert.False(SafeDelete.TryDelete(Path.Combine(junction, "keep.txt"), finalRoot));
            CleanupEngine.CleanDirectoryContents(root, null, CancellationToken.None);

            Assert.True(File.Exists(keep));
        }
        finally
        {
            Directory.Delete(junction);
            temp.Delete(true);
        }
    }

    [Fact]
    public void CleanupRemovesReadOnlyFilesAndEmptyFolders()
    {
        var root = Directory.CreateTempSubdirectory("wsreadonly");
        string sub = Directory.CreateDirectory(Path.Combine(root.FullName, "sub")).FullName;
        string file = Path.Combine(sub, "old.tmp");
        File.WriteAllText(file, "old");
        File.SetAttributes(file, FileAttributes.ReadOnly);

        try
        {
            var result = CleanupEngine.CleanDirectoryContents(root.FullName, null, CancellationToken.None);

            Assert.Equal(1, result.filesDeleted);
            Assert.False(Directory.Exists(sub));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void DiagnosticLogRedactsUsernamesOnAnyDrive()
    {
        Assert.Equal(@"C:\Users\<user>\AppData\Local\Temp\a.tmp",
            DiagnosticLog.Redact(@"C:\Users\Alice\AppData\Local\Temp\a.tmp"));
        Assert.Equal(@"D:\Users\<user>\AppData\Local\Temp\b.tmp",
            DiagnosticLog.Redact(@"D:\Users\Bob\AppData\Local\Temp\b.tmp"));
    }

    [Fact]
    public async Task ExecuteCleanReportsPerOperationBrowserCounts()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string cache = root.CreateSubdirectory("Default/Cache").FullName;
            File.WriteAllBytes(Path.Combine(cache, "one.bin"), [1, 2, 3, 4]);
            File.WriteAllBytes(Path.Combine(cache, "two.bin"), [5, 6]);
            var browser = new BrowserProfileInfo { BasePath = root.FullName };
            var options = new CleanupOptions(false, false, true, false, false, false, false, false, false, [browser]);

            var report = await CleanupEngine.ExecuteCleanAsync(options, cancellationToken: TestContext.Current.CancellationToken);
            var browserOp = Assert.Single(report.Operations, op => op.Operation == "Browser Cache");
            Assert.Equal("Succeeded", browserOp.Status);
            Assert.Equal("2 deleted; 0 skipped", browserOp.Detail);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void TempCleanupKeepsNewFilesAndRemovesOldOnes()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var token = TestContext.Current.CancellationToken;
            DateTime old = DateTime.UtcNow.AddDays(-2);
            DateTime cutoff = DateTime.UtcNow.AddHours(-24);

            string oldDir = root.CreateSubdirectory("old").FullName;
            string oldFile = Path.Combine(oldDir, "old.tmp");
            File.WriteAllBytes(oldFile, [1, 2, 3]);
            File.SetCreationTimeUtc(oldFile, old);
            File.SetLastWriteTimeUtc(oldFile, old);
            Directory.SetCreationTimeUtc(oldDir, old);
            Directory.SetLastWriteTimeUtc(oldDir, old);

            string newFile = Path.Combine(root.FullName, "new.tmp");
            File.WriteAllBytes(newFile, [4, 5]);
            string newDir = root.CreateSubdirectory("new-empty").FullName;

            Assert.Equal(3L, CleanupEngine.MeasureDirectorySize(root.FullName, cutoff, token));

            var result = CleanupEngine.CleanDirectoryContents(root.FullName, cutoff, token);

            Assert.Equal(3L, result.bytesFreed);
            Assert.Equal(1, result.filesDeleted);
            Assert.Equal(0, result.filesSkipped);
            Assert.False(Directory.Exists(oldDir));
            Assert.True(File.Exists(newFile));
            Assert.True(Directory.Exists(newDir));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void BoundedLogBufferKeepsOnlyLatestLines()
    {
        var buffer = new BoundedLogBuffer(maxLines: 3);
        buffer.AppendLine("line-1");
        buffer.AppendLine("line-2");
        buffer.AppendLine("line-3");
        buffer.AppendLine("line-4");

        Assert.Equal(3, buffer.Count);
        var text = buffer.ToString();
        Assert.DoesNotContain("line-1", text, StringComparison.Ordinal);
        Assert.Contains("line-2", text, StringComparison.Ordinal);
        Assert.Contains("line-4", text, StringComparison.Ordinal);

        buffer.Clear();
        Assert.Equal(0, buffer.Count);
        Assert.Equal(string.Empty, buffer.ToString());
    }

    [Fact]
    public void AppRuntimeReportsUnpackagedDesktopDefaultsInTestRunner()
    {
        Assert.False(AppRuntime.IsStoreBuild);
        Assert.False(AppRuntime.IsPackagedMsix);
        Assert.False(AppRuntime.IsStoreEdition);
    }

    [Fact]
    public async Task NativeMemoryEngineHonorsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            NativeMemoryEngine.CleanMemoryAsync(includeStandbyPurge: false, cancellationToken: cts.Token));
    }

    [Fact]
    public async Task ExecuteCleanHonorsCancellationBeforeDnsAndMemoryStages()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var options = new CleanupOptions(false, false, false, false, false, true, false, true, false, []);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CleanupEngine.ExecuteCleanAsync(options, cancellationToken: cts.Token));
    }

    [Fact]
    public async Task ExecuteCleanFlushesDnsViaNativeApi()
    {
        var options = new CleanupOptions(false, false, false, false, false, true, false, false, false, []);

        CleanReport report = await CleanupEngine.ExecuteCleanAsync(options, cancellationToken: TestContext.Current.CancellationToken);
        CleanupOperationResult dnsOp = Assert.Single(report.Operations, op => op.Operation == "DNS Flush");
        Assert.True(report.DnsAttempts is >= 1 and <= 2);
        Assert.DoesNotContain("ipconfig", dnsOp.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RingGeometryHelperHandlesZeroNormalAndFullPercentages()
    {
        Assert.True(RingGeometryHelper.CreateArc(0).IsEmpty());
        Assert.True(RingGeometryHelper.CreateArc(-5).IsEmpty());
        Assert.True(RingGeometryHelper.CreateArc(double.NaN).IsEmpty());

        var half = RingGeometryHelper.CreateArc(50);
        Assert.False(half.IsEmpty());
        Assert.True(half.IsFrozen);

        var full = RingGeometryHelper.CreateArc(100);
        Assert.False(full.IsEmpty());
        Assert.True(full.IsFrozen);
    }

    [Fact]
    public void ThemeManagerParsesValidAndFallbackThemes()
    {
        Assert.Equal(AppTheme.Light, ThemeManager.ParseTheme("Light"));
        Assert.Equal(AppTheme.Light, ThemeManager.ParseTheme("  light "));
        Assert.Equal(AppTheme.Dark, ThemeManager.ParseTheme("Dark"));
        Assert.Equal(AppTheme.Dark, ThemeManager.ParseTheme(null));
        Assert.Equal(AppTheme.Dark, ThemeManager.ParseTheme("unknown"));
    }

    [Fact]
    public void DarkAndLightThemeDictionariesHaveIdenticalResourceKeys()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string darkPath = Path.Combine(repoRoot, "Themes", "DarkTheme.xaml");
        string lightPath = Path.Combine(repoRoot, "Themes", "LightTheme.xaml");
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";

        string[] darkKeys = [.. XDocument.Load(darkPath).Root!.Elements().Select(e => e.Attribute(x + "Key")?.Value ?? string.Empty).OrderBy(k => k, StringComparer.Ordinal)];
        string[] lightKeys = [.. XDocument.Load(lightPath).Root!.Elements().Select(e => e.Attribute(x + "Key")?.Value ?? string.Empty).OrderBy(k => k, StringComparer.Ordinal)];

        Assert.NotEmpty(darkKeys);
        Assert.Equal(darkKeys, lightKeys);
    }
}
