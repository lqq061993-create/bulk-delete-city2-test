using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public struct SegmentXZ
    {
        public CoordXZ A;
        public CoordXZ B;

        public SegmentXZ(CoordXZ a, CoordXZ b)
        {
            A = a;
            B = b;
        }
    }

    public sealed class ShapeFillOverlayGeometry
    {
        public float FillBandWidth;
        public float MaxTerrainSampleStepMeters = 12f;
        public readonly List<SegmentXZ> FillSegments = new List<SegmentXZ>(96);
        public readonly List<SegmentXZ> GridSegments = new List<SegmentXZ>(64);
        public readonly List<SegmentXZ> OutlineSegments = new List<SegmentXZ>(128);

        public void Clear()
        {
            FillBandWidth = 0f;
            FillSegments.Clear();
            GridSegments.Clear();
            OutlineSegments.Clear();
        }
    }

    /// <summary>
    /// Computes Odd-Even horizontal scanline fill strips, clipped 8m grid segments, and
    /// terrain-subdivided outline segments for arbitrary polygons/freehand shapes so callers
    /// compute geometry only on draft change or closure and cache segments across frames.
    /// </summary>
    public static class ShapeOverlayBuilder
    {
        [ThreadStatic]
        private static List<float> s_CrossingsBuffer;

        public const float DefaultMaxTerrainSampleStepMeters = 12f;
        public const int MaxScanlineBands = 80;
        public const int MinScanlineBands = 8;

        public static void AppendSubdividedEdgeXZ(
            CoordXZ a,
            CoordXZ b,
            float maxStepMeters,
            List<SegmentXZ> outSegments,
            int maxSegmentsPerEdge = 24)
        {
            if (outSegments == null)
            {
                return;
            }

            float dx = b.X - a.X;
            float dz = b.Z - a.Z;
            float lenSq = dx * dx + dz * dz;
            if (float.IsNaN(lenSq) || float.IsInfinity(lenSq) || lenSq <= 1e-6f)
            {
                return;
            }

            float step = maxStepMeters > 0.5f ? maxStepMeters : DefaultMaxTerrainSampleStepMeters;
            float len = (float)Math.Sqrt(lenSq);
            int segments = Math.Max(1, Math.Min(maxSegmentsPerEdge, (int)Math.Ceiling(len / step)));
            if (segments == 1)
            {
                outSegments.Add(new SegmentXZ(a, b));
                return;
            }

            CoordXZ prev = a;
            for (int s = 1; s <= segments; s++)
            {
                float t = (float)s / segments;
                CoordXZ curr = (s == segments) ? b : new CoordXZ(a.X + dx * t, a.Z + dz * t);
                outSegments.Add(new SegmentXZ(prev, curr));
                prev = curr;
            }
        }

        public static void BuildFillAndGridSegments(
            IReadOnlyList<CoordXZ> ringVertices,
            ShapeFillOverlayGeometry output,
            float maxTerrainStepMeters = DefaultMaxTerrainSampleStepMeters,
            bool closedOutline = true)
        {
            if (output == null)
            {
                return;
            }

            output.Clear();
            output.MaxTerrainSampleStepMeters = maxTerrainStepMeters > 0.5f ? maxTerrainStepMeters : DefaultMaxTerrainSampleStepMeters;
            if (ringVertices == null || ringVertices.Count < 2)
            {
                return;
            }

            int n = ringVertices.Count;
            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float minZ = float.PositiveInfinity;
            float maxZ = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                CoordXZ v = ringVertices[i];
                if (float.IsNaN(v.X) || float.IsNaN(v.Z) || float.IsInfinity(v.X) || float.IsInfinity(v.Z))
                {
                    return;
                }
                if (v.X < minX) minX = v.X;
                if (v.X > maxX) maxX = v.X;
                if (v.Z < minZ) minZ = v.Z;
                if (v.Z > maxZ) maxZ = v.Z;
            }

            int edgeLimit = closedOutline ? n : (n - 1);
            for (int i = 0; i < edgeLimit; i++)
            {
                CoordXZ a = ringVertices[i];
                CoordXZ b = ringVertices[(i + 1) % n];
                AppendSubdividedEdgeXZ(a, b, output.MaxTerrainSampleStepMeters, output.OutlineSegments);
            }

            if (n < 3)
            {
                return;
            }

            float spanX = maxX - minX;
            float spanZ = maxZ - minZ;
            if (spanX <= 0.1f || spanZ <= 0.1f)
            {
                return;
            }

            if (s_CrossingsBuffer == null)
            {
                s_CrossingsBuffer = new List<float>(32);
            }
            var crossings = s_CrossingsBuffer;
            crossings.Clear();

            // 1. Odd-Even horizontal Z-scanlines covering [minZ, maxZ]
            float targetStepZ = Math.Max(0.8f, Math.Min(4.0f, spanZ / 48f));
            int bandCount = Math.Max(MinScanlineBands, Math.Min(MaxScanlineBands, (int)Math.Ceiling(spanZ / targetStepZ)));
            float bandWidth = spanZ / bandCount;
            output.FillBandWidth = bandWidth;

            for (int b = 0; b < bandCount; b++)
            {
                float zMid = minZ + (b + 0.5f) * bandWidth;
                CollectHorizontalCrossings(ringVertices, zMid, crossings);
                for (int c = 0; c + 1 < crossings.Count; c += 2)
                {
                    float x0 = crossings[c];
                    float x1 = crossings[c + 1];
                    if (x1 - x0 > 0.05f)
                    {
                        output.FillSegments.Add(new SegmentXZ(new CoordXZ(x0, zMid), new CoordXZ(x1, zMid)));
                    }
                }
            }

            // 2. Clipped 8m cell grid lines aligned with scaled CellSizeMeters
            float stepX = MarqueeShapeXZ.CellSizeMeters;
            while (spanX / stepX > 14f) stepX *= 2f;
            float stepZ = MarqueeShapeXZ.CellSizeMeters;
            while (spanZ / stepZ > 14f) stepZ *= 2f;

            float firstX = (float)Math.Ceiling(minX / stepX) * stepX;
            for (float gx = firstX; gx < maxX - 0.1f; gx += stepX)
            {
                if (gx <= minX + 0.1f) continue;
                CollectVerticalCrossings(ringVertices, gx, crossings);
                for (int c = 0; c + 1 < crossings.Count; c += 2)
                {
                    float z0 = crossings[c];
                    float z1 = crossings[c + 1];
                    if (z1 - z0 > 0.1f)
                    {
                        output.GridSegments.Add(new SegmentXZ(new CoordXZ(gx, z0), new CoordXZ(gx, z1)));
                    }
                }
            }

            float firstZ = (float)Math.Ceiling(minZ / stepZ) * stepZ;
            for (float gz = firstZ; gz < maxZ - 0.1f; gz += stepZ)
            {
                if (gz <= minZ + 0.1f) continue;
                CollectHorizontalCrossings(ringVertices, gz, crossings);
                for (int c = 0; c + 1 < crossings.Count; c += 2)
                {
                    float x0 = crossings[c];
                    float x1 = crossings[c + 1];
                    if (x1 - x0 > 0.1f)
                    {
                        output.GridSegments.Add(new SegmentXZ(new CoordXZ(x0, gz), new CoordXZ(x1, gz)));
                    }
                }
            }
        }

        private static void CollectHorizontalCrossings(IReadOnlyList<CoordXZ> verts, float z, List<float> outX)
        {
            outX.Clear();
            int n = verts.Count;
            for (int i = 0; i < n; i++)
            {
                CoordXZ a = verts[i];
                CoordXZ b = verts[(i + 1) % n];
                bool crosses = (a.Z <= z && b.Z > z) || (b.Z <= z && a.Z > z);
                if (!crosses)
                {
                    continue;
                }

                float t = (z - a.Z) / (b.Z - a.Z);
                outX.Add(a.X + t * (b.X - a.X));
            }
            outX.Sort();
        }

        private static void CollectVerticalCrossings(IReadOnlyList<CoordXZ> verts, float x, List<float> outZ)
        {
            outZ.Clear();
            int n = verts.Count;
            for (int i = 0; i < n; i++)
            {
                CoordXZ a = verts[i];
                CoordXZ b = verts[(i + 1) % n];
                bool crosses = (a.X <= x && b.X > x) || (b.X <= x && a.X > x);
                if (!crosses)
                {
                    continue;
                }

                float t = (x - a.X) / (b.X - a.X);
                outZ.Add(a.Z + t * (b.Z - a.Z));
            }
            outZ.Sort();
        }
    }

    public struct OverlayCacheRefreshDecision
    {
        public bool Rebuild2DGeometry;
        public bool Resample3DHeights;
    }

    /// <summary>
    /// Decides when cached XZ scanline/grid geometry vs 3D terrain heights must refresh.
    /// 2D geometry depends solely on polygon vertices; 3D Y coordinates additionally refresh
    /// on terrain slice signals or periodic intervals to pick up async GPU terrain readbacks.
    /// </summary>
    public static class ShapeOverlayCachePolicy
    {
        public const double DefaultHeightRefreshIntervalSeconds = 0.5;

        public static OverlayCacheRefreshDecision EvaluateRefresh(
            bool geometryKeyChanged,
            bool hasHeightDataChanged,
            bool terrainDirtyHint,
            double nowSeconds,
            double lastHeightSampleTimeSeconds,
            double refreshIntervalSeconds = DefaultHeightRefreshIntervalSeconds)
        {
            if (geometryKeyChanged)
            {
                return new OverlayCacheRefreshDecision
                {
                    Rebuild2DGeometry = true,
                    Resample3DHeights = true,
                };
            }

            bool timeExpired = double.IsNaN(lastHeightSampleTimeSeconds) ||
                               double.IsInfinity(lastHeightSampleTimeSeconds) ||
                               nowSeconds < lastHeightSampleTimeSeconds ||
                               (nowSeconds - lastHeightSampleTimeSeconds) >= Math.Max(0.05, refreshIntervalSeconds);

            bool resampleHeights = hasHeightDataChanged || terrainDirtyHint || timeExpired;
            return new OverlayCacheRefreshDecision
            {
                Rebuild2DGeometry = false,
                Resample3DHeights = resampleHeights,
            };
        }
    }

    /// <summary>
    /// Shared tool interaction coordinator combining SelectionMode, Rectangle press/drag,
    /// Polygon draft state, and Freehand stroke drawing so runtime and tests execute one path.
}
