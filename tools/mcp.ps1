#Requires -Version 5.1
# Builds and runs the MCP server of this working tree for agents (.mcp.json, .codex/config.toml).
# Stdout and stdin belong to the MCP protocol: every other output goes to stderr and no child may read stdin.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
# PowerShell 7 hands its module folders down through other processes, and Windows PowerShell cannot load them.
$env:PSModulePath = "$PSHOME\Modules"

function Write-Log([string]$Message) {
    [Console]::Error.WriteLine("paradox-helper: $Message")
}

function Invoke-Logged([string]$FileName, [string]$Arguments) {
    $start = New-Object System.Diagnostics.ProcessStartInfo $FileName, $Arguments
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($start)
    $process.StandardInput.Close()
    $output = $process.StandardOutput.ReadToEndAsync()
    $errors = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) {
        [Console]::Error.WriteLine($output.Result + $errors.Result)
        throw "'$FileName $Arguments' failed with exit code $($process.ExitCode)."
    }
}

function Get-RunFiles([string]$Source, [string]$Target) {
    $prefix = (Get-Item -LiteralPath $Source).FullName.Length + 1
    Get-ChildItem -LiteralPath $Source -Recurse -File | ForEach-Object {
        [pscustomobject]@{ Source = $_.FullName; Target = Join-Path $Target $_.FullName.Substring($prefix) }
    }
}

# Every build gets its own folder, so a rebuild never touches the files of a server that is still running.
function Publish-RunFolder([string]$RunRoot, [object[]]$Files) {
    $index = ($Files | Sort-Object Target | ForEach-Object { "$($_.Target) $((Get-FileHash -LiteralPath $_.Source).Hash)" }) -join "`n"
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $name = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($index))).Replace('-', '').Substring(0, 16)
    $folder = Join-Path $RunRoot $name
    if (-not (Test-Path -LiteralPath $folder)) {
        $staging = "$folder.tmp"
        if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
        foreach ($file in $Files) {
            $destination = Join-Path $staging $file.Target
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
            Copy-Item -LiteralPath $file.Source -Destination $destination
        }
        New-Item -ItemType File -Path (Join-Path $staging '.lock') | Out-Null
        Move-Item -LiteralPath $staging -Destination $folder
    }
    return $folder
}

# A folder in use cannot be renamed (its .lock is open), so only unused builds are removed.
function Remove-OldRunFolders([string]$RunRoot, [string]$Current) {
    foreach ($old in Get-ChildItem -LiteralPath $RunRoot -Directory | Where-Object { $_.FullName -ne $Current }) {
        $trash = if ($old.Name.EndsWith('.old')) { $old.FullName } else { "$($old.FullName).old" }
        try {
            if ($trash -ne $old.FullName) { [IO.Directory]::Move($old.FullName, $trash) }
            Remove-Item -LiteralPath $trash -Recurse -Force
        }
        catch {
            Write-Log "keeping $($old.Name), it is still in use: $($_.Exception.Message)"
        }
    }
}

try {
    $repo = Split-Path -Parent $PSScriptRoot
    if (-not (Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue)) {
        throw 'The .NET 10 SDK is required and dotnet is not on PATH: https://dotnet.microsoft.com/download/dotnet/10.0'
    }

    $work = Join-Path $repo 'artifacts\mcp'
    $build = Join-Path $work 'build'
    $runRoot = Join-Path $work 'run'
    New-Item -ItemType Directory -Force -Path $runRoot | Out-Null

    $sha = [System.Security.Cryptography.SHA256]::Create()
    $key = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($repo.ToLowerInvariant()))).Replace('-', '')
    $mutex = New-Object System.Threading.Mutex $false, "ParadoxHelper.Mcp.$key"
    try { [void]$mutex.WaitOne() }
    catch [System.Threading.AbandonedMutexException] { Write-Log 'a previous start was interrupted, building again' }
    try {
        if (-not (Test-Path -LiteralPath (Join-Path $repo 'tools\rakaly\rakaly.exe'))) {
            Write-Log 'fetching rakaly with tools/fetch-rakaly.ps1'
            try {
                Invoke-Logged 'powershell' "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$repo\tools\fetch-rakaly.ps1`""
            }
            catch {
                throw "rakaly is missing and tools/fetch-rakaly.ps1 could not get it (it needs access to github.com): $($_.Exception.Message)"
            }
        }

        Write-Log 'building the MCP server, the first start takes a while'
        # Own artifacts path: the normal bin/ and obj/ folders stay untouched. Build servers would keep the agent's pipes open.
        foreach ($project in 'src\ParadoxHelper.Mcp\ParadoxHelper.Mcp.csproj', 'src\Plugins\ParadoxHelper.Eu5\ParadoxHelper.Eu5.csproj') {
            Invoke-Logged 'dotnet' "build `"$repo\$project`" -c Release --artifacts-path `"$build`" --nologo --disable-build-servers"
        }

        $files = @(Get-RunFiles "$build\bin\ParadoxHelper.Mcp\release" '.') +
            @(Get-RunFiles "$build\bin\ParadoxHelper.Eu5\release" 'plugins\eu5') +
            @(Get-RunFiles "$repo\skills" 'skills') +
            @([pscustomobject]@{ Source = "$repo\src\Plugins\ParadoxHelper.Eu5\plugin.json"; Target = 'plugins\eu5\plugin.json' })
        $folder = Publish-RunFolder $runRoot $files
        $lock = [IO.File]::Open((Join-Path $folder '.lock'), 'Open', 'Read', 'Read')
        Remove-OldRunFolders $runRoot $folder
    }
    finally {
        $mutex.ReleaseMutex()
    }

    # No redirection: the server talks to the agent through the inherited stdin and stdout.
    $server = New-Object System.Diagnostics.ProcessStartInfo 'dotnet', "`"$folder\ParadoxHelper.Mcp.dll`" --shipped-plugins-only"
    $server.UseShellExecute = $false
    $process = [System.Diagnostics.Process]::Start($server)
    $process.WaitForExit()
    $lock.Dispose()
    exit $process.ExitCode
}
catch {
    Write-Log "cannot start the MCP server: $($_.Exception.Message)"
    exit 1
}
