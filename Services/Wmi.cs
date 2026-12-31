using System;

namespace WinSmoothPro.Services;

internal static class Wmi
{
    /// <summary>Opens a WMI namespace on this computer through the Windows scripting interface.</summary>
    public static dynamic Connect(string namespacePath)
    {
        if (Type.GetTypeFromProgID("WbemScripting.SWbemLocator") is not Type type || Activator.CreateInstance(type) is not object instance)
        {
            throw new InvalidOperationException("Windows Management Instrumentation is not available");
        }

        dynamic locator = instance;
        return locator.ConnectServer(".", namespacePath);
    }
}
