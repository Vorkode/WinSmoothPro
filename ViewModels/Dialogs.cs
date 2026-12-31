using System.Collections.Generic;
using System.Linq;
using WinSmoothPro.Services;

namespace WinSmoothPro.ViewModels;

/// <summary>One line in a pop-up. <paramref name="Icon"/> is a Segoe Fluent Icons glyph.</summary>
public sealed record DialogItem(string Icon, string Title, string Text, string Value = "");

/// <summary>Everything a pop-up shows. The buttons say what they do.</summary>
public sealed record DialogSpec(
    string Title,
    string Message,
    string Primary,
    string? Secondary = null,
    IReadOnlyList<DialogItem>? Items = null,
    bool PreferSecondary = false);

public static class Dialogs
{
    private const string AppIcon = "\uECAA";

    public static DialogSpec Clean(CleanupOptions options, ScanSizes sizes)
    {
        var items = new List<DialogItem>();
        void Add(bool isSelected, string icon, string title, string text, string value = "")
        {
            if (isSelected)
            {
                items.Add(new DialogItem(icon, title, text, value));
            }
        }

        Add(options.KillBackgroundApps, AppIcon, "Save your work first",
            "All open and background apps will be closed, including apps in the system tray. Downloads and running tasks stop.", sizes.Apps.Text);
        // The step that deletes personal files comes early, so nobody has to scroll to see it.
        Add(options.EmptyRecycleBin, "\uE74D", "Recycle Bin", "Its items are deleted for good, on all drives.", sizes.RecycleBin.Text);
        Add(options.CleanNormalTemp, "\uE8B7", "Windows temporary files", "Files in use are kept.", sizes.Temp.Text);
        Add(options.CleanBrowsers, "\uE774", "Browser caches", "Passwords and bookmarks stay.", sizes.Browser.Text);
        Add(options.CleanAppCaches, "\uE81E", "App and developer caches", "Logins and chats stay. Apps may start slower once.", sizes.App.Text);
        Add(options.CleanDetailedSystem, "\uE9D9", "Error reports and crash dumps", "Only needed to look into old errors.", sizes.Detailed.Text);
        Add(options.CleanProtectedCaches, "\uE777", "Prefetch and Windows Update cache",
            "Apps may start slower for a while, and updates may download again.");
        Add(options.CleanShaderAndThumbnails, "\uE7F4", "Graphics shader cache", "Games and apps build it again.", sizes.Shader.Text);
        Add(options.RunStandbyMemoryCleaner || options.QuickRamTrimOnly, "\uE950", "Memory", "Apps may feel slower at first.");
        Add(options.FlushDns, "\uE968", "DNS cache", "Windows builds it again.");

        return options.KillBackgroundApps
            ? new DialogSpec("Ready to clean?", "Windows, security and driver programs keep running.", "Close apps and clean", "Cancel", items)
            : new DialogSpec("Ready to clean?", "This is what will happen.", "Clean now", "Cancel", items);
    }

    public static DialogSpec AppsStillOpen(IReadOnlyList<string> apps) => new(
        apps.Count == 1 ? "1 app is still open" : $"{apps.Count} apps are still open",
        "They may be asking you to save. Save your work in them first. If you close them now, anything not saved is lost.",
        "Close them now",
        "Stop the cleanup",
        [.. apps.Select(app => new DialogItem(AppIcon, app, "Did not close by itself."))],
        PreferSecondary: true);

    public static DialogSpec WindowsIsUpdating() => new(
        "Windows is installing updates",
        "Cleaning the Windows Update cache now could break the update. Untick \"Prefetch & Windows Update cache\" or try again later.",
        "OK");

    public static DialogSpec CheckOnStartup(string title, string intro) => new(
        title,
        $"{intro}\n\nWinSmooth Pro can check GitHub for a new version each time it starts. Nothing is installed without your approval.",
        "Check at each start",
        "Do not check");

    public static DialogSpec Update(string version) => new(
        $"Version {version} is available",
        $"You have {AppInfo.VersionTag}. The app downloads the update, checks it and restarts.",
        "Update and restart",
        "Not now");

    public static DialogSpec UpdateFailed(string reason) => new(
        "The update did not finish",
        reason,
        "Open download page",
        "Close");
}
