using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace WinSmoothPro.Services;

/// <summary>A folder no installed program seems to own. <paramref name="IsSure"/> means there is a clear sign of it.</summary>
public sealed record Leftover(string Path, string Reason, bool IsSure, long Bytes = 0, DateTime LastUsed = default);

/// <summary>Where apps keep their data.</summary>
public sealed record LeftoverRoots(string Local, string Roaming, string LocalLow, string ProgramData, string Profile)
{
    public static LeftoverRoots ForThisUser()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new LeftoverRoots(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            System.IO.Path.Combine(profile, "AppData", "LocalLow"),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            profile);
    }

    public string Packages => System.IO.Path.Combine(Local, "Packages");
}

/// <summary>An app seen installed, with the data folders it had then.</summary>
public sealed record RememberedApp(string Name, List<string> Folders);

public static partial class Leftovers
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    // Windows, drivers, shared folders and everything that holds keys.
    private static readonly HashSet<string> Protected = new(Names)
    {
        ".ssh", ".gnupg", ".keystores", ".tpm-ssh", ".config", ".cache", ".local", ".aws", ".azure", ".kube",
        "Microsoft", "Packages", "Temp", "Programs", "Package Cache", "Common Files", "Comms", "Backup",
        "ConnectedDevicesPlatform", "D3DSCache", "Publishers", "PeerDistRepub", "PlaceholderTileLogoFolder",
        "VirtualStore", "SoftwareDistribution", "USOPrivate", "USOShared", "regid.1991-06.com.microsoft", "ssh",
        "Whesvc", "WinSmoothPro", "Application Data", "History", "Temporary Internet Files",
        "Intel", "AMD", "NVIDIA", "NVIDIA Corporation", "Realtek", "Dolby", "Lenovo", "Dell", "HP", "ASUS", "Acer",
        "Synaptics", "ELAN",
    };

    // Developer tools that are often unpacked by hand, so no list of installed programs names them.
    private static readonly HashSet<string> Tools = new(Names)
    {
        ".android", "Android", ".gradle", "kotlin", ".m2", ".cargo", ".rustup", ".dotnet", "go", ".nuget", "NuGet",
        "npm", "npm-cache", ".npm", "pip", "uv", "pnpm", "Yarn", ".yarn", ".bun", ".deno", ".conda", "ms-playwright", ".vscode", ".docker",
    };

    // Apps whose folders are known exactly.
    private static readonly (string App, Func<LeftoverRoots, string[]> Folders)[] Known =
    [
        ("Discord", r => [System.IO.Path.Combine(r.Roaming, "discord"), System.IO.Path.Combine(r.Local, "Discord")]),
        ("Slack", r => [System.IO.Path.Combine(r.Roaming, "Slack"), System.IO.Path.Combine(r.Local, "slack")]),
        ("Spotify", r => [System.IO.Path.Combine(r.Roaming, "Spotify"), System.IO.Path.Combine(r.Local, "Spotify")]),
        ("Zoom", r => [System.IO.Path.Combine(r.Roaming, "Zoom")]),
    ];

    private static readonly string[] KeyFiles = [".keystore", ".jks", ".kdbx", ".pfx", ".p12", ".ppk", ".gpg", ".kbx"];
    private static readonly HashSet<string> KeyNames = new(Names) { "id_rsa", "id_ed25519", "id_ecdsa", "adbkey", "wallet.dat" };

    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true,
        RecurseSubdirectories = true,
    };

    /// <summary>
    /// Finds the leftovers. <paramref name="inUse"/> holds the names of running programs, services and program folders.
    /// </summary>
    public static IReadOnlyList<Leftover> Find(
        LeftoverRoots roots,
        AppInventory apps,
        IEnumerable<string> inUse,
        IReadOnlyList<RememberedApp> remembered,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(apps);
        ArgumentNullException.ThrowIfNull(inUse);
        ArgumentNullException.ThrowIfNull(remembered);
        if (apps.Apps.Count == 0)
        {
            return [];
        }

        HashSet<string> owners = OwnerNames(apps, inUse);
        var found = new Dictionary<string, Leftover>(Names);
        void Add(string path, string reason, bool isSure)
        {
            if (!found.ContainsKey(path) && Measure(path, cancellationToken) is var (bytes, lastUsed, holdsKeys) && !holdsKeys)
            {
                found[path] = new Leftover(path, reason, isSure, bytes, lastUsed);
            }
        }

        foreach ((string app, Leftover item) in LeftByRemoved(roots, apps, owners, remembered, cancellationToken))
        {
            found.TryAdd(item.Path, item);
        }

        foreach ((string name, Func<LeftoverRoots, string[]> folders) in Known)
        {
            if (!owners.Any(owner => owner.Contains(Norm(name), StringComparison.Ordinal)))
            {
                foreach (string folder in folders(roots).Where(IsUsable))
                {
                    Add(folder, $"Left by {name}, which is not installed", isSure: true);
                }
            }
        }

        if (apps.PackageFamilies.Count > 0)
        {
            var installed = new HashSet<string>(apps.PackageFamilies, Names);
            foreach (string folder in Subfolders(roots.Packages))
            {
                string name = System.IO.Path.GetFileName(folder);
                if (StorePackage().IsMatch(name) && !installed.Contains(name) &&
                    !name.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) &&
                    !name.StartsWith("Windows", StringComparison.OrdinalIgnoreCase))
                {
                    Add(folder, "Data of a Store app that is not installed", isSure: true);
                }
            }
        }

        foreach (string root in new[] { roots.Local, roots.Roaming, roots.LocalLow, roots.ProgramData, roots.Profile })
        {
            foreach (string folder in Subfolders(root))
            {
                string name = System.IO.Path.GetFileName(folder);
                if ((root == roots.Profile && !name.StartsWith('.')) ||
                    Protected.Contains(name) || Tools.Contains(name) || IsOwned(folder, owners) ||
                    name.StartsWith("Windows", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) ||
                    Directory.Exists(System.IO.Path.Combine(folder, ".git")) ||
                    found.Keys.Any(path => path.StartsWith(folder + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                Add(folder, "No installed app found for it", isSure: false);
            }
        }

        return [.. found.Values.OrderByDescending(item => item.IsSure).ThenByDescending(item => item.Bytes)];
    }

    /// <summary>The folders of apps that were seen before and are no longer installed.</summary>
    public static IReadOnlyList<(string App, Leftover Item)> OfRemovedApps(
        LeftoverRoots roots,
        AppInventory apps,
        IReadOnlyList<RememberedApp> remembered,
        CancellationToken cancellationToken,
        IEnumerable<string>? inUse = null)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(apps);
        ArgumentNullException.ThrowIfNull(remembered);
        return Removed(remembered, apps).Any()
            ? [.. LeftByRemoved(roots, apps, OwnerNames(apps, inUse ?? NamesInUse(roots)), remembered, cancellationToken)]
            : [];
    }

    private static IEnumerable<(string App, Leftover Item)> LeftByRemoved(
        LeftoverRoots roots, AppInventory apps, HashSet<string> owners, IEnumerable<RememberedApp> remembered, CancellationToken cancellationToken)
    {
        foreach (RememberedApp app in Removed(remembered, apps))
        {
            foreach (string folder in app.Folders.Where(folder => IsDataFolder(roots, folder) && IsUsable(folder) && !IsOwned(folder, owners)))
            {
                if (Measure(folder, cancellationToken) is var (bytes, lastUsed, holdsKeys) && !holdsKeys)
                {
                    yield return (app.Name, new Leftover(folder, $"Left by {app.Name}, which you removed", true, bytes, lastUsed));
                }
            }
        }
    }

    /// <summary>
    /// Running programs, services, program folders and commands. A folder with one of these names is not a leftover.
    /// </summary>
    public static IReadOnlyList<string> NamesInUse(LeftoverRoots roots)
    {
        var names = new List<string>();
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                names.Add(process.ProcessName);
            }
        }

        using (RegistryKey? services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
        {
            names.AddRange(services?.GetSubKeyNames() ?? []);
        }

        var options = new EnumerationOptions { IgnoreInaccessible = true };
        foreach (string folder in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            System.IO.Path.Combine(roots.Local, "Programs"),
        })
        {
            if (Directory.Exists(folder))
            {
                names.AddRange(Directory.EnumerateDirectories(folder, "*", options).Select(System.IO.Path.GetFileName).OfType<string>());
            }
        }

        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Directory.Exists(folder))
            {
                names.AddRange(Directory.EnumerateFiles(folder, "*.exe", options).Select(System.IO.Path.GetFileNameWithoutExtension).OfType<string>());
            }
        }

        return names;
    }

    /// <summary>Apps that were seen before and are no longer installed.</summary>
    public static IEnumerable<RememberedApp> Removed(IEnumerable<RememberedApp> remembered, AppInventory apps)
    {
        var current = apps.Apps.Select(app => Key(app.Name)).ToHashSet(StringComparer.Ordinal);
        return current.Count == 0 ? [] : remembered.Where(app => !current.Contains(Key(app.Name)));
    }

    /// <summary>
    /// The new memory: every installed app with its data folders, plus removed apps whose folders still exist.
    /// </summary>
    public static List<RememberedApp> Remember(LeftoverRoots roots, AppInventory apps, IReadOnlyList<RememberedApp> before)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(apps);
        ArgumentNullException.ThrowIfNull(before);
        if (apps.Apps.Count == 0)
        {
            return [.. before];
        }

        var now = new Dictionary<string, RememberedApp>(Names);
        foreach (InstalledApp app in apps.Apps)
        {
            var folders = DataFolders(roots, app).Where(Directory.Exists).ToList();
            if (folders.Count > 0)
            {
                now[app.Name] = new RememberedApp(app.Name, folders);
            }
        }

        foreach (RememberedApp app in Removed(before, apps))
        {
            var left = app.Folders.Where(Directory.Exists).ToList();
            if (left.Count > 0)
            {
                now[app.Name] = new RememberedApp(app.Name, left);
            }
        }

        return [.. now.Values.OrderBy(app => app.Name, Names)];
    }

    // Only folders named exactly after the app, so a shared publisher folder is never remembered as its own.
    private static IEnumerable<string> DataFolders(LeftoverRoots roots, InstalledApp app)
    {
        string name = VersionText().Replace(app.Name, "").Trim();
        if (name.Length < 3 || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || Protected.Contains(name) || Tools.Contains(name))
        {
            yield break;
        }

        foreach (string root in new[] { roots.Local, roots.Roaming, roots.LocalLow, roots.ProgramData })
        {
            yield return System.IO.Path.Combine(root, name);
        }

        string publisher = app.Publisher.Split([' ', ',', '.'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (publisher.Length >= 3 && publisher.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0 &&
            name.StartsWith(publisher + " ", StringComparison.OrdinalIgnoreCase))
        {
            yield return System.IO.Path.Combine(roots.Local, publisher, name[(publisher.Length + 1)..]);
            yield return System.IO.Path.Combine(roots.Roaming, publisher, name[(publisher.Length + 1)..]);
        }
    }

    private static HashSet<string> OwnerNames(AppInventory apps, IEnumerable<string> inUse)
    {
        var owners = new HashSet<string>(StringComparer.Ordinal);
        void Add(string text)
        {
            if (Norm(text) is { Length: >= 2 } name)
            {
                owners.Add(name);
            }
        }

        foreach (InstalledApp app in apps.Apps)
        {
            Add(app.Name);
            Add(VersionText().Replace(app.Name, ""));
            foreach (string word in app.Name.Split([' ', '(', ')', ','], StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= 3))
            {
                Add(word);
            }

            Add(app.Publisher);
            foreach (string word in app.Publisher.Split([' ', ',', '.'], StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= 4))
            {
                Add(word);
            }
        }

        foreach (string part in apps.PackageFamilies.SelectMany(family => family.Split('_')[0].Split('.')))
        {
            Add(part);
        }

        foreach (string name in inUse)
        {
            Add(name);
        }

        return owners;
    }

    // "Discord-Data" would belong to Discord, so a folder that starts with a known name counts as owned.
    private static bool IsOwned(string folder, HashSet<string> owners)
    {
        string name = Norm(System.IO.Path.GetFileName(folder));
        return owners.Contains(name) || owners.Any(owner => owner.Length >= 5 && name.StartsWith(owner, StringComparison.Ordinal));
    }

    // The saved list is an ordinary file that another program could change, so only folders where apps keep data count.
    private static bool IsDataFolder(LeftoverRoots roots, string folder)
    {
        if (!System.IO.Path.IsPathFullyQualified(folder) || System.IO.Path.GetFullPath(folder) != folder)
        {
            return false;
        }

        string? parent = System.IO.Path.GetDirectoryName(folder);
        string[] data = [roots.Local, roots.Roaming, roots.LocalLow, roots.ProgramData];
        return data.Contains(parent, Names) ||
            (parent is not null && !Protected.Contains(System.IO.Path.GetFileName(parent)) && data.Contains(System.IO.Path.GetDirectoryName(parent), Names));
    }

    private static bool IsUsable(string folder) => Directory.Exists(folder) && !Protected.Contains(System.IO.Path.GetFileName(folder));

    private static (long Bytes, DateTime LastUsed, bool HoldsKeys)? Measure(string folder, CancellationToken cancellationToken)
    {
        try
        {
            var info = new DirectoryInfo(folder);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || SafeDelete.IsRedirected(folder))
            {
                return null;
            }

            long bytes = 0;
            DateTime lastUsed = info.LastWriteTime;
            foreach (FileInfo file in info.EnumerateFiles("*", Everything))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (KeyNames.Contains(file.Name) || KeyFiles.Contains(file.Extension, Names))
                {
                    return (0, default, true);
                }

                bytes += SafeDelete.SizeOnDisk(file);
                if (file.LastWriteTime > lastUsed)
                {
                    lastUsed = file.LastWriteTime;
                }
            }

            return (bytes, lastUsed, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string[] Subfolders(string path)
    {
        try
        {
            return Directory.GetDirectories(path, "*", new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // The same app with another version number is still the same app.
    private static string Key(string name) => Norm(VersionText().Replace(name, ""));

    private static string Norm(string text) => new([.. text.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant)]);

    [GeneratedRegex(@"\s*(\([^)]*\)|\bv?\d+(\.\d+)+\S*)")]
    private static partial Regex VersionText();

    [GeneratedRegex(@"^[^_]+_[a-z0-9]{13}$")]
    private static partial Regex StorePackage();

    /// <summary>Reads the remembered apps. A missing or damaged file means nothing is remembered.</summary>
    public static List<RememberedApp> Load(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<List<RememberedApp>>(File.ReadAllText(file)) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    public static void Save(string file, IReadOnlyList<RememberedApp> apps)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(apps));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Could not save the app list: {ex.Message}");
        }
    }

    public static string MemoryFile => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinSmoothPro", "apps.json");
}
