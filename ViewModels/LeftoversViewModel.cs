using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using WinSmoothPro.Services;

namespace WinSmoothPro.ViewModels;

/// <summary>One folder in the leftovers list. Nothing is ticked until the person ticks it.</summary>
public sealed partial class LeftoverChoice(Leftover item) : ObservableObject
{
    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    public Leftover Item { get; } = item;

    public string Title => Item.Path;

    public string Description => $"{Item.Reason}. Last used {Item.LastUsed.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}.";

    public ItemSize Amount => new(SystemTelemetry.FormatBytes(Item.Bytes));
}

/// <summary>Finds folders left behind by removed apps, and moves the ticked ones to the Recycle Bin.</summary>
public sealed partial class LeftoversViewModel : ObservableObject
{
    private readonly IWindowService _window;
    private readonly Func<CancellationToken, IReadOnlyList<Leftover>> _find;
    private readonly Func<string, bool> _remove;
    private readonly List<string> _moved = [];

    public LeftoversViewModel(
        IWindowService window,
        Func<CancellationToken, IReadOnlyList<Leftover>>? find = null,
        Func<string, bool>? remove = null)
    {
        _window = window;
        _find = find ?? FindOnThisPc;
        _remove = remove ?? RecycleBin.MoveToBin;
    }

    /// <summary>The folders that are now in the Recycle Bin.</summary>
    public IReadOnlyList<string> Moved => _moved;

    public ObservableCollection<LeftoverChoice> Sure { get; } = [];

    public ObservableCollection<LeftoverChoice> Unsure { get; } = [];

    [ObservableProperty]
    public partial string Status { get; private set; } = "Looking for leftovers...";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    public partial bool IsBusy { get; private set; }

    public bool HasChoice => Sure.Concat(Unsure).Any(choice => choice.IsChosen);

    private bool CanRemove => !IsBusy && HasChoice;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            IReadOnlyList<Leftover> found = await Task.Run(() => _find(cancellationToken), cancellationToken);
            Sure.Clear();
            Unsure.Clear();
            foreach (Leftover item in found)
            {
                var choice = new LeftoverChoice(item);
                choice.PropertyChanged += (_, _) => RemoveCommand.NotifyCanExecuteChanged();
                (item.IsSure ? Sure : Unsure).Add(choice);
            }

            Status = found.Count == 0
                ? "No leftover folders were found."
                : "Choose what to remove. Chosen folders go to the Recycle Bin.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private async Task RemoveAsync()
    {
        LeftoverChoice[] chosen = [.. Sure.Concat(Unsure).Where(choice => choice.IsChosen)];
        long bytes = chosen.Sum(choice => choice.Item.Bytes);
        if (!_window.Ask(Dialogs.RemoveLeftovers(chosen.Length, SystemTelemetry.FormatBytes(bytes))))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var kept = new List<string>();
            foreach (LeftoverChoice choice in chosen)
            {
                if (await Task.Run(() => _remove(choice.Item.Path)))
                {
                    _moved.Add(choice.Item.Path);
                    Sure.Remove(choice);
                    Unsure.Remove(choice);
                }
                else
                {
                    kept.Add(choice.Item.Path);
                }
            }

            Status = kept.Count == 0
                ? $"Moved {chosen.Length} to the Recycle Bin. Cleaning keeps them there until you open the app again."
                : $"Moved {chosen.Length - kept.Count} to the Recycle Bin. Kept, maybe in use: {string.Join(", ", kept)}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static IReadOnlyList<Leftover> FindOnThisPc(CancellationToken cancellationToken)
    {
        LeftoverRoots roots = LeftoverRoots.ForThisUser();
        AppInventory apps = AppInventory.Read();
        return Leftovers.Find(roots, apps, NamesInUse(roots), Leftovers.Load(Leftovers.MemoryFile), cancellationToken);
    }

    // Running programs, services, program folders and commands: a folder with one of these names is not a leftover.
    private static List<string> NamesInUse(LeftoverRoots roots)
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
            Path.Combine(roots.Local, "Programs"),
        })
        {
            if (Directory.Exists(folder))
            {
                names.AddRange(Directory.EnumerateDirectories(folder, "*", options).Select(Path.GetFileName).OfType<string>());
            }
        }

        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Directory.Exists(folder))
            {
                names.AddRange(Directory.EnumerateFiles(folder, "*.exe", options).Select(Path.GetFileNameWithoutExtension).OfType<string>());
            }
        }

        return names;
    }
}
