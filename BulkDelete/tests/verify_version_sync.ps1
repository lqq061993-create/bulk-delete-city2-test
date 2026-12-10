$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Get-Constant([string]$text, [string]$name) {
    $matches = [regex]::Matches($text, $name + '\s*=\s*"([^"]+)"')
    if ($matches.Count -ne 1) { throw "Expected a single $name constant in Core/Mod.cs." }
    $matches[0].Groups[1].Value
}

$source = Get-Content -LiteralPath (Join-Path $root 'Core/Mod.cs') -Raw
$modName = Get-Constant $source 'ModName'
$displayName = Get-Constant $source 'DisplayName'
$modVersion = Get-Constant $source 'ModVersion'
$manifest = Get-Content -LiteralPath (Join-Path $root 'mod.json') -Raw | ConvertFrom-Json
$ui = Get-Content -LiteralPath (Join-Path $root 'ui/mod.json') -Raw | ConvertFrom-Json
[xml]$config = Get-Content -LiteralPath (Join-Path $root 'Properties/PublishConfiguration.xml') -Raw
[xml]$project = Get-Content -LiteralPath (Join-Path $root 'BulkDelete.csproj') -Raw

$versions = [ordered]@{
    'mod.json' = [string]$manifest.version
    'ui/mod.json' = [string]$ui.version
    'PublishConfiguration.xml' = [string]$config.Publish.ModVersion.Value
    'BulkDelete.csproj' = [string]$project.Project.PropertyGroup.Version
}
foreach ($entry in $versions.GetEnumerator()) {
    if ($entry.Value -cne $modVersion) { throw "$($entry.Key) reports '$($entry.Value)' but Core/Mod.cs reports '$modVersion'." }
}
if ($manifest.id -cne $modName -or $ui.id -cne $modName -or $project.Project.PropertyGroup.AssemblyName -cne $modName -or
    $manifest.displayName -cne $displayName -or $ui.displayName -cne $displayName -or
    $config.Publish.DisplayName.Value -cne $displayName) {
    throw 'BulkDelete identity or display name does not match Core/Mod.cs.'
}
Write-Host "OK: $modName $modVersion agrees across C#, both manifests, the project and release metadata."
