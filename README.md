# WinSmooth Pro

<p>
  <a href="https://apps.microsoft.com/detail/9NSCMGBHTMNJ"><img src="Assets/badges/microsoft-store.svg" alt="Microsoft Store" height="22"></a>&nbsp;
  <a href="https://github.com/Vorkode/WinSmoothPro/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Vorkode/WinSmoothPro/ci.yml?style=flat&logo=githubactions&logoColor=34D399&label=CI&labelColor=181B32&color=10B981" alt="CI Build" height="22"></a>&nbsp;
  <a href="https://github.com/Vorkode/WinSmoothPro/releases/latest"><img src="https://img.shields.io/github/v/release/Vorkode/WinSmoothPro?style=flat&logo=github&logoColor=C4B5FD&label=Release&labelColor=181B32&color=7C3AED" alt="Release" height="22"></a>&nbsp;
  <a href="LICENSE"><img src="Assets/badges/license-gplv3.svg" alt="License: GPL v3" height="22"></a>&nbsp;
  <a href="#requirements"><img src="Assets/badges/dotnet-wpf.svg" alt=".NET 10 WPF x64" height="22"></a>
</p>

WinSmooth Pro cleans temporary files, browser and app caches and other leftovers on Windows 10 and 11, and can free up memory. It is a small desktop app written in C# with WPF on .NET 10. It collects nothing and uploads nothing. The Lite and Portable editions go online only to look for updates, and only if you allow it.

## What it cleans

**Standard mode**

- Your Temp folder: items older than 24 hours, or older than 1 hour when all apps were closed first
- `%SystemRoot%\Temp` and `SystemTemp`: items older than 24 hours
- Caches of Chrome, Edge, Brave, Vivaldi, Opera, Opera GX and Firefox
- Caches of Electron and WebView2 apps such as Discord and Teams, and of NuGet, npm, pip, uv, pnpm and Go
- The DNS cache (newer Windows versions allow this only for Administrators)
- Memory trim, off by default

**Advanced mode** adds

- Crash dumps and Windows Error Reporting files, for your account and the whole PC
- DirectX, NVIDIA, AMD and Intel shader caches
- The Recycle Bin
- The Windows standby list (Lite and Portable, as Administrator)
- Prefetch and the Windows Update cache, off by default (Lite and Portable, as Administrator)

**Lite and Portable, as Administrator,** can also

- list folders that removed apps left behind and move the ones you pick to the Recycle Bin. Folders that hold keys are never listed, and later cleanups leave the moved folders in the bin until WinSmooth Pro is opened again.
- run Windows Update Cleanup for old logs and replaced update files, and remove a previous Windows installation (`Windows.old`). Both use Windows' own tools and are off by default.
- wipe the page file once, at the next restart.
- clean and then offer to restart.

The Store edition has none of these Administrator features. They are not compiled into it.

## What to expect

- Nothing is deleted before you have seen a review. It lists every step and marks what cannot be undone.
- Browser passwords, cookies, bookmarks and history stay. Only the cache folders are cleaned.
- **Close apps first** warns you to save your work, asks open apps to close and stops the ones left in the background. Windows, security, driver, VPN and accessibility programs keep running.
- `Esc` cancels a scan or a cleanup. Windows Update Cleanup is the exception, because Windows cannot stop it halfway.
- Files that are in use are skipped.
- There is a light, a dark and a high contrast theme, and live gauges for memory and the system drive.

## Download

### GitHub (newest version)

1. Get a file from the [latest release](https://github.com/Vorkode/WinSmoothPro/releases/latest):
   - `WinSmooth-Portable.exe` runs on its own. Choose this one if you are not sure.
   - `WinSmooth-Lite.exe` is much smaller, but needs the .NET 10 Desktop Runtime.
2. To check the download, copy it and `SHA256SUMS.txt` into your copy of this repository and run:
   ```powershell
   .\samples\verify-checksum.ps1 -ExePath ".\WinSmooth-Portable.exe" -ChecksumFile ".\SHA256SUMS.txt"
   ```
3. Run the EXE. The files are not code-signed, so Windows may warn that the publisher is unknown.

The **Updates** button looks for a new version and lets you turn the check at startup on or off. An update is installed only after you approve it.

### Microsoft Store

[Get WinSmooth Pro from the Microsoft Store](https://apps.microsoft.com/detail/9NSCMGBHTMNJ), or run:

```powershell
winget install 9NSCMGBHTMNJ -s msstore
```

## How to use

1. Choose **Standard** for everyday cleaning or **Advanced** for more options.
2. Some options need **Restart as Administrator**.
3. Tick what you want to clean and press **Scan** (or `F5`) to see the sizes.
4. Press **Review and clean**, read what will happen, then confirm. Save your work first if **Close apps first** is on.
5. In Advanced mode, as Administrator, **Clean and restart** cleans and then offers to restart.
6. Open **Log** to see each step, its time and the space freed.

## Requirements

- Windows 10 (2004, build 19041) or later, or Windows 11, 64-bit. Microsoft [supports .NET 10](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md) on Windows 10 only in its LTSC editions.
- The .NET 10 Desktop Runtime for the Lite edition. Portable and Store bring their own.
- No Administrator rights, unless you want the options that need them.

## Build from source

You need [Git](https://git-scm.com/) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The Windows SDK is needed only for the `.msix` package. Visual Studio is not required.

```powershell
git clone https://github.com/Vorkode/WinSmoothPro.git
cd WinSmoothPro
.\build.ps1
```

`build.ps1` checks the version numbers, licenses, vulnerable packages and formatting, builds both the desktop and the Store version, and runs the tests.

To make the release files as well:

```powershell
.\build.ps1 -Release
```

They go to `release-assets`: the Lite EXE, the Portable EXE, the Store MSIX and `SHA256SUMS.txt`. The script removes its own build folders when it finishes.

## Publish a release

1. Set the same version in `WinSmoothPro.csproj`, `app.manifest` and `msix/Package.appxmanifest`.
2. Add the version to `CHANGELOG.md` and bring every document up to date.
3. Run `.\build.ps1`, then merge the change into `main` through a pull request and wait for all checks.
4. Create a signed tag that matches the version (`vX.Y.Z`) and push it. GitHub Actions builds the files, signs the update file and publishes the release.

The keys are explained in [Code signing](docs/CODE_SIGNING.md).

## More

- [Architecture](docs/ARCHITECTURE.md)
- [Code signing](docs/CODE_SIGNING.md)
- [Privacy policy](PRIVACY.md)
- [Security policy](SECURITY.md)
- [Changelog](CHANGELOG.md)
- [Third-party licenses](THIRD-PARTY-LICENSES.md)

## License

Copyright (C) 2026-2027 Vorkode

[![GNU GPLv3 logo](Assets/gplv3-127x51.png)](LICENSE)

WinSmooth Pro is free software under the GNU General Public License, version 3 only, as published by the Free Software Foundation. You may redistribute and modify it under those terms. It comes with ABSOLUTELY NO WARRANTY. See [LICENSE](LICENSE).
