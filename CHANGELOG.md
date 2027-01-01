# Changelog

All notable changes to **WinSmooth Pro** are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.4.4] - 2027-01-02

### Added
- List of folders left behind by removed apps. Chosen folders go to the Recycle Bin, and cleaning keeps them there until the app is opened again.
- Notice when a removed app left folders behind.
- Windows Update Cleanup and removal of previous Windows installations, through Windows' own tools.
- Clean and restart.

### Changed
- The review lists the page file reset and says that its size stays about the same.
- The review sets apart what is deleted for good.
- Advanced options are in groups, and the smaller buttons sit side by side.
- The scan counts old Windows update logs, and says "or more" when Windows itself does part of the cleaning.
- Prefetch and the Windows Update cache show their own size.
- The log gives each step its real time, the space freed, and how many kept files it does not list.
- Scroll bars are easier to see, and switches follow the Windows animation setting.

### Fixed
- Old Windows update logs that administrators may delete but not change are now removed.
- Folders that Windows keeps for itself no longer make an Administrator cleanup look incomplete.
- The notice about a removed app names only folders that the list also shows.
- A second cleanup right after Windows Update Cleanup no longer keeps more temporary files than the first.

## [1.4.3] - 2027-01-02

Not released on its own; its changes are part of 1.4.4.

### Added
- Cleanup of old Windows update logs, as Administrator.
- Option to wipe the page file at the next restart.
- Free disk space before and after a cleanup.
- Support for a second update key.

### Changed
- Administrator notices show only when they apply, and the result names what was not done.
- Signing helpers and more virtual machine programs are never closed.

### Fixed
- Cleaning no longer follows a linked parent folder.
- Files that a program has open are kept and no longer counted as deleted.
- Space freed is measured on disk, not by file length.
- Files waiting for the next restart are kept.
- Windows Update is checked again right before its files are cleaned, without freezing the window.

## [1.4.2] - 2026-12-31

### Added
- Recycle Bin size in the scan.

### Changed
- New violet design for every window, with light, dark and high contrast themes, larger text and no glare.
- Faster scan.
- Review and clean now always shows what will be done first.

### Fixed
- Delivery Optimization files are now found and cleaned.
- Windows DLLs are loaded only from the system folder.
- Folders that cannot be read no longer show as 0 B or as cleaned.
- Elevating with another account no longer cleans that account's files.
- Restarting as Administrator keeps your mode and choices.
- Old scan sizes are cleared when you change a choice.
- Cancelling keeps the results of what was already done.
- DNS flush without Administrator rights is no longer reported as a failure.
- Windows Update is checked more reliably.
- Progress bar animation and wording.

## [1.4.1] - 2026-12-31

### Changed
- The publisher name and all project links now use Vorkode, the new GitHub account name.

## [1.4.0] - 2026-12-25

### Added
- New "App & developer caches" option, on by default: cleans the rebuildable caches of Electron and WebView2 apps (such as Discord and Teams), NuGet, npm, pip, uv, pnpm and Go.
- Browser cleaning now also covers component, shader and shared-dictionary caches, Opera's second data folder, and Firefox startup and thumbnail caches.
- Shader cleaning now also covers AMD, Intel and more NVIDIA folders.
- Detailed system cleanup now covers error reports and crash dumps for the whole PC: `ProgramData` WER reports, `Minidump`, `LiveKernelReports` and `MEMORY.DMP`. Administrator mode is needed to clean all of them.
- Temporary folder cleanup now covers `Windows\SystemTemp`.
- The run log now names the apps that were closed or kept running, and unexpected errors.
- The DNS flush now shows how many entries the cache had before and after.
- The layout now adapts to the window. On low screens, plain numbers replace the gauges so the results stay readable. In a narrow window, header buttons show only their icon. On wide monitors, the content stays centered.

### Changed
- "Close all apps first" now closes every app before cleaning starts, including tray apps, terminals, editors, Store apps and File Explorer windows. Windows, security, driver, VPN and accessibility programs keep running.
- You are warned to save your work first, and asked again before an app that keeps a window open is stopped. The second question highlights No, which cancels the cleanup.
- Once all apps are closed, your Temp folder keeps only files from the last hour instead of 24 hours. The 24-hour limit still applies while an installer is running or waiting for a restart.
- Download files now have short names without a version number: `WinSmooth-Lite.exe`, `WinSmooth-Portable.exe` and `WinSmooth-Store.msix`. v1.4.x releases also carry the old names, so v1.3.x can update itself.
- Folders that Windows blocks are now reported, with a note when Administrator mode would help.
- Buttons and options that cannot be used at the moment now look switched off.
- The app now uses the MVVM Community Toolkit inside.
- Releases are now built with a fixed .NET 10 SDK version line, and only after all tests pass.

### Fixed
- The DNS flush no longer says "Succeeded" when Windows ignored it. Newer Windows versions allow it only for Administrators, and the app now says so.
- The DNS option no longer mentions a network refresh that never happened.
- The result now says when a step was not completed, and no longer lists the Recycle Bin as skipped when emptying it failed.
- The memory cleaner reports the Standby List as purged only when Windows really purged it.
- The result of the last run no longer stays on screen while a new one is running.
- The window now fits on small or strongly scaled screens, such as Full HD at 150%.
- "Elevate" and an update can no longer interrupt a running scan or cleanup.
- Automatic update checks can now also be turned off while an update is waiting.
- An interrupted update download is removed at the next start.
- The Portable edition no longer tries to delete the files it is running from.
- The run log hides the Windows account name in every message.
- The diagnostics no longer count a successful first DNS flush as a retry.

## [1.3.1] - 2026-12-24

### Changed
- The Profiles button now has an icon, matching the other header buttons.

## [1.3.0] - 2026-12-24

### Added
- Optional update check for the Lite and Portable editions, with signed downloads that install only after you approve.

## [1.2.2] - 2026-12-23

### Security
- Cleanup now deletes through a verified file handle, so a folder swapped for a link during cleaning cannot cause deletion outside the cleanup folder.

## [1.2.1] - 2026-12-23

### Changed
- Selection, progress and telemetry now use view models and data binding, and the version shown in the app comes from the build.
- Memory trimming is now off by default, and Standard mode has separate DNS and memory options.
- "Select all" no longer ticks Prefetch and Windows Update caches, and cleaning them is blocked while Windows installs updates.
- Prefetch and Windows Update caches moved to a separate Advanced option that is off by default and asks for confirmation.
- Temporary folder cleanup now keeps files and folders created or changed in the last 24 hours.

## [1.2.0] - 2026-12-22

### Highlights
- **Fluent Dark & Light Indigo-Purple UI:** Dynamic `Themes/DarkTheme.xaml` and `Themes/LightTheme.xaml` palettes with a 1-click Light/Dark header toggle, seamless Windows 11 DWM title bar and border tinting across all windows, and local theme persistence (`%LOCALAPPDATA%\WinSmoothPro\theme.txt`).
- **Dual Circular Telemetry Gauges & SettingsCard Controls:** Live RAM and system disk radial arc gauges (`RingGeometryHelper`), Fluent vector icons, ToggleSwitch cleanup cards, and matching `ThemedDialog` and `RunLogWindow` styling.
- **Microsoft Store Edition Isolation (`-p:StoreEdition=true`):** Compile-time and runtime packaged MSIX detection (`AppRuntime`) that compiles out UAC self-elevation (`runas`) and kernel Standby List purging (`NtSetSystemInformation`) in Store MSIX packages while keeping standard-user cleanup and working-set trimming fully functional.
- **Native Windows Cleanup & Safety:** Direct `dnsapi.dll!DnsFlushResolverCache` DNS flushing (no `ipconfig.exe` subprocesses), safe reparse-point-aware temp/browser/shader cleanup, graceful user-app shutdown with core Windows OS protection, and full `CancellationToken` support (`Esc` to cancel).
- **Performance, Accessibility & Quality:** Automatic telemetry pause when minimized (`0%` idle CPU), cached gauge geometry updates, single reusable `RunLogWindow` with persistent `Clear`, `AutomationProperties.Name` screen-reader support, deterministic release builds with path mapping, automated `build.ps1` version-sync and license verification, and 21 xUnit v3 tests.
