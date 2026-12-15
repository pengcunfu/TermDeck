# Bump TermDeck version and keep VERSION / TermDeck.csproj / CHANGELOG.md in sync.
# Usage:
#   .\scripts\bump-version.ps1                  # bump patch (0.2.0 -> 0.2.1)
#   .\scripts\bump-version.ps1 -Part minor      # bump minor
#   .\scripts\bump-version.ps1 -Part major      # bump major
#   .\scripts\bump-version.ps1 -Note "说明文字" # changelog bullet under the new version
#   .\scripts\bump-version.ps1 -DryRun          # print the new version only
#   .\scripts\bump-version.ps1 -Root <dir>      # operate on another checkout

param(
    [ValidateSet('patch', 'minor', 'major')]
    [string]$Part = 'patch',

    [string]$Note = '常规升级发布',

    [string]$Root = '',

    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Root)) {
    $root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
} else {
    $root = (Resolve-Path $Root).Path
}

$versionPath = Join-Path $root 'VERSION'
$csprojPath = Join-Path $root 'TermDeck\TermDeck.csproj'
$changelogPath = Join-Path $root 'CHANGELOG.md'

$current = ([System.IO.File]::ReadAllText($versionPath, [System.Text.Encoding]::UTF8)).Trim()
if ($current -notmatch '^(\d+)\.(\d+)\.(\d+)$') {
    Write-Error "VERSION '$current' is not semver"
    exit 1
}

$major = [int]$Matches[1]
$minor = [int]$Matches[2]
$patch = [int]$Matches[3]

switch ($Part) {
    'major' { $major++; $minor = 0; $patch = 0 }
    'minor' { $minor++; $patch = 0 }
    default { $patch++ }
}

$new = "$major.$minor.$patch"
$asm = "$major.$minor.$patch.0"

if ($DryRun) {
    Write-Output "[dry-run] version would change: $current -> $new"
    exit 0
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

# 1) VERSION
[System.IO.File]::WriteAllText($versionPath, "$new`n", $utf8NoBom)

# 2) TermDeck.csproj
$csproj = [System.IO.File]::ReadAllText($csprojPath, [System.Text.Encoding]::UTF8)
$csproj = $csproj -replace '<Version>[^<]*</Version>', "<Version>$new</Version>"
$csproj = $csproj -replace '<AssemblyVersion>[^<]*</AssemblyVersion>', "<AssemblyVersion>$asm</AssemblyVersion>"
$csproj = $csproj -replace '<FileVersion>[^<]*</FileVersion>', "<FileVersion>$asm</FileVersion>"
$csproj = $csproj -replace '<InformationalVersion>[^<]*</InformationalVersion>', "<InformationalVersion>$new</InformationalVersion>"
[System.IO.File]::WriteAllText($csprojPath, $csproj, $utf8NoBom)

# 3) CHANGELOG.md: prepend a new section before the newest existing one
$changelog = [System.IO.File]::ReadAllText($changelogPath, [System.Text.Encoding]::UTF8)
if ($changelog -notmatch [regex]::Escape("## [$new]")) {
    $marker = '## ['
    $index = $changelog.IndexOf($marker)
    if ($index -lt 0) {
        Write-Error "CHANGELOG.md has no '## [' entry to insert before"
        exit 1
    }
    $date = Get-Date -Format 'yyyy-MM-dd'
    $section = "## [$new] - $date`n`n### 变更`n`n- $Note`n`n"
    $changelog = $changelog.Substring(0, $index) + $section + $changelog.Substring($index)
    [System.IO.File]::WriteAllText($changelogPath, $changelog, $utf8NoBom)
}

if ([string]::IsNullOrWhiteSpace($Root)) {
    & (Join-Path $PSScriptRoot 'verify-version.ps1')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Output "[ok] version bumped: $current -> $new"
exit 0
