[CmdletBinding()]
param(
    [string]$UserDataPath = (Join-Path $env:USERPROFILE 'AppData/LocalLow/Colossal Order/Cities Skylines II')
)

$ErrorActionPreference = 'Stop'
if (Get-Process -Name Cities2 -ErrorAction SilentlyContinue) {
    throw 'Exit Cities: Skylines II before installing the local mod.'
}

$gameData = Get-Item -LiteralPath $UserDataPath -Force
if ($gameData -isnot [IO.DirectoryInfo] -or $null -eq $gameData.Parent -or
    $gameData.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
    throw "Expected a regular game data directory with a parent at $UserDataPath."
}
$userData = $gameData.FullName
$mods = Join-Path $userData 'Mods'
$target = Join-Path $mods 'BulkDelete'
# The game's asset database scans the entire user data directory.
$backupRoot = Join-Path $gameData.Parent.FullName ($gameData.Name + ' - BulkDelete Backups')
$marker = '.bulkdelete-owned'
$hasPrevious = Test-Path -LiteralPath $target
foreach ($path in $mods, $target, $backupRoot) {
    if (Test-Path -LiteralPath $path) {
        $item = Get-Item -LiteralPath $path
        if (-not $item.PSIsContainer -or $item.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
            throw "Expected a regular installation directory at $path."
        }
    }
}
if ($hasPrevious -and -not (Test-Path -LiteralPath (Join-Path $target $marker) -PathType Leaf)) {
    throw "This project does not own the existing directory: $target"
}

$stagingRoot = Join-Path $backupRoot ('BulkDelete-install-' + [Guid]::NewGuid().ToString('N'))
$pending = Join-Path $stagingRoot 'next'
$package = & (Join-Path $PSScriptRoot 'publish.ps1') -StageOnly -StagePath $pending
Set-Content -LiteralPath (Join-Path $pending $marker) -Value $package.SHA256 -NoNewline

if (Get-Process -Name Cities2 -ErrorAction SilentlyContinue) {
    throw 'Cities: Skylines II started during staging. Close the game and rerun the installer.'
}

$relocatedBackups = @(foreach ($legacy in Get-ChildItem -LiteralPath $userData -Directory -Force -Filter 'BulkDelete-install-*') {
    if ($legacy.Name -cnotmatch '^BulkDelete-install-[0-9a-f]{32}$' -or
        $legacy.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        continue
    }

    foreach ($candidate in Get-ChildItem -LiteralPath $legacy.FullName -Directory -Force) {
        if ($candidate.Name -in 'previous', 'next' -and
            -not $candidate.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -and
            (Test-Path -LiteralPath (Join-Path $candidate.FullName $marker) -PathType Leaf)) {
            $relocated = Join-Path $backupRoot $legacy.Name
            [IO.Directory]::Move($legacy.FullName, $relocated)
            $relocated
            break
        }
    }
})

New-Item -ItemType Directory -Path $mods -Force | Out-Null
$backup = Join-Path $stagingRoot 'previous'
if ($hasPrevious) { [IO.Directory]::Move($target, $backup) }
try {
    [IO.Directory]::Move($pending, $target)
} catch {
    if ($hasPrevious) { [IO.Directory]::Move($backup, $target) }
    throw
}
if (-not $hasPrevious) { [IO.Directory]::Delete($stagingRoot) }

[PSCustomObject]@{
    InstalledPath = $target
    SHA256 = $package.SHA256
    BackupRoot = $backupRoot
    PreviousInstall = if ($hasPrevious) { $backup } else { $null }
    RelocatedBackups = $relocatedBackups
}
