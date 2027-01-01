# WinSmooth Pro

<p>
  <a href="https://apps.microsoft.com/detail/9NSCMGBHTMNJ"><img src="Assets/badges/microsoft-store.svg" alt="Microsoft Store" height="22"></a>&nbsp;
  <a href="https://github.com/Vorkode/WinSmoothPro/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Vorkode/WinSmoothPro/ci.yml?style=flat&logo=githubactions&logoColor=34D399&label=CI&labelColor=181B32&color=10B981" alt="CI Build" height="22"></a>&nbsp;
  <a href="https://github.com/Vorkode/WinSmoothPro/releases/latest"><img src="https://img.shields.io/github/v/release/Vorkode/WinSmoothPro?style=flat&logo=github&logoColor=C4B5FD&label=Release&labelColor=181B32&color=7C3AED" alt="Release" height="22"></a>&nbsp;
  <a href="LICENSE"><img src="Assets/badges/license-gplv3.svg" alt="License: GPL v3" height="22"></a>&nbsp;
  <a href="#requirements"><img src="Assets/badges/dotnet-wpf.svg" alt=".NET 10 WPF x64" height="22"></a>
</p>

**WinSmooth Pro** is a lightweight, native **Windows 10 & 11** cleanup and memory utility built with **C# / .NET 10 WPF**. It runs locally with zero telemetry (the only network use is an optional update check in the Lite and Portable editions), offering Fluent Dark & Light themes, live RAM and system disk gauges, multi-browser cache cleanup, removal of app and Windows Update leftovers, native DNS flushing, and safe memory trimming.

## Features

- **Fluent Dark & Light Themes:** Violet Windows 11 design with matching native title bars, dual circular RAM/disk telemetry gauges, a 1-click Light/Dark switch and Windows high contrast support.
- **Responsive Async Engine:** Scans, cleanups, graceful app closures, and memory trims run off the UI thread with `Esc` cancel support (Windows Update Cleanup cannot be stopped halfway) and automatic telemetry pause (`0%` CPU) when minimized.
- **Standard & Advanced Modes:**
  - **Standard:** `%TEMP%` (items older than 24 hours, or 1 hour once all apps are closed), `%SystemRoot%\Temp` and `SystemTemp` (items older than 24 hours), browser caches, app and developer caches (Electron and WebView2 apps, NuGet, npm, pip, uv, pnpm, Go), optional working-set trim (off by default), and native DNS cache flush (Administrator mode on newer Windows versions).
  - **Advanced:** Adds crash dumps and Windows Error Reporting (WER) files for your account and the whole PC, DirectX, NVIDIA, AMD and Intel shader caches, Recycle Bin, and (when elevated in desktop EXEs) kernel Standby List purging, plus Prefetch and Windows Update caches as a separate option that is off by default.
- **Leftovers from Removed Apps** (Lite and Portable, as Administrator): lists folders that no installed app seems to own and moves the ones you choose to the Recycle Bin, never folders that hold keys. Cleaning keeps them there until the app is opened again.
- **Windows Update** (Lite and Portable, as Administrator): Windows Update Cleanup removes old update logs and replaced update files, and a previous Windows installation (`Windows.old`) can be removed. Both are off by default and use Windows' own tools.
- **Page File Reset & Restart** (Lite and Portable, as Administrator): can wipe the page file at the next restart, once, and offers **Clean and restart**.
- **Review Before Cleaning:** Every cleanup first shows what will happen and marks what is deleted for good. The log shows the time of each step and the space freed.
- **Safe App & Browser Handling:** After a "save your work" warning, asks every open app to close and stops the ones left in the background, while shielding Windows, security, driver and accessibility programs; clears browser caches only (**Chrome, Edge, Brave, Vivaldi, Opera, Opera GX, Firefox**) without touching passwords, cookies, or bookmarks.
- **Native Windows APIs & Store Isolation:** Uses `EmptyWorkingSet` and `dnsapi.dll!DnsFlushResolverCache` directly (no hidden `ipconfig.exe` child processes). Microsoft Store MSIX builds (`-p:StoreEdition=true`) compile out UAC self-elevation, kernel standby purging, leftovers removal, the Windows Update tools and the page file reset completely.

## Download & Install

### GitHub Releases (newest version)

1. Download from the [Latest Release](https://github.com/Vorkode/WinSmoothPro/releases/latest):
   - `WinSmooth-Portable.exe` runs on its own. Choose this one if you are not sure.
   - `WinSmooth-Lite.exe` is much smaller, but needs the .NET 10 Desktop Runtime.
2. *(Optional)* Check the download against `SHA256SUMS.txt`. Copy both files into your copy of this repository and run:
   ```powershell
   .\samples\verify-checksum.ps1 -ExePath ".\WinSmooth-Portable.exe" -ChecksumFile ".\SHA256SUMS.txt"
   ```
3. Run the EXE. The Lite and Portable editions can check for new versions with the **Updates** button and install one only after you approve it.

### Microsoft Store

- [Get WinSmooth Pro on Microsoft Store](https://apps.microsoft.com/detail/9NSCMGBHTMNJ), or run `winget install 9NSCMGBHTMNJ`.
- The Store edition has no leftover folder removal, Windows Update tools, page file reset or Administrator mode.

## How to Use

1. Choose **Standard** for everyday cleaning or **Advanced** for more options.
2. For the options that need it, press **Restart as Administrator**.
3. Tick what you want to clean, then press **Scan** to see the sizes.
4. Press **Review and clean**, read what will happen, then confirm. Save your work first if **Close apps first** is on.
5. In Advanced mode, as Administrator, **Clean and restart** cleans and then offers to restart.
6. Open **Log** to see each step, its time and the space freed.

## Requirements

- **OS:** Windows 10 (2004 / build 19041+) or Windows 11 (64-bit `x64`)
- **Runtime:** Built into the Portable EXE and the Store package; the Lite EXE needs the `.NET 10` Desktop Runtime
- **Privileges:** Standard user by default (`asInvoker`); Administrator only when you ask for it, in the Lite and Portable editions

## Build from Source

You need [Git](https://git-scm.com/) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The Windows SDK is needed only for the `.msix` package. Visual Studio is not required.

1. Get the code:
   ```powershell
   git clone https://github.com/Vorkode/WinSmoothPro.git
   ```
2. Open the folder:
   ```powershell
   cd WinSmoothPro
   ```
3. Check everything (versions, licences, vulnerable packages, formatting, both builds and the tests):
   ```powershell
   .\build.ps1
   ```
4. Make the release files in `release-assets` (Lite EXE, Portable EXE, Store MSIX and `SHA256SUMS.txt`):
   ```powershell
   .\build.ps1 -Release
   ```

The script removes its build folders when it finishes.

## Publishing a Release

1. Set the same version in `WinSmoothPro.csproj`, `app.manifest` and `msix/Package.appxmanifest`.
2. Add the version to `CHANGELOG.md` and bring every document up to date.
3. Run `.\build.ps1`, then merge the change into `main` through a pull request and wait for all checks.
4. Create a signed tag that matches the version (`vX.Y.Z`) and push it. GitHub Actions builds, signs the update file and publishes the release.

The signing keys are described in [Code Signing & Store Packaging](docs/CODE_SIGNING.md).

## Build Toolchain

- **SDK & Runtime:** `.NET 10.0 LTS` (`net10.0-windows`; `global.json` keeps every build on .NET 10)
- **UI Framework:** Windows Presentation Foundation (WPF) with the MVVM Community Toolkit
- **Tests:** `xUnit v3` on `Microsoft.Testing.Platform`
- **CI / Security:** GitHub Actions (`windows-latest`), CodeQL, Gitleaks, Dependency Review, Dependabot

## Documentation

- [Architecture & Safety](docs/ARCHITECTURE.md)
- [Code Signing & Store Packaging](docs/CODE_SIGNING.md)
- [Privacy Policy](PRIVACY.md)
- [Security Policy](SECURITY.md)
- [Changelog](CHANGELOG.md)
- [Third-Party Licenses](THIRD-PARTY-LICENSES.md)

## License

Copyright (C) 2026-2027 Vorkode

[![GNU GPLv3 logo](Assets/gplv3-127x51.png)](LICENSE)

This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License as published by the Free Software Foundation, version 3 only. See [LICENSE](LICENSE) for details.

This program comes with ABSOLUTELY NO WARRANTY. It is free software under the GNU GPL v3.
