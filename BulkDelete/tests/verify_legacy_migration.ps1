$ErrorActionPreference = 'Stop'
$core = Join-Path (Split-Path -Parent $PSScriptRoot) 'Core'
$migration = Get-Content -LiteralPath (Join-Path $core 'LegacySettingsMigrator.cs') -Raw
$settings = Get-Content -LiteralPath (Join-Path $core 'Settings.cs') -Raw

# Compile the real migration code with an in-memory substitute for the game settings.
$properties = [regex]::Matches($settings, '(?m)^\s*public (?:bool|int|float|string|InterfaceLanguage|OverlayDetailLevel|ProxyBinding) \w+ \{ get; set; \}') |
    ForEach-Object { $_.Value.Trim() }
$fixture = @'
namespace Game.Input
{
    public struct ProxyModifier { public int m_Component; public string m_Name; public string m_Path; }
    public static class InputManager { public static string GetModifierName(int component) => "modifier"; }
    public struct ProxyBinding
    {
        public int component;
        public string mapName;
        public string path;
        public System.Collections.Generic.IReadOnlyList<ProxyModifier> modifiers;
    }
}
namespace BulkDelete
{
    using Game.Input;

    public enum InterfaceLanguage { FollowGame, SimplifiedChinese, English }
    public enum OverlayDetailLevel { Minimal, Standard, Detailed }
    public class Settings
    {
        SETTINGS_PROPERTIES
        public bool EnableGlobalUndo { get; set; }
        public int MaxUndoHistorySteps { get; set; }
        public ProxyBinding UndoBinding { get; set; }
        public int KeyBindingApplies { get; private set; }
        public void ApplyMigratedKeyBindings() => KeyBindingApplies++;
    }

    public static class LegacySettingsMigrationTests
    {
        public static bool Migrate(string path, Settings settings) => LegacySettingsMigrator.TryMigrate(path, settings);
    }
}
'@
$fixture = $fixture.Replace('SETTINGS_PROPERTIES', ($properties -join [Environment]::NewLine))
$references = @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object { $_.FullName })
$references += Join-Path $PSHOME 'Newtonsoft.Json.dll'
# PowerShell may bundle Newtonsoft.Json compiled against an older runtime reference version.
Add-Type -TypeDefinition ($migration + [Environment]::NewLine + $fixture) -ReferencedAssemblies $references -CompilerOptions '/nowarn:1701'

$testDirectory = Join-Path $PSScriptRoot ('obj/legacy-settings-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDirectory | Out-Null
$legacyPath = Join-Path $testDirectory 'MarqueeDelete.coc'
try {
    $legacy = @'
MarqueeDelete
{
  "DeleteTrees": true,
  "DeleteDecals": "wrong type",
  "DeletionBatchSize": 32,
  "Language": 2,
  "ColorAssetTree": "#123456",
  "AlphaMarqueeFill": 0.25,
  "CustomFilterPreset1": "BD1|1|0",
  "EnableGlobalUndo": true,
  "MaxUndoHistorySteps": 20,
  "UndoBinding": { "m_Path": "<Keyboard>/z" },
  "ToggleToolBinding": {
    "m_MapName": "MarqueeDelete.MarqueeDelete.Mod",
    "m_Path": "<Keyboard>/v",
    "m_Modifiers": [{ "m_Path": "<Keyboard>/leftShift" }]
  }
}
'@
    [IO.File]::WriteAllText($legacyPath, $legacy)
    $hash = (Get-FileHash -LiteralPath $legacyPath -Algorithm SHA256).Hash
    $settings = [BulkDelete.Settings]::new()
    $settings.DeleteDecals = $true
    $binding = [Game.Input.ProxyBinding]::new()
    $binding.mapName = 'BulkDelete.BulkDelete.Mod'
    $settings.ToggleToolBinding = $binding
    if (-not [BulkDelete.LegacySettingsMigrationTests]::Migrate($legacyPath, $settings) -or
        -not $settings.MigratedFromMarqueeDelete -or -not $settings.DeleteTrees -or -not $settings.DeleteDecals -or
        $settings.DeletionBatchSize -ne 32 -or [int]$settings.Language -ne 2 -or
        $settings.ColorAssetTree -cne '#123456' -or $settings.AlphaMarqueeFill -ne 0.25 -or
        $settings.CustomFilterPreset1 -cne 'BD1|1|0' -or $settings.EnableGlobalUndo -or
        $settings.MaxUndoHistorySteps -ne 0 -or $null -ne $settings.UndoBinding.path -or
        $settings.ToggleToolBinding.mapName -cne 'BulkDelete.BulkDelete.Mod' -or
        $settings.ToggleToolBinding.path -cne '<Keyboard>/v' -or
        $settings.ToggleToolBinding.modifiers[0].m_Path -cne '<Keyboard>/leftShift' -or
        $settings.KeyBindingApplies -ne 1) {
        throw 'Legacy migration did not import the supported settings and rebind the new action only.'
    }
    if ((Get-FileHash -LiteralPath $legacyPath -Algorithm SHA256).Hash -cne $hash) {
        throw 'Legacy migration changed the source file.'
    }
    $settings.DeletionBatchSize = 64
    if ([BulkDelete.LegacySettingsMigrationTests]::Migrate($legacyPath, $settings) -or
        $settings.DeletionBatchSize -ne 64 -or $settings.KeyBindingApplies -ne 1) {
        throw 'Legacy migration replaced an updated preference on a second attempt.'
    }

    $settings = [BulkDelete.Settings]::new()
    [IO.File]::WriteAllText($legacyPath, 'MarqueeDelete' + [Environment]::NewLine + '{"DeleteTrees":true,')
    if ([BulkDelete.LegacySettingsMigrationTests]::Migrate($legacyPath, $settings) -or
        $settings.DeleteTrees -or $settings.MigratedFromMarqueeDelete) {
        throw 'Malformed legacy settings were partially applied.'
    }
} finally {
    if (Test-Path -LiteralPath $legacyPath -PathType Leaf) { Remove-Item -LiteralPath $legacyPath }
    Remove-Item -LiteralPath $testDirectory
}
Write-Host 'OK: delete settings migrate once with independent keybindings and leave the legacy file intact.'
