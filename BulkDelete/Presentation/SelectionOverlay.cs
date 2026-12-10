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
        private void SyncHighlights(SelectionResult selection)
        {
            PrepareAssetOverlays(selection);

            m_DesiredHighlights.Clear();
            if (selection != null)
            {
                foreach (var item in selection.Items)
                {
                    Entity e = item.Entity;
                    bool alive = EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e);
                    if (AssetOverlayLogic.ShouldApplyNativeHighlight(
                            item.Category,
                            m_OverflowFallbackEntities.Contains(e),
                            alive))
                    {
                        m_DesiredHighlights.Add(e);
                    }
                }
            }

            m_ToRemoveHighlights.Clear();
            foreach (Entity existing in m_Highlighted)
            {
                if (!m_DesiredHighlights.Contains(existing))
                {
                    m_ToRemoveHighlights.Add(existing);
                }
            }

            if (m_ToRemoveHighlights.Count == 0 && m_DesiredHighlights.Count == 0)
            {
                return;
            }

            // ToolOutputBarrier.CreateCommandBuffer() throws outside ToolSystem update phase
            // (e.g. OnGamePreload / UI triggers), so only batch via ECB during OnUpdate.
            bool useEcb = m_InToolUpdate && m_DeletionBarrier != null && World != null && World.IsCreated;
            bool hasEcb = false;
            EntityCommandBuffer ecb = default(EntityCommandBuffer);

            for (int i = 0; i < m_ToRemoveHighlights.Count; i++)
            {
                Entity e = m_ToRemoveHighlights[i];
                m_Highlighted.Remove(e);
                if (m_OwnedHighlights.Remove(e) && EntityManager.Exists(e))
                {
                    if (EntityManager.HasComponent<Highlighted>(e))
                    {
                        if (useEcb)
                        {
                            if (!hasEcb) { ecb = m_DeletionBarrier.CreateCommandBuffer(); hasEcb = true; }
                            ecb.RemoveComponent<Highlighted>(e);
                        }
                        else EntityManager.RemoveComponent<Highlighted>(e);
                    }
                    if (!EntityManager.HasComponent<Deleted>(e) && !EntityManager.HasComponent<BatchesUpdated>(e))
                    {
                        if (useEcb)
                        {
                            if (!hasEcb) { ecb = m_DeletionBarrier.CreateCommandBuffer(); hasEcb = true; }
                            ecb.AddComponent<BatchesUpdated>(e);
                        }
                        else EntityManager.AddComponent<BatchesUpdated>(e);
                    }
                }
            }

            foreach (Entity next in m_DesiredHighlights)
            {
                if (m_Highlighted.Add(next))
                {
                    if (!EntityManager.HasComponent<Highlighted>(next))
                    {
                        if (useEcb)
                        {
                            if (!hasEcb) { ecb = m_DeletionBarrier.CreateCommandBuffer(); hasEcb = true; }
                            ecb.AddComponent<Highlighted>(next);
                        }
                        else EntityManager.AddComponent<Highlighted>(next);
                        m_OwnedHighlights.Add(next);
                    }
                    if (!EntityManager.HasComponent<BatchesUpdated>(next))
                    {
                        if (useEcb)
                        {
                            if (!hasEcb) { ecb = m_DeletionBarrier.CreateCommandBuffer(); hasEcb = true; }
                            ecb.AddComponent<BatchesUpdated>(next);
                        }
                        else EntityManager.AddComponent<BatchesUpdated>(next);
                    }
                }
            }
        }

        private void RenderOverlays()
        {
            if (m_OverlayRenderSystem == null)
            {
                return;
            }

            bool drawPolyDraft = m_Session.Mode == MarqueeSelectionMode.Polygon && m_Session.HasPolygonDraft;
            bool drawFreehandDraft = m_Session.FreehandDrawing && m_Session.FreehandDraft.HasDraft;
            bool paintingBrush = m_Session.BrushDraft.IsActive;
            bool hasLiveDraft = m_Dragging || drawPolyDraft || drawFreehandDraft || paintingBrush;
            BrushSelection retainedBrush = m_PendingResult?.Shape.Brush;
            // A brush append combines its coverage with the retained stroke. Other drafts replace the old shape.
            bool showRetainedBrush = retainedBrush != null && (!hasLiveDraft || (paintingBrush && !IsReviewingInterruptedDeletion));
            bool drawBox = m_Dragging || (!hasLiveDraft && m_PendingResult != null &&
                !m_PendingResult.Shape.IsBrush && m_PendingResult.Shape.IsUsable());
            bool drawBrush = m_Session.Mode == MarqueeSelectionMode.Brush || showRetainedBrush;
            if (!drawBrush && retainedBrush == null) m_BrushArea.Clear();
            if (!drawBox && !drawBrush && !drawPolyDraft && !drawFreehandDraft && !m_HasCursorWorld && !HasPending)
            {
                return;
            }

            // Refresh 1600-primitive viewport/proximity split BEFORE acquiring OverlayRenderSystem.Buffer
            // so any Highlighted fallback component additions happen cleanly outside buffer lock.
            if (PrepareAssetOverlays(CurrentResult))
            {
                SyncHighlights(CurrentResult);
            }

            TerrainHeightData heightData = default(TerrainHeightData);
            bool hasHeightData = false;
            if (m_TerrainSystem != null)
            {
                heightData = m_TerrainSystem.GetHeightData(waitForPending: false);
                hasHeightData = heightData.isCreated;
            }

            OverlayRenderSystem.Buffer buffer = m_OverlayRenderSystem.GetBuffer(out JobHandle deps);
            deps.Complete();

            try
            {
                ResolvedOverlayColors colors = GetResolvedColors();
                double time = UnityEngine.Time.realtimeSinceStartupAsDouble;
                bool terrainDirtyHint = ComputeTerrainDirtyHint();
                float borderOutlineWidth = colors.OutlineAlpha <= 0.001f ? 0f : 0.2f;
                UnityEngine.Color baseBorderRgb = m_Underground ? colors.MarqueeUndergroundBorder : colors.MarqueeGroundBorder;
                Rgb24 fillTint = m_Underground ? colors.MarqueeUndergroundFill : colors.MarqueeGroundFill;
                var fill = ColorLibrary.SampleMarqueeFill(time, fillTint, colors.MarqueeFillAlpha);
                UnityEngine.Color fillColor = new UnityEngine.Color(fill.Red, fill.Green, fill.Blue, fill.Alpha);

                if (drawBox)
                {
                    MarqueeShapeXZ shape = m_Dragging
                        ? BuildRectShape(m_DragStartWorld, m_DragEndWorld)
                        : m_PendingResult.Shape;

                    if (shape.IsFinite())
                    {
                        float fallbackY = m_Dragging ? m_DragStartWorld.y : (m_HasCursorWorld ? m_CursorWorld.y : 0f);
                        float span = shape.IsRectangleFastPath
                            ? math.max(shape.Width, shape.Depth)
                            : math.max(shape.MaxX - shape.MinX, shape.MaxZ - shape.MinZ);
                        float lineWidth = math.clamp(span * 0.015f, 0.45f, 2.2f);
                        float cornerDiameter = math.clamp(lineWidth * 2.1f, 0.9f, 4.0f);

                        UnityEngine.Color borderColor = new UnityEngine.Color(
                            baseBorderRgb.r,
                            baseBorderRgb.g,
                            baseBorderRgb.b,
                            m_Dragging ? 0.93f : 0.98f);
                        UnityEngine.Color glowColor = new UnityEngine.Color(borderColor.r, borderColor.g, borderColor.b, 0.26f);
                        UnityEngine.Color outlineColor = colors.DarkOutline;

                        if (shape.IsRectangleFastPath)
                        {
                            float3 c0 = SampleCorner(ref heightData, hasHeightData, shape.P0, fallbackY);
                            float3 c1 = SampleCorner(ref heightData, hasHeightData, shape.P1, fallbackY);
                            float3 c2 = SampleCorner(ref heightData, hasHeightData, shape.P2, fallbackY);
                            float3 c3 = SampleCorner(ref heightData, hasHeightData, shape.P3, fallbackY);

                            if (shape.Depth > 0.25f && shape.Width > 0.25f && fillColor.a > 0.001f)
                            {
                                float3 leftMid = (c0 + c3) * 0.5f;
                                float3 rightMid = (c1 + c2) * 0.5f;
                                DrawProjectedEdge(ref buffer, fillColor, fillColor, shape.Depth, leftMid, rightMid, 0f);
                            }

                            // 8m Cell Grid Lines inside the box (derived from border color)
                            float stepW = MarqueeShapeXZ.CellSizeMeters;
                            while (shape.Width / stepW > 14f) stepW *= 2f;
                            float stepD = MarqueeShapeXZ.CellSizeMeters;
                            while (shape.Depth / stepD > 14f) stepD *= 2f;

                            UnityEngine.Color gridRgb = UnityEngine.Color.Lerp(baseBorderRgb, UnityEngine.Color.white, 0.28f);
                            UnityEngine.Color gridColor = new UnityEngine.Color(gridRgb.r, gridRgb.g, gridRgb.b, 0.18f);
                            float gridLineWidth = math.clamp(lineWidth * 0.26f, 0.12f, 0.32f);

                            for (float d = stepW; d < shape.Width - 0.5f; d += stepW)
                            {
                                float t = d / shape.Width;
                                float3 gA = math.lerp(c0, c1, t);
                                float3 gB = math.lerp(c3, c2, t);
                                buffer.DrawLine(gridColor, gridColor, 0f, OverlayRenderSystem.StyleFlags.Projected, new Line3.Segment(gA, gB), gridLineWidth, new float2(0f, 0f));
                            }
                            for (float d = stepD; d < shape.Depth - 0.5f; d += stepD)
                            {
                                float t = d / shape.Depth;
                                float3 gA = math.lerp(c0, c3, t);
                                float3 gB = math.lerp(c1, c2, t);
                                buffer.DrawLine(gridColor, gridColor, 0f, OverlayRenderSystem.StyleFlags.Projected, new Line3.Segment(gA, gB), gridLineWidth, new float2(0f, 0f));
                            }

                            // Dual-Layer Smooth Border & Edges (glow derived from border color)
                            DrawProjectedEdge(ref buffer, glowColor, glowColor, lineWidth * 2.1f, c0, c1, 0f);
                            DrawProjectedEdge(ref buffer, glowColor, glowColor, lineWidth * 2.1f, c1, c2, 0f);
                            DrawProjectedEdge(ref buffer, glowColor, glowColor, lineWidth * 2.1f, c2, c3, 0f);
                            DrawProjectedEdge(ref buffer, glowColor, glowColor, lineWidth * 2.1f, c3, c0, 0f);

                            DrawProjectedEdge(ref buffer, outlineColor, borderColor, lineWidth, c0, c1, borderOutlineWidth);
                            DrawProjectedEdge(ref buffer, outlineColor, borderColor, lineWidth, c1, c2, borderOutlineWidth);
                            DrawProjectedEdge(ref buffer, outlineColor, borderColor, lineWidth, c2, c3, borderOutlineWidth);
                            DrawProjectedEdge(ref buffer, outlineColor, borderColor, lineWidth, c3, c0, borderOutlineWidth);

                            DrawCornerMarker(ref buffer, outlineColor, borderColor, c0, cornerDiameter, borderOutlineWidth);
                            DrawCornerMarker(ref buffer, outlineColor, borderColor, c1, cornerDiameter, borderOutlineWidth);
                            DrawCornerMarker(ref buffer, outlineColor, borderColor, c2, cornerDiameter, borderOutlineWidth);
                            DrawCornerMarker(ref buffer, outlineColor, borderColor, c3, cornerDiameter, borderOutlineWidth);
                        }
                        else if (shape.VertexCount >= 3)
                        {
                            m_ClosedOverlayCache.EnsureForShape(
                                in shape,
                                m_ClosedShapeVersion,
                                ref heightData,
                                hasHeightData,
                                terrainDirtyHint,
                                time,
                                fallbackY);

                            UnityEngine.Color gridRgb = UnityEngine.Color.Lerp(baseBorderRgb, UnityEngine.Color.white, 0.28f);
                            UnityEngine.Color gridColor = new UnityEngine.Color(gridRgb.r, gridRgb.g, gridRgb.b, 0.18f);
                            float gridLineWidth = math.clamp(lineWidth * 0.26f, 0.12f, 0.32f);

                            DrawCachedShapeFillAndGrid(ref buffer, m_ClosedOverlayCache, fillColor, gridColor, gridLineWidth);
                            DrawCachedOutlineSegments(ref buffer, m_ClosedOverlayCache, outlineColor, glowColor, borderColor, lineWidth, borderOutlineWidth);

                            int vCount = m_ClosedOverlayCache.VertexPositions3D.Count;
                            bool drawAllMarkers = shape.Mode == MarqueeSelectionMode.Polygon || vCount <= 24;
                            for (int i = 0; i < vCount; i++)
                            {
                                if (drawAllMarkers || (i & 1) == 0)
                                {
                                    DrawCornerMarker(
                                        ref buffer,
                                        outlineColor,
                                        borderColor,
                                        m_ClosedOverlayCache.VertexPositions3D[i],
                                        cornerDiameter * 0.85f,
                                        borderOutlineWidth);
                                }
                            }
                        }
                    }
                }

                if (drawPolyDraft)
                {
                    DrawLivePolygonDraft(
                        ref buffer,
                        ref heightData,
                        hasHeightData,
                        terrainDirtyHint,
                        time,
                        in colors,
                        baseBorderRgb,
                        fillColor,
                        borderOutlineWidth);
                }
                else if (drawFreehandDraft)
                {
                    DrawLiveFreehandDraft(
                        ref buffer,
                        ref heightData,
                        hasHeightData,
                        terrainDirtyHint,
                        time,
                        in colors,
                        baseBorderRgb,
                        fillColor,
                        borderOutlineWidth);
                }
                else if (!drawBox && !drawBrush && m_HasCursorWorld)
                {
                    float y = SampleHeight(ref heightData, hasHeightData, m_CursorWorld) + 0.1f;
                    float3 p = new float3(m_CursorWorld.x, y, m_CursorWorld.z);
                    UnityEngine.Color cursorFill = new UnityEngine.Color(baseBorderRgb.r, baseBorderRgb.g, baseBorderRgb.b, 0.85f);
                    float cursorOutlineWidth = colors.OutlineAlpha <= 0.001f ? 0f : 0.15f;
                    buffer.DrawCircle(
                        colors.DarkOutline,
                        cursorFill,
                        cursorOutlineWidth,
                        OverlayRenderSystem.StyleFlags.Projected,
                        new float2(0f, 1f),
                        p,
                        3.2f);
                }

                if (drawBrush)
                {
                    DrawBrushOverlays(ref buffer, ref heightData, hasHeightData, terrainDirtyHint, time,
                        showRetainedBrush ? retainedBrush : null, fillColor, baseBorderRgb, drawBox || showRetainedBrush);
                }

                double warningPhase = (time % ColorLibrary.OverlayColorCycleSeconds) / ColorLibrary.OverlayColorCycleSeconds;
                float warningPulse = (float)(0.5 - 0.5 * Math.Cos(warningPhase * (2.0 * Math.PI)));
                DrawBuildingOverlays(ref buffer, CurrentResult, warningPulse, in colors);
                DrawAssetOverlays(ref buffer, in colors);
                DrawRoadFacilityMarkers(ref buffer, CurrentResult, in colors);
            }
            finally
            {
                m_OverlayRenderSystem.AddBufferWriter(default(JobHandle));
                if (hasHeightData && m_TerrainSystem != null)
                {
                    m_TerrainSystem.AddCPUHeightReader(default(JobHandle));
                }
            }
        }

        private static void DrawProjectedEdge(
            ref OverlayRenderSystem.Buffer buffer,
            UnityEngine.Color outlineColor,
            UnityEngine.Color fillColor,
            float width,
            float3 a,
            float3 b,
            float outlineWidth = 0.2f)
        {
            buffer.DrawLine(
                outlineColor,
                fillColor,
                outlineWidth,
                OverlayRenderSystem.StyleFlags.Projected,
                new Line3.Segment(a, b),
                width,
                new float2(0f, 0f));
        }

        private static void DrawCornerMarker(
            ref OverlayRenderSystem.Buffer buffer,
            UnityEngine.Color outlineColor,
            UnityEngine.Color fillColor,
            float3 corner,
            float diameter,
            float outlineWidth = 0.2f)
        {
            buffer.DrawCircle(
                outlineColor,
                fillColor,
                outlineWidth,
                OverlayRenderSystem.StyleFlags.Projected,
                new float2(0f, 1f),
                corner,
                diameter);
        }

        private static float3 SampleCorner(ref TerrainHeightData heightData, bool hasHeightData, CoordXZ pt, float fallbackY)
        {
            float3 probe = new float3(pt.X, fallbackY, pt.Z);
            float y = SampleHeight(ref heightData, hasHeightData, probe);
            return new float3(pt.X, y, pt.Z);
        }

        private static float SampleHeight(ref TerrainHeightData heightData, bool hasHeightData, float3 pos)
        {
            if (hasHeightData)
            {
                float sampled = TerrainUtils.SampleHeight(ref heightData, pos);
                if (!float.IsNaN(sampled) && !float.IsInfinity(sampled))
                {
                    return sampled + 0.15f;
                }
            }
            return pos.y + 0.15f;
        }
    }
}
