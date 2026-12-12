using System;
using System.Collections.Generic;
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
        private SelectionResult m_InterruptedReview;

        public bool TogglePickSimilar()
        {
            if (IsReviewingInterruptedDeletion || IsEditingRoadFacilities) return false;
            if (m_Session.HasPolygonDraft)
            {
                m_Session.PickSimilarArmed = false;
                SelectionNotice = "similar_blocked_polygon";
                PlayUiSound(selectEntity: false);
                return false;
            }

            if (!IsToolActive || HasActiveUndo || m_Session.IsMouseButtonActive ||
                m_ImportantModalOpen || ColorModalOpen || m_QueuedDeletion != null || !HasPending)
            {
                m_Session.PickSimilarArmed = false;
                return false;
            }

            m_Session.PickSimilarArmed = !m_Session.PickSimilarArmed;
            PlayUiSound(selectEntity: m_Session.PickSimilarArmed);
            return true;
        }

        public bool ApplyFilterPreset(string presetId)
        {
            Settings s = Mod.Settings;
            if (s == null || string.IsNullOrEmpty(presetId))
            {
                return false;
            }

            FilterPresetValues preset;
            bool prefersUnderground = false;
            if (!FilterPresetValues.TryGetBuiltIn(presetId, out preset, out prefersUnderground))
            {
                int slot = presetId switch
                {
                    "custom1" => 1,
                    "custom2" => 2,
                    "custom3" => 3,
                    _ => 0,
                };
                if (slot <= 0 || !s.TryGetCustomFilterPreset(slot, out preset))
                {
                    return false;
                }
            }

            s.ApplyFilterPresetValues(in preset);
            bool targetUnderground = m_PresetViewTracker.ResolveViewForPreset(prefersUnderground, m_Underground);
            bool viewChanged = targetUnderground != m_Underground;
            if (viewChanged)
            {
                SetUndergroundState(targetUnderground, fromPreset: true);
            }
            else
            {
                ReevaluatePending();
            }

            s.ApplyAndSave();
            PlayUiSound(selectEntity: true);
            return true;
        }

        public void OnFilterResetOrAllChanged()
        {
            bool targetUnderground = m_PresetViewTracker.ResolveViewForPreset(false, m_Underground);
            if (targetUnderground != m_Underground)
            {
                SetUndergroundState(targetUnderground, fromPreset: true);
            }
            else
            {
                ReevaluatePending();
            }
        }

        public void SetColorModalOpen(bool open)
        {
            open = open && !m_ImportantModalOpen;
            bool wasOpen = ColorModalOpen;
            ColorModalOpen = open;
            if (!wasOpen && open)
            {
                m_Session.OnPermissionOrModalInterruption(abortPolygonDraft: false);
                m_PressHitEntity = Entity.Null;
                m_PolygonSnapActive = false;
                if (!IsLiveSelectionPreview) ResetInteractionVisuals();
            }
        }

        public void CloseColorModalFromUi()
        {
            if (!ColorModalOpen)
            {
                return;
            }

            ColorModalOpen = false;
            PlayUiSound(selectEntity: false);
        }

        public void SetSelectionMode(MarqueeSelectionMode targetMode)
        {
            if (HasActiveUndo)
            {
                return;
            }

            MarqueeSelectionMode clean = MarqueePointerLogic.SanitizeSelectionMode((int)targetMode);
            bool hadActiveDraft = m_Session.IsBusy;
            bool modeChanged = m_Session.SetMode(clean);
            if (hadActiveDraft)
            {
                ResetInteractionVisuals();
            }

            if (modeChanged || hadActiveDraft)
            {
                m_LastClosedShapeInvalid = false;
                m_PolygonVertexCapWarned = false;
                if (Mod.Settings != null)
                {
                    Mod.Settings.SetSelectionModeValue(clean);
                    Mod.Settings.ApplyAndSave();
                }

                PlayUiSound(selectEntity: false);
            }
        }

        public MarqueeSelectionMode CycleSelectionMode()
        {
            MarqueeSelectionMode next = MarqueePointerLogic.CycleSelectionMode(m_Session.Mode);
            SetSelectionMode(next);
            return m_Session.Mode;
        }

        public void ClearInvalidShapeFeedback()
        {
            m_LastClosedShapeInvalid = false;
        }

        public string ImportantListRaw => m_ImportantListRaw ?? string.Empty;

        public bool ExcludeImportantBuildings()
        {
            if (HasActiveUndo || m_Session.IsMouseButtonActive || m_QueuedDeletion != null || !HasPending)
            {
                return false;
            }

            SelectionResult next = SelectionCollector.ExcludeImportantBuildings(EntityManager, m_PendingResult, out int excludedCount);
            if (excludedCount <= 0)
            {
                return false;
            }

            m_ImportantModalOpen = false;
            m_QueuedDeletion = null;

            bool reviewing = IsReviewingInterruptedDeletion;
            if (next != null && next.Count > 0)
            {
                // Keep the remaining items visible before confirming, including in direct-delete mode.
                SetPending(next, interruptedReview: reviewing);
                if (!next.AffectsProtectedObject)
                {
                    SelectionNotice = $"excluded|{excludedCount}";
                }
                PlayUiSound(selectEntity: true);
            }
            else
            {
                SetPending(next, retainIfEmpty: reviewing, interruptedReview: reviewing);
                SelectionNotice = $"excluded_all|{excludedCount}";
                PlayUiSound(selectEntity: false);
            }

            return true;
        }

        public void ClearPending()
        {
            m_FacilityBatch = null;
            m_ActiveFacilityHistory = null;
            bool wasRunning = m_Demolition.IsRunning;
            m_Demolition.PauseDeletion("stopped");
            ResetLiveSelectionPreview();
            m_ReevaluatePendingAfterDraft = false;
            m_QueuedDeletion = null;
            m_QueuedAllowsPartialUndo = false;
            m_LastClosedShapeInvalid = false;
            m_PolygonVertexCapWarned = false;
            m_CachedImpactReport = string.Empty;
            m_CachedImpactRevision = -1;
            SetPending(null);
            if (wasRunning && m_Demolition.RecordingFailed) SelectionNotice = UndoCaptureSession.FailureNotice;
        }

        private void SetPendingResultAndBumpRevision(SelectionResult result)
        {
            m_InterruptedReview = null;
            m_PartialUndoGate.Clear();
            m_CoverageOperation = null;
            m_PreviewHadHost = false;
            CoverageEstimate = string.Empty;
            m_PendingResult = result;
            m_PendingFacilityHistory = result?.FacilityTargets == null ? null : new FacilityHistory();
            m_Revisions.ChangeSelection();
            m_CachedImpactReport = string.Empty;
            m_CachedImpactRevision = -1;
        }

        private void SetPending(
            SelectionResult result,
            bool changed = false,
            bool openImportantModal = false,
            bool retainIfEmpty = false,
            bool interruptedReview = false)
        {
            bool retain = result != null && (result.Count > 0 || (retainIfEmpty && result.HasRetainedEdits));
            SetPendingResultAndBumpRevision(retain ? result : null);
            if (interruptedReview) m_InterruptedReview = m_PendingResult;
            if (!m_SuppressHistoryPush && retain && result != null && result.Shape.IsUsable())
            {
                PushSelectionHistory(result.Shape);
            }
            m_Session.PickSimilarArmed = false;
            m_ClosedShapeVersion++;
            m_ShapeRevision++;
            bool hasVisible = m_PendingResult != null && m_PendingResult.Count > 0;
            if (hasVisible)
            {
                m_LastClosedShapeInvalid = false;
            }
            bool blocked = hasVisible && m_PendingResult.AffectsProtectedObject;
            m_ImportantListRaw = hasVisible ? BuildImportantListRaw(m_PendingResult) : string.Empty;
            m_ImportantModalOpen = openImportantModal && hasVisible && !blocked && m_PendingResult.Breakdown.ImportantBuildings > 0;
            if (m_ImportantModalOpen)
            {
                ColorModalOpen = false;
            }
            if (blocked)
            {
                SelectionNotice = "protected";
            }
            else if (changed)
            {
                SelectionNotice = "changed";
            }
            else if (retain && !hasVisible)
            {
                SelectionNotice = MarqueePointerLogic.ComputeHiddenRetainedNotice(
                    m_PendingResult.Count,
                    m_PendingResult.Shape.IsUsable(),
                    m_PendingResult.ManuallyAdded.Count);
            }
            else
            {
                SelectionNotice = string.Empty;
            }
            SyncHighlights(CurrentResult);
        }

        public void ReevaluatePending()
        {
            if (Mod.Settings == null || IsEditingRoadFacilities) return;
            if (IsLiveSelectionPreview)
            {
                m_PreviewDirty = true;
                m_ReevaluatePendingAfterDraft = m_PendingResult != null;
                return;
            }

            if (m_Demolition.IsRunning)
            {
                m_Demolition.PauseDeletion("stopped");
                SelectionNotice = m_Demolition.RecordingFailed ? UndoCaptureSession.FailureNotice : "deletion_stopped";
            }
            if (IsReviewingInterruptedDeletion)
            {
                m_QueuedDeletion = null;
                SelectionResult revised = m_Demolition.RevalidateInterrupted(m_InterruptedReview);
                bool keepImportantModal = m_ImportantModalOpen && revised.Breakdown.ImportantBuildings > 0;
                SetPending(revised, openImportantModal: keepImportantModal,
                    retainIfEmpty: true, interruptedReview: true);
                if (revised.Plan.Submitted.Count == 0) SelectionNotice = "resume_unavailable";
                return;
            }
            bool wasModalOpen = m_ImportantModalOpen;
            m_QueuedDeletion = null;
            if (m_PendingResult != null)
            {
                // Re-apply current filters to both box-collected and manually clicked items,
                // preserving manually added and manually excluded records even when 0 items match right now.
                var result = SelectionCollector.ReevaluateWithCurrentFilters(
                    World,
                    EntityManager,
                    m_PendingResult,
                    Mod.Settings.BuildFilterMask(),
                    Mod.Settings.BuildSafetyOptions(),
                    m_Underground);
                bool keepModal = wasModalOpen && result.Count > 0 && !result.AffectsProtectedObject && result.Breakdown.ImportantBuildings > 0;
                SetPending(result, changed: false, openImportantModal: keepModal, retainIfEmpty: true);
            }
        }

        private SelectionResult Collect(MarqueeShapeXZ shape, bool includeCascade, IReadOnlyCollection<Entity> excluded = null,
            int previewCandidateLimit = 0) =>
            IsEditingRoadFacilities
                ? RoadFacilities.Collect(World, EntityManager, in shape, FacilityMode, previewCandidateLimit)
                : SelectionCollector.Collect(World, EntityManager, shape, Mod.Settings.BuildFilterMask(),
                    Mod.Settings.BuildSafetyOptions(), m_Underground, includeCascade, excluded, previewCandidateLimit);

        private string BuildImportantListRaw(SelectionResult res)
        {
            if (res == null || res.ImportantEntities.Count == 0)
            {
                return string.Empty;
            }

            var sb = new System.Text.StringBuilder();
            int added = 0;
            const int maxListed = 10;

            foreach (var item in res.ImportantEntities)
            {
                if (added >= maxListed) break;
                var kind = item.Value;
                string kindTag = (kind & ImportantBuildingKind.Signature) != 0
                    ? "L"
                    : ((kind & ImportantBuildingKind.Unique) != 0 ? "U" : "S");

                string name = ResolveEntityDisplayName(item.Key);
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(kindTag).Append('|').Append(name);
                added++;
            }

            int remaining = res.ImportantEntities.Count - added;
            if (remaining > 0)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("MORE|").Append(remaining);
            }

            return sb.ToString();
        }

        public bool CanRestoreSelectionHistory()
        {
            return RestoreSelectionGate.CanRestore(
                isToolActive: IsToolActive,
                hasActiveUndo: HasActiveUndo,
                isPointerBusy: IsPointerBusy,
                isMouseButtonBusy: IsMouseButtonBusy,
                importantModalOpen: m_ImportantModalOpen,
                colorModalOpen: ColorModalOpen,
                hasActiveDraft: m_Session.HasPolygonDraft || m_Session.FreehandDrawing,
                hasQueuedDeletion: HasQueuedDeletion,
                historyCount: m_SelectionHistory.Count);
        }

        public void PushSelectionHistory(MarqueeShapeXZ shape)
        {
            if (m_SuppressHistoryPush || !shape.IsUsable()) return;
            SelectionHistoryPolicy.PushHistory(m_SelectionHistory, in shape, SelectionHistoryPolicy.MaxHistoryCount);
        }

        internal string RestoreLastSelection()
        {
            if (!CanRestoreSelectionHistory())
            {
                return m_SelectionHistory.Count == 0 ? "history_empty" : "restore_blocked";
            }

            int lastIndex = m_SelectionHistory.Count - 1;
            MarqueeShapeXZ shape = m_SelectionHistory[lastIndex];
            m_SelectionHistory.RemoveAt(lastIndex);

            ClearPending();
            m_SuppressHistoryPush = true;
            try
            {
                InitializePendingFromShape(shape, allowAutoDelete: false);
            }
            finally
            {
                m_SuppressHistoryPush = false;
            }
            return string.Empty;
        }

        private string ResolveEntityDisplayName(Entity entity)
        {
            if (entity == Entity.Null || !EntityManager.Exists(entity))
            {
                return "Building";
            }

            string name = null;
            if (m_NameSystem != null)
            {
                name = m_NameSystem.GetRenderedLabelName(entity);
            }

            if (string.IsNullOrWhiteSpace(name) && EntityManager.HasComponent<PrefabRef>(entity) && m_PrefabSystem != null)
            {
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab;
                if (prefab != Entity.Null && EntityManager.Exists(prefab))
                {
                    name = m_PrefabSystem.GetPrefabName(prefab);
                }
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                name = $"#{entity.Index}";
            }

            return name.Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private void HandlePickSimilarAtCursor(Entity pickedEntity)
        {
            if (HasActiveUndo || m_ImportantModalOpen || !HasPending)
            {
                SelectionNotice = "similar_no_target";
                PlayUiSound(selectEntity: false);
                return;
            }

            SelectionFilterMask mask = Mod.Settings != null
                ? Mod.Settings.BuildFilterMask()
                : SelectionFilterMask.All;
            SelectionResult next = SelectionCollector.FilterPendingBySimilarEntity(
                EntityManager,
                m_PendingResult,
                pickedEntity,
                out MatchSimilarOutcome outcome,
                out int matchedCount,
                mask);

            switch (outcome)
            {
                case MatchSimilarOutcome.Matched:
                    SetPending(next, changed: false, openImportantModal: false);
                    SelectionNotice = $"similar_matched|{matchedCount}";
                    PlayUiSound(selectEntity: true);
                    break;
                case MatchSimilarOutcome.NoPrefab:
                    SelectionNotice = "similar_no_prefab";
                    PlayUiSound(selectEntity: false);
                    break;
                case MatchSimilarOutcome.NoMatchesInSelection:
                    SelectionNotice = "similar_no_match";
                    PlayUiSound(selectEntity: false);
                    break;
                default:
                    SelectionNotice = "similar_no_target";
                    PlayUiSound(selectEntity: false);
                    break;
            }
        }

        private void HandleSingleClickAdd(Entity pickedEntity)
        {
            if (IsEditingRoadFacilities || Mod.Settings == null || HasActiveUndo || m_ImportantModalOpen ||
                IsReviewingInterruptedDeletion || pickedEntity == Entity.Null)
            {
                return;
            }

            SelectionResult next = SelectionCollector.AddSingleEntity(
                World,
                EntityManager,
                m_PendingResult,
                pickedEntity,
                Mod.Settings.BuildFilterMask(),
                Mod.Settings.BuildSafetyOptions(),
                m_Underground,
                out bool added,
                out _);

            if (!added || next == null)
            {
                return;
            }

            SetPending(next, changed: false, openImportantModal: false);
            PlayUiSound(selectEntity: true);
        }

        private void HandleSingleClickRemove(Entity pickedEntity)
        {
            if (IsEditingRoadFacilities || HasActiveUndo || m_ImportantModalOpen || !HasPending ||
                pickedEntity == Entity.Null)
            {
                return;
            }

            SelectionResult next = SelectionCollector.RemoveSingleEntity(
                EntityManager,
                m_PendingResult,
                pickedEntity,
                out bool removed);

            if (!removed)
            {
                return;
            }

            SetPending(next, retainIfEmpty: true, interruptedReview: IsReviewingInterruptedDeletion);
            PlayUiSound(selectEntity: false);
        }
    }
}
