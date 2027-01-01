#if !STORE_EDITION
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace WinSmoothPro.Services;

/// <summary>
/// Makes Windows wipe the page file at the next restart, once. Windows has a setting for this; a task that runs
/// at the next start switches the setting off again and removes itself.
/// </summary>
public static class PageFileReset
{
    private const string MemoryKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    private const string ValueName = "ClearPageFileAtShutdown";
    private const string TaskName = "WinSmooth Pro page file reset";
    private const int CreateOrUpdate = 6;
    private const int ServiceAccountLogon = 5;

    public static (string status, string detail) Schedule()
    {
        try
        {
            using RegistryKey? memory = Registry.LocalMachine.OpenSubKey(MemoryKey, writable: true);
            if (memory is null)
            {
                return ("Failed", "Windows has no page file setting");
            }

            // Already on by the person's own choice or a company rule, so it is not ours to switch off.
            if (memory.GetValue(ValueName) is 1 && !TaskExists())
            {
                return ("Succeeded", "Windows already wipes it at every shutdown");
            }

            // The task first: if it cannot be made, the setting is never left on.
            RegisterTask();
            memory.SetValue(ValueName, 1, RegistryValueKind.DWord);
            return ("Succeeded", "Restart to wipe it. Shut down with Fast Startup does not count");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or COMException)
        {
            return ("Failed", ex.Message);
        }
    }

    /// <summary>The task, run once by Windows itself at the next start.</summary>
    public static string TaskXml()
    {
        string system = Environment.SystemDirectory;
        string command = SecurityElement.Escape(
            $"/d /c \"\"{Path.Combine(system, "reg.exe")}\" add \"HKLM\\{MemoryKey}\" /v {ValueName} /t REG_DWORD /d 0 /f " +
            $"&& \"{Path.Combine(system, "schtasks.exe")}\" /delete /tn \"{TaskName}\" /f\"");

        return $"""
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>
              <Principals><Principal id="System"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
              </Settings>
              <Actions Context="System"><Exec><Command>{SecurityElement.Escape(Path.Combine(system, "cmd.exe"))}</Command><Arguments>{command}</Arguments></Exec></Actions>
            </Task>
            """;
    }

    private static dynamic RootFolder()
    {
        Type type = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!;
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        return service.GetFolder("\\");
    }

    private static bool TaskExists()
    {
        try
        {
            _ = RootFolder().GetTask(TaskName);
            return true;
        }
        catch (Exception ex) when (ex is COMException or FileNotFoundException)
        {
            return false;
        }
    }

    private static void RegisterTask() =>
        _ = RootFolder().RegisterTask(TaskName, TaskXml(), CreateOrUpdate, "S-1-5-18", null, ServiceAccountLogon);
}
#endif
