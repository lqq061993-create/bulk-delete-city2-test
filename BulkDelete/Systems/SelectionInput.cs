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
        private bool m_PointerPressed
        {
            get => m_Session.PointerPressed;
            set => m_Session.PointerPressed = value;
        }

        private bool m_Dragging
        {
            get => m_Session.Dragging;
            set => m_Session.Dragging = value;
        }

        private float2 m_PressScreenPos
        {
            get => new float2(m_Session.PressScreenX, m_Session.PressScreenY);
            set
            {
                m_Session.PressScreenX = value.x;
                m_Session.PressScreenY = value.y;
            }
        }

        private float3 m_PressWorld
        {
            get => new float3(m_Session.PressWorldXZ.X, m_Session.PressWorldY, m_Session.PressWorldXZ.Z);
            set
            {
                m_Session.PressWorldXZ = new CoordXZ(value.x, value.z);
                m_Session.PressWorldY = value.y;
            }
        }

        private float3 m_DragStartWorld
        {
            get => new float3(m_Session.DragStartXZ.X, m_Session.DragStartY, m_Session.DragStartXZ.Z);
            set
            {
                m_Session.DragStartXZ = new CoordXZ(value.x, value.z);
                m_Session.DragStartY = value.y;
            }
        }

        private float3 m_DragEndWorld
        {
            get => new float3(m_Session.DragEndXZ.X, m_Session.DragEndY, m_Session.DragEndXZ.Z);
            set
            {
                m_Session.DragEndXZ = new CoordXZ(value.x, value.z);
                m_Session.DragEndY = value.y;
            }
        }

        public MarqueeShapeXZ ActiveShape
        {
            get
            {
                if (m_Dragging)
                {
                    return BuildRectShape(m_DragStartWorld, m_DragEndWorld);
                }

                return IsLiveSelectionPreview ? GetLiveDraftMetricsShape() : m_PendingResult?.Shape ?? default;
            }
        }

        private MarqueeShapeXZ GetLiveDraftMetricsShape()
        {
            if (m_Session.Mode == MarqueeSelectionMode.Polygon && m_Session.PolygonDraft.Count >= 3)
            {
                int rev = m_Session.PolygonDraft.Revision;
                if (m_CachedDraftMetricsMode != MarqueeSelectionMode.Polygon || m_CachedDraftMetricsRevision != rev)
                {
                    m_CachedDraftMetricsMode = MarqueeSelectionMode.Polygon;
                    m_CachedDraftMetricsRevision = rev;
                    m_CachedDraftMetricsShape = MarqueeShapeXZ.FromPolygon(m_Session.PolygonDraft.Vertices,
                        MarqueeSelectionMode.Polygon, m_Session.PolygonDraft.MaxVertices);
                }
                return m_CachedDraftMetricsShape;
            }

            if (m_Session.FreehandDrawing && m_Session.FreehandDraft.Count >= 3)
            {
                int rev = m_Session.FreehandDraft.Revision;
                if (m_CachedDraftMetricsMode != MarqueeSelectionMode.Freehand || m_CachedDraftMetricsRevision != rev)
                {
                    m_CachedDraftMetricsMode = MarqueeSelectionMode.Freehand;
                    m_CachedDraftMetricsRevision = rev;
                    m_CachedDraftMetricsShape = MarqueeShapeXZ.FromPolygon(m_Session.FreehandDraft.Points, MarqueeSelectionMode.Freehand);
                }
                return m_CachedDraftMetricsShape;
            }

            return default(MarqueeShapeXZ);
        }

        private void ResetInteractionVisuals()
        {
            m_PressHitEntity = Entity.Null;
            m_PolygonSnapActive = false;
            m_PolygonVertexCapWarned = false;
            ResetLiveSelectionPreview();
            RestorePendingAfterPreview();
            if (!HasPending && m_PendingResult != null && m_PendingResult.HasRetainedEdits)
            {
                SelectionNotice = MarqueePointerLogic.ComputeHiddenRetainedNotice(
                    m_PendingResult.Count,
                    m_PendingResult.Shape.IsUsable(),
                    m_PendingResult.ManuallyAdded.Count);
            }
        }

        private void UpdateLabelViewportPositions()
        {
            MarqueeShapeXZ shape = ActiveShape;
            if (shape.IsBrush || !shape.IsUsable())
            {
                return;
            }

            Camera cam = ResolveActiveCamera();
            if (cam == null)
            {
                return;
            }

            float y = m_Dragging ? 0.5f * (m_DragStartWorld.y + m_DragEndWorld.y) : m_CursorWorld.y;
            if (!shape.IsRectangleFastPath)
            {
                CoordXZ c = shape.Centroid;
                Vector3 vpC = cam.WorldToViewportPoint(new Vector3(c.X, y, c.Z));
                if (vpC.z > 0f && !float.IsNaN(vpC.x) && !float.IsNaN(vpC.y))
                {
                    float2 pos = new float2(math.clamp(vpC.x, 0.08f, 0.90f), math.clamp(1f - vpC.y, 0.08f, 0.90f));
                    m_WidthLabelViewportPos = pos;
                    m_DepthLabelViewportPos = pos;
                }
                return;
            }

            float cx = 0.25f * (shape.P0.X + shape.P1.X + shape.P2.X + shape.P3.X);
            float cz = 0.25f * (shape.P0.Z + shape.P1.Z + shape.P2.Z + shape.P3.Z);

            // 两条 Width 边 (P0-P1 与 P3-P2) 的中点，沿远离中心方向偏移
            float wOffset = math.clamp(shape.Depth * 0.06f, 2.5f, 10f);
            float2 wDir0 = math.normalizesafe(new float2(0.5f * (shape.P0.X + shape.P1.X) - cx, 0.5f * (shape.P0.Z + shape.P1.Z) - cz));
            float2 wDir1 = math.normalizesafe(new float2(0.5f * (shape.P3.X + shape.P2.X) - cx, 0.5f * (shape.P3.Z + shape.P2.Z) - cz));
            CoordXZ wMid0 = new CoordXZ(
                0.5f * (shape.P0.X + shape.P1.X) + wDir0.x * wOffset,
                0.5f * (shape.P0.Z + shape.P1.Z) + wDir0.y * wOffset);
            CoordXZ wMid1 = new CoordXZ(
                0.5f * (shape.P3.X + shape.P2.X) + wDir1.x * wOffset,
                0.5f * (shape.P3.Z + shape.P2.Z) + wDir1.y * wOffset);

            // 两条 Depth 边 (P0-P3 与 P1-P2) 的中点，沿远离中心方向偏移
            float dOffset = math.clamp(shape.Width * 0.06f, 2.5f, 10f);
            float2 dDir0 = math.normalizesafe(new float2(0.5f * (shape.P0.X + shape.P3.X) - cx, 0.5f * (shape.P0.Z + shape.P3.Z) - cz));
            float2 dDir1 = math.normalizesafe(new float2(0.5f * (shape.P1.X + shape.P2.X) - cx, 0.5f * (shape.P1.Z + shape.P2.Z) - cz));
            CoordXZ dMid0 = new CoordXZ(
                0.5f * (shape.P0.X + shape.P3.X) + dDir0.x * dOffset,
                0.5f * (shape.P0.Z + shape.P3.Z) + dDir0.y * dOffset);
            CoordXZ dMid1 = new CoordXZ(
                0.5f * (shape.P1.X + shape.P2.X) + dDir1.x * dOffset,
                0.5f * (shape.P1.Z + shape.P2.Z) + dDir1.y * dOffset);

            Vector3 vpW0 = cam.WorldToViewportPoint(new Vector3(wMid0.X, y, wMid0.Z));
            Vector3 vpW1 = cam.WorldToViewportPoint(new Vector3(wMid1.X, y, wMid1.Z));
            // 选择屏幕下方（1 - vp.y 更大，即更靠近玩家视角底部）且在视野内的 Width 边框中点
            Vector3 chosenW = (vpW0.z > 0f && (1f - vpW0.y) >= (1f - vpW1.y)) ? vpW0 : (vpW1.z > 0f ? vpW1 : vpW0);
            if (chosenW.z > 0f && !float.IsNaN(chosenW.x) && !float.IsNaN(chosenW.y))
            {
                m_WidthLabelViewportPos = new float2(
                    math.clamp(chosenW.x, 0.06f, 0.92f),
                    math.clamp(1f - chosenW.y, 0.06f, 0.92f));
            }

            Vector3 vpD0 = cam.WorldToViewportPoint(new Vector3(dMid0.X, y, dMid0.Z));
            Vector3 vpD1 = cam.WorldToViewportPoint(new Vector3(dMid1.X, y, dMid1.Z));
            // 选择屏幕右侧（vp.x 更大）且在视野内的 Depth 边框中点
            Vector3 chosenD = (vpD1.z > 0f && vpD1.x >= vpD0.x) ? vpD1 : (vpD0.z > 0f ? vpD0 : vpD1);
            if (chosenD.z > 0f && !float.IsNaN(chosenD.x) && !float.IsNaN(chosenD.y))
            {
                m_DepthLabelViewportPos = new float2(
                    math.clamp(chosenD.x, 0.06f, 0.92f),
                    math.clamp(1f - chosenD.y, 0.06f, 0.92f));
            }
        }

        private bool TryProjectPolygonStartScreen(out float2 startScreen)
        {
            startScreen = float2.zero;
            if (m_Session.PolygonDraft.Count < 3)
            {
                return false;
            }

            Camera cam = ResolveActiveCamera();
            if (cam == null)
            {
                return false;
            }

            CoordXZ xz = m_Session.PolygonDraft.StartVertexXZ;
            float y = m_Session.PolygonDraft.StartVertexY;
            Vector3 sp = cam.WorldToScreenPoint(new Vector3(xz.X, y, xz.Z));
            if (sp.z <= 0f || float.IsNaN(sp.x) || float.IsNaN(sp.y))
            {
                return false;
            }

            startScreen = new float2(sp.x, sp.y);
            return true;
        }

        private void UpdatePolygonSnapState(float2 curScreenPos)
        {
            UpdatePolygonSnapState(curScreenPos, out _, out _);
        }

        private void UpdatePolygonSnapState(float2 curScreenPos, out bool hasStartScreen, out float2 startScreen)
        {
            hasStartScreen = false;
            startScreen = float2.zero;
            if (m_Session.Mode != MarqueeSelectionMode.Polygon || m_Session.PolygonDraft.Count < 3)
            {
                m_PolygonSnapActive = false;
                return;
            }

            hasStartScreen = TryProjectPolygonStartScreen(out startScreen);
            m_PolygonSnapActive = m_Session.PolygonDraft.IsSnapToStart(
                curScreenPos.x,
                curScreenPos.y,
                hasStartScreen,
                startScreen.x,
                startScreen.y);
        }

        private void CompleteDrag()
        {
            m_Dragging = false;
            MarqueeShapeXZ shape = BuildRectShape(m_DragStartWorld, m_DragEndWorld);
            FinalizeCompletedShape(shape);
        }

        private void FinalizeCompletedShape(MarqueeShapeXZ shape, bool allowAutoDelete = true)
        {
            InitializePendingFromShape(shape, allowAutoDelete);
        }

        private void CompleteBrushStroke(in MarqueeShapeXZ painted)
        {
            InitializePendingFromShape(painted, allowAutoDelete: false, previousBrush: AppendableBrushSelection);
        }

        private bool InitializePendingFromShape(MarqueeShapeXZ shape, bool allowAutoDelete, SelectionResult previousBrush = null)
        {
            ResetLiveSelectionPreview();
            if (Mod.Settings == null)
            {
                return false;
            }

            if (!shape.IsUsable())
            {
                if (shape.IsRectangleFastPath)
                {
                    m_ReevaluatePendingAfterDraft = false;
                    SetPending(null);
                    SelectionNotice = "rectangle_too_small";
                }
                else
                {
                    m_LastClosedShapeInvalid = true;
                    m_InvalidShapeMode = shape.Mode;
                    RestorePendingAfterPreview();
                }
                PlayUiSound(selectEntity: false);
                return false;
            }

            m_ReevaluatePendingAfterDraft = false;
            m_LastClosedShapeInvalid = false;
            float started = UnityEngine.Time.realtimeSinceStartup;
            SelectionResult finalResult;
            if (previousBrush != null && !IsEditingRoadFacilities)
            {
                finalResult = SelectionCollector.AppendBrushStroke(World, EntityManager, previousBrush, in shape,
                    Mod.Settings.BuildFilterMask(), Mod.Settings.BuildSafetyOptions(), m_Underground);
            }
            else
            {
                if (previousBrush != null) shape = previousBrush.Shape.AppendBrushSelection(in shape);
                finalResult = Collect(shape, includeCascade: true);
            }
            float elapsedMs = (UnityEngine.Time.realtimeSinceStartup - started) * 1000f;
            if (elapsedMs >= 25f || finalResult.Count >= 500)
                AppendStatusLine($"[State: selection-locked, Selected: {finalResult.Count}, Networks: {finalResult.Breakdown.Networks}, CollectionMs: {elapsedMs:F1}]");
            if (finalResult.FacilityTargets != null)
            {
                SetPending(finalResult, retainIfEmpty: shape.IsBrush);
                if (HasPending) PlayUiSound(selectEntity: true);
                return true;
            }

            allowAutoDelete = allowAutoDelete && !shape.IsBrush;
            if (SelectionRestoreExecutionPolicy.ShouldExecuteAutoDelete(
                    allowAutoDelete,
                    finalResult.EffectiveCount,
                    finalResult.Breakdown.ImportantBuildings,
                    Mod.Settings.ConfirmBeforeDelete,
                    Mod.Settings.LargeSelectionThreshold) &&
                m_Demolition.Interrupted == null && !finalResult.AffectsProtectedObject && !HasActiveUndo)
            {
                // A refused write must not swallow the selection that was just drawn: keep it pending
                // and say why nothing was submitted instead of clearing it before the gate answers.
                if (!CanSubmitDeletionNow)
                {
                    AppendStatusLine("[State: deletion-blocked, Reason: DeletionSubmit " + (int)Compatibility.GetTier(CompatibilityGroup.DeletionSubmit) + ", Stage: auto]");
                    SetPending(finalResult, changed: false, openImportantModal: false);
                    SelectionNotice = "deletion_blocked_compat";
                    if (HasPending) PlayUiSound(selectEntity: true);
                    return true;
                }

                ExecuteDeletion(finalResult);
                return true;
            }

            bool openImportantModalImmediately = allowAutoDelete && m_Demolition.Interrupted == null && !Mod.Settings.ConfirmBeforeDelete &&
                                                 !finalResult.AffectsProtectedObject &&
                                                 finalResult.Breakdown.ImportantBuildings > 0;
            SetPending(finalResult, openImportantModal: openImportantModalImmediately, retainIfEmpty: true);
            if (HasPending) PlayUiSound(selectEntity: true);
            return true;
        }

        private Camera ResolveActiveCamera()
        {
            if (m_CameraUpdateSystem != null && m_CameraUpdateSystem.activeCamera != null)
            {
                return m_CameraUpdateSystem.activeCamera;
            }
            return Camera.main;
        }

        private static bool HasCameraMovedSignificantly(Camera cam, ref float3 lastPos, ref float3 lastFwd, ref bool hasLast)
        {
            if (cam == null) return false;
            float3 pos = cam.transform.position;
            float3 fwd = cam.transform.forward;
            if (!hasLast)
            {
                lastPos = pos;
                lastFwd = fwd;
                hasLast = true;
                return true;
            }

            if (math.distancesq(pos, lastPos) > 0.0625f || math.dot(fwd, lastFwd) < 0.9995f)
            {
                lastPos = pos;
                lastFwd = fwd;
                return true;
            }

            return false;
        }

        private void CaptureRectangleAxes()
        {
            m_RectangleCameraAligned = Mod.Settings != null && Mod.Settings.CameraAlignedMarquee;
            m_RectangleForwardXZ = new CoordXZ(0f, 1f);
            Camera cam = ResolveActiveCamera();
            if (m_RectangleCameraAligned && cam != null)
            {
                UnityEngine.Transform tr = cam.transform;
                Vector3 right = tr.right;
                Vector3 fwd = tr.forward;
                Vector3 up = tr.up;
                m_RectangleForwardXZ = MarqueeShapeXZ.ResolveCameraForwardXZ(right.x, right.z, fwd.x, fwd.z, up.x, up.z);
            }
        }

        private MarqueeShapeXZ BuildRectShape(float3 startWorld, float3 endWorld) =>
            MarqueeShapeXZ.FromPoints(
                new CoordXZ(startWorld.x, startWorld.z),
                new CoordXZ(endWorld.x, endWorld.z),
                m_RectangleForwardXZ,
                m_RectangleCameraAligned);

        private static float2 ReadMouseScreenPosition()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return float2.zero;
            }
            Vector2 pos = mouse.position.ReadValue();
            return new float2(pos.x, pos.y);
        }

        private float3 ResolveGroundPointForPress(float2 screenPos, Entity hitEntity, float3 fallbackWorld)
        {
            if (hitEntity == Entity.Null || m_TerrainSystem == null)
            {
                return fallbackWorld;
            }

            Camera cam = ResolveActiveCamera();
            if (cam == null)
            {
                return fallbackWorld;
            }

            TerrainHeightData heightData = default(TerrainHeightData);
            bool hasHeightData = false;
            try
            {
                heightData = m_TerrainSystem.GetHeightData(waitForPending: false);
                hasHeightData = heightData.isCreated;
                if (!hasHeightData)
                {
                    return fallbackWorld;
                }

                Ray ray = cam.ScreenPointToRay(new Vector3(screenPos.x, screenPos.y, 0f));
                float prevT = 1f;
                float step = 3f;
                for (int i = 0; i < 160 && prevT < 15000f; i++)
                {
                    float nextT = prevT + step;
                    Vector3 sample = ray.origin + ray.direction * nextT;
                    float3 pos = new float3(sample.x, sample.y, sample.z);
                    float terrainY = TerrainUtils.SampleHeight(ref heightData, pos);
                    if (!float.IsNaN(terrainY) && !float.IsInfinity(terrainY) && pos.y <= terrainY)
                    {
                        float lo = prevT;
                        float hi = nextT;
                        for (int b = 0; b < 10; b++)
                        {
                            float mid = 0.5f * (lo + hi);
                            Vector3 midVec = ray.origin + ray.direction * mid;
                            float midTerrain = TerrainUtils.SampleHeight(ref heightData, new float3(midVec.x, midVec.y, midVec.z));
                            if (midVec.y <= midTerrain) hi = mid;
                            else lo = mid;
                        }

                        Vector3 finalVec = ray.origin + ray.direction * hi;
                        float finalY = TerrainUtils.SampleHeight(ref heightData, new float3(finalVec.x, finalVec.y, finalVec.z));
                        float3 resolved = new float3(finalVec.x, float.IsFinite(finalY) ? finalY : fallbackWorld.y, finalVec.z);
                        if (IsFinite(resolved))
                        {
                            return resolved;
                        }
                        break;
                    }

                    prevT = nextT;
                    step = math.min(250f, step * 1.06f);
                }
            }
            finally
            {
                if (hasHeightData)
                {
                    m_TerrainSystem.AddCPUHeightReader(default(JobHandle));
                }
            }

            return fallbackWorld;
        }

        private bool TryResolveCursor(out Entity hitEntity, out float3 worldPos)
        {
            hitEntity = Entity.Null;
            if (GetRaycastResult(out Entity entity, out RaycastHit hit))
            {
                if (IsFinite(hit.m_HitPosition))
                {
                    hitEntity = entity;
                    worldPos = hit.m_HitPosition;
                    return true;
                }
            }

            Camera cam = ResolveActiveCamera();
            Mouse mouse = Mouse.current;
            if (cam != null && mouse != null)
            {
                Vector2 screenPos = mouse.position.ReadValue();
                Ray ray = cam.ScreenPointToRay(new Vector3(screenPos.x, screenPos.y, 0f));
                float fallbackY = m_Dragging ? m_DragStartWorld.y : (m_HasCursorWorld ? m_CursorWorld.y : 0f);
                if (math.abs(ray.direction.y) > 1e-4f)
                {
                    float t = (fallbackY - ray.origin.y) / ray.direction.y;
                    if (t > 0.1f && t < 50000f)
                    {
                        Vector3 hitVec = ray.origin + ray.direction * t;
                        worldPos = new float3(hitVec.x, fallbackY, hitVec.z);
                        return true;
                    }
                }
            }

            worldPos = default(float3);
            return false;
        }
    }
}
