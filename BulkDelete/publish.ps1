<#
.SYNOPSIS
    Stage a local BulkDelete release and optionally produce a ZIP archive.
#>
[CmdletBinding()]
param(
    [string]$StagePath,
    [switch]$StageOnly
)

$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'tests/verify_version_sync.ps1') | Out-Host

$dist = Join-Path $PSScriptRoot 'dist'
$ui = Join-Path $dist '_ui_stage/Mods/BulkDelete'
$manifest = Join-Path $PSScriptRoot 'mod.json'
$evidencePath = Join-Path $PSScriptRoot 'verification.json'
$binary = Join-Path $dist 'BulkDelete.dll'
$files = @(
    $binary,
    (Join-Path $dist 'BulkDelete.pdb'),
    (Join-Path $ui 'BulkDelete.mjs'),
    (Join-Path $ui 'BulkDelete.css'),
    $manifest,
    $evidencePath
)
foreach ($file in $files) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
        throw "Missing $file. Build the C# and UI projects, then run tests/verify_cecil.ps1."
    }
}

$metadata = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
$banner = (Get-Content -LiteralPath (Join-Path $ui 'BulkDelete.mjs') -TotalCount 10) -join [Environment]::NewLine
$expectedId = [regex]::Escape([string]$metadata.id)
$expectedVersion = [regex]::Escape([string]$metadata.version)
if ($banner -cnotmatch "(?m)^ \* Id: $expectedId\r?$" -or
    $banner -cnotmatch "(?m)^ \* Version: $expectedVersion\r?$") {
    throw 'The staged UI module has a different name or version. Rebuild the UI.'
}
$evidence = Get-Content -LiteralPath $evidencePath -Raw | ConvertFrom-Json
$hash = (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash
if ($evidence.ModHash -ine $hash -or $evidence.version -cne $metadata.version -or
    $evidence.mod -cne 'BulkDelete' -or $evidence.unresolvedMemberReferences -ne 0 -or
    $evidence.compatibilityBoundaries.SearchAndPick -cne 'Verified' -or
    $evidence.compatibilityBoundaries.DeletionSubmit -cne 'Verified' -or
    $evidence.compatibilityBoundaries.UIAccess -cne 'Verified') {
    throw 'verification.json must describe this DLL and record three verified compatibility boundaries. Run tests/verify_cecil.ps1.'
}

if (-not $StagePath) {
    $StagePath = Join-Path $dist ('_package/' + [Guid]::NewGuid().ToString('N') + '/BulkDelete')
}
$stage = [IO.Path]::GetFullPath($StagePath)
if (Test-Path -LiteralPath $stage) { throw "The stage path already exists: $stage" }

New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item -LiteralPath $files -Destination $stage
$licenses = @(Get-ChildItem -LiteralPath $ui -File -Filter '*.LICENSE.txt')
foreach ($license in $licenses) {
    Copy-Item -LiteralPath $license.FullName -Destination $stage
}
$images = Join-Path $ui 'images'
if (Test-Path -LiteralPath $images -PathType Container) {
    Copy-Item -LiteralPath $images -Destination $stage -Recurse
}
if ((Get-FileHash -LiteralPath (Join-Path $stage 'BulkDelete.dll') -Algorithm SHA256).Hash -ine $hash) {
    throw 'The built DLL changed while staging the package. Build and verify again.'
}

$archive = $null
if (-not $StageOnly) {
    $archive = Join-Path $dist ('BulkDelete-' + $metadata.version + '.zip')
    Compress-Archive -LiteralPath $stage -DestinationPath $archive -Force
}

[PSCustomObject]@{ StagePath = $stage; ArchivePath = $archive; SHA256 = $hash }
