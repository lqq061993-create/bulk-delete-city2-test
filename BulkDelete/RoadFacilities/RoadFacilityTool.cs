using System.Collections.Generic;
using Colossal.Collections;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;


namespace BulkDelete
{
    public sealed partial class BulkDeleteToolSystem
    {
        private const int RoadFacilityBatchSize = 12;
        private const int RoadFacilityMarkerLimit = 256;
        private readonly HashSet<Entity> m_FacilityUpdated = new HashSet<Entity>();
        private SelectionResult m_FacilityBatch;
        private FacilityHistory m_PendingFacilityHistory;
        private FacilityHistory m_ActiveFacilityHistory;
        internal bool FacilityRecording => m_PendingFacilityHistory?.Enabled == true;
        private int m_FacilityCursor;
        private int m_FacilitySubmitted;
        private int m_FacilitySkipped;

        internal RoadFacilityMode FacilityMode { get; private set; }
        internal bool IsEditingRoadFacilities => FacilityMode != RoadFacilityMode.None;
        internal bool RoadFacilitiesBusy => m_FacilityBatch != null;

        internal bool ToggleRoadFacilityMode(RoadFacilityMode mode)
        {
            if ((mode != RoadFacilityMode.TrafficLights && mode != RoadFacilityMode.Crosswalks) ||
                !IsToolActive || m_Underground || !CanSubmitDeletionNow || HasQueuedDeletion || HasActiveUndo ||
                m_Demolition.Interrupted != null || m_Session.IsBusy || ColorModalOpen || ImportantModalOpen)
                return false;

            ClearPending();
            FacilityMode = FacilityMode == mode ? RoadFacilityMode.None : mode;
            PlayUiSound(selectEntity: IsEditingRoadFacilities);
            return true;
        }

        private void ConfirmRoadFacilities(SelectionResult reviewed)
        {
            if (reviewed.FacilityMode != FacilityMode || m_Underground || !CanSubmitDeletionNow || HasActiveUndo)
            {
                SelectionNotice = "deletion_blocked_compat";
                return;
            }

            var current = RoadFacilities.Revalidate(EntityManager, reviewed, out bool changed);
            if (changed || m_PendingFacilityHistory?.Unchanged != true)
            {
                SetPending(current, changed: true);
                return;
            }

            m_ActiveFacilityHistory = m_PendingFacilityHistory;
            SetPending(null);
            m_FacilityBatch = current;
            m_FacilityCursor = 0;
            m_FacilitySubmitted = 0;
            m_FacilitySkipped = 0;
            SelectionNotice = "facility_running";
        }

        private void AdvanceRoadFacilities()
        {
            var batch = m_FacilityBatch;
            int frameCount = UnityEngine.Time.frameCount;
            bool escapeStopped = Keyboard.current?.escapeKey.wasPressedThisFrame == true &&
                                 !ColorModalOpen && !m_ImportantModalOpen &&
                                 !m_EscapeGate.IsConsumedThisFrame(frameCount) &&
                                 m_EscapeGate.TryConsume(frameCount);
            bool blocked = !CanSubmitDeletionNow || HasActiveUndo;
            bool stopped = escapeStopped || blocked;
            bool historyFailed = false;
            if (!stopped)
            {
                var edits = new Dictionary<Entity, Upgraded>();
                var ready = new List<RoadFacilityTarget>();
                int end = System.Math.Min(m_FacilityCursor + RoadFacilityBatchSize, batch.FacilityTargets.Count);
                for (; m_FacilityCursor < end; m_FacilityCursor++)
                {
                    var target = batch.FacilityTargets[m_FacilityCursor];
                    if (RoadFacilities.TryPrepare(EntityManager, batch, in target, out var upgrade) &&
                        !edits.ContainsKey(target.Entity))
                    {
                        edits.Add(target.Entity, upgrade);
                        ready.Add(target);
                    }
                    else m_FacilitySkipped += target.Count;
                }

                bool accepted = false;
                try { accepted = m_ActiveFacilityHistory.TryRecord(World, edits); }
                catch (System.Exception ex)
                {
                    AppendStatusLine($"[State: facility-history-failed, Error: {ex.Message}]");
                }
                if (accepted)
                {
                    var buffer = m_DeletionBarrier.CreateCommandBuffer();
                    m_FacilityUpdated.Clear();
                    foreach (var target in ready)
                    {
                        RoadFacilities.Submit(EntityManager, buffer, in target, edits[target.Entity], m_FacilityUpdated);
                        m_FacilitySubmitted += target.Count;
                    }
                    if (m_FacilityCursor < batch.FacilityTargets.Count) return;
                }
                else historyFailed = true;
            }

            bool recorded = m_ActiveFacilityHistory?.Enabled == true && m_FacilitySubmitted > 0;
            m_ActiveFacilityHistory = null;
            m_FacilityBatch = null;
            int unprocessed = batch.Count - m_FacilitySubmitted - m_FacilitySkipped;
            string reason = historyFailed ? "history" : blocked ? "blocked" : escapeStopped ? "cancelled" : "complete";
            SelectionNotice = $"facility_result|{reason}|{m_FacilitySubmitted}|{m_FacilitySkipped}|{unprocessed}|{(recorded ? 1 : 0)}";
            AppendStatusLine($"[State: facility-result, Mode: {batch.FacilityMode}, Reason: {reason}, Submitted: {m_FacilitySubmitted}, Skipped: {m_FacilitySkipped}, Unprocessed: {unprocessed}]");
        }

        private static void DrawRoadFacilityMarkers(
            ref OverlayRenderSystem.Buffer buffer, SelectionResult selection, in ResolvedOverlayColors colors)
        {
            if (selection?.FacilityTargets == null) return;
            var fill = selection.FacilityMode == RoadFacilityMode.TrafficLights
                ? new Color(1f, 0.48f, 0.27f, 0.96f)
                : new Color(1f, 0.83f, 0.26f, 0.96f);
            int count = System.Math.Min(selection.FacilityTargets.Count, RoadFacilityMarkerLimit);
            for (int i = 0; i < count; i++)
            {
                var target = selection.FacilityTargets[i];
                if (target.Start.Selected) DrawFacilityMarker(ref buffer, target.Start.Position, fill, colors.DarkOutline);
                if (target.End.Selected) DrawFacilityMarker(ref buffer, target.End.Position, fill, colors.DarkOutline);
            }
        }

        private static void DrawFacilityMarker(ref OverlayRenderSystem.Buffer buffer, float3 position, Color fill, Color border)
        {
            buffer.DrawCircle(border, fill, 0.3f, OverlayRenderSystem.StyleFlags.Projected,
                new float2(0f, 1f), position + new float3(0f, 0.12f, 0f), 3.2f);
        }
    }
}
