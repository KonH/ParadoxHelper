#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Version = '0.8.29'
$AssetName = "rakaly-$Version-x86_64-pc-windows-msvc.zip"
$ExpectedSha256 = 'AA08CE210733B08C9241480E1D26364C774D17C226F488B00AFDDA50470F3BC3'
$DownloadUrl = "https://github.com/rakaly/cli/releases/download/v$Version/$AssetName"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$OutDir = Join-Path $RepoRoot 'tools\rakaly'
$tempDir = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([Guid]::NewGuid().ToString('N')))
try {
    $ZipPath = Join-Path $tempDir.FullName $AssetName
    Write-Host "Downloading $DownloadUrl"
    Invoke-WebRequest -Uri $DownloadUrl -OutFile $ZipPath -UseBasicParsing

    $hash = (Get-FileHash -LiteralPath $ZipPath -Algorithm SHA256).Hash
    if ($hash -ne $ExpectedSha256) {
        throw "SHA256 mismatch for $AssetName. Expected $ExpectedSha256 but got $hash."
    }

    $extractDir = Join-Path $tempDir.FullName 'extracted'
    Expand-Archive -LiteralPath $ZipPath -DestinationPath $extractDir
    $exe = Get-ChildItem -LiteralPath $extractDir -Filter 'rakaly.exe' -Recurse | Select-Object -First 1
    if (-not $exe) {
        throw 'rakaly.exe not found in downloaded archive.'
    }

    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    Copy-Item -LiteralPath $exe.FullName -Destination (Join-Path $OutDir 'rakaly.exe') -Force
    Write-Host "Installed rakaly $Version to $OutDir\rakaly.exe"
}
finally {
    # Only remove the unique directory created by this invocation.
    $resolvedTemp = [IO.Path]::GetFullPath($tempDir.FullName)
    $tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
    if (-not $resolvedTemp.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove temporary directory outside TEMP: $resolvedTemp"
    }
    Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
}
