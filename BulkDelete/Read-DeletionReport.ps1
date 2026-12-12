# Read-only. Match the short operation ID printed in the footer, or show the latest attempt.
[CmdletBinding()]
param(
    [string]$LogDir = (Join-Path $env:USERPROFILE 'AppData/LocalLow/Colossal Order/Cities Skylines II/Logs'),
    [ValidatePattern('^[0-9a-fA-F]{8,32}$')][string]$Operation,
    [switch]$Benchmark
)
$ErrorActionPreference = 'Stop'
$bulk = Join-Path $LogDir 'BulkDelete.status.log'
$undo = Join-Path $LogDir 'UndoLastAction.status.log'
$lines = @(Get-Content -LiteralPath $bulk -Encoding UTF8 | Where-Object {
    $_ -match '\bOperation: [0-9a-f]{32}\b' -and
        ($_ -match 'State: (before-confirm|before-write|deletion-metrics),' -or $_ -match 'RecordedBatches:')
})
if ($Benchmark) {
    # Exclude interrupted runs, missing receipts and partial history. Warm up each size
    # separately and run ten more times in an otherwise isolated test session.
    $complete = @{}
    foreach ($line in $lines) {
        if ($line -match 'State: complete,.*Operation: ([0-9a-f]{32}),.*Unconfirmed: 0, Pending: 0,.*History: saved, Stage: none') {
            $complete[$Matches[1]] = $true
        }
    }
    $samples = foreach ($line in $lines) {
        if ($line -match 'State: deletion-metrics, Operation: ([0-9a-f]{32}), Game: ([^,]+), Selected: (\d+), PreflightMs: ([\d.]+), SnapshotMs: ([\d.]+), FirstBatchMs: ([\d.]+), ManagedSampleMaxBytes: (\d+)' -and $complete.ContainsKey($Matches[1])) {
            [pscustomobject]@{ Game = $Matches[2]; Size = [int]$Matches[3]; PreflightMs = [double]$Matches[4]
                SnapshotMs = [double]$Matches[5]; FirstBatchMs = [double]$Matches[6]; ManagedSampleMaxBytes = [long]$Matches[7] }
        }
    }
    foreach ($group in ($samples | Group-Object Game,Size)) {
        $runs = @($group.Group | Select-Object -Last 10)
        if ($runs.Count -lt 10) {
            Write-Warning "$($group.Name) has only $($runs.Count) eligible runs. Need 10."
            continue
        }
        foreach ($metric in 'PreflightMs','SnapshotMs','FirstBatchMs','ManagedSampleMaxBytes') {
            $values = @($runs | ForEach-Object { $_.$metric } | Sort-Object)
            [pscustomobject]@{ Game = $runs[0].Game; Targets = $runs[0].Size; Metric = $metric
                N = 10; Median = ($values[4] + $values[5]) / 2; Max = $values[9] }
        }
    }
    if (!$samples) { Write-Warning 'No complete runs with saved history in the current log.' }
    return
}
$ids = @(foreach ($line in $lines) {
    if ($line -match '\bOperation: ([0-9a-f]{32})\b' -and (!$Operation -or $Matches[1].StartsWith($Operation, [StringComparison]::OrdinalIgnoreCase))) {
        $Matches[1]
    }
})
if (!$ids.Count) { throw 'No matching operation in the current BulkDelete log.' }
if ($Operation -and @($ids | Sort-Object -Unique).Count -gt 1) { throw 'Ambiguous prefix. Use a longer operation ID.' }
$id = $ids[-1]
$lines | Where-Object { $_ -match "Operation: $id\b" }
if (Test-Path -LiteralPath $undo -PathType Leaf) {
    Get-Content -LiteralPath $undo -Encoding UTF8 | Where-Object { $_ -match "Operation: $id\b" }
}
