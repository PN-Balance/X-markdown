#Requires -Version 7.5
# Builds locally. Never publishes to a remote or changes the root installer.
param([switch]$Preview,[string]$WixBin='build\wix\tools\bin',[switch]$Isolated,[switch]$InstallerOnly)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Push-Location (Split-Path $PSScriptRoot)
try {
    $app='build\app'
    $options=@()
    if($Isolated){
        $app='build\preview-app'
        $options=@('--isolated')
        $null=New-Item -ItemType Directory -Force -Path $app
        foreach($file in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','LICENSE.txt'){
            Copy-Item -LiteralPath "build\app\$file" -Destination $app -Force
        }
    }
    node desktop/bundle.mjs @options
    $metadata=Get-Content build/release.json -Raw | ConvertFrom-Json -DateKind String
    if(!$Preview -and !$metadata.releaseDate){throw 'A stable release requires releaseDate in desktop/version.mjs.'}
    $csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $flags='/nologo','/codepage:65001','/platform:x64','/optimize+','/target:winexe','/win32icon:desktop\XMarkdown.ico'
    & $csc @flags /r:build\app\Microsoft.Web.WebView2.Core.dll /r:build\app\Microsoft.Web.WebView2.WinForms.dll /r:System.Web.Extensions.dll /r:System.Net.Http.dll /win32manifest:desktop\app.manifest "/out:$app\XMarkdown.exe" /resource:build\release.json,release.json /resource:desktop\update-public.xml,update-public.xml desktop\EditorWindow.cs desktop\UpdateManager.cs desktop\UpdateSession.cs
    node desktop/package.mjs @options
    & "$WixBin\candle.exe" -nologo -ext WixUIExtension -out build\package.wixobj build\package.wxs
    & "$WixBin\light.exe" -nologo -sval -ext WixUIExtension -cultures:zh-CN -out build\XMarkdown.msi build\package.wixobj
    pwsh -NoProfile -NonInteractive -File desktop/installer/style-progress.ps1 -Package build/XMarkdown.msi
    & $csc @flags /win32manifest:desktop\app.manifest /resource:build\XMarkdown.msi,XMarkdown.msi /out:build\XMarkdown-Setup.exe /r:System.Web.Extensions.dll desktop\Setup.cs desktop\InstallWindow.cs desktop\MsiProgress.cs desktop\UpdateSession.cs
    $null=New-Item -ItemType Directory -Force -Path dist
    $suffix=if($InstallerOnly -and $Preview){'-Preview'}else{''}
    $out="dist\X-Markdown-$($metadata.version)$suffix-Setup.exe"
    if(Test-Path $out){
        $backup="build\X-Markdown-$($metadata.version)-Setup-before-"+(Get-FileHash $out).Hash.Substring(0,12)+'.exe'
        if(!(Test-Path $backup)){Copy-Item $out $backup}
    }
    Copy-Item build\XMarkdown-Setup.exe $out -Force
    if($InstallerOnly){
        Write-Output "Local installer only: $out. No signed update manifest generated."
        return
    }
    & "$PSScriptRoot\sign-update.ps1" -Preview:$Preview
} finally { Pop-Location }
