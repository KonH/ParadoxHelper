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
$ZipPath = Join-Path $ArtifactsDir 'ParadoxHelper-win-x64.zip'
$AppProject = Join-Path $RepoRoot 'src\ParadoxHelper.App\ParadoxHelper.App.csproj'

if (Test-Path -LiteralPath $OutDir) {
    Remove-Item -LiteralPath $OutDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $ArtifactsDir | Out-Null

dotnet publish $AppProject -c Release -r win-x64 --self-contained true -o $OutDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit $LASTEXITCODE."
}

# Native Skia and HarfBuzz symbols alone are about 100 MiB.
Get-ChildItem -LiteralPath $OutDir -Filter '*.pdb' -Recurse -File | Remove-Item -Force

$BundledRakaly = Join-Path $OutDir 'plugins\eu5\rakaly\rakaly.exe'
if (-not (Test-Path -LiteralPath $BundledRakaly)) {
    throw "rakaly.exe missing from publish output at $BundledRakaly. Run tools/fetch-rakaly.ps1 and publish again."
}

foreach ($required in @(
        'ParadoxHelper.exe',
        'ParadoxHelper.Mcp.exe',
        'plugins\eu5\plugin.json',
        'plugins\claude\plugin.json',
        'plugins\codex\plugin.json',
        'skills\shared\eu5-advisor\GUIDE.md'
    )) {
    $path = Join-Path $OutDir $required
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Publish output is missing $required."
    }
}

if (Test-Path -LiteralPath $ZipPath) {
    Remove-Item -LiteralPath $ZipPath -Force
}
Compress-Archive -Path (Join-Path $OutDir '*') -DestinationPath $ZipPath
Write-Host "Published $OutDir"
Write-Host "Zip $ZipPath"
