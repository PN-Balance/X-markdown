# X Markdown

[English](./README.en.md)

作者 **PNBlance**。

轻量的 Windows x64 Markdown 查看与编辑器。可以直接阅读文件，也可以在分栏中编辑源码、查看实时预览。正式版 **1.0.3** 的安装包约 **2.45 MB**，使用系统的 Microsoft Edge WebView2 Runtime。

## 快速开始

1. 下载 [X Markdown 1.0.3 安装包](./X-markdown-Setup.exe)。
2. 双击安装包，选择安装位置，完成后启动 **X Markdown**。
3. 按 **Ctrl+O** 打开 Markdown 文件，或直接输入新笔记。按 **F3** 并排查看源码和实时预览，按 **Ctrl+S** 保存。**F2** 切换为源码，**F4** 切换为预览，**F5** 重新读取磁盘上的文件。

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
  /r:build/app/Microsoft.Web.WebView2.WinForms.dll desktop/EditorWindow.cs
```

`desktop/app.manifest` 声明 PerMonitorV2 DPI 感知。缺少该清单时，Windows 会把 96 DPI 的窗口整体位图拉伸到显示缩放比例（例如 125%），宿主和预览文字都会发虚。

将宿主、WebView2 托管程序集、x64 加载器和随附许可放入 `build/app/` 后，执行 `node desktop/package.mjs` 生成 WiX 配置，再用 candle 和 light 生成 MSI：

```sh
candle -ext WixUIExtension -out build/package.wixobj build/package.wxs
light -sval -ext WixUIExtension -cultures:zh-CN -out build/XMarkdown.msi build/package.wixobj
```

`light` 必须带 `-sval`：安装目录位于用户配置目录，ICE38、ICE43、ICE64 会按每台机器安装的规则校验并报错。

以 `desktop/installer/style-progress.ps1` 应用安装样式，然后以资源名 `XMarkdown.msi` 将 MSI 嵌入安装器。发布时分发 `X-markdown-Setup.exe`（文件名不带版本号）。
