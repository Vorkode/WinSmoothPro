using System;
using System.Threading.Tasks;
using WinSmoothPro.ViewModels;

namespace WinSmoothPro.Services;

/// <summary>What the view models need from the window. Tests use a stand-in, so no window has to open.</summary>
public interface IWindowService
{
    /// <summary>Shows a pop-up and returns true when its main button was chosen.</summary>
    bool Ask(DialogSpec dialog);

    void ShowInfo(string title, string message);

    void ShowWarning(string title, string message);

    /// <summary>Runs a question on the window's own thread, so a background task can ask it.</summary>
    Task<bool> AskFromBackgroundAsync(Func<bool> question);

    void CloseApp();

    void ShowLeftovers();

    /// <summary>Asks Windows to restart, without forcing any app closed.</summary>
    void Restart();
}
