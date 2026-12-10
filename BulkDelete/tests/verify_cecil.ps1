param(
    [string]$GameInstallDir = $(if ($env:CSII_INSTALLATIONPATH) {
        $env:CSII_INSTALLATIONPATH
    } else {
        'D:\Steam\steamapps\common\Cities Skylines II'
    }),
    [switch]$Probe
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$managed = if (Test-Path -LiteralPath (Join-Path $GameInstallDir 'Game.dll') -PathType Leaf) {
    $GameInstallDir
} else {
    Join-Path $GameInstallDir 'Cities2_Data/Managed'
}
$gameDll = Join-Path $managed 'Game.dll'
$cecil = Join-Path $managed 'Colossal.Mono.Cecil.dll'
$modDll = Join-Path $root 'dist/BulkDelete.dll'
foreach ($file in $gameDll, $cecil, $modDll) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Required assembly not found: $file" }
}
& (Join-Path $PSScriptRoot 'verify_version_sync.ps1')

$compatibility = Get-Content -LiteralPath (Join-Path $root 'Core/Compatibility.cs') -Raw
$versions = [regex]::Matches($compatibility, 'VerifiedGameVersion\s*=\s*"(.*?)"')
$mvids = [regex]::Matches($compatibility, 'VerifiedGameMvid\s*=\s*"(.*?)"')
if ($versions.Count -ne 1 -or $versions[0].Groups[1].Value -notmatch '^\d+\.\d+\.\d+f\d+$' -or
    $mvids.Count -ne 1 -or $mvids[0].Groups[1].Value -notmatch '^[0-9A-F]{32}$') {
    throw 'Core/Compatibility.cs must declare a game version and a 32-digit MVID.'
}
$targetVersion = $versions[0].Groups[1].Value
$targetMvid = $mvids[0].Groups[1].Value.ToUpperInvariant()
$metadata = Get-Content -LiteralPath (Join-Path $root 'mod.json') -Raw | ConvertFrom-Json
$gameHash = (Get-FileHash -LiteralPath $gameDll -Algorithm SHA256).Hash
$modHash = (Get-FileHash -LiteralPath $modDll -Algorithm SHA256).Hash

Add-Type -Path $cecil
$resolver = [Colossal.Mono.Cecil.DefaultAssemblyResolver]::new()
$resolver.AddSearchDirectory((Resolve-Path -LiteralPath $managed).ProviderPath)
$reader = [Colossal.Mono.Cecil.ReaderParameters]::new()
$reader.AssemblyResolver = $resolver
$mod = $null
$game = $null
$resolved = @{ Member = 0; Type = 0 }
$unresolved = [System.Collections.Generic.List[object]]::new()

function Get-Constant($type, [string]$name) {
    if ($null -eq $type) { return $null }
    ($type.Fields | Where-Object { $_.Name -ceq $name -and $_.IsLiteral }).Constant
}

function Get-Boundary([string]$symbol) {
    if ($symbol -match 'Deleted|Signature|UniqueObject|UnderConstruction|ModificationBarrier|ToolOutputBarrier|Upgraded|Crosswalk|TrafficLights') {
        return 'DeletionSubmit'
    }
    if ($symbol -match 'Colossal\.UI|Localization|ProxyAction|ProxyBinding|ToolUISystem|BulldozeToolSystem|InputManager') {
        return 'UIAccess'
    }
    if ($symbol -match 'Raycast|Terrain|SearchSystem|Transform|Owner|Attached|Building|Game\.Net') {
        return 'SearchAndPick'
    }
    return 'Shared'
}

function Test-References($references, [string]$kind) {
    foreach ($reference in $references) {
        try {
            if ($null -eq $reference.Resolve()) { throw 'No matching definition.' }
            $resolved[$kind]++
        } catch {
            $unresolved.Add([ordered]@{
                kind = $kind
                fullName = $reference.FullName
                featureGroup = Get-Boundary $reference.FullName
                reason = $_.Exception.Message
            })
        }
    }
}

try {
    $mod = [Colossal.Mono.Cecil.AssemblyDefinition]::ReadAssembly($modDll, $reader)
    $game = [Colossal.Mono.Cecil.AssemblyDefinition]::ReadAssembly($gameDll, $reader)
    $gameMvid = $game.MainModule.Mvid.ToString('N').ToUpperInvariant()
    $attribute = $game.CustomAttributes | Where-Object { $_.AttributeType.FullName -ceq 'Colossal.VersionInternalAttribute' }
    $versionText = if ($attribute -and $attribute.ConstructorArguments.Count -gt 0) {
        [string]$attribute.ConstructorArguments[0].Value
    } else { '' }
    $gameVersion = [regex]::Match($versionText, '^\d+\.\d+\.\d+f\d+(?=\s|$)').Value

    $compiledCompatibility = $mod.MainModule.GetType('BulkDelete.Compatibility')
    $compiledMod = $mod.MainModule.GetType('BulkDelete.Mod')
    if ($mod.Name.Name -cne 'BulkDelete' -or
        (Get-Constant $compiledMod 'ModVersion') -cne $metadata.version -or
        (Get-Constant $compiledCompatibility 'VerifiedGameVersion') -cne $targetVersion -or
        (Get-Constant $compiledCompatibility 'VerifiedGameMvid') -ine $targetMvid) {
        throw 'The compiled mod identity or compatibility target differs from source. Rebuild BulkDelete.dll.'
    }
    if ($mod.MainModule.AssemblyReferences.Name -contains 'UndoLastAction' -or
        $mod.MainModule.AssemblyReferences.Name -contains 'MarqueeDelete') {
        throw 'BulkDelete cannot reference a separate mod assembly.'
    }

    Test-References ($mod.MainModule.GetMemberReferences()) 'Member'
    Test-References ($mod.MainModule.GetTypeReferences()) 'Type'
} finally {
    if ($null -ne $mod) { $mod.Dispose() }
    if ($null -ne $game) { $game.Dispose() }
    $resolver.Dispose()
}

Write-Host '=== Declared and installed game builds ==='
Write-Host "Declared $targetVersion $targetMvid"
Write-Host "Detected $gameVersion $gameMvid"
Write-Host '=== Cecil symbol resolution ==='
Write-Host ("{0} members, {1} types, {2} unresolved" -f $resolved.Member, $resolved.Type, $unresolved.Count)
foreach ($item in $unresolved) {
    Write-Host ("  [{0}] {1}: {2}" -f $item.featureGroup, $item.fullName, $item.reason)
}

& (Join-Path $PSScriptRoot 'verify_compat_typenames.ps1') -GameInstallDir $managed
if ($LASTEXITCODE -ne 0) { throw 'Required runtime type names are missing.' }

$matchesTarget = $gameVersion -ceq $targetVersion -and $gameMvid -ceq $targetMvid
$boundaries = [ordered]@{}
Write-Host '=== Compatibility boundaries ==='
foreach ($boundary in 'SearchAndPick', 'DeletionSubmit', 'UIAccess') {
    $missing = @($unresolved | Where-Object { $_.featureGroup -in @($boundary, 'Shared') })
    $tier = if ($missing.Count -gt 0) { 'Unavailable' } elseif ($matchesTarget) { 'Verified' } else { 'PreviewOnly' }
    $boundaries[$boundary] = $tier
    Write-Host ("  {0,-15} {1}" -f $boundary, $tier)
}
if ($unresolved.Count -gt 0) { throw 'Cecil found unresolved references. No verification evidence was written.' }
if ($Probe) { return }
if (-not $matchesTarget) { throw 'Installed game build differs from the declared target. Use -Probe for an unverified build.' }
if ((Get-FileHash -LiteralPath $gameDll -Algorithm SHA256).Hash -ine $gameHash -or
    (Get-FileHash -LiteralPath $modDll -Algorithm SHA256).Hash -ine $modHash) {
    throw 'An input binary changed during verification. Run the check again.'
}

$evidence = [ordered]@{
    mod = 'BulkDelete'
    version = $metadata.version
    gameVersion = $gameVersion
    GameMvid = $gameMvid
    GameHash = $gameHash
    ModHash = $modHash
    resolvedMemberReferences = $resolved.Member
    resolvedTypeReferences = $resolved.Type
    unresolvedMemberReferences = $unresolved.Count
    compatibilityBoundaries = $boundaries
}
$evidence | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root 'verification.json') -Encoding utf8
