$ErrorActionPreference = 'Stop'
$dir = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('BulkDelete-report-' + [guid]::NewGuid().ToString('N')))).FullName
try {
    $report = Join-Path $PSScriptRoot '../Read-DeletionReport.ps1'
    $log = Join-Path $dir 'BulkDelete.status.log'
    $fixture = foreach ($n in 1..11) {
        $id = $n.ToString('x32')
        "[State: deletion-metrics, Operation: $id, Game: 1.7.0f1, Selected: 128, PreflightMs: $n.125, SnapshotMs: 2.000, FirstBatchMs: 3.000, ManagedSampleMaxBytes: 10000]"
        "[State: complete, Operation: $id, Unconfirmed: 0, Pending: 0, RecordedBatches: 1/1, History: saved, Stage: none]"
    }
    $fixture += '[State: before-confirm, Operation: abcdef1234567890abcdef1234567890, Reason: offline_before_confirm]'
    $fixture | Set-Content -LiteralPath $log
    "[State: capture-end, Operation: $id, Recorded: 128]" | Set-Content -LiteralPath (Join-Path $dir 'UndoLastAction.status.log')
    $latest = @(& $report -LogDir $dir)
    if ($latest.Count -ne 1 -or $latest[0] -notmatch 'offline_before_confirm') { throw 'Latest failed attempt missing' }
    $specific = @(& $report -LogDir $dir -Operation $id)
    if ($specific.Count -ne 3 -or $specific[2] -notmatch 'Recorded: 128') { throw 'Missing bridge detail' }
    $metrics = @(& $report -LogDir $dir -Benchmark)
    if ($metrics.Count -ne 4 -or $metrics[0].Median -ne 6.625 -or $metrics[0].Max -ne 11.125) { throw 'Bad median/max' }
    Write-Output 'OK: last attempt, joined receipt, and latest ten successful samples.'
} finally {
    Remove-Item -LiteralPath $dir -Recurse -Force
}
