using System;
using System.Collections.Generic;
using System.Linq;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;

namespace BulkDelete
{
    internal sealed partial class DemolitionScheduler
    {
        private SelectionResult m_BatchedDeletion;

        private List<SelectedEntityItem> m_DeletionItems;

        private List<SelectedEntityItem> m_BlockedDeletionItems;

        private List<Entity> m_DeferredDeletionNodes;

        private List<Entity> m_BlockedDeletionNodes;

        private bool m_BatchedDeletionUnderground;

        private InterruptedDeletion m_InterruptedDeletion;

        private int m_NextDeletionItem;

        private const int MaxBatchImpact = 512;

        private const int MaxBatchRoots = 128;

        // How long the game gets to actually remove a submitted batch before the tool stops
        // trusting the plan and asks the player to review the remainder.
        private const float BatchObserveTimeout = 3f;

        private const float NodeObserveTimeout = 6f;

        private readonly List<Entity> m_LastBatchSubmitted = new List<Entity>();

        private int[] m_RootImpact;

        private int m_LastBatchOutstanding;

        private float m_BatchObserveDeadline;

        private int m_BatchLength = MaxBatchRoots;

        private int m_LastBatchCostMs;

        private bool m_TaskSkipBatchRevalidation;

        private BatchTaskRecord m_TaskRecord;

        internal sealed class InterruptedDeletion
        {
            public SelectionResult Approved;
            public List<SelectedEntityItem> Items;
            public List<Entity> Nodes;
            public bool Underground;
            public bool RequiresReview;
            /// <summary>Facility units among the remaining items, so a resume can say how many are involved.</summary>
            public int UnitCount;
            /// <summary>Entities in the largest of those units.</summary>
            public int LargestUnit;
        }

        /// <summary>
        /// Per-task record of what the batched deletion actually did, so a pause or a finish
        /// answers "what is still pending, what was handed over, what did the game really remove,
        /// what was kept, what needs review" for the entities this task touched only.
        /// </summary>
        private sealed class BatchTaskRecord
        {
            public int Pending;
            public int Unconfirmed;
            public int Submitted;
            public int Observed;
            public int Kept;
            public int Review;
            public int OversizedUnits;
            public int LargestUnit;
            public int Batches;
            public int EmptyWindows;
            public int PlanningPasses;

        }

        private sealed class DeletionAuditLog
        {
            public string OperationId;
            public int Selected;
            public int Affected;
            public int Submitted;
            public int EntitiesBefore;
            public int Batches;
            public int Observed;
            public int Pending;
            public int Review;
            public int Expected;
            public int Uncovered;
            public int Saved;
            public int RecordedBatches;
            public string History;
            public string FailureStage;
            public readonly List<Entity> Outstanding = new List<Entity>();
            public string State = "complete";
            public int FramesRemaining = 2;
            public string Extra = string.Empty;
        }

        private DeletionAuditLog m_PendingAuditLog;

        private int DeletionPhase(SelectedEntityItem item)
        {
            if (item.Category == SelectionCategory.Moving) return 0;
            // Remove buildings/props/trees/decals BEFORE road edges so road-adjacent buildings don't
            // trigger unnecessary orphan cascades or re-review pauses before their own batch runs.
            if (EntityManager.HasComponent<Edge>(item.Entity)) return 2;
            return item.Category == SelectionCategory.Area ? 3 : 1;
        }

        /// <summary>Remaining targets of the running task, for the progress notice.</summary>
        private string RemainingText()
        {
            if (m_DeletionItems == null) return "0";
            int nodes = m_DeferredDeletionNodes != null ? m_DeferredDeletionNodes.Count : 0;
            int remaining = m_DeletionItems.Count + nodes - m_NextDeletionItem;
            return remaining < 0 ? "0" : remaining.ToString();
        }

        /// <summary>Batch size the player configured, clamped to what the setting offers.</summary>
        private static int ResolveBatchSize()
        {
            int configured = Mod.Settings != null ? Mod.Settings.DeletionBatchSize : MaxBatchRoots;
            if (configured < 8) configured = 8;
            if (configured > MaxBatchRoots) configured = MaxBatchRoots;
            return configured;
        }

        /// <summary>Main-thread time a single batch may spend on revalidation and command creation.</summary>
        private static int ResolveBatchBudgetMs()
        {
            int configured = Mod.Settings != null ? Mod.Settings.DeletionBatchBudgetMs : BatchWindowPolicy.DefaultBudgetMs;
            if (configured < 2) configured = 2;
            if (configured > 33) configured = 33;
            return configured;
        }

        /// <summary>True once the game stopped reporting every entity of the previous batch as live.</summary>
        private bool BatchObservedAll()
        {
            if (m_LastBatchOutstanding <= 0) return true;
            for (int i = 0; i < m_LastBatchSubmitted.Count; i++)
            {
                if (IsLiveDeletionTarget(m_LastBatchSubmitted[i])) return false;
            }
            return true;
        }

        private void RecordObservation(DeletionPlan plan)
        {
            m_LastBatchSubmitted.Clear();
            m_LastBatchSubmitted.AddRange(plan.Submitted);
            m_LastBatchOutstanding = m_LastBatchSubmitted.Count;
        }

        private void FinishBatchObservation()
        {
            m_LastBatchSubmitted.Clear();
            m_LastBatchOutstanding = 0;
            m_BatchObserveDeadline = 0f;
        }

        internal SelectionResult RevalidateInterrupted(SelectionResult currentReview)
        {
            InterruptedDeletion interrupted = m_InterruptedDeletion;
            Settings settings = Mod.Settings;
            return SelectionCollector.Revalidate(World, EntityManager, currentReview ?? interrupted.Approved, interrupted.Items,
                settings.BuildFilterMask(), settings.BuildSafetyOptions(), interrupted.Underground, interrupted.Nodes);
        }

        private readonly World World;
        private EntityManager EntityManager => World.EntityManager;
        private readonly ToolOutputBarrier m_DeletionBarrier;
        private readonly Func<CompatibilityTier> m_GetDeletionTier;
        private readonly UndoCaptureSession m_Capture;
        private readonly IUndoInteropClient m_Client;
        private int m_Expected, m_Uncovered;
        public string LastResult { get; private set; } = string.Empty;
        private readonly HashSet<Entity> m_SubmittedEntities = new HashSet<Entity>();
        private string m_Notice;

        public bool RecordingFailed => m_Notice == UndoCaptureSession.FailureNotice;
        public bool IsRunning => m_BatchedDeletion != null;
        public InterruptedDeletion Interrupted => m_InterruptedDeletion;

        public DemolitionScheduler(World world, ToolOutputBarrier deletionBarrier, IUndoInteropClient undoClient,
            Func<CompatibilityTier> getDeletionTier)
        {
            World = world;
            m_DeletionBarrier = deletionBarrier;
            m_GetDeletionTier = getDeletionTier;
            m_Client = undoClient;
            m_Capture = new UndoCaptureSession(undoClient);
        }

        public (bool CanDelete, int CapturedCount, int UncapturedCount, string Reason) PrepareCapture(
            string operation, int revision, SelectionResult result, bool underground,
            PartialUndoGateState gate, bool allowPartial, bool resume, bool previewHadHost = false)
        {
            FlushPendingAuditLog();
            IReadOnlyCollection<Entity> submitted = result.Plan.Submitted;
            IReadOnlyCollection<Entity> affected = result.Plan.Affected;
            if (resume && m_SubmittedEntities.Count > 0)
            {
                submitted = result.Plan.Submitted.Where(entity => !m_SubmittedEntities.Contains(entity)).ToArray();
                affected = result.Plan.Affected.Where(entity => !m_SubmittedEntities.Contains(entity)).ToArray();
            }
            var capture = m_Capture.Prepare(World, EntityManager, operation, revision,
                result.Entities, submitted, affected, underground, gate, allowPartial, resume, previewHadHost);
            m_Expected = capture.CapturedCount;
            m_Uncovered = capture.UncapturedCount;
            if (!capture.CanDelete)
            {
                string reason = m_Capture.FailureStage == "none" ? capture.Reason : m_Capture.FailureStage;
                StatusLogger.AppendStatusLine($"[State: before-confirm, Operation: {operation}, Game: {GameBuild}, " +
                    $"Batches: 0, Expected: {m_Expected}, Uncovered: {m_Uncovered}, Recorded: 0, Reason: {reason}]");
            }
            return capture;
        }

        public (bool Started, string Notice) Start(SelectionResult result, bool skipRevalidation, bool underground,
            bool resume, string operation, BatchTargets targets = null)
        {
            FlushPendingAuditLog();
            if (!resume) m_SubmittedEntities.Clear();
            LastResult = string.Empty;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            m_PendingAuditLog = new DeletionAuditLog
            {
                OperationId = operation,
                Expected = m_Expected,
                Uncovered = m_Uncovered,
                Selected = result.Count,
                Affected = result.Plan.Affected.Count,
                EntitiesBefore = EntityManager.UniversalQuery.CalculateEntityCount(),
            };

            if (!RequiresBatches(result))
            {
                string blockReason = SubmitDeletionPlan(result.Plan);
                if (blockReason != null)
                {
                    StatusLogger.AppendStatusLine($"[State: before-write, Operation: {operation}, Game: {GameBuild}, " +
                        $"Batches: 0, Expected: {m_Expected}, Uncovered: {m_Uncovered}, Recorded: 0, Reason: {blockReason}, Stage: {m_Capture.FailureStage}]");
                    m_Capture.Reset(World, "blocked");
                    m_PendingAuditLog = null;
                    return (false, blockReason);
                }
                m_InterruptedDeletion = null;
                LogTiming(operation, result.Count, started);
                m_PendingAuditLog.Outstanding.AddRange(result.Plan.Submitted);
                bool recorded = m_Capture.Finish(World, "complete");
                SettleAudit(recorded ? "complete" : "record_failed");
                return (true, recorded ? string.Empty : UndoCaptureSession.FailureNotice);
            }

            targets ??= PrepareBatchTargets(result, resume);
            m_InterruptedDeletion = null;
            m_BatchedDeletion = result;
            m_DeletionItems = targets.Items;
            m_DeferredDeletionNodes = targets.Nodes;
            m_RootImpact = targets.RootImpact;
            m_BlockedDeletionItems = null;
            m_BlockedDeletionNodes = null;
            m_BatchedDeletionUnderground = underground;
            m_NextDeletionItem = 0;
            m_BatchLength = ResolveBatchSize();
            m_LastBatchCostMs = 0;
            m_TaskSkipBatchRevalidation = skipRevalidation || Mod.Settings.SkipBatchRevalidation;
            FinishBatchObservation();
            m_TaskRecord = new BatchTaskRecord
            {
                LargestUnit = targets.LargestUnit,
                OversizedUnits = targets.OversizedUnits,
            };
            if (targets.OversizedUnits > 0) LogBatchRecord("oversized-unit", m_TaskRecord);
            m_Notice = "deleting|" + RemainingText();
            // PrepareCapture and the first command submission share one ToolUpdate.
            SubmitReadyBatches(BatchAdvance.Advance);
            LogTiming(operation, result.Count, started);
            return (true, m_Notice);
        }

        public string Advance(JobHandle inputDeps, bool stopped)
        {
            m_Notice = null;
            if (stopped)
            {
                inputDeps.Complete();
                m_Notice = "deletion_stopped";
                PauseDeletion("stopped");
                return m_Notice;
            }
            if (m_LastBatchOutstanding > 0) inputDeps.Complete();
            BatchAdvance advance = BatchWindowPolicy.Evaluate(m_LastBatchOutstanding, BatchObservedAll(),
                UnityEngine.Time.realtimeSinceStartup, m_BatchObserveDeadline);
            if (advance != BatchAdvance.Wait)
            {
                inputDeps.Complete();
                SubmitReadyBatches(advance);
            }
            return m_Notice;
        }

        public void AdvanceAudit(JobHandle inputDeps)
        {
            if (m_PendingAuditLog == null || IsRunning || --m_PendingAuditLog.FramesRemaining > 0) return;
            inputDeps.Complete();
            FlushPendingAuditLog();
        }

        public int DiscardInterrupted()
        {
            int submitted = m_SubmittedEntities.Count;
            m_InterruptedDeletion = null;
            m_SubmittedEntities.Clear();
            return submitted;
        }

        public void ResetForWorldChange(string reason)
        {
            CancelPreparation(reason);
            m_Capture.Reset(World, reason);
            LastResult = string.Empty;
            m_Expected = m_Uncovered = 0;
            m_BatchedDeletion = null;
            m_DeletionItems = null;
            m_DeferredDeletionNodes = null;
            m_BlockedDeletionItems = null;
            m_BlockedDeletionNodes = null;
            m_TaskRecord = null;
            m_PendingAuditLog = null;
            m_Notice = null;
            m_RootImpact = null;
            FinishBatchObservation();
            DiscardInterrupted();
        }

        private bool IsUnsubmittedLiveTarget(Entity entity) =>
            !m_SubmittedEntities.Contains(entity) && IsLiveDeletionTarget(entity);
    }
}
