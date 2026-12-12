using System;
using Unity.Entities;

namespace BulkDelete
{
    internal sealed partial class DemolitionScheduler
    {
        private static string GameBuild => Compatibility.DetectedMvid == Compatibility.VerifiedGameMvid
            ? Compatibility.VerifiedGameVersion : "unknown/" + Compatibility.DetectedMvid;

        // This estimate is display-only. Never hand a preview snapshot to the command writer.
        internal (string Text, bool HadHost) PreviewCoverage(string operation, int revision, SelectionResult result, bool underground)
        {
            var status = m_Client.QueryStatus(World);
            int count = result.Plan.Submitted.Count;
            if (!status.Available) return ($"0|{count}|offline", false);
            if (!status.CanRecordBulkDelete || status.BlocksDemolition) return ($"0|{count}|unavailable", true);
            var estimate = m_Client.PreflightCoverage(World, EntityManager, operation, revision, result.Entities,
                result.Plan.Submitted, result.Plan.Affected, underground);
            if (!estimate.Success || estimate.SelectionRevision != revision ||
                (estimate.CapturedEstimate == 0 && estimate.UncapturedEstimate == 0))
                return ($"0|{count}|unavailable", true);
            string reason = estimate.Reason == "dynamic_targets" ? "dynamic_targets" :
                estimate.NeedsPartialConfirm ? "capacity_limit" : "full";
            return ($"{estimate.CapturedEstimate}|{estimate.UncapturedEstimate}|{reason}", true);
        }

        private void LogTiming(string operation, int count, long start)
        {
            double first = ElapsedMilliseconds(start);
            long managed = Math.Max(GC.GetTotalMemory(false), m_Capture.SampledManagedBytes);
            StatusLogger.AppendStatusLine(FormattableString.Invariant(
                $"[State: deletion-metrics, Operation: {operation}, Game: {GameBuild}, Selected: {count}, PreflightMs: {m_Capture.PreflightMs:F3}, SnapshotMs: {m_Capture.SnapshotMs:F3}, FirstBatchMs: {first:F3}, ManagedSampleMaxBytes: {managed}]"));
        }

        private void SettleAudit(string state)
        {
            var audit = m_PendingAuditLog;
            audit.State = state;
            audit.Saved = m_Capture.SavedCount;
            audit.History = m_Capture.HistoryState;
            audit.FailureStage = m_Capture.FailureStage;
            audit.RecordedBatches = m_Capture.RecordedBatches;
            UpdateResult(audit);
        }

        private void UpdateResult(DeletionAuditLog audit)
        {
            // Only check this segment's IDs, including a final write that failed to record.
            // A falling city-wide entity count is not proof any one of them disappeared.
            int before = audit.Outstanding.Count;
            audit.Outstanding.RemoveAll(e => !IsLiveDeletionTarget(e));
            audit.Observed += before - audit.Outstanding.Count;
            LastResult = $"{audit.Submitted}|{audit.Observed}|{audit.Review}|{audit.Pending}|" +
                $"{audit.History}|{audit.Saved}|{audit.FailureStage}|{audit.OperationId}";
        }
    }
}
