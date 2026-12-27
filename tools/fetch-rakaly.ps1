#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

$Version = '0.8.29'
$AssetName = "rakaly-$Version-x86_64-pc-windows-msvc.zip"
$ExpectedSha256 = 'AA08CE210733B08C9241480E1D26364C774D17C226F488B00AFDDA50470F3BC3'
$DownloadUrl = "https://github.com/rakaly/cli/releases/download/v$Version/$AssetName"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$OutDir = Join-Path $RepoRoot 'tools\rakaly'
$ZipPath = Join-Path $env:TEMP "paradoxhelper-$AssetName"

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Write-Host "Downloading $DownloadUrl"
Invoke-WebRequest -Uri $DownloadUrl -OutFile $ZipPath -UseBasicParsing

$hash = (Get-FileHash -Path $ZipPath -Algorithm SHA256).Hash
if ($hash.ToUpperInvariant() -ne $ExpectedSha256) {
    throw "SHA256 mismatch for $AssetName. Expected $ExpectedSha256 but got $hash."
}

$extractDir = Join-Path $env:TEMP "paradoxhelper-rakaly-$Version"
if (Test-Path $extractDir) {
    Remove-Item -Recurse -Force $extractDir
}
Expand-Archive -Path $ZipPath -DestinationPath $extractDir -Force

$exe = Get-ChildItem -Path $extractDir -Filter 'rakaly.exe' -Recurse | Select-Object -First 1
if (-not $exe) {
    throw "rakaly.exe not found in downloaded archive."
}

Copy-Item -Path $exe.FullName -Destination (Join-Path $OutDir 'rakaly.exe') -Force
Write-Host "Installed rakaly $Version to $OutDir\rakaly.exe"

Remove-Item -Force $ZipPath
Remove-Item -Recurse -Force $extractDir