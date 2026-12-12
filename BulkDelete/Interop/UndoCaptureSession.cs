using System;
using System.Collections.Generic;
using Unity.Entities;

namespace BulkDelete
{
    internal sealed class UndoCaptureSession
    {
        private readonly IUndoInteropClient m_Client;
        private string m_Ticket;
        private int m_Sequence;
        private bool m_ExpectedHistory;
        private bool m_Partial;
        private bool m_RequiresHost;
        internal int SavedCount { get; private set; }
        internal int RecordedBatches { get; private set; }
        internal string HistoryState { get; private set; } = "none";
        internal string FailureStage { get; private set; } = "none";
        internal double PreflightMs { get; private set; }
        internal double SnapshotMs { get; private set; }
        internal long SampledManagedBytes { get; private set; }
        internal bool RecordFailed { get; private set; }
        internal const string FailureNotice = "undo_record_failed";

        public UndoCaptureSession(IUndoInteropClient client) => m_Client = client;

        public (bool CanDelete, int CapturedCount, int UncapturedCount, string Reason) Prepare(
            World world, EntityManager em, string operationId, int revision, IReadOnlyCollection<Entity> roots,
            IReadOnlyCollection<Entity> submitted, IReadOnlyCollection<Entity> affected, bool underground,
            PartialUndoGateState gate, bool allowPartial, bool resume = false, bool previewHadHost = false)
        {
            SavedCount = RecordedBatches = 0;
            HistoryState = FailureStage = "none";
            PreflightMs = SnapshotMs = 0;
            SampledManagedBytes = GC.GetTotalMemory(false);
            BridgeStatus status = m_Client.QueryStatus(world);
            if (status.BlocksDemolition) return (false, 0, 0, "undo_busy");
            m_RequiresHost = previewHadHost || (resume && m_RequiresHost);
            RecordFailed = false;
            int total = Math.Max(affected.Count, submitted.Count);
            if (!status.Available)
            {
                if (m_RequiresHost || allowPartial || gate.IsRequired)
                {
                    FailureStage = "offline_before_confirm";
                    return RequireConfirmation(0, total, "capture_failed");
                }
                return (true, 0, submitted.Count, string.Empty);
            }
            m_RequiresHost = true;
            if (!status.CanRecordBulkDelete) return RequireConfirmation(0, total, "capture_failed");

            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            var preflight = m_Client.PreflightCoverage(world, em, operationId, revision, roots, submitted, affected, underground);
            PreflightMs = Elapsed(start);
            SampledManagedBytes = Math.Max(SampledManagedBytes, GC.GetTotalMemory(false));
            if (m_Client.QueryStatus(world).BlocksDemolition) return (false, 0, 0, "undo_busy");
            if (!preflight.Success || preflight.SelectionRevision != revision ||
                (submitted.Count > 0 && preflight.CapturedEstimate == 0 && preflight.UncapturedEstimate == 0))
                return RequireConfirmation(0, total, "capture_failed");
            string partialReason = preflight.Reason == "dynamic_targets" ? "dynamic_targets" : "capacity_limit";
            if (preflight.NeedsPartialConfirm &&
                (!allowPartial || !gate.Accepts(revision, preflight.UncapturedEstimate, partialReason)))
                return (false, preflight.CapturedEstimate, preflight.UncapturedEstimate, partialReason);

            start = System.Diagnostics.Stopwatch.GetTimestamp();
            var capture = m_Client.BeginCaptureBeforeFirstWrite(world, em, operationId, revision, submitted, affected, underground);
            SnapshotMs = Elapsed(start);
            SampledManagedBytes = Math.Max(SampledManagedBytes, GC.GetTotalMemory(false));
            if (!capture.Success)
            {
                if (m_Client.QueryStatus(world).BlocksDemolition) return (false, 0, 0, "undo_busy");
                return RequireConfirmation(0, total, "capture_failed");
            }
            // The 0.1 host does not count selected traffic at either stage.
            int uncovered = capture.UncapturedCount + preflight.LegacyMovingCount;
            bool lostCoverage = capture.CapturedCount < preflight.CapturedEstimate ||
                (allowPartial && gate.Matches(revision) && capture.CapturedCount < gate.CapturedCount);
            if (lostCoverage || ((capture.IsPartial || uncovered > 0) &&
                (!allowPartial || !gate.Accepts(revision, uncovered, partialReason))))
            {
                m_Client.NotifyWorldOrLifecycleReset(world, capture.TicketId, "awaiting_confirmation");
                return (false, capture.CapturedCount, Math.Max(uncovered, preflight.CapturedEstimate - capture.CapturedCount), partialReason);
            }

            m_Ticket = capture.TicketId;
            m_Sequence = 0;
            m_ExpectedHistory = capture.CapturedCount > 0;
            m_Partial = capture.IsPartial || uncovered > 0;
            return (true, capture.CapturedCount, uncovered, string.Empty);

            (bool, int, int, string) RequireConfirmation(int captured, int uncaptured, string reason)
            {
                if (FailureStage == "none") FailureStage = "capture_failed";
                return (allowPartial && gate.Accepts(revision, uncaptured, reason), captured, uncaptured, reason);
            }

            static double Elapsed(long start) =>
                (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000d / System.Diagnostics.Stopwatch.Frequency;
        }

        public string CheckBeforeWrite(World world)
        {
            BridgeStatus status = m_Client.QueryStatus(world);
            if (RecordFailed || (m_Ticket != null && (!status.Available || status.ActiveTicketId != m_Ticket)))
            {
                if (!RecordFailed) FailureStage = "disconnected_before_batch";
                return FailureNotice;
            }
            return status.BlocksDemolition ? "undo_busy" : null;
        }

        public void Record(World world, IReadOnlyCollection<Entity> submitted)
        {
            if (m_Ticket != null && submitted.Count > 0 && !RecordFailed)
            {
                RecordFailed = !m_Client.RecordSubmittedBatch(world, m_Ticket, ++m_Sequence, submitted);
                if (RecordFailed) FailureStage = "record_failed";
                else RecordedBatches++;
            }
        }

        public bool Finish(World world, string reason)
        {
            if (m_Ticket == null) return true;
            string ticket = m_Ticket;
            m_Ticket = null;
            if (m_Sequence == 0)
            {
                m_Client.NotifyWorldOrLifecycleReset(world, ticket, reason);
                return true;
            }
            var result = m_Client.FinalizeCapture(world, ticket, m_Sequence, reason);
            m_Sequence = 0;
            // A successful Record call only stages data. Only the host's final receipt
            // can establish how many snapshot entries were actually pushed.
            bool saved = result.Completed && result.PushedHistory && result.CapturedTotal > 0;
            SavedCount = saved ? result.CapturedTotal : 0;
            bool failed = !result.Completed || (m_ExpectedHistory && !saved);
            if (failed && FailureStage == "none") FailureStage = "finalize_failed";
            HistoryState = failed ? "unknown" : !saved ? "none" :
                m_Partial || RecordFailed || FailureStage != "none" || result.UncapturedTotal > 0 ? "partial" : "saved";
            return !RecordFailed && !failed && FailureStage != "disconnected_before_batch";
        }

        public void Reset(World world, string reason)
        {
            RecordFailed = false;
            m_RequiresHost = false;
            if (m_Ticket == null) return;
            string ticket = m_Ticket;
            m_Ticket = null;
            m_Sequence = 0;
            m_Client.NotifyWorldOrLifecycleReset(world, ticket, reason);
        }
    }
}
