using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using WinSmoothPro.ViewModels;

namespace WinSmoothPro.Services;

/// <summary>Shows the themed dialogs on top of the main window.</summary>
public sealed class WindowService(Window owner) : IWindowService
{
    public bool Ask(DialogSpec dialog) => ThemedDialog.Run(owner, dialog);

    public void ShowInfo(string title, string message) => ThemedDialog.ShowInfo(owner, title, message);

    /// <summary>A warning raised while the app starts waits until the window is on screen.</summary>
    public void ShowWarning(string title, string message)
    {
        if (owner.IsLoaded)
        {
            ThemedDialog.ShowWarning(owner, title, message);
            return;
        }

        void ShowWhenRendered(object? sender, EventArgs e)
        {
            owner.ContentRendered -= ShowWhenRendered;
            ThemedDialog.ShowWarning(owner, title, message);
        }

        owner.ContentRendered += ShowWhenRendered;
    }

    public Task<bool> AskFromBackgroundAsync(Func<bool> question) => owner.Dispatcher.InvokeAsync(question).Task;

    public void CloseApp() => Application.Current.Shutdown();

    public IReadOnlyList<string> ShowLeftovers()
    {
        var window = new LeftoversWindow { Owner = owner };
        window.ShowDialog();
        return window.Moved;
    }

    public void Restart()
    {
        using var restart = Process.Start(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0");
    }
}
