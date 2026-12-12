using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Colossal.Collections;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Audio;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Game.UI;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BulkDelete
{
    public sealed partial class BulkDeleteToolSystem
    {
        private string m_CoverageOperation;
        private (int Revision, bool Available, bool CanRecord, bool Underground) m_CoverageKey;
        private bool m_PreviewHadHost;
        internal string CoverageEstimate { get; private set; } = string.Empty;
        internal string DeletionResult => m_Demolition?.LastResult ?? string.Empty;

        private bool m_QueuedSkipRevalidation;

        private bool m_QueuedAllowsPartialUndo;

        private (SelectionFilterMask Filter, bool ProtectOutside, bool ProtectUnique, bool Underground,
            bool SkipReview, int Threshold, bool Confirm, MarqueeSelectionMode Mode) m_PreparationInputs;

        public bool ConfirmPendingDeletion() => ConfirmPendingDeletion(false);

        public bool ConfirmPendingDeletion(bool forceSkipRevalidation)
        {
            if (HasActiveUndo || ColorModalOpen || IsPointerBusy || HasQueuedDeletion || !CanConfirmCurrentSelection ||
                !HasPending || m_PendingResult.AffectsProtectedObject || PartialUndoRequired)
                return false;
            m_QueuedSkipRevalidation = forceSkipRevalidation;
            if (m_PendingResult.Breakdown.ImportantBuildings > 0)
            {
                m_ImportantModalOpen = true;
                return false;
            }
            return QueueDeletion(forceSkipRevalidation);
        }

        public bool ForceConfirmPendingDeletion()
        {
            if (HasActiveUndo || m_Session.IsMouseButtonActive || HasQueuedDeletion || !CanConfirmCurrentSelection ||
                !HasPending || PartialUndoRequired || !m_ImportantModalOpen || m_PendingResult.AffectsProtectedObject)
                return false;
            return QueueDeletion(m_QueuedSkipRevalidation);
        }

        public bool ConfirmPartialUndoDeletion(int selectionRevision)
        {
            if (!m_PartialUndoGate.Matches(selectionRevision) || m_Revisions.Pending != selectionRevision || !HasPending || !CanConfirmCurrentSelection ||
                HasQueuedDeletion || HasActiveUndo || IsPointerBusy || ColorModalOpen || ImportantModalOpen ||
                m_PendingResult.AffectsProtectedObject)
            {
                return false;
            }

            return QueueDeletion(m_PartialUndoGate.SkipRevalidation, allowPartialUndo: true);
        }

        private bool QueueDeletion(bool skipRevalidation = false, bool allowPartialUndo = false)
        {
            if (!CanSubmitDeletionNow || HasActiveUndo || PartialUndoRequired != allowPartialUndo)
                return false;
            m_QueuedRevision = m_Revisions.Pending;
            m_QueuedDeletion = m_PendingResult;
            m_QueuedSkipRevalidation = skipRevalidation;
            m_QueuedAllowsPartialUndo = allowPartialUndo;
            m_ImportantModalOpen = false;
            return true;
        }

        public void CancelImportantModal()
        {
            if (!m_ImportantModalOpen) return;
            m_ImportantModalOpen = false;
            m_QueuedSkipRevalidation = false;
        }

        private (SelectionFilterMask Filter, bool ProtectOutside, bool ProtectUnique, bool Underground,
            bool SkipReview, int Threshold, bool Confirm, MarqueeSelectionMode Mode) CurrentPreparationInputs()
        {
            Settings settings = Mod.Settings;
            SafetyOptions safety = settings.BuildSafetyOptions();
            return (settings.BuildFilterMask(), safety.ProtectOutsideConnections, safety.ProtectUniqueBuildings,
                m_Underground, settings.SkipBatchRevalidation, settings.LargeSelectionThreshold,
                settings.ConfirmBeforeDelete, settings.GetSelectionMode());
        }

        private void StageDeletion(SelectionResult reviewed, SelectionResult candidate, bool forceSkipRevalidation,
            bool allowPartialUndo, bool autoApproved = false)
        {
            m_QueuedDeletion = reviewed;
            m_QueuedRevision = m_Revisions.Pending;
            m_QueuedSkipRevalidation = forceSkipRevalidation;
            m_QueuedAllowsPartialUndo = allowPartialUndo;
            m_PreparationInputs = CurrentPreparationInputs();
            m_Demolition.BeginPreparation(reviewed, candidate, m_QueuedRevision, autoApproved, m_CoverageOperation);
            SelectionNotice = "deletion_preparing";
        }

        private void AdvanceQueuedDeletion(JobHandle inputDeps)
        {
            SelectionResult reviewed = m_QueuedDeletion;
            bool skipReview = m_QueuedSkipRevalidation;
            bool allowPartial = m_QueuedAllowsPartialUndo;
            bool preparing = m_Demolition.IsPreparing;
            DemolitionScheduler.BatchPreparation preparation = null;

            string cancellation = null;
            if (reviewed == null || reviewed != m_PendingResult || m_QueuedRevision != m_Revisions.Pending)
                cancellation = "selection-changed";
            else if (!IsToolActive || ColorModalOpen || ImportantModalOpen || IsPointerBusy ||
                (preparing && CurrentPreparationInputs() != m_PreparationInputs))
                cancellation = "interaction-changed";
            else if ((preparing || DemolitionScheduler.RequiresBatches(reviewed)) && TryStopWithEscape())
                cancellation = "stopped";
            else if (preparing && HasActiveUndo)
                cancellation = "undo_busy";
            else if (preparing && !CanSubmitDeletionNow)
                cancellation = "deletion_blocked_compat";

            if (cancellation == null) inputDeps.Complete();
            if (preparing)
            {
                preparation = m_Demolition.AdvancePreparation(m_PendingResult, m_Revisions.Pending, cancellation);
                if (m_Demolition.IsPreparing) return;
            }

            m_QueuedDeletion = null;
            m_QueuedSkipRevalidation = false;
            m_QueuedAllowsPartialUndo = false;
            if (cancellation != null)
            {
                if (SelectionNotice == "deletion_preparing")
                {
                    SelectionNotice = cancellation == "undo_busy" || cancellation == "deletion_blocked_compat"
                        ? cancellation
                        : "deletion_stopped";
                }
                return;
            }

            SubmitConfirmedDeletion(reviewed, skipReview, allowPartial, preparation);
        }

        private void SubmitConfirmedDeletion(SelectionResult reviewed, bool forceSkipRevalidation = false,
            bool allowPartialUndo = false, DemolitionScheduler.BatchPreparation preparation = null)
        {
            bool undoBusy = HasActiveUndo;
            if (undoBusy || Mod.Settings == null || allowPartialUndo != PartialUndoRequired)
            {
                if (preparation != null)
                {
                    SelectionNotice = undoBusy ? "undo_busy" : "deletion_stopped";
                    preparation.LogOutcome(SelectionNotice);
                }
                return;
            }
            if (reviewed.FacilityTargets != null)
            {
                ConfirmRoadFacilities(reviewed);
                return;
            }
            if (preparation == null && DemolitionScheduler.RequiresBatches(reviewed))
            {
                StageDeletion(reviewed, reviewed, forceSkipRevalidation, allowPartialUndo);
                return;
            }

            Settings settings = Mod.Settings;
            bool reviewing = reviewed == m_InterruptedReview && m_Demolition.Interrupted != null;
            bool selectionUnderground = reviewing
                ? m_Demolition.Interrupted.Underground
                : m_Underground;
            if (reviewing) SetUndergroundState(selectionUnderground, reevaluate: false);
            bool skipReview = forceSkipRevalidation || settings.SkipBatchRevalidation;
            // The world can change while the tool works on the unit estimates. Use one fresh
            // aggregate review for both this approval and the immediately following undo capture.
            var (current, needsReview, hasNewImportant) = m_Demolition.ReviewConfirmation(
                reviewed, settings.BuildFilterMask(), settings.BuildSafetyOptions(), selectionUnderground,
                skipReview, settings.LargeSelectionThreshold, preparation);

            if (needsReview || current.AffectsProtectedObject)
            {
                preparation?.LogOutcome(current.AffectsProtectedObject ? "protected" : "review");
                bool keepImportantModal = hasNewImportant && !current.AffectsProtectedObject && current.Breakdown.ImportantBuildings > 0;
                SetPending(current, changed: needsReview, openImportantModal: keepImportantModal,
                    retainIfEmpty: true, interruptedReview: reviewing);
                return;
            }

            // Checked before any state is dropped: a refused write must not consume the preview the
            // player is looking at, nor the interrupted record they could resume from.
            if (!CanSubmitDeletionNow)
            {
                AppendStatusLine("[State: deletion-blocked, Reason: DeletionSubmit " + (int)Compatibility.GetTier(CompatibilityGroup.DeletionSubmit) + ", Stage: confirm]");
                preparation?.LogOutcome("deletion_blocked_compat");
                SetPending(current, retainIfEmpty: true, interruptedReview: reviewing);

                SelectionNotice = "deletion_blocked_compat";
                return;
            }

            if (preparation == null && DemolitionScheduler.RequiresBatches(current))
            {
                StageDeletion(reviewed, current, forceSkipRevalidation, allowPartialUndo);
                return;
            }
            ExecuteDeletion(current, skipReview, selectionUnderground, reviewing, allowPartialUndo, preparation);
        }

        public void ReviewInterruptedDeletion()
        {
            if (m_Demolition.Interrupted == null || Mod.Settings == null || HasQueuedDeletion || HasActiveUndo ||
                IsPointerBusy || ImportantModalOpen || ColorModalOpen) return;

            var interrupted = m_Demolition.Interrupted;
            var result = m_Demolition.RevalidateInterrupted(IsReviewingInterruptedDeletion ? m_InterruptedReview : null);
            SetUndergroundState(interrupted.Underground, reevaluate: false);
            SetPending(result, retainIfEmpty: true, interruptedReview: true);
            if (result.Plan.Submitted.Count == 0) SelectionNotice = "resume_unavailable";
        }

        public void ContinueInterruptedDeletion(bool skipRevalidation = true)
        {
            if (InterruptedReviewRequired || m_Demolition.Interrupted == null || Mod.Settings == null || IsReviewingInterruptedDeletion ||
                HasQueuedDeletion || HasActiveUndo || IsPointerBusy || ImportantModalOpen || ColorModalOpen) return;

            var interrupted = m_Demolition.Interrupted;
            var result = m_Demolition.RevalidateInterrupted(null);
            bool hasNewImportant = DemolitionScheduler.HasNewImportantBuilding(result, interrupted.Approved);
            bool needsReview = result.RequiresIdentityReview || result.Plan.ExpandsConfirmation(interrupted.Approved.Plan);
            SetUndergroundState(interrupted.Underground, reevaluate: false);
            SetPending(result, changed: hasNewImportant || needsReview,
                openImportantModal: hasNewImportant && !result.AffectsProtectedObject,
                retainIfEmpty: true, interruptedReview: true);
            if (result.Plan.Submitted.Count == 0)
            {
                SelectionNotice = "resume_unavailable";
                return;
            }

            if (result.AffectsProtectedObject || hasNewImportant || needsReview) return;
            QueueDeletion(skipRevalidation);
            PlayUiSound(selectEntity: true);
        }

        public void DiscardInterruptedDeletion()
        {
            if (m_Demolition.Interrupted == null || HasQueuedDeletion || ImportantModalOpen) return;

            if (IsReviewingInterruptedDeletion) SetPending(null);
            int submitted = m_Demolition.DiscardInterrupted();
            SelectionNotice = $"deletion_remainder_discarded|{submitted}";
        }

        private readonly PartialUndoGateState m_PartialUndoGate = new PartialUndoGateState();
        private bool m_SubmittingDeletion;
        private int m_QueuedRevision;

        public bool PartialUndoRequired => m_PartialUndoGate.Matches(m_Revisions.Pending);
        public int PartialUndoRevision => m_PartialUndoGate.SelectionRevision;
        public int PartialUndoCapturedCount => m_PartialUndoGate.CapturedCount;
        public int PartialUndoUncapturedCount => m_PartialUndoGate.UncapturedCount;
        public string PartialUndoReason => m_PartialUndoGate.ReasonCode;
        public bool UndoCaptureAvailable => s_UndoBridge.QueryStatus(World).CanRecordBulkDelete;
        public bool InterruptedReviewRequired => m_Demolition?.Interrupted?.RequiresReview == true;
        public bool HasRetainedSelection => m_PendingResult?.HasRetainedEdits == true;
        public bool SelectionProtected => m_PendingResult?.AffectsProtectedObject == true;
        public int InterruptedDeletionCount =>
            (m_Demolition?.Interrupted?.Items.Count ?? 0) + (m_Demolition?.Interrupted?.Nodes.Count ?? 0);
        public int InterruptedDeletionUnitCount => m_Demolition?.Interrupted?.UnitCount ?? 0;
        public int InterruptedDeletionLargestUnit => m_Demolition?.Interrupted?.LargestUnit ?? 0;
        private bool CanConfirmCurrentSelection => m_Demolition.Interrupted == null || IsReviewingInterruptedDeletion;

        private void ExecuteDeletion(SelectionResult result, bool skipRevalidation = false,
            bool? selectionUnderground = null, bool reviewingInterrupted = false, bool allowPartialUndo = false,
            DemolitionScheduler.BatchPreparation preparation = null)
        {
            if (HasActiveUndo || result.AffectsProtectedObject) return;
            if (!CanSubmitDeletionNow)
            {
                preparation?.LogOutcome("deletion_blocked_compat");
                SelectionNotice = "deletion_blocked_compat";
                return;
            }
            if (result.Plan.Submitted.Count == 0)
            {
                preparation?.LogOutcome("empty");
                SetPending(result, retainIfEmpty: true, interruptedReview: reviewingInterrupted);
                return;
            }

            if (preparation == null && DemolitionScheduler.RequiresBatches(result))
            {
                SetPending(result, retainIfEmpty: true, interruptedReview: reviewingInterrupted);
                StageDeletion(result, result, skipRevalidation, allowPartialUndo, autoApproved: true);
                return;
            }

            m_SubmittingDeletion = true;
            string outcome = "failed";
            try
            {
                string operation = preparation?.OperationId ?? m_CoverageOperation ?? Guid.NewGuid().ToString("N");
                bool underground = selectionUnderground ?? m_Underground;
                DemolitionScheduler.BatchTargets targets = preparation != null && DemolitionScheduler.RequiresBatches(result)
                    ? m_Demolition.PrepareBatchTargets(result, reviewingInterrupted, preparation)
                    : null;
                long captureStarted = preparation != null ? Stopwatch.GetTimestamp() : 0;
                var capture = m_Demolition.PrepareCapture(operation, m_Revisions.Pending, result, underground,
                    m_PartialUndoGate, allowPartialUndo, reviewingInterrupted, m_PreviewHadHost);
                if (preparation != null) preparation.UndoMs = DemolitionScheduler.ElapsedMilliseconds(captureStarted);
                if (!capture.CanDelete)
                {
                    outcome = capture.Reason;
                    if (capture.Reason != "undo_busy")
                    {
                        SetPending(result, retainIfEmpty: true, interruptedReview: reviewingInterrupted);
                        m_CoverageOperation = operation;
                        m_PartialUndoGate.Arm(m_Revisions.Pending, skipRevalidation,
                            capture.CapturedCount, capture.UncapturedCount, capture.Reason);
                    }
                    else
                    {
                        if (m_PendingResult == null)
                            SetPending(result, retainIfEmpty: true, interruptedReview: reviewingInterrupted);
                        SelectionNotice = "undo_busy";
                    }
                    return;
                }

                long firstBatchStarted = preparation != null ? Stopwatch.GetTimestamp() : 0;
                var started = m_Demolition.Start(result, skipRevalidation, underground, reviewingInterrupted, operation, targets);
                if (preparation != null) preparation.FirstBatchMs = DemolitionScheduler.ElapsedMilliseconds(firstBatchStarted);
                outcome = started.Started ? "started" : started.Notice;
                if (started.Started) SetPending(null);
                else if (m_PendingResult == null)
                    SetPending(result, retainIfEmpty: true, interruptedReview: reviewingInterrupted);
                SelectionNotice = started.Notice;
                if (!started.Started) return;
                bool heavy = result.Breakdown.Buildings > 0 || result.Breakdown.Networks > 0 || result.Breakdown.Areas > 0;
                PlayBulldozeSound(heavy);
            }
            finally
            {
                m_SubmittingDeletion = false;
                preparation?.LogOutcome(outcome);
            }
        }
    }
}
