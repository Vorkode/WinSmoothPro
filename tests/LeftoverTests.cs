using System.IO;
using System.Linq;
using WinSmoothPro.Services;
using WinSmoothPro.ViewModels;
using Xunit;

namespace WinSmoothPro.Tests;

public sealed class LeftoverTests
{
    private static readonly string[] NothingRunning = [];

    // A made-up PC inside a temporary folder.
    private sealed class FakePc : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("wsleft");

        public FakePc()
        {
            Roots = new LeftoverRoots(
                Folder("Local"), Folder("Roaming"), Folder("LocalLow"), Folder("ProgramData"), Folder("Profile"));
        }

        public LeftoverRoots Roots { get; }

        public string Folder(string path, string file = "data.bin")
        {
            string folder = Directory.CreateDirectory(Path.Combine(_root.FullName, path)).FullName;
            if (path.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                File.WriteAllBytes(Path.Combine(folder, file), new byte[10]);
            }

            return folder;
        }

        public void Dispose() => _root.Delete(recursive: true);
    }

    private static AppInventory Installed(params string[] names) =>
        new([.. names.Select(name => new InstalledApp(name))], []);

    private static IReadOnlyList<Leftover> Find(FakePc pc, AppInventory apps, params RememberedApp[] remembered) =>
        Leftovers.Find(pc.Roots, apps, NothingRunning, remembered, TestContext.Current.CancellationToken);

    [Fact]
    public void FoldersWithoutAnAppAreListedAsUnsureOnly()
    {
        using var pc = new FakePc();
        string orphan = pc.Folder(Path.Combine("Roaming", "Glide"));
        pc.Folder(Path.Combine("Roaming", "Mozilla Notes"));
        pc.Folder(Path.Combine("Local", "Discord-Data"));

        var found = Find(pc, Installed("Mozilla Notes 2.1", "Discord"));

        Leftover item = Assert.Single(found);
        Assert.Equal(orphan, item.Path);
        Assert.False(item.IsSure);
        Assert.Equal(10, item.Bytes);
    }

    [Fact]
    public void KeysToolsDriversAndProjectsAreNeverListed()
    {
        using var pc = new FakePc();
        pc.Folder(Path.Combine("Profile", ".ssh"));
        pc.Folder(Path.Combine("Profile", ".keystores"));
        pc.Folder(Path.Combine("Profile", ".gradle"));
        pc.Folder(Path.Combine("Profile", "Documents"));
        pc.Folder(Path.Combine("Local", "Realtek"));
        pc.Folder(Path.Combine("Roaming", "SomeWallet"), "release.jks");
        pc.Folder(Path.Combine("Roaming", "MyProject", ".git"));

        Assert.Empty(Find(pc, Installed("Something")));
    }

    [Fact]
    public void NothingIsListedWhenTheAppListCannotBeRead()
    {
        using var pc = new FakePc();
        pc.Folder(Path.Combine("Roaming", "Glide"));

        Assert.Empty(Find(pc, Installed()));
    }

    [Fact]
    public void KnownAppFoldersAreSureOnlyWhileTheAppIsGone()
    {
        using var pc = new FakePc();
        string own = pc.Folder(Path.Combine("Roaming", "Spotify"));
        pc.Folder(Path.Combine("Roaming", "Other Tool"));

        Leftover item = Assert.Single(Find(pc, Installed("Something")), found => found.IsSure);

        Assert.Equal(own, item.Path);
        Assert.DoesNotContain(Find(pc, Installed("Spotify")), found => found.Path == own);
    }

    [Fact]
    public void RemovedAppIsRememberedAndItsFolderIsSure()
    {
        using var pc = new FakePc();
        string data = pc.Folder(Path.Combine("Roaming", "Paint Box"));
        var before = Leftovers.Remember(pc.Roots, Installed("Paint Box 3.1", "Keeper"), []);
        AppInventory after = Installed("Keeper");

        Assert.Equal("Paint Box 3.1", Assert.Single(Leftovers.Removed(before, after)).Name);
        Leftover item = Assert.Single(Find(pc, after, [.. before]));
        Assert.Equal((data, true), (item.Path, item.IsSure));
        Assert.Contains("Paint Box", item.Reason, StringComparison.Ordinal);

        // A newer version of the same app is not a removal.
        Assert.Empty(Leftovers.Removed(before, Installed("Paint Box 4.0")));
    }

    [Fact]
    public void TheNoticeNamesOnlyFoldersThatTheListShows()
    {
        using var pc = new FakePc();
        string data = pc.Folder(@"Local\Paint Box", "data.bin");
        string used = pc.Folder(@"Local\Shared Box", "data.bin");
        RememberedApp[] before = [new("Paint Box", [data]), new("Shared Box", [used])];

        var left = Leftovers.OfRemovedApps(pc.Roots, Installed("Keeper"), before, TestContext.Current.CancellationToken, ["Shared Box"]);

        Assert.Equal(("Paint Box", data), (Assert.Single(left).App, left[0].Item.Path));
    }

    [Fact]
    public void ASavedListCannotPointOutsideTheDataFolders()
    {
        using var pc = new FakePc();
        string outside = pc.Folder(Path.Combine("Windows", "System32"));
        string guarded = pc.Folder(Path.Combine("Local", "Microsoft", "Edge"));
        string dotted = Path.Combine(pc.Roots.Local, "..", "Windows", "System32");

        Assert.Empty(Find(pc, Installed("Keeper"), new RememberedApp("Paint Box", [outside, guarded, dotted, "relative"])));
    }

    [Fact]
    public void RememberedAppsAreSavedAndADamagedFileIsIgnored()
    {
        using var pc = new FakePc();
        string file = Path.Combine(pc.Folder("memory"), "apps.json");
        Leftovers.Save(file, [new RememberedApp("Paint Box", [@"C:\data"])]);

        Assert.Equal("Paint Box", Assert.Single(Leftovers.Load(file)).Name);
        File.WriteAllText(file, "not json");
        Assert.Empty(Leftovers.Load(file));
    }

    [Fact]
    public async Task OnlyTickedFoldersAreMovedAndOnlyAfterAYes()
    {
        var window = new StandIn();
        var moved = new List<string>();
        var viewModel = new LeftoversViewModel(
            window,
            _ => [new Leftover(@"C:\a", "reason", true, 5), new Leftover(@"C:\b", "reason", false, 7)],
            path =>
            {
                moved.Add(path);
                return true;
            });

        await viewModel.LoadAsync(TestContext.Current.CancellationToken);
        Assert.False(viewModel.RemoveCommand.CanExecute(null));

        viewModel.Unsure[0].IsChosen = true;
        window.Answer = false;
        await viewModel.RemoveCommand.ExecuteAsync(null);
        Assert.Empty(moved);

        window.Answer = true;
        await viewModel.RemoveCommand.ExecuteAsync(null);
        Assert.Equal([@"C:\b"], moved);
        Assert.Equal(moved, viewModel.Moved);
        Assert.Empty(viewModel.Unsure);
        Assert.Single(viewModel.Sure);
    }

    [Fact]
    public void APathThatIsNotFullIsNeverMovedToTheRecycleBin() =>
        Assert.False(RecycleBin.MoveToBin("relative\\folder"));

    [Theory]
    [InlineData(0, "Succeeded", "1 KB freed")]
    [InlineData(3010, "Succeeded", "1 KB freed; restart to finish")]
    [InlineData(unchecked((int)0x800F0806), "Skipped", "Restart first, because an update is waiting for it")]
    [InlineData(5, "Failed", "Windows reported error 0x00000005")]
    public void WindowsOwnCleanupIsReportedByItsExitCode(int exitCode, string status, string detail) =>
        Assert.Equal((status, detail), WindowsUpdateLeftovers.Describe(exitCode, 1024));

    [Fact]
    public void UpdateLeftoversStayOffUntilChosenAndNeedAdministrator()
    {
        var selection = new CleanupSelectionViewModel { IsAdvancedMode = true };
        selection.SelectAll();
        Assert.False(selection.BuildOptions([]).TouchesWindowsUpdate);

        selection.UpdateLeftovers = true;
        selection.OldWindows = true;
        CleanupOptions options = selection.BuildOptions([]);
        Assert.True(options.CleanUpdateLeftovers && options.RemoveOldWindows && options.TouchesWindowsUpdate);

        selection.IsProtectedCachesAllowed = false;
        Assert.False(selection.UpdateLeftovers || selection.OldWindows || selection.PageFile);
    }

    [Fact]
    public void RemovingThePreviousWindowsVersionIsWarnedAbout()
    {
        var selection = new CleanupSelectionViewModel { IsAdvancedMode = true, OldWindows = true };

        DialogSpec dialog = Dialogs.Clean(selection.BuildOptions([]), new ScanSizes());

        Assert.Contains(dialog.Items!, item => item.Title == "Previous Windows installation(s)" && item.Text.StartsWith("You cannot go back", StringComparison.Ordinal));
    }

    [Fact]
    public void DiskCleanupMarkHasFourDigits() => Assert.Equal("StateFlags4100", WindowsUpdateLeftovers.FlagName(4100));

    private sealed class StandIn : IWindowService
    {
        public bool Answer { get; set; }

        public bool Ask(DialogSpec dialog) => Answer;

        public void ShowInfo(string title, string message) => throw new InvalidOperationException();

        public void ShowWarning(string title, string message) => throw new InvalidOperationException();

        public Task<bool> AskFromBackgroundAsync(Func<bool> question) => Task.FromResult(question());

        public void CloseApp() => throw new InvalidOperationException();

        public IReadOnlyList<string> ShowLeftovers() => throw new InvalidOperationException();

        public void Restart() => throw new InvalidOperationException();
    }
}
