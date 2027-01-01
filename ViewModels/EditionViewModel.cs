namespace WinSmoothPro.ViewModels;

/// <summary>Texts and limits that depend on the edition and on Administrator rights.</summary>
public sealed class EditionViewModel(bool isStoreEdition, bool isAdministrator)
{
    public bool IsDesktopEdition => !isStoreEdition;

    public bool CanElevate => !isStoreEdition && !isAdministrator;

    public bool IsProtectedCachesAllowed => !isStoreEdition && isAdministrator;

    public string DnsDescription => isAdministrator
        ? "Windows builds it again."
        : "Newer Windows versions allow this only for Administrators.";

    public string DetailedDescription => isAdministrator
        ? "Crash dumps, error reports and old Windows update logs."
        : "Some of them can only be deleted by an Administrator.";

    public string LeftoversDescription => isAdministrator
        ? "Folders that no installed app seems to own."
        : "Needs Administrator.";

    public string MemoryCleanerDescription => isStoreEdition
        ? "Trims the memory used by running apps. The Store edition cannot clear the standby list."
        : "Trims the memory used by running apps. As Administrator it also clears the standby list.";

    public string QuickMemoryStep => isStoreEdition ? "Trimming app memory..." : "Freeing memory...";
}
