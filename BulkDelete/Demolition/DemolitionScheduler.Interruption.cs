using System;
using System.Collections.Generic;
using Unity.Entities;

namespace BulkDelete
{
    internal sealed partial class DemolitionScheduler
    {
        internal void PauseDeletion(string reason)
        {
            CancelPreparation(reason);
            if (m_BatchedDeletion == null) return;

            int rootsTotal = m_DeletionItems.Count;
            var unitAlive = new bool[rootsTotal];
            for (int i = 0; i < rootsTotal; i++)
            {
                unitAlive[i] = IsUnsubmittedLiveTarget(m_DeletionItems[i].Entity);
            }

            var deferred = m_DeferredDeletionNodes;
            var nodeAlive = new bool[deferred.Count];
            for (int i = 0; i < nodeAlive.Length; i++)
            {
                nodeAlive[i] = IsUnsubmittedLiveTarget(deferred[i]);
            }

            // Collected by index, so the same pause point always yields the same remainder list no
            // matter in which order the game happens to report entities.
            var unitIndices = new List<int>();
            var nodeIndices = new List<int>();
            InterruptedCapture.Capture(m_NextDeletionItem, rootsTotal, unitAlive, nodeAlive,
                unitIndices, nodeIndices, out _, out _);

            var roots = new List<SelectedEntityItem>(unitIndices.Count + (m_BlockedDeletionItems?.Count ?? 0));
            if (m_BlockedDeletionItems != null)
            {
                foreach (SelectedEntityItem item in m_BlockedDeletionItems)
                {
                    if (IsUnsubmittedLiveTarget(item.Entity)) roots.Add(item);
                }
            }
            for (int i = 0; i < unitIndices.Count; i++)
            {
                roots.Add(m_DeletionItems[unitIndices[i]]);
            }

            var nodes = new List<Entity>(nodeIndices.Count + (m_BlockedDeletionNodes != null ? m_BlockedDeletionNodes.Count : 0));
            var seen = new HashSet<Entity>();
            if (m_BlockedDeletionNodes != null)
            {
                for (int i = 0; i < m_BlockedDeletionNodes.Count; i++)
                {
                    Entity node = m_BlockedDeletionNodes[i];
                    if (IsUnsubmittedLiveTarget(node) && seen.Add(node)) nodes.Add(node);
                }
            }

            for (int i = 0; i < nodeIndices.Count; i++)
            {
                Entity node = deferred[nodeIndices[i]];
                if (seen.Add(node)) nodes.Add(node);
            }

            if (roots.Count + nodes.Count > 0)
            {
                CountRemainingUnits(roots, out int unitCount, out int largestUnit);
                m_InterruptedDeletion = new InterruptedDeletion
                {
                    Approved = m_BatchedDeletion,
                    Items = roots,
                    Nodes = nodes,
                    Underground = m_BatchedDeletionUnderground,
                    RequiresReview = reason == "changed" || reason == "record_failed" || m_Notice == UndoCaptureSession.FailureNotice,
                    UnitCount = unitCount,
                    LargestUnit = largestUnit
                };
            }

            else if (reason == "changed")
            {
                reason = "complete";
            }

            if (m_TaskRecord != null)
            {
                m_TaskRecord.Pending = roots.Count + nodes.Count;

                // The cursor already moved past everything this task submitted, so those entities are
                // not in the returned selection. A pause is not a cancellation: count what was written
                // but never observed gone, separately from what was never submitted.
                int unconfirmed = 0;
                for (int i = 0; i < m_LastBatchSubmitted.Count; i++)
                {
                    if (IsLiveDeletionTarget(m_LastBatchSubmitted[i])) unconfirmed++;
                }
                if (unconfirmed > 0) m_TaskRecord.Unconfirmed += unconfirmed;
                m_TaskRecord.Observed += m_LastBatchSubmitted.Count - unconfirmed;
                m_PendingAuditLog.Outstanding.AddRange(m_LastBatchSubmitted);

                LogBatchRecord(reason, m_TaskRecord);
            }

            FinishDeletionBatches(reason);
        }

        private void FinishDeletionBatches(string state)
        {
            FinishBatchObservation();
            if (m_BatchedDeletion == null) return;

            m_BatchedDeletion = null;
            m_DeletionItems = null;
            m_BlockedDeletionItems = null;
            m_DeferredDeletionNodes = null;
            m_BlockedDeletionNodes = null;
            m_RootImpact = null;
            if (!m_Capture.Finish(World, state))
            {
                m_Notice = UndoCaptureSession.FailureNotice;
                if (m_InterruptedDeletion != null) m_InterruptedDeletion.RequiresReview = true;
                state = "record_failed";
            }
            if (m_PendingAuditLog != null)
            {
                if (m_TaskRecord != null)
                {
                    m_PendingAuditLog.Extra = DescribeWork(m_TaskRecord);
                }
                m_PendingAuditLog.Pending = (m_InterruptedDeletion?.Items.Count ?? 0) + (m_InterruptedDeletion?.Nodes.Count ?? 0);
                m_PendingAuditLog.Review = m_InterruptedDeletion?.RequiresReview == true ? m_PendingAuditLog.Pending : 0;
                SettleAudit(state);
                m_PendingAuditLog.FramesRemaining = 2;
            }
        }

        internal void FlushPendingAuditLog()
        {
            if (m_PendingAuditLog == null || m_BatchedDeletion != null)
            {
                return;
            }

            DeletionAuditLog pending = m_PendingAuditLog;
            m_PendingAuditLog = null;
            if (!Mod.RuntimeActive || World == null || !World.IsCreated)
            {
                return;
            }

            try
            {
                UpdateResult(pending);
                int entitiesAfter = EntityManager.UniversalQuery.CalculateEntityCount();
                LogDeletionStatus(
                    pending.Selected,
                    pending.Affected,
                    pending.Submitted,
                    pending.EntitiesBefore,
                    entitiesAfter,
                    pending.State,
                    $"Operation: {pending.OperationId}, Game: {GameBuild}, Observed: {pending.Observed}, " +
                    $"Unconfirmed: {pending.Submitted - pending.Observed}, Pending: {pending.Pending}, Review: {pending.Review}, " +
                    $"Expected: {pending.Expected}, Uncovered: {pending.Uncovered}, Recorded: {pending.Saved}, " +
                    $"RecordedBatches: {pending.RecordedBatches}/{pending.Batches}, History: {pending.History}, " +
                    $"Stage: {pending.FailureStage}" + (string.IsNullOrEmpty(pending.Extra) ? string.Empty : ", " + pending.Extra));
            }
            catch
            {
                // Ignore world teardown races when stopping the tool during scene/game exit.
            }
        }

        private static string DescribeRecord(BatchTaskRecord record)
        {
            // Pending is what was never submitted; Unconfirmed is what was submitted but not observed
            // gone. A pause is not a cancellation, so the two must never be reported as one number.
            return $"TaskPending: {record.Pending}, TaskUnconfirmed: {record.Unconfirmed}, TaskSubmitted: {record.Submitted}, " +
                   $"TaskObserved: {record.Observed}, TaskKept: {record.Kept}, TaskReview: {record.Review}, " +
                   DescribeWork(record);
        }

        private static string DescribeWork(BatchTaskRecord record) =>
            $"Batches: {record.Batches}, EmptyWindows: {record.EmptyWindows}, PlanningPasses: {record.PlanningPasses}, " +
            $"OversizedUnits: {record.OversizedUnits}, LargestUnit: {record.LargestUnit}";

        private void LogBatchRecord(string state, BatchTaskRecord record)
        {
            if (record == null) return;
            StatusLogger.AppendStatusLine($"[State: {state}, Operation: {m_PendingAuditLog?.OperationId}, {DescribeRecord(record)}]");
        }

        internal static void LogDeletionStatus(int selected, int affected, int submitted, int entitiesBefore, int entitiesAfter, string state, string extra = null)
        {
            int reducedApprox = entitiesBefore - entitiesAfter;
            string entry = $"[State: {state}, Selected: {selected}, EstimatedAffected: {affected}, Submitted: {submitted}, EntitiesBefore: {entitiesBefore}, EntitiesAfter: {entitiesAfter}, ReducedApprox: {reducedApprox}";
            if (!string.IsNullOrEmpty(extra))
            {
                entry += ", " + extra;
            }
            StatusLogger.AppendStatusLine(entry + "]");
        }

        internal static bool HasNewImportantBuilding(SelectionResult current, SelectionResult reviewed)
        {
            foreach (var item in current.ImportantEntities)
            {
                if (!reviewed.ImportantEntities.TryGetValue(item.Key, out var reviewedKind) ||
                    (item.Value & ~reviewedKind) != 0)
                    return true;
            }
            return false;
        }
    }
}
