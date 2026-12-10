using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Input;
using Game.Rendering;
using Game.Simulation;
using Unity.Mathematics;
using UnityEngine;

namespace BulkDelete
{
    public sealed partial class BulkDeleteToolSystem
    {
        private const int BrushAreaDrawBudget = 1600;
        private readonly CachedBrushOverlay m_BrushArea = new CachedBrushOverlay();
        private readonly ShapeFillOverlayGeometry m_CursorStarGeometry = new ShapeFillOverlayGeometry();
        private readonly Plane[] m_BrushFrustum = new Plane[6];
        private readonly List<int> m_VisibleBrushStrips = new List<int>();
        private readonly List<int> m_VisibleBrushContour = new List<int>();
        private BrushFootprint m_CursorBrush;

        private BrushFootprint GetCursorBrush()
        {
            BrushKind kind = BrushSettings.GetKind(Mod.Settings?.BrushShape ?? 0);
            int size = BrushSettings.GetSize(Mod.Settings?.BrushSize ?? 0);
            if (m_CursorBrush == null || m_CursorBrush.Kind != kind || m_CursorBrush.Size != size)
            {
                m_CursorBrush = new BrushFootprint(kind, size);
                if (kind == BrushKind.Star)
                    ShapeOverlayBuilder.BuildFillAndGridSegments(m_CursorBrush.Outline, m_CursorStarGeometry);
            }
            return m_CursorBrush;
        }

        private void DrawBrushOverlays(ref OverlayRenderSystem.Buffer buffer, ref TerrainHeightData heightData,
            bool hasHeightData, bool terrainDirtyHint, double nowSeconds, BrushSelection selection, Color fill, Color borderRgb,
            bool hasSelectionArea)
        {
            float fallbackY = m_HasCursorWorld ? m_CursorWorld.y : 0f;
            BrushDraft draft = m_Session.BrushDraft;
            m_BrushArea.Ensure(selection, draft, ref heightData, hasHeightData, terrainDirtyHint, nowSeconds, fallbackY);

            DrawBrushArea(ref buffer, fill, new Color(borderRgb.r, borderRgb.g, borderRgb.b, 0.55f));

            if (draft.IsActive || m_Session.Mode != MarqueeSelectionMode.Brush || !m_HasCursorWorld || m_Session.PickSimilarArmed ||
                InputManager.instance?.mouseOverUI == true || InputManager.instance?.hasInputFieldFocus == true ||
                !Application.isFocused || ColorModalOpen || m_ImportantModalOpen || HasActiveUndo || HasQueuedDeletion)
            {
                return;
            }

            // The cursor remains visible without blending a second fill over an existing selection.
            DrawBrushCursor(ref buffer, ref heightData, hasHeightData, fallbackY,
                new CoordXZ(m_CursorWorld.x, m_CursorWorld.z), GetCursorBrush(),
                hasSelectionArea ? Color.clear : fill, new Color(borderRgb.r, borderRgb.g, borderRgb.b, 0.68f));
        }

        private void DrawBrushArea(ref OverlayRenderSystem.Buffer buffer, Color fill, Color border)
        {
            List<ProjectedBrushStrip> strips = m_BrushArea.FillStrips;
            List<Line3.Segment> contour = m_BrushArea.OutlineSegments;
            float width = BrushContourWidth(m_BrushArea.Geometry.SmallestBrushSize);
            int visibleStripCount = fill.a > 0.001f ? strips.Count : 0;
            int visibleContourCount = contour.Count;
            List<int> stripIndices = null;
            List<int> contourIndices = null;
            if (visibleStripCount + visibleContourCount > BrushAreaDrawBudget)
            {
                Camera camera = ResolveActiveCamera();
                if (camera != null)
                {
                    GeometryUtility.CalculateFrustumPlanes(camera, m_BrushFrustum);
                    // Projected curves extend through the terrain's height range, including on steep slopes.
                    float2 heightScaleOffset = m_TerrainSystem.heightScaleOffset;
                    float projectionHeight = heightScaleOffset.x + 100f;
                    float projectionCenterY = heightScaleOffset.y - 50f + projectionHeight * 0.5f;
                    m_VisibleBrushStrips.Clear();
                    for (int i = 0; i < visibleStripCount; i++)
                    {
                        ProjectedBrushStrip strip = strips[i];
                        if (IsBrushLineVisible(m_BrushFrustum, strip.Line, strip.Width, projectionCenterY, projectionHeight))
                            m_VisibleBrushStrips.Add(i);
                    }
                    m_VisibleBrushContour.Clear();
                    for (int i = 0; i < visibleContourCount; i++)
                    {
                        if (IsBrushLineVisible(m_BrushFrustum, contour[i], width, projectionCenterY, projectionHeight))
                            m_VisibleBrushContour.Add(i);
                    }
                    stripIndices = m_VisibleBrushStrips;
                    contourIndices = m_VisibleBrushContour;
                    visibleStripCount = stripIndices.Count;
                    visibleContourCount = contourIndices.Count;
                }
            }

            // Reserve a share for each visible layer and give any unused allowance to the other.
            int fillCount = Math.Min(visibleStripCount, BrushAreaDrawBudget - Math.Min(visibleContourCount, BrushAreaDrawBudget / 2));
            int contourCount = Math.Min(visibleContourCount, BrushAreaDrawBudget - fillCount);
            for (int i = 0; i < fillCount; i++)
            {
                int index = BrushOverlayGeometry.SelectDrawIndex(i, fillCount, visibleStripCount);
                ProjectedBrushStrip strip = strips[stripIndices == null ? index : stripIndices[index]];
                DrawProjectedEdge(ref buffer, fill, fill, strip.Width, strip.Line.a, strip.Line.b, 0f);
            }

            for (int i = 0; i < contourCount; i++)
            {
                int index = BrushOverlayGeometry.SelectDrawIndex(i, contourCount, visibleContourCount);
                Line3.Segment edge = contour[contourIndices == null ? index : contourIndices[index]];
                DrawBrushContour(ref buffer, border, width, edge);
            }
        }

        private static bool IsBrushLineVisible(Plane[] frustum, Line3.Segment line, float width, float projectionCenterY,
            float projectionHeight)
        {
            float3 center = (line.a + line.b) * 0.5f;
            float3 size = math.abs(line.b - line.a) + new float3(width * 2f, 0f, width * 2f);
            return GeometryUtility.TestPlanesAABB(frustum,
                new Bounds(new Vector3(center.x, projectionCenterY, center.z), new Vector3(size.x, projectionHeight, size.z)));
        }

        private void DrawBrushCursor(ref OverlayRenderSystem.Buffer buffer, ref TerrainHeightData heightData,
            bool hasHeightData, float fallbackY, CoordXZ center, BrushFootprint footprint, Color fill, Color border)
        {
            float width = BrushContourWidth(footprint.Size);
            if (footprint.Kind == BrushKind.Circle)
            {
                float3 world = SampleCorner(ref heightData, hasHeightData, center, fallbackY);
                buffer.DrawCircle(border, fill, width, OverlayRenderSystem.StyleFlags.Projected,
                    new float2(0f, 1f), world, footprint.Size);
                return;
            }

            if (fill.a > 0.001f)
            {
                if (footprint.Kind == BrushKind.Square)
                {
                    CoordXZ extent = new CoordXZ(footprint.Radius, 0f);
                    float3 a = SampleCorner(ref heightData, hasHeightData, center - extent, fallbackY);
                    float3 b = SampleCorner(ref heightData, hasHeightData, center + extent, fallbackY);
                    DrawProjectedEdge(ref buffer, fill, fill, footprint.Size, a, b, 0f);
                }
                else
                {
                    foreach (SegmentXZ strip in m_CursorStarGeometry.FillSegments)
                    {
                        float3 a = SampleCorner(ref heightData, hasHeightData, center + strip.A, fallbackY);
                        float3 b = SampleCorner(ref heightData, hasHeightData, center + strip.B, fallbackY);
                        DrawProjectedEdge(ref buffer, fill, fill, m_CursorStarGeometry.FillBandWidth, a, b, 0f);
                    }
                }
            }

            IReadOnlyList<CoordXZ> ring = footprint.Outline;
            float3 start = SampleCorner(ref heightData, hasHeightData, center + ring[ring.Count - 1], fallbackY);
            for (int i = 0; i < ring.Count; i++)
            {
                float3 end = SampleCorner(ref heightData, hasHeightData, center + ring[i], fallbackY);
                DrawBrushContour(ref buffer, border, width, new Line3.Segment(start, end));
                start = end;
            }
        }

        private static float BrushContourWidth(int size) => math.clamp(size * 0.019f, 0.4f, 1.05f);

        private static void DrawBrushContour(ref OverlayRenderSystem.Buffer buffer, Color color, float width, Line3.Segment line)
        {
            buffer.DrawLine(color, color, 0f, OverlayRenderSystem.StyleFlags.Projected, line, width, new float2(1f, 1f));
        }

        private readonly struct ProjectedBrushStrip
        {
            public readonly Line3.Segment Line;
            public readonly float Width;

            public ProjectedBrushStrip(Line3.Segment line, float width)
            {
                Line = line;
                Width = width;
            }
        }

        private sealed class CachedBrushOverlay
        {
            public readonly BrushOverlayGeometry Geometry = new BrushOverlayGeometry();
            public readonly List<ProjectedBrushStrip> FillStrips = new List<ProjectedBrushStrip>();
            public readonly List<Line3.Segment> OutlineSegments = new List<Line3.Segment>();
            private Dictionary<(float X, float Z), float3> m_Vertices = new Dictionary<(float, float), float3>();
            private Dictionary<(float X, float Z), float3> m_NextVertices = new Dictionary<(float, float), float3>();
            private bool m_HasHeightData;
            private float m_FallbackY;
            private double m_LastHeightSampleTime = double.NegativeInfinity;

            public void Clear()
            {
                if (!Geometry.Update(null, null)) return;
                FillStrips.Clear();
                OutlineSegments.Clear();
                m_Vertices.Clear();
                m_NextVertices.Clear();
                m_LastHeightSampleTime = double.NegativeInfinity;
            }

            public void Ensure(BrushSelection selection, BrushDraft draft, ref TerrainHeightData heightData,
                bool hasHeightData, bool terrainDirtyHint, double nowSeconds, float fallbackY)
            {
                bool changed = Geometry.Update(selection, draft);
                bool fallbackChanged = !hasHeightData && m_FallbackY != fallbackY;
                bool resample = ShapeOverlayCachePolicy.EvaluateRefresh(false, m_HasHeightData != hasHeightData || fallbackChanged,
                    terrainDirtyHint, nowSeconds, m_LastHeightSampleTime).Resample3DHeights;
                if (!changed && !resample) return;

                if (resample)
                {
                    m_Vertices.Clear();
                    m_LastHeightSampleTime = nowSeconds;
                    m_HasHeightData = hasHeightData;
                    m_FallbackY = fallbackY;
                }

                FillStrips.Clear();
                OutlineSegments.Clear();
                foreach (BrushOverlayStrip strip in Geometry.FillStrips)
                {
                    // One projected primitive per merged strip avoids internal joints and preserves the draw budget.
                    float3 a = ProjectVertex(strip.Center.A, ref heightData, hasHeightData, fallbackY);
                    float3 b = ProjectVertex(strip.Center.B, ref heightData, hasHeightData, fallbackY);
                    FillStrips.Add(new ProjectedBrushStrip(new Line3.Segment(a, b), strip.Width));
                }
                foreach (SegmentXZ edge in Geometry.OutlineSegments)
                {
                    ProjectOutlineSegment(edge, ref heightData, hasHeightData, fallbackY);
                }
                // Reuse unchanged vertices when extending a draft and retain only current geometry.
                m_Vertices.Clear();
                (m_Vertices, m_NextVertices) = (m_NextVertices, m_Vertices);
            }

            private void ProjectOutlineSegment(SegmentXZ segment, ref TerrainHeightData heightData,
                bool hasHeightData, float fallbackY)
            {
                CoordXZ delta = segment.B - segment.A;
                int steps = math.clamp((int)math.ceil(delta.Length() / ShapeOverlayBuilder.DefaultMaxTerrainSampleStepMeters), 1, 16);
                float3 prev = ProjectVertex(segment.A, ref heightData, hasHeightData, fallbackY);
                for (int i = 1; i <= steps; i++)
                {
                    CoordXZ point = i == steps ? segment.B : segment.A + delta * ((float)i / steps);
                    float3 next = ProjectVertex(point, ref heightData, hasHeightData, fallbackY);
                    OutlineSegments.Add(new Line3.Segment(prev, next));
                    prev = next;
                }
            }

            private float3 ProjectVertex(CoordXZ point, ref TerrainHeightData heightData, bool hasHeightData, float fallbackY)
            {
                var key = (point.X, point.Z);
                if (m_NextVertices.TryGetValue(key, out float3 vertex)) return vertex;
                if (!m_Vertices.TryGetValue(key, out vertex))
                {
                    vertex = SampleCorner(ref heightData, hasHeightData, point, fallbackY);
                }
                m_NextVertices.Add(key, vertex);
                return vertex;
            }
        }
    }
}
