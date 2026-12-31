#Requires -Version 5.1
param([string]$ArtifactsDir)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$RepoRoot = Split-Path -Parent $PSScriptRoot
$Rakaly = Join-Path $RepoRoot 'tools\rakaly\rakaly.exe'
if (-not (Test-Path -LiteralPath $Rakaly)) {
    & (Join-Path $PSScriptRoot 'fetch-rakaly.ps1')
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) {
        throw "tools/fetch-rakaly.ps1 failed with exit $LASTEXITCODE."
    }
    if (-not (Test-Path -LiteralPath $Rakaly)) {
        throw "rakaly.exe is still missing at $Rakaly after fetch-rakaly.ps1."
    }
}

if (-not $ArtifactsDir) { $ArtifactsDir = Join-Path $RepoRoot 'artifacts' }
$OutDir = Join-Path $ArtifactsDir 'win-x64'
$AppProject = Join-Path $RepoRoot 'src\ParadoxHelper.App\ParadoxHelper.App.csproj'

if (Test-Path -LiteralPath $OutDir) {
    Remove-Item -LiteralPath $OutDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $ArtifactsDir | Out-Null

dotnet publish $AppProject -c Release -r win-x64 --self-contained true -o $OutDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit $LASTEXITCODE."
}

$Files = @(Get-ChildItem -LiteralPath $OutDir -Recurse -File)
if ($Files.Count -ne 1 -or $Files[0].FullName -ne (Join-Path (Get-Item -LiteralPath $OutDir).FullName 'ParadoxHelper.exe')) {
    throw "Publish output must be ParadoxHelper.exe alone, but it is: $($Files.FullName -join ', ')."
}

Write-Host "Published $($Files[0].FullName) ($([math]::Round($Files[0].Length / 1MB, 1)) MiB)"
