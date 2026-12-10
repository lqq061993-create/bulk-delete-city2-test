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

        public UndoCaptureSession(IUndoInteropClient client) => m_Client = client;

        public (bool CanDelete, int CapturedCount, int UncapturedCount, string Reason) Prepare(
            World world, EntityManager em, string operationId, int revision, IReadOnlyCollection<Entity> roots,
            IReadOnlyCollection<Entity> submitted, IReadOnlyCollection<Entity> affected, bool underground,
            PartialUndoGateState gate, bool allowPartial)
        {
            BridgeStatus status = m_Client.QueryStatus(world);
            if (status.BlocksDemolition) return (false, 0, 0, "undo_busy");
            if (!status.Available) return (true, 0, 0, string.Empty);
            int total = Math.Max(affected.Count, submitted.Count);
            if (!status.CanRecordBulkDelete) return RequireConfirmation(0, total, "capture_failed");

            var preflight = m_Client.PreflightCoverage(world, em, operationId, revision, roots, submitted, affected, underground);
            if (m_Client.QueryStatus(world).BlocksDemolition) return (false, 0, 0, "undo_busy");
            if (!preflight.Success || preflight.SelectionRevision != revision)
                return RequireConfirmation(0, total, "capture_failed");
            if (preflight.NeedsPartialConfirm &&
                (!allowPartial || !gate.Accepts(revision, preflight.UncapturedEstimate, "capacity_limit")))
                return (false, preflight.CapturedEstimate, preflight.UncapturedEstimate, "capacity_limit");

            var capture = m_Client.BeginCaptureBeforeFirstWrite(world, em, operationId, revision, submitted, affected, underground);
            if (!capture.Success)
            {
                if (m_Client.QueryStatus(world).BlocksDemolition) return (false, 0, 0, "undo_busy");
                return RequireConfirmation(0, total, "capture_failed");
            }
            if (capture.IsPartial &&
                (!allowPartial || !gate.Accepts(revision, capture.UncapturedCount, "capacity_limit")))
            {
                m_Client.NotifyWorldOrLifecycleReset(world, capture.TicketId, "awaiting_confirmation");
                return (false, capture.CapturedCount, capture.UncapturedCount, "capacity_limit");
            }

            m_Ticket = capture.TicketId;
            m_Sequence = 0;
            return (true, capture.CapturedCount, capture.UncapturedCount, string.Empty);

            (bool, int, int, string) RequireConfirmation(int captured, int uncaptured, string reason) =>
                (allowPartial && gate.Accepts(revision, uncaptured, reason), captured, uncaptured, reason);
        }

        public void Record(World world, IReadOnlyCollection<Entity> submitted)
        {
            if (m_Ticket != null && submitted.Count > 0)
                m_Client.RecordSubmittedBatch(world, m_Ticket, ++m_Sequence, submitted);
        }

        public void Finish(World world, int unsubmitted, string reason)
        {
            if (m_Ticket == null) return;
            string ticket = m_Ticket;
            m_Ticket = null;
            if (m_Sequence == 0) m_Client.NotifyWorldOrLifecycleReset(world, ticket, reason);
            else m_Client.FinalizeCapture(world, ticket, unsubmitted, reason);
            m_Sequence = 0;
        }

        public void Reset(World world, string reason)
        {
            if (m_Ticket == null) return;
            string ticket = m_Ticket;
            m_Ticket = null;
            m_Sequence = 0;
            m_Client.NotifyWorldOrLifecycleReset(world, ticket, reason);
        }
    }
}
