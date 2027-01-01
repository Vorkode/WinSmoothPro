# Privacy Policy — WinSmooth Pro

**Effective date:** January 2, 2027

WinSmooth Pro is a local Windows desktop utility. Your privacy is respected by design:

- **No personal data collection:** WinSmooth Pro does not collect, transmit, sell, or share personal information, analytics, or telemetry.
- **No network tracking:** The application runs locally on your PC and does not upload usage statistics or any data about you or your PC.
- **Optional update check (Lite and Portable only):** If you allow it, the app downloads the latest release list from GitHub when it starts, and downloads a new version only after you approve it. GitHub sees your IP address, as with any download. You can turn this off with the **Updates** button. The Microsoft Store edition never does this.
- **Local settings & logs only:** Your Light/Dark theme preference is stored locally in `%LOCALAPPDATA%\WinSmoothPro\theme.txt`, and your update-check choice in `updates.txt` in the same folder. The Lite and Portable editions also keep a list of installed apps and their data folders in `apps.json` there, to find what a removed app leaves behind. It never leaves your PC. Activity and redacted developer diagnostic logs are kept in memory during your session and are only written to disk if you explicitly choose **Save as file** in the Run Log window, to the file location you select. The log names the apps that were closed, so check it before you share it.
- **User-initiated cleanup only:** Every scan, cleanup, removal of leftover folders, Windows Update cleanup, page file reset, background app shutdown, memory trim, or restart happens only when you start it.

For security or privacy questions, see [SECURITY.md](SECURITY.md) or open an issue at https://github.com/Vorkode/WinSmoothPro/issues.
