# Codex Launcher 1.1

Unofficial Windows desktop utility. Not affiliated with OpenAI.

Launch two independently signed-in Codex desktop profiles using one existing Windows installation.

## Download

**[Download CodexLauncher.exe](https://github.com/CyrusVibeCoding/CodexLauncher/releases/latest/download/CodexLauncher.exe)** from the latest [GitHub release](https://github.com/CyrusVibeCoding/CodexLauncher/releases/latest) and run it. No ZIP extraction or installer is required. The executable is unsigned; Windows may display a SmartScreen warning. You can review the source and compare the SHA-256 checksum provided with the release.

The official Codex desktop app must already be installed. The original PowerShell and CMD files remain available as an alternative.

## Get Started (script version)
1. Extract the entire ZIP to a normal folder on your Windows PC.
2. Double-click Launch.cmd. No installer or additional runtime is required.
3. The launcher detects your registered OpenAI.Codex Windows app.
4. On your first use, close any normal Codex window, then click Launch on
   Second account. Expect a separate, fresh sign-in. If it opens your existing
   account instead, stop: do not sign out or change accounts in that window.
5. Sign in with your second account using the official app's own sign-in UI.
6. Click Launch on Main account and confirm both windows show different accounts.
   Check both accounts again after closing and reopening them. If isolation
   fails, stop using the secondary launcher and use Codex's supported sign-in
   options instead.
7. Once verified, use Launch both accounts, or launch each individually.

The first launch might trigger the official Codex Windows sandbox setup.
Do not approve anything unexpected. If a browser callback goes to the wrong
window, do not continue; verify each account separately.

## What's new in 1.1

- Refined dark interface with clearer profile cards and installation status.
- Matching custom executable, taskbar and window icon.
- Existing isolated profile location and launch logic are unchanged.

## What It Does
- Main account: opens the registered desktop app normally.
- Second account: starts the installed executable in its MSIX package context
  with a separate CODEX_HOME and Electron/Chromium user-data-dir.
- Resolves the package each launch so Store version updates are not hardcoded.
- Keeps the second profile at %LOCALAPPDATA%\CodexLauncher\Secondary.
- Does not copy credentials, change your global environment or change permissions.
- Uses a generated local wrapper and Windows' built-in package-context command.
- No API keys, additional apps, background service, telemetry or automatic login.
- Launch.cmd uses a per-process PowerShell execution policy override for this
  unsigned local script; it does not change the user's or system's policy.
  On a managed PC, follow your organization's script and app policies.

## Important Limitations
This is an experimental, version-sensitive profile isolation method, not an
official Codex feature. The initial user confirmed it worked on their Windows PC,
but compatibility with other installations is unverified. The launcher cannot guarantee
account isolation when the app changes, and its UI reports launch requests,
not verified account identities. Keep your two accounts' ordinary entitlements
and workspace policies intact. This utility does not alter usage limits.

### Troubleshooting
- If no package is detected, install/update the official Windows desktop app.
- If the second account doesn't open, try launching it alone. Check any Windows
  Script Host error that appears. Some PCs disable VBScript or package debugging;
  no policy changes are made by this launcher. Do not modify WindowsApps ACLs.
- If the normal account opens twice, stop; your current version may not support
  this technique.
- If opening both quickly fails, launch them manually one at a time.

## Uninstall
Close both Codex windows. Delete this extracted launcher folder. The isolated
profile is retained intentionally. If you have backed up anything important and
want to erase the secondary account's local data, manually delete only
%LOCALAPPDATA%\CodexLauncher\Secondary. Do not delete your main .codex folder.

## Technical basis
Microsoft Invoke-CommandInDesktopPackage documentation.
Community report: Running multiple isolated Codex Desktop profiles on Windows
Store/MSIX, OpenAI Developer Community, September 2026.
https://community.openai.com/t/running-multiple-isolated-codex-desktop-profiles-on-windows-store-msix/1400772
