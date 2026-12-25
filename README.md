# X Markdown

[English](./README.en.md) · [更新日志](./CHANGELOG.md)

作者 **PNBlance**。

轻量的 Windows x64 Markdown 查看与编辑器。可以直接阅读文件，也可以在分栏中编辑源码、查看实时预览。正式版 **1.0.8** 的安装包约 **2.51 MB**，使用系统的 Microsoft Edge WebView2 Runtime。

## 快速开始

**1.0.8 目前需手动安装。** 自动更新仍提供 1.0.7。升级前请保存文档并关闭所有旧版 X Markdown 窗口。

1. 下载 [X Markdown 1.0.8 安装包](./releases/1.0.8/X-Markdown-1.0.8-Setup.exe)。
2. 双击安装包，选择安装位置，完成后启动 **X Markdown**。
3. 按 **Ctrl+O** 打开 Markdown 文件，或直接输入新笔记。按 **F3** 并排查看源码和实时预览，按 **Ctrl+S** 保存。**F2** 切换为源码，**F4** 切换为预览，**F5** 重新读取磁盘上的文件。

## 检查更新（从 1.0.4 开始）

默认在启动后约 5 秒检查 Gitee、GitHub 的 main；如果距离上次检查不到 1 小时，则等到满 1 小时后再检查。运行期间，检查间隔依次为 15 分钟、1 小时、4 小时、12 小时和 24 小时；检查失败后按 5 分钟、15 分钟、1 小时、4 小时重试。升级到新版本后会重置上次检查时间。只请求公开版本信息，不上传文档内容或路径。在「设置 → 关于」可以关闭自动检查、手动检查、查看更新日志或跳过某个版本。

新版本首次出现时，设置左侧的下载箭头会短暂浮动。点击才下载。下载中再次点击进度环，或在「关于」中选择「查看进度」，可查看大小、平均速度和下载来源。点击外部或按 Esc 收起面板，下载继续。选择「取消下载」会停止传输并清理临时文件。橙色重试图标表示下载失败，红色警告图标表示安装包校验失败，点击可重试。

校验通过后，绿色对勾表示待安装。点击「取消」、关闭提示或按 Esc 都会保留安装包。再次点击对勾即可继续。在「设置 → 关于」选择「跳过此版本」会删除下载的安装包并停止提醒该版本。新版启动时会清理更新缓存。

## 项目结构

| 路径 | 内容 |
| --- | --- |
| `desktop/` | WinForms 与 WebView2 宿主、界面模板、Markdown 渲染、样式和构建脚本 |
| `desktop/installer/` | 安装向导图像和 MSI 样式脚本 |
| `build/`、`dist/` | 本机构建目录和安装包输出，均由 Git 忽略 |

## 开发

在仓库根目录执行以下命令构建 WebView 界面，需要 Node.js 和 npm。

```sh
npm ci
node desktop/bundle.mjs
```

界面输出至 `build/app/ui/`。修改 `desktop/index.template.html`、JavaScript 或 CSS 后重新构建。版本号统一维护在 `desktop/version.mjs`。

Windows 桌面构建使用 .NET Framework C# 编译器、Microsoft.Web.WebView2 SDK 和 WiX 3。宿主入口是 `desktop/EditorWindow.cs`，安装器入口是 `desktop/Setup.cs`。编译宿主时必须嵌入图标和 `desktop/app.manifest`：

```sh
csc /target:winexe /platform:x64 /optimize+ ^
  /win32icon:desktop/XMarkdown.ico /win32manifest:desktop/app.manifest ^
  /out:build/app/XMarkdown.exe ^
  /r:build/app/Microsoft.Web.WebView2.Core.dll ^
  /r:build/app/Microsoft.Web.WebView2.WinForms.dll /r:System.Web.Extensions.dll /r:System.Net.Http.dll ^
  /resource:build/release.json,release.json /resource:desktop/update-public.xml,update-public.xml ^
  /codepage:65001 desktop\EditorWindow.cs desktop\UpdateManager.cs desktop\UpdateSession.cs
```

`desktop/app.manifest` 声明 PerMonitorV2 DPI 感知。缺少该清单时，Windows 会把 96 DPI 的窗口整体位图拉伸到显示缩放比例（例如 125%），宿主和预览文字都会发虚。

将宿主、WebView2 托管程序集、x64 加载器和随附许可放入 `build/app/` 后，执行 `node desktop/package.mjs` 生成 WiX 配置，再用 candle 和 light 生成 MSI：

```sh
candle -ext WixUIExtension -out build/package.wixobj build/package.wxs
light -sval -ext WixUIExtension -cultures:zh-CN -out build/XMarkdown.msi build/package.wixobj
```

`light` 必须带 `-sval`：安装目录位于用户配置目录，ICE38、ICE43、ICE64 会按每台机器安装的规则校验并报错。

以 `desktop/installer/style-progress.ps1` 设置 MSI 内置界面。编译 `desktop/Setup.cs`、`desktop/InstallWindow.cs`、`desktop/MsiProgress.cs` 和 `desktop/UpdateSession.cs` (`System.Web.Extensions.dll`) 时嵌入 `desktop/app.manifest`、应用图标及资源 `XMarkdown.msi`。从 1.0.8 开始，EXE 安装器读取 Windows Installer 的实际进度，安装成功后显示 100%。发布自动更新时分发 `X-markdown-Setup.exe`（文件名不带版本号）。

开发版可用 `./desktop/build-release.ps1 -Preview -Isolated -InstallerOnly` 构建本地测试安装包。单独构建带发布日期的安装包可用 `./desktop/build-release.ps1 -Isolated -InstallerOnly`。这两种方式都不生成更新清单，也不改动仓库根目录的正式安装包。建议在测试账户或虚拟机试装，预览包与正式版共用安装标识。

### 1.0.8 更新流程

从应用内或独立安装包发起更新，只需确认一次。安装器逐个询问未保存的文档，所有窗口确认后才统一关闭。任一文档取消保存或另存为，都会停止本次更新。窗口和未保存的编辑仍保留，已经完成的保存也会生效。「取消」会保留安装包。「跳过此版本」在「设置 → 关于」中操作。

「更新」安装后退出。「更新并重启软件」会按最后保存的路径重新打开每个文件，恢复窗口位置、大小和视图模式。选择「不保存」后只恢复磁盘上的内容，未命名文档会恢复为空白窗口。安装器只在本次更新期间保留恢复信息，不缓存文档正文。若系统授权被取消或安装失败，安装器会尝试重新打开已关闭的窗口。

窗口恢复需要原编辑器和安装包都支持 1.0.8 的更新流程。1.0.7 及以前的窗口需先手动保存并关闭，无法自动恢复。

## 发布更新

使用 PowerShell 7.5 或更高版本，在发布账户下运行下列脚本。先准备上述依赖并运行 `npm test`。默认使用 `build/wix/tools/bin` 中的 WiX，也可指定 `-WixBin`。

1. 在 `desktop/version.mjs` 维护版本号，并在中英文更新日志中新增对应的二级标题和条目。开发时发布日期保留为 `null`，执行 `./desktop/build-release.ps1 -Preview`，输出到 `dist/preview`。预览清单不会触发稳定版更新。
2. 正式发布时将 `releaseDate` 设为首次发布日期，格式为 `YYYY-MM-DD`。去掉日志对应的开发中标记，更新 README，运行 `./desktop/build-release.ps1`。脚本从中文日志提取本版更新条目，签名后输出到 `dist/stable`。
3. 将同一份 `update.json` 和 `X-markdown-Setup.exe` 一起发布到两个仓库的 main 根目录。不要为同一版本重复打包。客户端选择较高的稳定版本，同版本取较早的日期，文件大小或哈希冲突时停止更新。构建脚本不会自动提交或推送。

客户端内嵌 `desktop/update-public.xml`。发布私钥保存在发布账户的 `%LOCALAPPDATA%\X Markdown Publisher\update-key.dpapi`，由 Windows 当前账户保护。请妥善备份该账户及其密钥恢复材料，切勿提交私钥或随软件分发。更换公钥前需用旧密钥签发过渡版本，否则已安装客户端无法验证新版本。1.0.6 因原私钥不可用而更换了公钥，1.0.5 及更早版本需要手动安装一次；请备份新的发布私钥。
