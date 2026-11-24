# X Markdown

[简体中文](./README.md)

X Markdown is a lightweight Markdown viewer and editor for 64-bit Windows, developed by **PNBlance**. Read a document in preview mode or edit its source alongside a live preview. The **1.0.2** installer is approximately **2.44 MB** and uses the Microsoft Edge WebView2 Runtime installed on your system.

## Quick start

1. Download the [X Markdown 1.0.2 installer](./X-markdown-Setup.exe).
2. Run the installer, choose an installation folder, then launch **X Markdown**.
3. Press **Ctrl+O** to open a Markdown file, or start typing a new note. Press **F3** for a split view with live preview and **Ctrl+S** to save. **F2** shows the source, **F4** shows the preview, and **F5** re-reads the file from disk.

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
  /r:build/app/Microsoft.Web.WebView2.WinForms.dll desktop/EditorWindow.cs
```

`desktop/app.manifest` declares PerMonitorV2 DPI awareness. Without it Windows bitmap-stretches the 96 DPI window to the display scale (125%, for example), which blurs both the host and the preview.

To package a release, place the compiled host, WebView2 managed assemblies, x64 loader, and accompanying license in `build/app/`. Run `node desktop/package.mjs` to generate the WiX configuration, then build the MSI with Candle and Light:

```sh
candle -ext WixUIExtension -out build/package.wixobj build/package.wxs
light -sval -ext WixUIExtension -cultures:zh-CN -out build/XMarkdown.msi build/package.wixobj
```

`light` needs `-sval` because the install directory lives in the user profile, where the ICE38, ICE43, and ICE64 checks assume a per-machine install and report errors.

Apply the installer styling with `desktop/installer/style-progress.ps1`, then embed the MSI in the setup executable under the resource name `XMarkdown.msi`. Distribute the resulting setup executable as `X-markdown-Setup.exe`; the file name carries no version.
