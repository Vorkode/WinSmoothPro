using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace WinSmoothPro.Services;

/// <summary>A program Windows knows about. <paramref name="Name"/> is what it calls itself.</summary>
public sealed record InstalledApp(string Name, string Publisher = "");

/// <summary>The programs and Store packages installed for this user, read from the registry.</summary>
public sealed record AppInventory(IReadOnlyList<InstalledApp> Apps, IReadOnlyList<string> PackageFamilies)
{
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string Packages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    public static AppInventory Read()
    {
        var apps = new List<InstalledApp>();
        try
        {
            foreach ((RegistryHive hive, RegistryView view) in new[]
            {
                (RegistryHive.LocalMachine, RegistryView.Registry64),
                (RegistryHive.LocalMachine, RegistryView.Registry32),
                (RegistryHive.CurrentUser, RegistryView.Default),
            })
            {
                using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? list = root.OpenSubKey(Uninstall);
                foreach (string name in list?.GetSubKeyNames() ?? [])
                {
                    using RegistryKey? entry = list!.OpenSubKey(name);
                    if (entry?.GetValue("DisplayName") is string display && display.Length > 0)
                    {
                        apps.Add(new InstalledApp(display, entry.GetValue("Publisher") as string ?? ""));
                    }
                }
            }

            using RegistryKey? repository = Registry.CurrentUser.OpenSubKey(Packages);
            return new AppInventory(apps, [.. (repository?.GetSubKeyNames() ?? []).Select(FamilyName).OfType<string>().Distinct()]);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Without the full list, everything would look removed.
            return new AppInventory([], []);
        }
    }

    // Name_Version_Architecture_Resource_Publisher becomes Name_Publisher.
    private static string? FamilyName(string fullName)
    {
        string[] parts = fullName.Split('_');
        return parts.Length >= 5 ? $"{parts[0]}_{parts[^1]}" : null;
    }
}
