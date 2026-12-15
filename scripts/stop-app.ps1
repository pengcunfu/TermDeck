# Stop any running host instance before `make build` / `make run`.
#
# Match the assembly name EXACTLY (`Get-Process -Name $assemblyName`).
# The WPF host keeps its output directory open, so the next build fails
# with MSB3027 / MSB3021 until the old instance is gone.
# Usage: .\scripts\stop-app.ps1

param(
    [string]$Project = ''
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

if (-not $Project) {
    $Project = Join-Path $root 'TermDeck\TermDeck.csproj'
}

if (-not (Test-Path $Project)) {
    Write-Error "Project not found: $Project"
    exit 1
}

[xml]$projectXml = [System.IO.File]::ReadAllText($Project, [System.Text.Encoding]::UTF8)
$assemblyName = $projectXml.Project.PropertyGroup.AssemblyName
if (-not $assemblyName) {
    Write-Error "AssemblyName not found in $Project"
    exit 1
}

$running = @(Get-Process -Name $assemblyName -ErrorAction SilentlyContinue |
    Where-Object { $_.Id -ne $PID })

if ($running.Count -eq 0) {
    Write-Output "[ok] no running $assemblyName"
    exit 0
}

$failed = @()
foreach ($proc in $running) {
    # Ask the window to close first so the app can save its session, then
    # terminate whatever is left.
    try {
        $null = $proc.CloseMainWindow()
    } catch {
        # Already exiting
    }
    try {
        $null = $proc.WaitForExit(3000)
    } catch {
        # Handle already gone
    }

    if (-not $proc.HasExited) {
        Write-Output "[info] pid $($proc.Id) ignored WM_CLOSE, terminating"
        try {
            $proc.Kill()
            $null = $proc.WaitForExit(5000)
        } catch {
            $failed += "pid $($proc.Id) ($($_.Exception.Message))"
            continue
        }
    }

    if ($proc.HasExited) {
        Write-Output "[ok] stopped $assemblyName (pid $($proc.Id))"
    } else {
        $failed += "pid $($proc.Id)"
    }
}

if ($failed.Count -gt 0) {
    Write-Error "Unable to stop $assemblyName ($($failed -join ', ')); close it manually and retry."
    exit 1
}

exit 0
