param(
    [switch]$Offline,
    [string]$GameInstallDir = $(if ($env:CSII_INSTALLATIONPATH) {
        $env:CSII_INSTALLATIONPATH
    } else {
        'D:\Steam\steamapps\common\Cities Skylines II'
    })
)

$ErrorActionPreference = 'Stop'
foreach ($name in 'BulkDelete.Tests', 'BulkDelete.Regression') {
    Write-Host "=== $name ==="
    $project = Join-Path $PSScriptRoot ($name + '.csproj')
    & dotnet run --project $project --configuration Release --no-launch-profile
    if ($LASTEXITCODE -ne 0) { throw "$name failed." }
}

Write-Host '=== Local operation report ==='
& (Join-Path $PSScriptRoot 'verify_report.ps1')

Write-Host '=== Legacy settings migration ==='
& (Join-Path $PSScriptRoot 'verify_legacy_migration.ps1')

Write-Host '=== Version and identity ==='
& (Join-Path $PSScriptRoot 'verify_version_sync.ps1')

Write-Host '=== Install and backup layout ==='
& (Join-Path $PSScriptRoot 'verify_install_backups.ps1')

if (-not $Offline) {
    Write-Host '=== Game type names ==='
    & (Join-Path $PSScriptRoot 'verify_compat_typenames.ps1') -GameInstallDir $GameInstallDir
    if ($LASTEXITCODE -ne 0) { throw 'Game type-name verification failed.' }

    Write-Host '=== Verification evidence ==='
    & (Join-Path $PSScriptRoot 'check_verification.ps1') -GameInstallDir $GameInstallDir
}
