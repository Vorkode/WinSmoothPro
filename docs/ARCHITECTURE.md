# Architecture

WinSmooth Pro is a WPF app on .NET 10 (`net10.0-windows`). Scans, cleanups and memory trims run in the background, so the window stays usable while they work.

## Project structure

```text
WinSmoothPro/
├── App.xaml                        # Startup and the last handler for unexpected errors
├── MainWindow.xaml                 # Main window: Standard and Advanced mode, results, gauges
├── RunLogWindow.xaml               # Activity log and technical details
├── LeftoversWindow.xaml            # Folders left behind by removed apps
├── ThemedDialog.xaml               # Questions, messages and the About box
├── app.manifest                    # asInvoker, Windows 10/11, PerMonitorV2 DPI
├── WinSmoothPro.csproj             # App version and build settings
├── global.json                     # Keeps the build on .NET 10 and selects the test runner
├── build.ps1                       # All checks, both builds, the tests and the release files
├── Assets/                         # Icons, badges and the public update keys
├── Themes/
│   ├── DarkTheme.xaml              # Violet dark colors
│   ├── LightTheme.xaml             # Violet light colors
│   ├── ContrastTheme.xaml          # Windows high contrast colors
│   ├── Controls.xaml               # Control styles shared by every window
│   └── *.cs                        # Small controls for the rows and texts
├── Services/
│   ├── AppCacheLocator.cs          # Finds app and developer tool caches by their known layout
│   ├── AppInfo.cs                  # App name and version, read from the build
│   ├── AppRestart.cs               # Restarts as Administrator (not in the Store edition)
│   ├── AppRuntime.cs               # Tells the Store edition from the desktop editions
│   ├── AppWindows.cs               # Lists open windows and asks them to close
│   ├── BoundedLogBuffer.cs         # Log in memory, 500 lines at most
│   ├── CleanupEngine.cs            # Scans and cleans; also flushes the DNS cache
│   ├── DeliveryOptimizationCache.cs # Clears the Delivery Optimization cache through Windows
│   ├── DiagnosticLog.cs            # Technical log lines without the account name
│   ├── DllSearchPath.cs            # Loads Windows DLLs from System32 only
│   ├── InstalledApps.cs            # Installed programs and Store packages, from the registry
│   ├── IWindowService.cs           # What the view models need from the window
│   ├── Leftovers.cs                # Finds folders that no installed app owns
│   ├── NativeMemoryEngine.cs       # Trims working sets; purges the standby list (not in the Store edition)
│   ├── PageFileReset.cs            # Wipes the page file once at the next restart (not in the Store edition)
│   ├── ProcessManager.cs           # Closes user apps and knows which processes to leave alone
│   ├── RecycleBin.cs               # Size, emptying, and moving folders into it
│   ├── RingGeometryHelper.cs       # Draws the arcs of the gauges
│   ├── SafeDelete.cs               # Deletes through a checked handle, so a link cannot redirect it
│   ├── SystemTelemetry.cs          # Memory and disk numbers, and the Administrator check
│   ├── TextScale.cs                # Follows the Windows text size setting
│   ├── ThemeManager.cs             # Switches the theme and remembers it
│   ├── UpdateManifest.cs           # Checks the signature and contents of update.json
│   ├── UpdatePreference.cs         # Remembers whether to check for updates at startup
│   ├── UpdateService.cs            # Downloads, checks and installs an update
│   ├── WindowHelper.cs             # Title bar and border colors
│   ├── WindowService.cs            # Shows the dialogs for the view models
│   ├── WindowsUpdateLeftovers.cs   # Old update logs, replaced files, Windows.old (not in the Store edition)
│   └── Wmi.cs                      # Helper for Windows management queries
├── ViewModels/
│   ├── MainViewModel.cs            # Runs scans and cleanups; owns the other view models
│   ├── UpdateViewModel.cs          # Update check, download and restart (Lite and Portable)
│   └── ...                         # Options, progress, review, gauges, log and layout
├── msix/                           # Package manifest for the Microsoft Store
├── tests/                          # xUnit v3 tests
├── docs/                           # This file and the code signing guide
├── samples/                        # Scripts to check a download and to make a shortcut
└── .github/                        # Build, security scans, release and templates
```

## Window and logic

`MainWindow.xaml.cs` looks after the window only: size, theme, timer and the log window. Everything the window shows is bound to `MainViewModel`, using the MVVM Community Toolkit. The view models open dialogs only through `IWindowService`, so the tests run without a window.

`CleanupEngine.ScanAsync`, `CleanupEngine.ExecuteCleanAsync` and `NativeMemoryEngine.CleanMemoryAsync` do their work on background threads and report a percentage and a short text back to the window.

## Desktop and Store editions

`app.manifest` asks for normal user rights (`asInvoker`). In the Lite and Portable editions you can restart the app as Administrator for the standby list, `%SystemRoot%\Prefetch`, the Windows Update cache and the other protected items.

The Store package is built with `-p:StoreEdition=true`. That build contains no code to restart as Administrator, purge the standby list, reset the page file or run the Windows Update tools. It still trims working sets and cleans files and browser caches. Newer Windows versions let only Administrators flush the DNS cache, so there the Store edition reports that step as not done.

## Safety rules

- **Closing apps:** `ProcessManager.CloseUserAppsAsync` finishes before any cleaning starts. It sends `WM_CLOSE` to every app window and asks again before it stops an app that keeps a window open. Of `explorer.exe` it closes only the folder windows. Session 0 and the processes in `ProcessManager.ProtectedProcesses` are left alone.
- **Browsers:** Only known cache folders are cleaned: `Cache`, `Code Cache`, `GPUCache`, the shader and component caches, `Shared Dictionary`, `Service Worker\CacheStorage`, and `cache2`, `startupCache` and `thumbnails` in Firefox. Cookies, passwords, bookmarks and history are somewhere else and are not touched.
- **App caches:** `AppCacheLocator` knows the Chromium profile layout and a fixed list of developer tools. The word "cache" in a folder name is never enough. `Package Cache`, `WebCache` and the `LocalCache` of a Store app can hold files or logins that are still needed, so they stay.
- **Leftovers:** Only folders that no installed app seems to own are listed, never key or Windows folders. The ones you pick go to the Recycle Bin, and cleaning leaves them there.
- **Windows files:** `WindowsUpdateLeftovers` leaves these to `Dism.exe` and Disk Cleanup instead of deleting them itself.
- **Files in use:** They are skipped and counted, and the cleanup goes on.
