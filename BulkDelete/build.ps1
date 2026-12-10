[CmdletBinding()]
param(
    [string]$GameInstallDir = $(if ($env:CSII_INSTALLATIONPATH) {
        $env:CSII_INSTALLATIONPATH
    } else {
        'D:\Steam\steamapps\common\Cities Skylines II'
    })
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'BulkDelete.csproj'
$gamePath = [IO.Path]::GetFullPath($GameInstallDir)
$dll = Join-Path $PSScriptRoot 'dist/BulkDelete.dll'
& dotnet build $project --configuration Release --disable-build-servers --nologo "-p:GameInstallDir=$gamePath"
if ($LASTEXITCODE -ne 0) { throw 'BulkDelete compilation failed.' }
Get-FileHash -LiteralPath $dll -Algorithm SHA256
