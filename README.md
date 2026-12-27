# Codex Launcher 1.2

Unofficial Windows utility for launching two separate Codex desktop profiles from one installed app. Not affiliated with OpenAI.

## Security notice and downloads

A user reported an antivirus detection on the v1.1.0 executable. Do not disable antivirus, allow-list the file, or bypass a download block. This report is not an independent malware analysis.

Version 1.2.0 is a native C# WPF rebuild with the same UI, icon, and profile storage. It no longer extracts scripts, invokes script hosts, or changes PowerShell execution policy. It uses the built-in Windows Appx cmdlets through their typed .NET API. It is the latest release after the initial user confirmed it worked on their Windows PC. Independent malware analysis is still pending; compatibility with other systems is unverified. The executable is unsigned. A successful compilation or checksum does not prove a file is safe.

[View the latest release](https://github.com/CyrusVibeCoding/CodexLauncher/releases/latest)

## Usage

The official Codex Windows desktop app must already be installed. If your security software blocks any release, stop and report the detection.

- Main account opens the existing app normally.
- Second account requests a separate app context and uses independent local profile directories.
- Verify that the second window has a different sign-in before using both accounts.
- If the same account appears twice, stop rather than signing out or modifying the main account.
- The isolated data stays under `%LOCALAPPDATA%\CodexLauncher\Secondary` as in the earlier version.

The package-context launch uses the documented Windows `Invoke-CommandInDesktopPackage` cmdlet. It is an experimental, unsupported Codex multi-profile technique and may break after an application or Windows update. All account entitlements, security protections, and organization policies remain in effect. This is not a way to change usage limits.

## Source

- `src/Program.cs`: native WPF application and package launch implementation
- `src/Launcher.xaml`: interface
- `assets/CodexLauncher.ico.b64`: multi-resolution icon source
- `.github/workflows/release.yml`: Windows compiler and release pipeline

The original script versions remain in the repository history. The current executable embeds only WPF markup and its icon, not executable scripts.

## Uninstall

Close the launcher and remove its executable. Your isolated profile is deliberately retained. Do not erase either account's data without a backup.

## Technical references

- [Windows package-context command](https://learn.microsoft.com/en-us/powershell/module/appx/invoke-commandindesktoppackage)
- [Microsoft file analysis submissions](https://www.microsoft.com/en-us/wdsi/filesubmission)
