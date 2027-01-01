# Privacy Policy for WinSmooth Pro

**Effective date:** January 2, 2027

WinSmooth Pro runs on your PC and does not collect, send, sell or share any information about you or your PC. It has no analytics and no telemetry.

## Update check

Only the Lite and Portable editions have one. If you allow it, the app asks GitHub for the latest release when it starts. It also asks when you press **Updates**, where you can turn the check at startup off. A new version is downloaded only after you approve it. GitHub sees your IP address, as with any download. The Microsoft Store edition never does this.

## What is stored on your PC

These files are in `%LOCALAPPDATA%\WinSmoothPro` and never leave your PC:

- `theme.txt`: the light or dark theme you chose
- `updates.txt`: whether to check for updates (Lite and Portable)
- `apps.json`: a list of installed apps and their data folders, used to find what a removed app leaves behind (Lite and Portable)

The activity log is kept in memory and is gone when you close the app. It is written to a file only if you choose **Save as file** in the **Activity log** window. Your Windows account name is hidden in it, but it names the apps that were closed, so read it before you share it.

## What starts a cleanup

Only you. The app never scans, cleans, closes apps, trims memory or restarts the PC by itself. When they start, the Lite and Portable editions only compare the installed apps with the list above, to tell you when a removed app left folders behind.

## Questions

Open an issue at https://github.com/Vorkode/WinSmoothPro/issues. For security problems, see [SECURITY.md](SECURITY.md).
