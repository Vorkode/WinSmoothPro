# Security Policy

## Supported versions

Only the latest release gets security fixes.

| Version | Supported |
| ------- | --------- |
| 1.4.x   | Yes       |
| < 1.4   | No        |

## How the app limits what it can do

WinSmooth Pro deletes files and closes programs, so these rules are built in:

- **Normal user rights.** `app.manifest` uses `asInvoker`. The Lite and Portable editions get Administrator rights only when you press **Restart as Administrator**. The Store edition is built with `-p:StoreEdition=true` and contains neither that button's code nor the code that purges the standby list.
- **No telemetry.** The only network use is the update check in the Lite and Portable editions, which accepts only signed updates from GitHub. See [PRIVACY.md](PRIVACY.md).
- **Deleting.** `Services/CleanupEngine.cs` skips links and other reparse points and limits how deep it goes into a folder. `Services/SafeDelete.cs` deletes through a checked file handle, so a folder swapped for a link cannot send a delete somewhere else.
- **Browsers.** Only cache folders are cleaned, never passwords, cookies, sessions or bookmarks.
- **Closing apps.** `Services/ProcessManager.cs` never touches session 0, core Windows processes such as `csrss`, `lsass`, `svchost`, `winlogon`, `dwm` and `explorer`, or security, driver, VPN and accessibility programs. After you confirm, open apps are asked to close and apps left in the background are stopped. An app that keeps its window open is stopped only if you confirm again; otherwise the cleanup is cancelled.
- **Leftover folders.** Only the folders you pick are moved, and they go to the Recycle Bin. Windows, driver and key folders, and folders that hold key files, are never listed.
- **Programs it starts.** For cleaning, only `Dism.exe` and `cleanmgr.exe` from the Windows system folder, and only in the Lite and Portable editions. **Clean and restart** uses `shutdown.exe`. The DNS cache is cleared with a direct call to `dnsapi.dll`.
- **Page file reset.** In the Lite and Portable editions it turns on a Windows setting and adds a one-time task. The task turns the setting off at the next start and removes itself.
- **Memory.** `Services/NativeMemoryEngine.cs` opens processes with only `PROCESS_QUERY_LIMITED_INFORMATION` and `PROCESS_SET_QUOTA`. The two privileges needed for the standby list are turned off again right after use.

Every push is scanned for secrets with Gitleaks. Pull requests also go through CodeQL, Dependency Review and a license check. Each release has `SHA256SUMS.txt` and a GitHub build provenance attestation.

## Report a vulnerability

Please do not open a public issue for things like unsafe deletion, following links out of a folder, or gaining rights.

[Report it privately on GitHub](https://github.com/Vorkode/WinSmoothPro/security/advisories/new) and include the steps, your Windows version, the app version and edition, and whether the app ran as Administrator.

The aim is a first reply within 48 hours and a fix as soon as possible after that.

## If a key or secret leaks

Deleting a secret from a file does not remove it from the Git history.

1. Revoke it first: the certificate at the certificate authority, or the Azure or GitHub credential where it was made.
2. Put the new value in **Settings → Secrets and variables → Actions**.
3. If the update key leaks (`UPDATE_SIGNING_KEY`, `UPDATE_SIGNING_KEY_PASSWORD`), publish a version that trusts only a new key. Version 1.4.4 and later also accept the second key in `Assets/update-public-2.pem`. Older versions know only the first key, so their users have to download the new version by hand once. To misuse the key, someone would also need write access to the releases of this repository.
4. Look through recent releases and workflow logs for anything you did not do, and run the Gitleaks history scan (`.github/workflows/history.yml`).
