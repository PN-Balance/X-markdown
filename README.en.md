# X Markdown

[简体中文](./README.md) · [Changelog](./CHANGELOG.en.md)

X Markdown is a lightweight Markdown viewer and editor for 64-bit Windows, developed by **PNBlance**. Read a document in preview mode or edit its source alongside a live preview. The **1.0.8** installer is approximately **2.51 MB** and uses the Microsoft Edge WebView2 Runtime installed on your system.

## Quick start

**Install 1.0.8 manually for now.** Automatic updates still offer 1.0.7. Save your documents and close all earlier versions of X Markdown before upgrading.

1. Download the [X Markdown 1.0.8 installer](./releases/1.0.8/X-Markdown-1.0.8-Setup.exe).
2. Run the installer, choose an installation folder, then launch **X Markdown**.
3. Press **Ctrl+O** to open a Markdown file, or start typing a new note. Press **F3** for a split view with live preview and **Ctrl+S** to save. **F2** shows the source, **F4** shows the preview, and **F5** re-reads the file from disk.

## Checking for updates (1.0.4 and later)

The editor checks the public Gitee and GitHub main branches about five seconds after startup; if the previous check was less than an hour ago, the startup check waits until that hour has passed. While running, checks back off to 15 minutes, 1 hour, 4 hours, 12 hours and 24 hours. Failed checks retry after 5 minutes, 15 minutes, 1 hour and 4 hours. Upgrading to a new version resets the last check time. No document text or paths are sent. Use Settings → About to disable automatic checks, check manually, skip a version or read the changelog.

The arrow beside Settings animates briefly the first time a version appears. Click to download. Click the progress ring or open View progress in About to check the size, average speed and download source. Click outside or press Esc to keep downloading in the background. Cancel download stops the transfer and removes partial files. An orange retry icon signals a failed download. A red warning indicates a failed integrity check. Click either icon to retry.

A green check means the verified installer is ready. Choose Cancel, close the dialog or press Esc to keep the package. Click the check again to continue. Skip this version in Settings → About deletes the package and mutes reminders for that version. Starting the upgraded app clears the downloaded package.

## Project layout

| Path | Contents |
| --- | --- |
| `desktop/` | WinForms and WebView2 host, UI template, Markdown renderer, styles, and build scripts |
| `desktop/installer/` | Installer artwork and MSI styling script |
| `build/`, `dist/` | Local build files and installer output. Git ignores both directories. |

## Development

To build the WebView interface, run these commands from the repository root with Node.js and npm installed.

```sh
npm ci
node desktop/bundle.mjs
```

The bundle is written to `build/app/ui/`. Rebuild it after editing `desktop/index.template.html`, JavaScript, or CSS. The version number is maintained in `desktop/version.mjs`.

The Windows desktop build requires the .NET Framework C# compiler, the Microsoft.Web.WebView2 SDK, and WiX 3. The desktop host entry point is `desktop/EditorWindow.cs`, and the installer entry point is `desktop/Setup.cs`. Compile the host with its icon and `desktop/app.manifest`:

```sh
csc /target:winexe /platform:x64 /optimize+ ^
  /win32icon:desktop/XMarkdown.ico /win32manifest:desktop/app.manifest ^
  /out:build/app/XMarkdown.exe ^
  /r:build/app/Microsoft.Web.WebView2.Core.dll ^
  /r:build/app/Microsoft.Web.WebView2.WinForms.dll /r:System.Web.Extensions.dll /r:System.Net.Http.dll ^
  /resource:build/release.json,release.json /resource:desktop/update-public.xml,update-public.xml ^
  /codepage:65001 desktop\EditorWindow.cs desktop\UpdateManager.cs desktop\UpdateSession.cs
```

`desktop/app.manifest` declares PerMonitorV2 DPI awareness. Without it Windows bitmap-stretches the 96 DPI window to the display scale (125%, for example), which blurs both the host and the preview.

To package a release, place the compiled host, WebView2 managed assemblies, x64 loader, and accompanying license in `build/app/`. Run `node desktop/package.mjs` to generate the WiX configuration, then build the MSI with Candle and Light:

```sh
candle -ext WixUIExtension -out build/package.wixobj build/package.wxs
light -sval -ext WixUIExtension -cultures:zh-CN -out build/XMarkdown.msi build/package.wixobj
```

`light` needs `-sval` because the install directory lives in the user profile, where the ICE38, ICE43, and ICE64 checks assume a per-machine install and report errors.

Style the MSI with `desktop/installer/style-progress.ps1`. Compile `desktop/Setup.cs`, `desktop/InstallWindow.cs`, `desktop/MsiProgress.cs` and `desktop/UpdateSession.cs` (`System.Web.Extensions.dll`) with `desktop/app.manifest`, the application icon and the embedded `XMarkdown.msi` resource. Starting in 1.0.8, the setup executable tracks Windows Installer progress and displays 100% only after success. For automatic updates, distribute the executable as `X-markdown-Setup.exe`.

For local testing, run `./desktop/build-release.ps1 -Preview -Isolated -InstallerOnly`. For a standalone installer with a release date, run `./desktop/build-release.ps1 -Isolated -InstallerOnly`. Both commands leave the root installer unchanged and skip signing the update manifest. Use a test account or VM because preview and stable builds share an upgrade identity.

### Updating in 1.0.8

Confirm once in the app or standalone installer. Each editor prompts for unsaved changes in turn. All windows stay open until every document is ready. Cancelling any save or Save As stops the update, preserving unsaved edits and any saves already completed. Cancel keeps the package. Skip this version remains in Settings → About.

Update leaves the editor closed. Update and restart reopens each file at its last saved path and restores window placement and view mode. Discarded edits are not restored. Discarded untitled documents reopen as blank windows. The installer keeps only temporary window metadata, without document contents. If elevation is cancelled or installation fails, setup attempts to reopen the windows it closed.

Both the running editor and installer must support the 1.0.8 update flow. Save and close older windows manually. They cannot be restored automatically.

## Publishing updates

Use PowerShell 7.5 or later under the signing account. Prepare the dependencies above, run `npm test`, then use `./desktop/build-release.ps1 -Preview` for a local build. WiX defaults to `build/wix/tools/bin`. Override it with `-WixBin`. Keep `releaseDate` null for previews.

For a stable build, set the version and first publication date (YYYY-MM-DD) in `desktop/version.mjs`, update both changelogs and READMEs, then run `./desktop/build-release.ps1`. Release notes come from the matching section in the Chinese changelog. Publish the same pair of files from `dist/stable` (`update.json` and `X-markdown-Setup.exe`) together at the root of both main branches. The script does not push. Clients use the highest stable version and the earliest date for that version. Conflicting file sizes or hashes block installation.

The public verification key lives in `desktop/update-public.xml`. The private key in `%LOCALAPPDATA%\X Markdown Publisher\update-key.dpapi` is protected by the Windows user account. Back up the account and its recovery material securely. Never commit or distribute the private key. Public key rotation requires a transition release signed with the previous key. Version 1.0.6 rotated the public key because the previous private key was unavailable, so users on 1.0.5 or earlier must install it manually; back up the new signing key.
