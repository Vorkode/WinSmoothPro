namespace WinSmoothPro.ViewModels;

/// <summary>Texts and limits that depend on the edition and on Administrator rights.</summary>
public sealed class EditionViewModel(bool isStoreEdition, bool isAdministrator)
{
    public bool IsDesktopEdition => !isStoreEdition;

    public bool CanElevate => !isStoreEdition && !isAdministrator;

    public bool IsProtectedCachesAllowed => !isStoreEdition && isAdministrator;

    public string BadgeText => isStoreEdition ? "Store Edition" : isAdministrator ? "Administrator Mode" : "Standard User (Elevate)";

    public string? BadgeToolTip => isStoreEdition ? "Microsoft Store edition runs with standard user privileges." : null;

    public string AdvancedDescription => isStoreEdition
        ? "More cleanup options, including memory trimming and the shader cache"
        : "More cleanup options, including system files and the standby memory cleaner";

    public string ProtectedCachesDescription => isAdministrator
        ? "Optional. Apps may start slower for a while, and updates may download again. Do not use during an update."
        : "Requires Administrator mode.";

    public string MemoryCleanerTitle => isStoreEdition ? "Working Set Memory Cleaner" : "Standby Memory Cleaner";

    public string MemoryCleanerDescription => isStoreEdition
        ? "Trims the memory used by running apps. The Store edition cannot clear the standby list."
        : "Trims the memory used by running apps. As Administrator it also clears the standby list.";

    public string QuickMemoryText => isStoreEdition ? "Trim app memory" : "Free memory now";

    public string QuickMemoryStep => isStoreEdition ? "Trimming app memory..." : "Freeing memory...";
}
