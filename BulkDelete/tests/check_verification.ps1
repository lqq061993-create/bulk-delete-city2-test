param(
    [string]$GameInstallDir = $(if ($env:CSII_INSTALLATIONPATH) {
        $env:CSII_INSTALLATIONPATH
    } else {
        'D:\Steam\steamapps\common\Cities Skylines II'
    })
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$modPath = Join-Path $root 'dist/BulkDelete.dll'
$evidencePath = Join-Path $root 'verification.json'
$managed = if (Test-Path -LiteralPath (Join-Path $GameInstallDir 'Game.dll') -PathType Leaf) {
    $GameInstallDir
} else {
    Join-Path $GameInstallDir 'Cities2_Data/Managed'
}
$gamePath = Join-Path $managed 'Game.dll'
$cecilPath = Join-Path $managed 'Colossal.Mono.Cecil.dll'
foreach ($file in $modPath, $evidencePath, $gamePath, $cecilPath) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing verification input: $file" }
}

$evidence = Get-Content -LiteralPath $evidencePath -Raw | ConvertFrom-Json
$manifest = Get-Content -LiteralPath (Join-Path $root 'mod.json') -Raw | ConvertFrom-Json
$compat = Get-Content -LiteralPath (Join-Path $root 'Core/Compatibility.cs') -Raw
$mvids = [regex]::Matches($compat, 'VerifiedGameMvid\s*=\s*"([0-9A-F]{32})"')
$versions = [regex]::Matches($compat, 'VerifiedGameVersion\s*=\s*"([^"]+)"')
if ($mvids.Count -ne 1 -or $versions.Count -ne 1) { throw 'Unable to read the declared game build.' }

Add-Type -Path $cecilPath
$game = [Colossal.Mono.Cecil.AssemblyDefinition]::ReadAssembly($gamePath)
try {
    $mvid = $game.MainModule.Mvid.ToString('N').ToUpperInvariant()
    $versionAttribute = $game.CustomAttributes | Where-Object { $_.AttributeType.FullName -ceq 'Colossal.VersionInternalAttribute' }
    $version = [regex]::Match([string]$versionAttribute.ConstructorArguments[0].Value, '^\d+\.\d+\.\d+f\d+(?=\s|$)').Value
} finally { $game.Dispose() }

$modHash = (Get-FileHash -LiteralPath $modPath -Algorithm SHA256).Hash
$gameHash = (Get-FileHash -LiteralPath $gamePath -Algorithm SHA256).Hash
if ($evidence.mod -cne $manifest.id -or $evidence.version -cne $manifest.version -or $evidence.ModHash -ine $modHash) {
    throw 'verification.json does not match the current BulkDelete.dll and mod.json.'
}
if ($evidence.GameHash -ine $gameHash -or $evidence.GameMvid -cne $mvid -or
    $mvid -cne $mvids[0].Groups[1].Value -or $evidence.gameVersion -cne $version -or
    $version -cne $versions[0].Groups[1].Value) {
    throw 'verification.json does not match the declared and installed game build.'
}
if ($evidence.unresolvedMemberReferences -ne 0 -or
    $evidence.compatibilityBoundaries.SearchAndPick -cne 'Verified' -or
    $evidence.compatibilityBoundaries.DeletionSubmit -cne 'Verified' -or
    $evidence.compatibilityBoundaries.UIAccess -cne 'Verified') {
    throw 'verification.json does not attest all three compatibility boundaries.'
}
Write-Host "OK: verification.json matches BulkDelete $($manifest.version), its DLL hash, and game build $version ($mvid)."
