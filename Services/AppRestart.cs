using System;
using System.Globalization;
using System.Security.Principal;
#if !STORE_EDITION
using System.ComponentModel;
using System.Diagnostics;
#endif

namespace WinSmoothPro.Services;

/// <summary>Every switch in the window, so that a restart can keep them.</summary>
[Flags]
public enum CleanupSwitches
{
    None = 0,
    KillApps = 1,
    NormalTemp = 1 << 1,
    Browsers = 1 << 2,
    AppCaches = 1 << 3,
    QuickDns = 1 << 4,
    QuickRam = 1 << 5,
    DetailedSystem = 1 << 6,
    ProtectedCaches = 1 << 7,
    StandbyMemory = 1 << 8,
    ShaderThumb = 1 << 9,
    DnsFlush = 1 << 10,
    RecycleBin = 1 << 11,
    PageFile = 1 << 12,
    UpdateLeftovers = 1 << 13,
    OldWindows = 1 << 14,
    All = (1 << 15) - 1,
}

/// <summary>What the copy started as Administrator takes over: who started it, the mode and the switches.</summary>
public sealed record RestartState(string UserSid, bool IsAdvancedMode, CleanupSwitches Switches)
{
    private const string Marker = "--restart";
    private const string Advanced = "advanced";
    private const string Standard = "standard";

    public string[] ToArguments() =>
    [
        Marker,
        UserSid,
        IsAdvancedMode ? Advanced : Standard,
        ((int)Switches).ToString(CultureInfo.InvariantCulture),
    ];

    /// <summary>Returns null unless the arguments are exactly what <see cref="ToArguments"/> writes.</summary>
    public static RestartState? Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args is not [Marker, string sid, (Advanced or Standard) and string mode, string number] ||
            !IsSid(sid) ||
            !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int switches) ||
            (switches & ~(int)CleanupSwitches.All) != 0)
        {
            return null;
        }

        return new RestartState(sid, mode == Advanced, (CleanupSwitches)switches);
    }

    private static bool IsSid(string text)
    {
        // The constructor also takes short names such as "BA", which this app never writes.
        if (!text.StartsWith("S-1-", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            return new SecurityIdentifier(text).Value == text;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

public static class AppRestart
{
    /// <summary>Set at startup when this copy was started by <see cref="TryStartAsAdministrator"/>.</summary>
    public static RestartState? Received { get; set; }

    public static string CurrentUserSid
    {
        get
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value ?? throw new InvalidOperationException("Windows did not say which account runs the app.");
        }
    }

    /// <summary>Starts a second copy as Administrator. Returns false if the user says no to the Windows question.</summary>
    public static bool TryStartAsAdministrator(RestartState state)
    {
#if STORE_EDITION
        return false;
#else
        ArgumentNullException.ThrowIfNull(state);
        if (Environment.ProcessPath is not string exePath)
        {
            return false;
        }

        var start = new ProcessStartInfo(exePath) { UseShellExecute = true, Verb = "runas" };
        foreach (string argument in state.ToArguments())
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using Process? started = Process.Start(start);
            return started is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
#endif
    }
}
