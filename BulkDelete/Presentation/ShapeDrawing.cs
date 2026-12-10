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
        private static bool IsFinite(float3 v)
        {
            return math.all(math.isfinite(v));
        }

        private void DrawLivePolygonDraft(
            ref OverlayRenderSystem.Buffer buffer,
            ref TerrainHeightData heightData,
            bool hasHeightData,
            bool terrainDirtyHint,
            double timeSeconds,
            in ResolvedOverlayColors colors,
            UnityEngine.Color baseBorderRgb,
            UnityEngine.Color fillColor,
            float borderOutlineWidth)
        {
            var draft = m_Session.PolygonDraft;
            int count = draft.Count;
            if (count <= 0)
            {
                return;
            }

            float fallbackY = m_HasCursorWorld ? m_CursorWorld.y : draft.StartVertexY;
            float span = ComputeVertexListSpan(draft.Vertices, m_HasCursorWorld, new CoordXZ(m_CursorWorld.x, m_CursorWorld.z));
            float lineWidth = math.clamp(span * 0.015f, 0.45f, 2.2f);
            float cornerDiameter = math.clamp(lineWidth * 2.1f, 0.9f, 4.0f);

            UnityEngine.Color borderColor = new UnityEngine.Color(baseBorderRgb.r, baseBorderRgb.g, baseBorderRgb.b, 0.93f);
            UnityEngine.Color glowColor = new UnityEngine.Color(borderColor.r, borderColor.g, borderColor.b, 0.26f);
            UnityEngine.Color outlineColor = colors.DarkOutline;

            m_DraftOverlayCache.EnsureForDraft(
                MarqueeSelectionMode.Polygon,
                draft.Revision,
                draft.Vertices,
                ref heightData,
                hasHeightData,
                terrainDirtyHint,
                timeSeconds,
                fallbackY);

            if (count >= 3)
            {
                UnityEngine.Color gridRgb = UnityEngine.Color.Lerp(baseBorderRgb, UnityEngine.Color.white, 0.28f);
                UnityEngine.Color gridColor = new UnityEngine.Color(gridRgb.r, gridRgb.g, gridRgb.b, 0.18f);
                float gridLineWidth = math.clamp(lineWidth * 0.26f, 0.12f, 0.32f);
                DrawCachedShapeFillAndGrid(ref buffer, m_DraftOverlayCache, fillColor, gridColor, gridLineWidth);
            }

            DrawCachedOutlineSegments(ref buffer, m_DraftOverlayCache, outlineColor, glowColor, borderColor, lineWidth, borderOutlineWidth);

            CoordXZ lastXz = draft.Vertices[count - 1];
            CoordXZ startXz = draft.Vertices[0];
            CoordXZ cursorXz = new CoordXZ(m_CursorWorld.x, m_CursorWorld.z);
            UnityEngine.Color previewColor = UnityEngine.Color.Lerp(borderColor, UnityEngine.Color.white, 0.32f);
            previewColor.a = 0.85f;
            float previewWidth = math.max(0.32f, lineWidth * 0.72f);

            if (count >= 3 && m_PolygonSnapActive)
            {
                DrawProjectedDashedLine(
                    ref buffer, ref heightData, hasHeightData, outlineColor, previewColor,
                    previewWidth, borderOutlineWidth, lastXz, startXz, fallbackY);
            }
            else if (m_HasCursorWorld)
            {
                DrawProjectedDashedLine(
                    ref buffer, ref heightData, hasHeightData, outlineColor, previewColor,
                    previewWidth, borderOutlineWidth, lastXz, cursorXz, fallbackY);
                if (count >= 2)
                {
                    UnityEngine.Color closePreviewColor = new UnityEngine.Color(previewColor.r, previewColor.g, previewColor.b, 0.58f);
                    DrawProjectedDashedLine(
                        ref buffer, ref heightData, hasHeightData, outlineColor, closePreviewColor,
                        previewWidth * 0.85f, borderOutlineWidth, cursorXz, startXz, fallbackY);
                }
            }

            var verts3D = m_DraftOverlayCache.VertexPositions3D;
            for (int i = 1; i < verts3D.Count; i++)
            {
                DrawCornerMarker(ref buffer, outlineColor, borderColor, verts3D[i], cornerDiameter * 0.85f, borderOutlineWidth);
            }

            if (verts3D.Count > 0)
            {
                UnityEngine.Color startFill = count >= 3
                    ? UnityEngine.Color.Lerp(borderColor, UnityEngine.Color.white, m_PolygonSnapActive ? 0.55f : 0.25f)
                    : borderColor;
                float startDiameter = cornerDiameter * (m_PolygonSnapActive ? 1.45f : 1.25f);
                DrawCornerMarker(ref buffer, outlineColor, startFill, verts3D[0], startDiameter, borderOutlineWidth);

                if (m_PolygonSnapActive && count >= 3)
                {
                    UnityEngine.Color snapRingOutline = UnityEngine.Color.Lerp(borderColor, UnityEngine.Color.white, 0.60f);
                    UnityEngine.Color snapRingFill = new UnityEngine.Color(snapRingOutline.r, snapRingOutline.g, snapRingOutline.b, 0.20f);
                    float snapRingDiameter = cornerDiameter * 2.5f;
                    float snapRingWidth = math.max(0.30f, lineWidth * 0.45f);
                    buffer.DrawCircle(
                        snapRingOutline,
                        snapRingFill,
                        snapRingWidth,
                        OverlayRenderSystem.StyleFlags.Projected,
                        new float2(0f, 1f),
                        verts3D[0],
                        snapRingDiameter);
                }
            }
        }

        private void DrawLiveFreehandDraft(
            ref OverlayRenderSystem.Buffer buffer,
            ref TerrainHeightData heightData,
            bool hasHeightData,
            bool terrainDirtyHint,
            double timeSeconds,
            in ResolvedOverlayColors colors,
            UnityEngine.Color baseBorderRgb,
            UnityEngine.Color fillColor,
            float borderOutlineWidth)
        {
            var draft = m_Session.FreehandDraft;
            int count = draft.Count;
            if (count <= 0)
            {
                return;
            }

            float fallbackY = m_HasCursorWorld ? m_CursorWorld.y : draft.StartPointY;
            CoordXZ cursorXz = new CoordXZ(m_CursorWorld.x, m_CursorWorld.z);
            float span = ComputeVertexListSpan(draft.Points, m_HasCursorWorld, cursorXz);
            float lineWidth = math.clamp(span * 0.015f, 0.45f, 2.2f);
            float cornerDiameter = math.clamp(lineWidth * 2.1f, 0.9f, 4.0f);

            UnityEngine.Color borderColor = new UnityEngine.Color(baseBorderRgb.r, baseBorderRgb.g, baseBorderRgb.b, 0.93f);
            UnityEngine.Color glowColor = new UnityEngine.Color(borderColor.r, borderColor.g, borderColor.b, 0.26f);
            UnityEngine.Color outlineColor = colors.DarkOutline;

            m_DraftOverlayCache.EnsureForDraft(
                MarqueeSelectionMode.Freehand,
                draft.Revision,
                draft.Points,
                ref heightData,
                hasHeightData,
                terrainDirtyHint,
                timeSeconds,
                fallbackY);

            if (count >= 3)
            {
                UnityEngine.Color gridRgb = UnityEngine.Color.Lerp(baseBorderRgb, UnityEngine.Color.white, 0.28f);
                UnityEngine.Color gridColor = new UnityEngine.Color(gridRgb.r, gridRgb.g, gridRgb.b, 0.18f);
                float gridLineWidth = math.clamp(lineWidth * 0.26f, 0.12f, 0.32f);
                DrawCachedShapeFillAndGrid(ref buffer, m_DraftOverlayCache, fillColor, gridColor, gridLineWidth);
            }

            DrawCachedOutlineSegments(ref buffer, m_DraftOverlayCache, outlineColor, glowColor, borderColor, lineWidth, borderOutlineWidth);

            CoordXZ startXz = draft.Points[0];
            CoordXZ tailStartXz = draft.Points[count - 1];
            CoordXZ closeStartXz = m_HasCursorWorld ? cursorXz : tailStartXz;

            if (m_HasCursorWorld)
            {
                DrawTerrainSubdividedSegment(
                    ref buffer, ref heightData, hasHeightData,
                    outlineColor, glowColor, borderColor,
                    lineWidth, borderOutlineWidth,
                    tailStartXz, cursorXz, fallbackY);
            }

            UnityEngine.Color previewColor = UnityEngine.Color.Lerp(borderColor, UnityEngine.Color.white, 0.30f);
            previewColor.a = 0.78f;
            float closeDistSq = (closeStartXz - startXz).LengthSquared();
            if (closeDistSq > 0.5f)
            {
                DrawProjectedDashedLine(
                    ref buffer, ref heightData, hasHeightData,
                    outlineColor, previewColor,
                    math.max(0.32f, lineWidth * 0.72f), borderOutlineWidth,
                    closeStartXz, startXz, fallbackY);
            }

            if (m_DraftOverlayCache.VertexPositions3D.Count > 0)
            {
                DrawCornerMarker(
                    ref buffer,
                    outlineColor,
                    UnityEngine.Color.Lerp(borderColor, UnityEngine.Color.white, 0.30f),
                    m_DraftOverlayCache.VertexPositions3D[0],
                    cornerDiameter * 1.1f,
                    borderOutlineWidth);
            }
        }

        private static float ComputeVertexListSpan(IReadOnlyList<CoordXZ> pts, bool includeExtra, CoordXZ extra)
        {
            if (pts == null || pts.Count == 0)
            {
                return 0f;
            }

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float minZ = float.PositiveInfinity;
            float maxZ = float.NegativeInfinity;
            for (int i = 0; i < pts.Count; i++)
            {
                CoordXZ p = pts[i];
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Z < minZ) minZ = p.Z;
                if (p.Z > maxZ) maxZ = p.Z;
            }
            if (includeExtra)
            {
                if (extra.X < minX) minX = extra.X;
                if (extra.X > maxX) maxX = extra.X;
                if (extra.Z < minZ) minZ = extra.Z;
                if (extra.Z > maxZ) maxZ = extra.Z;
            }
            return math.max(maxX - minX, maxZ - minZ);
        }

        private static void DrawCachedShapeFillAndGrid(
            ref OverlayRenderSystem.Buffer buffer,
            CachedShapeOverlay cache,
            UnityEngine.Color fillTint,
            UnityEngine.Color gridColor,
            float gridLineWidth)
        {
            if (fillTint.a > 0.001f && cache.Geometry.FillBandWidth > 0.05f)
            {
                var fills = cache.FillSegments3D;
                float bandWidth = cache.Geometry.FillBandWidth;
                for (int i = 0; i < fills.Count; i++)
                {
                    buffer.DrawLine(
                        fillTint,
                        fillTint,
                        0f,
                        OverlayRenderSystem.StyleFlags.Projected,
                        fills[i],
                        bandWidth,
                        new float2(0f, 0f));
                }
            }

            var grid = cache.GridSegments3D;
            for (int i = 0; i < grid.Count; i++)
            {
                buffer.DrawLine(
                    gridColor,
                    gridColor,
                    0f,
                    OverlayRenderSystem.StyleFlags.Projected,
                    grid[i],
                    gridLineWidth,
                    new float2(0f, 0f));
            }
        }

        private static void DrawCachedOutlineSegments(
            ref OverlayRenderSystem.Buffer buffer,
            CachedShapeOverlay cache,
            UnityEngine.Color outlineColor,
            UnityEngine.Color glowColor,
            UnityEngine.Color borderColor,
            float lineWidth,
            float borderOutlineWidth)
        {
            var edges = cache.OutlineSegments3D;
            float glowWidth = lineWidth * 2.1f;
            for (int i = 0; i < edges.Count; i++)
            {
                Line3.Segment seg = edges[i];
                DrawProjectedEdge(ref buffer, glowColor, glowColor, glowWidth, seg.a, seg.b, 0f);
                DrawProjectedEdge(ref buffer, outlineColor, borderColor, lineWidth, seg.a, seg.b, borderOutlineWidth);
            }
        }

        private static void DrawTerrainSubdividedSegment(
            ref OverlayRenderSystem.Buffer buffer,
            ref TerrainHeightData heightData,
            bool hasHeightData,
            UnityEngine.Color outlineColor,
            UnityEngine.Color glowColor,
            UnityEngine.Color borderColor,
            float lineWidth,
            float borderOutlineWidth,
            CoordXZ a,
            CoordXZ b,
            float fallbackY)
        {
            float dx = b.X - a.X;
            float dz = b.Z - a.Z;
            float lenSq = dx * dx + dz * dz;
            if (lenSq <= 0.01f)
            {
                return;
            }

            float len = math.sqrt(lenSq);
            int steps = math.clamp((int)math.ceil(len / ShapeOverlayBuilder.DefaultMaxTerrainSampleStepMeters), 1, 16);
            float3 prev = SampleCorner(ref heightData, hasHeightData, a, fallbackY);
            float glowWidth = lineWidth * 2.1f;
            for (int s = 1; s <= steps; s++)
            {
                float t = (float)s / steps;
                CoordXZ currXz = (s == steps) ? b : new CoordXZ(a.X + dx * t, a.Z + dz * t);
                float3 curr = SampleCorner(ref heightData, hasHeightData, currXz, fallbackY);
                DrawProjectedEdge(ref buffer, glowColor, glowColor, glowWidth, prev, curr, 0f);
                DrawProjectedEdge(ref buffer, outlineColor, borderColor, lineWidth, prev, curr, borderOutlineWidth);
                prev = curr;
            }
        }

        private static void DrawProjectedDashedLine(
            ref OverlayRenderSystem.Buffer buffer,
            ref TerrainHeightData heightData,
            bool hasHeightData,
            UnityEngine.Color outlineColor,
            UnityEngine.Color fillColor,
            float width,
            float borderOutlineWidth,
            CoordXZ a,
            CoordXZ b,
            float fallbackY,
            float dashMeters = 2.4f,
            float gapMeters = 1.6f)
        {
            float dx = b.X - a.X;
            float dz = b.Z - a.Z;
            float lenSq = dx * dx + dz * dz;
            if (lenSq <= 0.06f)
            {
                return;
            }

            float len = math.sqrt(lenSq);
            float cycle = math.max(0.5f, dashMeters + gapMeters);
            int maxDashes = 48;
            if (len / cycle > maxDashes)
            {
                cycle = len / maxDashes;
                dashMeters = cycle * 0.6f;
            }

            for (float d = 0f; d < len; d += cycle)
            {
                float dEnd = math.min(len, d + dashMeters);
                if (dEnd - d <= 0.1f)
                {
                    break;
                }

                float t0 = d / len;
                float t1 = dEnd / len;
                CoordXZ p0 = new CoordXZ(a.X + dx * t0, a.Z + dz * t0);
                CoordXZ p1 = new CoordXZ(a.X + dx * t1, a.Z + dz * t1);
                float3 w0 = SampleCorner(ref heightData, hasHeightData, p0, fallbackY);
                float3 w1 = SampleCorner(ref heightData, hasHeightData, p1, fallbackY);
                DrawProjectedEdge(ref buffer, outlineColor, fillColor, width, w0, w1, borderOutlineWidth);
            }
        }

        private bool ComputeTerrainDirtyHint()
        {
            if (m_TerrainSystem == null)
            {
                return false;
            }

            bool dirty = m_TerrainSystem.NewMap || m_TerrainSystem.heightMapRenderRequired;
            float2 curScaleOffset = m_TerrainSystem.heightScaleOffset;
            if (!m_HasLastTerrainHeightScaleOffset || !math.all(curScaleOffset == m_LastTerrainHeightScaleOffset))
            {
                m_HasLastTerrainHeightScaleOffset = true;
                m_LastTerrainHeightScaleOffset = curScaleOffset;
                dirty = true;
            }

            if (!dirty)
            {
                bool[] slices = m_TerrainSystem.heightMapSliceUpdated;
                if (slices != null)
                {
                    for (int i = 0; i < slices.Length; i++)
                    {
                        if (slices[i])
                        {
                            dirty = true;
                            break;
                        }
                    }
                }
            }

            return dirty;
        }

        private sealed class CachedShapeOverlay
        {
            public readonly ShapeFillOverlayGeometry Geometry = new ShapeFillOverlayGeometry();
            public readonly List<Line3.Segment> FillSegments3D = new List<Line3.Segment>(96);
            public readonly List<Line3.Segment> GridSegments3D = new List<Line3.Segment>(64);
            public readonly List<Line3.Segment> OutlineSegments3D = new List<Line3.Segment>(128);
            public readonly List<float3> VertexPositions3D = new List<float3>(64);
            private readonly List<CoordXZ> m_CachedVerts = new List<CoordXZ>(64);

            private uint m_LastClosedVersion = uint.MaxValue;
            private MarqueeSelectionMode m_LastMode;
            private int m_LastRevision = -1;
            private bool m_LastHasHeightData;
            private double m_LastHeightSampleTime = double.NegativeInfinity;

            public void EnsureForShape(
                in MarqueeShapeXZ shape,
                uint closedVersion,
                ref TerrainHeightData heightData,
                bool hasHeightData,
                bool terrainDirtyHint,
                double nowSeconds,
                float fallbackY)
            {
                bool geomChanged = m_LastClosedVersion != closedVersion;
                OverlayCacheRefreshDecision refresh = ShapeOverlayCachePolicy.EvaluateRefresh(
                    geomChanged,
                    m_LastHasHeightData != hasHeightData,
                    terrainDirtyHint,
                    nowSeconds,
                    m_LastHeightSampleTime);
                if (!refresh.Rebuild2DGeometry && !refresh.Resample3DHeights)
                {
                    return;
                }

                if (refresh.Rebuild2DGeometry)
                {
                    m_LastClosedVersion = closedVersion;
                    m_CachedVerts.Clear();
                    int n = shape.VertexCount;
                    for (int i = 0; i < n; i++)
                    {
                        m_CachedVerts.Add(shape.GetVertex(i));
                    }

                    ShapeOverlayBuilder.BuildFillAndGridSegments(m_CachedVerts, Geometry, closedOutline: true);
                }

                m_LastHasHeightData = hasHeightData;
                m_LastHeightSampleTime = nowSeconds;
                Rebuild3DSegments(m_CachedVerts, ref heightData, hasHeightData, fallbackY);
            }

            public void EnsureForDraft(
                MarqueeSelectionMode mode,
                int revision,
                IReadOnlyList<CoordXZ> verts,
                ref TerrainHeightData heightData,
                bool hasHeightData,
                bool terrainDirtyHint,
                double nowSeconds,
                float fallbackY)
            {
                bool geomChanged = m_LastMode != mode || m_LastRevision != revision;
                OverlayCacheRefreshDecision refresh = ShapeOverlayCachePolicy.EvaluateRefresh(
                    geomChanged,
                    m_LastHasHeightData != hasHeightData,
                    terrainDirtyHint,
                    nowSeconds,
                    m_LastHeightSampleTime);
                if (!refresh.Rebuild2DGeometry && !refresh.Resample3DHeights)
                {
                    return;
                }

                if (refresh.Rebuild2DGeometry)
                {
                    m_LastMode = mode;
                    m_LastRevision = revision;
                    m_CachedVerts.Clear();
                    if (verts != null)
                    {
                        for (int i = 0; i < verts.Count; i++)
                        {
                            m_CachedVerts.Add(verts[i]);
                        }
                    }

                    ShapeOverlayBuilder.BuildFillAndGridSegments(m_CachedVerts, Geometry, closedOutline: false);
                }

                m_LastHasHeightData = hasHeightData;
                m_LastHeightSampleTime = nowSeconds;
                Rebuild3DSegments(m_CachedVerts, ref heightData, hasHeightData, fallbackY);
            }

            private void Rebuild3DSegments(
                IReadOnlyList<CoordXZ> verts,
                ref TerrainHeightData heightData,
                bool hasHeightData,
                float fallbackY)
            {
                FillSegments3D.Clear();
                for (int i = 0; i < Geometry.FillSegments.Count; i++)
                {
                    SegmentXZ s = Geometry.FillSegments[i];
                    FillSegments3D.Add(new Line3.Segment(
                        SampleCorner(ref heightData, hasHeightData, s.A, fallbackY),
                        SampleCorner(ref heightData, hasHeightData, s.B, fallbackY)));
                }

                GridSegments3D.Clear();
                for (int i = 0; i < Geometry.GridSegments.Count; i++)
                {
                    SegmentXZ s = Geometry.GridSegments[i];
                    GridSegments3D.Add(new Line3.Segment(
                        SampleCorner(ref heightData, hasHeightData, s.A, fallbackY),
                        SampleCorner(ref heightData, hasHeightData, s.B, fallbackY)));
                }

                OutlineSegments3D.Clear();
                for (int i = 0; i < Geometry.OutlineSegments.Count; i++)
                {
                    SegmentXZ s = Geometry.OutlineSegments[i];
                    OutlineSegments3D.Add(new Line3.Segment(
                        SampleCorner(ref heightData, hasHeightData, s.A, fallbackY),
                        SampleCorner(ref heightData, hasHeightData, s.B, fallbackY)));
                }

                VertexPositions3D.Clear();
                if (verts != null)
                {
                    for (int i = 0; i < verts.Count; i++)
                    {
                        VertexPositions3D.Add(SampleCorner(ref heightData, hasHeightData, verts[i], fallbackY));
                    }
                }
            }
        }
    }
}
