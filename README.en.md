# X Markdown

[简体中文](./README.md) · [Changelog](./CHANGELOG.en.md)

X Markdown is a lightweight Markdown viewer and editor for 64-bit Windows, developed by **PNBlance**. Read a document in preview mode or edit its source alongside a live preview. The **1.0.7** installer is approximately **2.47 MB** and uses the Microsoft Edge WebView2 Runtime installed on your system.

## Quick start

1. Download the [X Markdown 1.0.7 installer](./X-markdown-Setup.exe).
2. Run the installer, choose an installation folder, then launch **X Markdown**.
3. Press **Ctrl+O** to open a Markdown file, or start typing a new note. Press **F3** for a split view with live preview and **Ctrl+S** to save. **F2** shows the source, **F4** shows the preview, and **F5** re-reads the file from disk.

## Checking for updates (1.0.4 and later)

The editor checks the public Gitee and GitHub main branches about five seconds after startup; if the previous check was less than an hour ago, the startup check waits until that hour has passed. While running, checks back off to 15 minutes, 1 hour, 4 hours, 12 hours and 24 hours. Failed checks retry after 5 minutes, 15 minutes, 1 hour and 4 hours. Upgrading to a new version resets the last check time. No document text or paths are sent. Use Settings → About to disable automatic checks, check manually, skip a version or read the changelog.

The arrow beside Settings animates briefly the first time a version appears. Click to download. Click the progress ring or open View progress in About to check the size, average speed and download source. Click outside or press Esc to keep downloading in the background. Cancel download stops the transfer and removes partial files. An orange retry icon signals a failed download. A red warning indicates a failed integrity check. Click either icon to retry.

A green check means the verified installer is ready. Install later, closing the prompt and Esc all keep the package for later. Skip this version deletes the package and mutes reminders for that version. Save your work and close other X Markdown windows before installing. Starting the upgraded app clears the downloaded package. Because 1.0.6 rotates the update signing key, users on 1.0.5 or earlier must install 1.0.6 manually; automatic checks resume from 1.0.6.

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
  /codepage:65001 desktop\EditorWindow.cs desktop\UpdateManager.cs
```

`desktop/app.manifest` declares PerMonitorV2 DPI awareness. Without it Windows bitmap-stretches the 96 DPI window to the display scale (125%, for example), which blurs both the host and the preview.

To package a release, place the compiled host, WebView2 managed assemblies, x64 loader, and accompanying license in `build/app/`. Run `node desktop/package.mjs` to generate the WiX configuration, then build the MSI with Candle and Light:

```sh
candle -ext WixUIExtension -out build/package.wixobj build/package.wxs
light -sval -ext WixUIExtension -cultures:zh-CN -out build/XMarkdown.msi build/package.wixobj
```

`light` needs `-sval` because the install directory lives in the user profile, where the ICE38, ICE43, and ICE64 checks assume a per-machine install and report errors.

Apply the installer styling with `desktop/installer/style-progress.ps1`, then embed the MSI in the setup executable under the resource name `XMarkdown.msi`. Distribute the resulting setup executable as `X-markdown-Setup.exe`; the file name carries no version.

## Publishing updates

Use PowerShell 7.5 or later under the signing account. Prepare the dependencies above, run `npm test`, then use `./desktop/build-release.ps1 -Preview` for a local build. WiX defaults to `build/wix/tools/bin`. Override it with `-WixBin`. Keep `releaseDate` null for previews.

For a stable build, set the version and first publication date (YYYY-MM-DD) in `desktop/version.mjs`, update both changelogs and READMEs, then run `./desktop/build-release.ps1`. Release notes come from the matching section in the Chinese changelog. Publish the same pair of files from `dist/stable` (`update.json` and `X-markdown-Setup.exe`) together at the root of both main branches. The script does not push. Clients use the highest stable version and the earliest date for that version. Conflicting file sizes or hashes block installation.

The public verification key lives in `desktop/update-public.xml`. The private key in `%LOCALAPPDATA%\X Markdown Publisher\update-key.dpapi` is protected by the Windows user account. Back up the account and its recovery material securely. Never commit or distribute the private key. Public key rotation requires a transition release signed with the previous key. Version 1.0.6 rotated the public key because the previous private key was unavailable, so users on 1.0.5 or earlier must install it manually; back up the new signing key.
