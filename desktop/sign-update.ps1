#Requires -Version 7.5
param([switch]$Initialize,[switch]$Preview)
$ErrorActionPreference='Stop'
$public=Join-Path $PSScriptRoot 'update-public.xml'
$private=Join-Path $env:LOCALAPPDATA 'X Markdown Publisher\update-key.dpapi'
$utf8=[Text.UTF8Encoding]::new($false)
$rsa=[Security.Cryptography.RSA]::Create(3072)
$scope=[Security.Cryptography.DataProtectionScope]::CurrentUser
try {
    if($Initialize){
        if((Test-Path $private) -or (Test-Path $public)){throw 'Refusing to replace an existing update key.'}
        [IO.Directory]::CreateDirectory((Split-Path $private)) | Out-Null
        $wrapped=[Security.Cryptography.ProtectedData]::Protect($rsa.ExportPkcs8PrivateKey(),$null,$scope)
        $file=[IO.File]::Open($private,'CreateNew')
        try {$file.Write($wrapped)} finally {$file.Dispose()}
        [IO.File]::WriteAllText($public,$rsa.ToXmlString($false),$utf8)
        Write-Output "Public key created. Keep the protected signing key at $private"
        return
    }
    $key=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($private),$null,$scope)
    $read=0
    $rsa.ImportPkcs8PrivateKey($key,[ref]$read)
    if($rsa.ToXmlString($false) -cne [IO.File]::ReadAllText($public).Trim()){throw 'Signing key mismatch'}
    $root=Split-Path $PSScriptRoot
    $release=Get-Content "$root\build\release.json" -Raw | ConvertFrom-Json -DateKind String
    if(!$Preview -and !$release.releaseDate){throw 'Set releaseDate and rebuild before signing a stable release.'}
    $dir=Join-Path $root $(if($Preview){'dist\preview'}else{'dist\stable'})
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    $installer="$dir\X-markdown-Setup.exe"
    Copy-Item -LiteralPath "$root\dist\X-Markdown-$($release.version)-Setup.exe" -Destination $installer -Force
    $payload=[ordered]@{
        version=$release.version
        channel=if($Preview){'preview'}else{'stable'}
        releaseDate=$release.releaseDate
        size=(Get-Item $installer).Length
        sha256=(Get-FileHash $installer -Algorithm SHA256).Hash
        changes=$release.changes
    } | ConvertTo-Json -Compress
    $signature=$rsa.SignData($utf8.GetBytes($payload),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $json=[ordered]@{payload=$payload;signature=[Convert]::ToBase64String($signature)} | ConvertTo-Json
    [IO.File]::WriteAllText("$dir\update.json",$json,$utf8)
    Write-Output "Staged installer and signed update.json in $dir"
} finally {
    if($key){[Array]::Clear($key,0,$key.Length)}
    $rsa.Dispose()
}
