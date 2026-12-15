# Upgrade a production TermDeck install in place (Windows only):
#   stop the running instance at -To -> back up old exe -> replace -> start new exe.
# If the new exe fails to start, the old exe is restored and started again.
#
# Usage:
#   .\scripts\upgrade.ps1 -From publish\win-x64\TermDeck.exe -To D:\App\Tools\TermDeck\TermDeck.exe
#   .\scripts\upgrade.ps1 -From ... -To ... -DryRun
#
# Keep this script ASCII-only for Windows PowerShell 5.1.

param(
    [Parameter(Mandatory = $true)]
    [string]$From,

    [string]$To = 'D:/App/Tools/TermDeck/TermDeck.exe',

    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

function Fail([string]$Message) {
    Write-Host "[error] $Message" -ForegroundColor Red
    exit 1
}

function Step([string]$Message) {
    Write-Host "[upgrade] $Message"
}

$From = [System.IO.Path]::GetFullPath($From)
$To = [System.IO.Path]::GetFullPath($To)
$ToDir = Split-Path -Parent $To
$ToName = Split-Path -Leaf $To
$Bak = "$To.bak"

if (-not (Test-Path -LiteralPath $From -PathType Leaf)) {
    Fail "new exe not found: $From"
}
if (-not (Test-Path -LiteralPath $ToDir -PathType Container)) {
    Fail "target directory not found: $ToDir"
}

Step "new exe    : $From"
Step "target exe : $To"

function Get-TargetProcesses {
    @(Get-CimInstance Win32_Process -Filter "Name='$ToName'" -ErrorAction SilentlyContinue |
        Where-Object {
            $_.ExecutablePath -and
            ([System.IO.Path]::GetFullPath($_.ExecutablePath) -ieq $To)
        })
}

function Stop-TargetProcesses {
    $procs = @(Get-TargetProcesses)
    foreach ($p in $procs) {
        # Ask the window to close first so the app can save its session.
        try {
            $managed = Get-Process -Id $p.ProcessId -ErrorAction SilentlyContinue
            if ($managed) {
                $null = $managed.CloseMainWindow()
                $null = $managed.WaitForExit(3000)
            }
        } catch {
            # Already exiting
        }
    }

    $left = @(Get-TargetProcesses)
    if ($left.Count -gt 0) {
        Step "force-killing remaining process(es): $((($left | ForEach-Object { $_.ProcessId }) -join ' '))"
        foreach ($p in $left) {
            try {
                Stop-Process -Id $p.ProcessId -Force -ErrorAction Stop
            } catch {
                # Process may have exited meanwhile
            }
        }
        $deadline = (Get-Date).AddSeconds(10)
        while (@(Get-TargetProcesses).Count -gt 0) {
            if ((Get-Date) -gt $deadline) {
                Fail "process is still running after 10s: $To"
            }
            Start-Sleep -Milliseconds 500
        }
    }
}

function Start-Target {
    Step "starting new version"
    $proc = Start-Process -FilePath $To -WorkingDirectory $ToDir -PassThru
    Start-Sleep -Seconds 3
    if ($proc.HasExited) {
        return $false
    }
    Step "running: $To (pid $($proc.Id))"
    return $true
}

if ($DryRun) {
    $running = @(Get-TargetProcesses)
    if ($running.Count -gt 0) {
        Step "dry run: would stop pid(s) $((($running | ForEach-Object { $_.ProcessId }) -join ' '))"
    } else {
        Step "dry run: no running instance at target"
    }
    Step "dry run: would backup to $Bak, replace $To, then start it"
    exit 0
}

# 1) Stop the running instance (only the one at the target exe path).
$running = @(Get-TargetProcesses)
if ($running.Count -gt 0) {
    Step "stopping running instance (pid $((($running | ForEach-Object { $_.ProcessId }) -join ' ')))"
    Stop-TargetProcesses
    if (@(Get-TargetProcesses).Count -gt 0) {
        Fail "could not stop the running instance"
    }
}

# 2) Back up the current exe (rolling single copy).
if (Test-Path -LiteralPath $To -PathType Leaf) {
    Copy-Item -LiteralPath $To -Destination $Bak -Force
    Step "backup: $Bak"
}

# 3) Replace the exe, retrying briefly in case Windows still holds the file.
$fromHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $From).Hash
$replaced = $false
for ($n = 1; $n -le 5; $n++) {
    try {
        Copy-Item -LiteralPath $From -Destination $To -Force
        $toHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $To).Hash
        if ($toHash -eq $fromHash) {
            $replaced = $true
            break
        }
    } catch {
        # Retry while the old process releases the file
    }
    Start-Sleep -Seconds 1
}
if (-not $replaced) {
    if (Test-Path -LiteralPath $Bak -PathType Leaf) {
        Copy-Item -LiteralPath $Bak -Destination $To -Force
        Step "restored old exe after failed copy"
    }
    Fail "replace failed (target may be locked): $To"
}
Step "replaced: $To"

# 4) Start the new version. On failure roll back to the backup and start it.
if (Start-Target) {
    Step "done"
    exit 0
}

Step "start failed, rolling back"
if (Test-Path -LiteralPath $Bak -PathType Leaf) {
    try {
        Copy-Item -LiteralPath $Bak -Destination $To -Force
    } catch {
        Fail "rollback copy failed; backup is at $Bak"
    }
    $proc = Start-Process -FilePath $To -WorkingDirectory $ToDir -PassThru
    Start-Sleep -Seconds 3
    if (-not $proc.HasExited) {
        Step "rolled back to previous version (pid $($proc.Id))"
    } else {
        Fail "rollback start failed; backup is at $Bak"
    }
} else {
    Fail "start failed and no backup exists: $To"
}
exit 1
