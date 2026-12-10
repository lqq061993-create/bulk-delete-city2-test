$ErrorActionPreference = 'Stop'

# Exercise the real installer with a temporary game data directory and a small staged package.
function Get-Process {
    [CmdletBinding()]
    param([string]$Name)
    if ($Name -ne 'Cities2') { throw "Unexpected process check: $Name" }
}

$tempDir = Get-Item -LiteralPath ([IO.Path]::GetTempPath())
$fixtureName = 'BulkDelete-install-test-' + [Guid]::NewGuid().ToString('N')
$fixture = [IO.Directory]::CreateDirectory((Join-Path $tempDir.FullName $fixtureName))
try {
    $data = Join-Path $fixture.FullName 'Game data'
    [IO.Directory]::CreateDirectory($data) | Out-Null
    $installer = Join-Path $fixture.FullName 'install.ps1'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../install.ps1') -Destination $installer
    Set-Content -LiteralPath (Join-Path $fixture.FullName 'publish.ps1') -Value @'
param([switch]$StageOnly, [string]$StagePath)
if (-not $StageOnly) { throw 'Expected a staged install.' }
[IO.Directory]::CreateDirectory($StagePath) | Out-Null
$dll = Join-Path $StagePath 'BulkDelete.dll'
Set-Content -LiteralPath $dll -Value 'current code' -NoNewline
Set-Content -LiteralPath (Join-Path $StagePath 'BulkDelete.mjs') -Value 'current UI' -NoNewline
[PSCustomObject]@{ SHA256 = (Get-FileHash -LiteralPath $dll).Hash }
'@

    $first = & $installer -UserDataPath $data
    $legacyName = 'BulkDelete-install-' + [Guid]::NewGuid().ToString('N')
    $legacy = Join-Path $data $legacyName
    $oldInstall = Join-Path $legacy 'previous'
    [IO.Directory]::CreateDirectory($oldInstall) | Out-Null
    $oldDll = Join-Path $oldInstall 'BulkDelete.dll'
    Set-Content -LiteralPath $oldDll -Value 'legacy code' -NoNewline
    Set-Content -LiteralPath (Join-Path $oldInstall 'BulkDelete.mjs') -Value 'legacy UI' -NoNewline
    $oldHash = (Get-FileHash -LiteralPath $oldDll).Hash
    Set-Content -LiteralPath (Join-Path $oldInstall '.bulkdelete-owned') -Value $oldHash -NoNewline

    $unknown = Join-Path $data ('BulkDelete-install-' + [Guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($unknown) | Out-Null

    $second = & $installer -UserDataPath $data
    $dataPrefix = $data + [IO.Path]::DirectorySeparatorChar
    if ((Test-Path -LiteralPath $legacy) -or $second.PreviousInstall.StartsWith($dataPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The game can still load a BulkDelete backup from its data directory.'
    }
    $relocated = Join-Path $second.BackupRoot ($legacyName + '/previous/BulkDelete.dll')
    if ((Get-FileHash -LiteralPath $relocated).Hash -cne $oldHash -or
        (Get-FileHash -LiteralPath (Join-Path $second.PreviousInstall 'BulkDelete.dll')).Hash -cne $first.SHA256) {
        throw 'A previous install was not preserved byte for byte.'
    }
    $loadable = @(Get-ChildItem -LiteralPath $data -File -Recurse -Filter 'BulkDelete.*' | Where-Object { $_.Extension -in '.dll', '.mjs' })
    if ($loadable.Count -ne 2 -or @($loadable | Where-Object { $_.DirectoryName -ne $second.InstalledPath }).Count -ne 0) {
        throw 'Expected only the active code and UI module under game data.'
    }
    if (-not (Test-Path -LiteralPath $unknown -PathType Container)) {
        throw 'An unowned directory was moved.'
    }
} finally {
    $testDir = Get-Item -LiteralPath $fixture.FullName
    if ($testDir.Parent.FullName -eq $tempDir.FullName -and $testDir.Name -ceq $fixtureName -and
        -not $testDir.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $testDir.FullName -Recurse -Force
    }
}
Write-Host 'OK: only one BulkDelete installation is visible to the game, and both backups are preserved.'
