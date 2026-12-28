#Requires -Version 5.1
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

$OutDir = Join-Path $RepoRoot '.tmp\native-aot'
$AppProject = Join-Path $RepoRoot 'src\ParadoxHelper.App\ParadoxHelper.App.csproj'
$McpProject = Join-Path $RepoRoot 'src\ParadoxHelper.Mcp\ParadoxHelper.Mcp.csproj'

if (Test-Path -LiteralPath $OutDir) {
    Remove-Item -LiteralPath $OutDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

dotnet publish $AppProject -c Release -r win-x64 --self-contained true -p:PublishAot=true -o $OutDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "NativeAOT publish failed with exit $LASTEXITCODE. This script does not fall back to a non-AOT build."
}

$AppExe = Join-Path $OutDir 'ParadoxHelper.exe'
if (-not (Test-Path -LiteralPath $AppExe)) {
    throw "NativeAOT publish did not produce $AppExe."
}

$runtimeConfig = Join-Path $OutDir 'ParadoxHelper.runtimeconfig.json'
if (Test-Path -LiteralPath $runtimeConfig) {
    throw "NativeAOT output still contains $runtimeConfig. Refusing to label a non-AOT publish as NativeAOT."
}

$McpOut = Join-Path $OutDir '_mcp-publish'
dotnet publish $McpProject -c Release -r win-x64 --self-contained true -o $McpOut --nologo
if ($LASTEXITCODE -ne 0) {
    throw "MCP publish failed with exit $LASTEXITCODE."
}

$McpExe = Join-Path $OutDir 'ParadoxHelper.Mcp.exe'
if (-not (Test-Path -LiteralPath $McpExe)) {
    Copy-Item -LiteralPath (Join-Path $McpOut 'ParadoxHelper.Mcp.exe') -Destination $McpExe -Force
}
Get-ChildItem -LiteralPath $McpOut -File | ForEach-Object {
    $destination = Join-Path $OutDir $_.Name
    if (-not (Test-Path -LiteralPath $destination)) {
        Copy-Item -LiteralPath $_.FullName -Destination $destination
    }
}
Remove-Item -LiteralPath $McpOut -Recurse -Force

$BundledRakaly = Join-Path $OutDir 'plugins\eu5\rakaly\rakaly.exe'
if (-not (Test-Path -LiteralPath $BundledRakaly)) {
    throw "rakaly.exe missing from NativeAOT output at $BundledRakaly. Run tools/fetch-rakaly.ps1 and publish again."
}

foreach ($required in @(
        'ParadoxHelper.exe',
        'ParadoxHelper.Mcp.exe',
        'plugins\eu5\plugin.json',
        'plugins\claude\plugin.json',
        'skills\shared\eu5-advisor\GUIDE.md'
    )) {
    $path = Join-Path $OutDir $required
    if (-not (Test-Path -LiteralPath $path)) {
        throw "NativeAOT output is missing $required."
    }
}

Write-Host "Published NativeAOT client $AppExe"
