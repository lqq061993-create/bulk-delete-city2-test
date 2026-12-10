using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public struct CoordXZ
    {
        public float X;
        public float Z;

        public CoordXZ(float x, float z)
        {
            X = x;
            Z = z;
        }

        public static CoordXZ operator +(CoordXZ a, CoordXZ b) => new CoordXZ(a.X + b.X, a.Z + b.Z);
        public static CoordXZ operator -(CoordXZ a, CoordXZ b) => new CoordXZ(a.X - b.X, a.Z - b.Z);
        public static CoordXZ operator *(CoordXZ a, float s) => new CoordXZ(a.X * s, a.Z * s);

        public float LengthSquared() => X * X + Z * Z;
        public float Length() => (float)Math.Sqrt(LengthSquared());
        public static float Dot(CoordXZ a, CoordXZ b) => a.X * b.X + a.Z * b.Z;
        public static float Cross(CoordXZ a, CoordXZ b) => a.X * b.Z - a.Z * b.X;
    }

    public struct ShapeMetricsSnapshot
    {
        public MarqueeSelectionMode Mode;
        public bool IsUsable;
        public bool IsRectangle;
        public int WidthCells;
        public int DepthCells;
        public int WidthMeters;
        public int DepthMeters;
        public int AreaSqMeters;
        public int PerimeterMeters;
        public int VertexCount;
        public int EquivalentCells;
        public int OriginalVertexCount;
        public bool WasVertexLimitApplied;
    }

    public enum MarqueeSelectionMode : byte
    {
        Rectangle = 0,
        Polygon = 1,
        Freehand = 2,
        Brush = 3,
    }

    /// <summary>
    /// Unified 2D XZ marquee selection region supporting:
    ///   - Rectangle (allocation-free O(1) fast path matching MarqueeQuadXZ)
    ///   - Polygon (arbitrary concave or self-intersecting N-gon via Odd-Even ray casting)
    ///   - Freehand (Douglas-Peucker simplified closed stroke with Odd-Even ray casting)
    ///   - Brush (union of swept brush footprints)
    /// </summary>
    public partial struct MarqueeShapeXZ
    {
        public const float CellSizeMeters = 8f;

        public const float MinPolygonAreaSqMeters = 1.0f;

        public const int MaxPolygonVertices = 64;

        public const int DefaultFreehandMaxVertices = MaxPolygonVertices;

        public MarqueeSelectionMode Mode;

        public CoordXZ P0;

        public CoordXZ P1;

        public CoordXZ P2;

        public CoordXZ P3;

        public CoordXZ Right;

        public CoordXZ Forward;

        public float MinX;

        public float MaxX;

        public float MinZ;

        public float MaxZ;

        public float Width;

        public float Depth;

        public float AreaSqMeters;

        public float PerimeterMeters;

        public CoordXZ Centroid;

        public int OriginalVertexCount;

        public bool WasVertexLimitApplied;

        private CoordXZ[] m_Vertices;
        internal BrushSelection Brush { get; private set; }

        private bool m_NonFinitePolygon;
        private bool m_SelfIntersecting;

        public int WidthCells => Width <= 0.01f ? 0 : Math.Max(1, (int)Math.Round(Width / CellSizeMeters));

        public int DepthCells => Depth <= 0.01f ? 0 : Math.Max(1, (int)Math.Round(Depth / CellSizeMeters));

        public int EquivalentCells => AreaSqMeters <= 0.01f ? 0 : Math.Max(1, (int)Math.Round(AreaSqMeters / (CellSizeMeters * CellSizeMeters)));

        public int AreaCells => IsRectangleFastPath ? WidthCells * DepthCells : EquivalentCells;

        public ShapeMetricsSnapshot GetMetricsSnapshot()
        {
            bool usable = IsUsable();
            if (!usable)
            {
                return new ShapeMetricsSnapshot
                {
                    Mode = Mode,
                    OriginalVertexCount = OriginalVertexCount,
                    WasVertexLimitApplied = WasVertexLimitApplied,
                };
            }

            bool isRect = IsRectangleFastPath;
            return new ShapeMetricsSnapshot
            {
                Mode = Mode,
                IsUsable = true,
                IsRectangle = isRect,
                WidthCells = isRect ? WidthCells : 0,
                DepthCells = isRect ? DepthCells : 0,
                WidthMeters = isRect ? (int)Math.Round(Width) : 0,
                DepthMeters = isRect ? (int)Math.Round(Depth) : 0,
                AreaSqMeters = (int)Math.Round(AreaSqMeters),
                PerimeterMeters = (int)Math.Round(PerimeterMeters),
                VertexCount = VertexCount,
                EquivalentCells = isRect ? (WidthCells * DepthCells) : EquivalentCells,
                OriginalVertexCount = OriginalVertexCount,
                WasVertexLimitApplied = WasVertexLimitApplied,
            };
        }

        public bool IsRectangleFastPath => Mode == MarqueeSelectionMode.Rectangle && m_Vertices == null;

        public int VertexCount => IsRectangleFastPath ? 4 : (m_Vertices != null ? m_Vertices.Length : 0);

        public CoordXZ GetVertex(int index)
        {
            if (IsRectangleFastPath)
            {
                switch (index)
                {
                    case 0: return P0;
                    case 1: return P1;
                    case 2: return P2;
                    case 3: return P3;
                    default: throw new ArgumentOutOfRangeException(nameof(index));
                }
            }

            if (m_Vertices == null)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            return m_Vertices[index];
        }

        /// <summary>
        /// Extracts a pitch-invariant horizontal camera forward direction on the XZ plane.
        /// Using <c>camera.right</c> first (<c>forward = (-right.z, right.x)</c> in Unity's
        /// left-handed XZ basis) prevents the 90-degree top-down gimbal collapse where
        /// <c>camera.forward</c> points straight down (0, -1, 0) and loses its XZ yaw.
        /// </summary>
        public static CoordXZ ResolveCameraForwardXZ(
            float rightX, float rightZ,
            float fwdX, float fwdZ,
            float upX, float upZ)
        {
            float rLenSq = rightX * rightX + rightZ * rightZ;
            if (rLenSq > 1e-4f && !float.IsNaN(rLenSq) && !float.IsInfinity(rLenSq))
            {
                return new CoordXZ(-rightZ, rightX);
            }

            float fLenSq = fwdX * fwdX + fwdZ * fwdZ;
            if (fLenSq > 1e-4f && !float.IsNaN(fLenSq) && !float.IsInfinity(fLenSq))
            {
                return new CoordXZ(fwdX, fwdZ);
            }

            float uLenSq = upX * upX + upZ * upZ;
            if (uLenSq > 1e-4f && !float.IsNaN(uLenSq) && !float.IsInfinity(uLenSq))
            {
                return new CoordXZ(upX, upZ);
            }

            return new CoordXZ(0f, 1f);
        }

        public static MarqueeShapeXZ FromPoints(CoordXZ a, CoordXZ b, CoordXZ cameraForward, bool cameraAligned)
        {
            CoordXZ right = new CoordXZ(1f, 0f);
            CoordXZ forward = new CoordXZ(0f, 1f);

            if (cameraAligned)
            {
                float lenSq = cameraForward.LengthSquared();
                if (lenSq > 1e-6f && !float.IsNaN(lenSq) && !float.IsInfinity(lenSq))
                {
                    float inv = 1f / (float)Math.Sqrt(lenSq);
                    forward = new CoordXZ(cameraForward.X * inv, cameraForward.Z * inv);
                    // Unity left-handed ground basis: forward=(0,0,1) => right=(1,0,0)=(fwd.z, -fwd.x)
                    right = new CoordXZ(forward.Z, -forward.X);
                }
            }

            CoordXZ delta = b - a;
            float u = CoordXZ.Dot(delta, right);
            float v = CoordXZ.Dot(delta, forward);

            CoordXZ p0 = a;
            CoordXZ p1 = a + right * u;
            CoordXZ p2 = p1 + forward * v;
            CoordXZ p3 = a + forward * v;
            float w = Math.Abs(u);
            float d = Math.Abs(v);

            return new MarqueeShapeXZ
            {
                Mode = MarqueeSelectionMode.Rectangle,
                P0 = p0,
                P1 = p1,
                P2 = p2,
                P3 = p3,
                Right = right,
                Forward = forward,
                MinX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X)),
                MaxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X)),
                MinZ = Math.Min(Math.Min(p0.Z, p1.Z), Math.Min(p2.Z, p3.Z)),
                MaxZ = Math.Max(Math.Max(p0.Z, p1.Z), Math.Max(p2.Z, p3.Z)),
                Width = w,
                Depth = d,
                AreaSqMeters = w * d,
                PerimeterMeters = 2f * (w + d),
                Centroid = new CoordXZ((p0.X + p2.X) * 0.5f, (p0.Z + p2.Z) * 0.5f),
                OriginalVertexCount = 4,
                WasVertexLimitApplied = false,
                m_Vertices = null,
                m_NonFinitePolygon = false,
            };
        }

        public static MarqueeShapeXZ FromPolygon(
            IReadOnlyList<CoordXZ> vertices,
            MarqueeSelectionMode mode = MarqueeSelectionMode.Polygon,
            int maxVertices = MaxPolygonVertices)
        {
            if (mode == MarqueeSelectionMode.Rectangle)
            {
                mode = MarqueeSelectionMode.Polygon;
            }

            if (vertices == null || vertices.Count == 0)
            {
                return new MarqueeShapeXZ { Mode = mode };
            }

            var cleaned = new List<CoordXZ>(vertices.Count);
            for (int i = 0; i < vertices.Count; i++)
            {
                CoordXZ v = vertices[i];
                if (!IsFiniteCoord(v))
                {
                    return new MarqueeShapeXZ
                    {
                        Mode = mode,
                        MinX = float.NaN,
                        MaxX = float.NaN,
                        MinZ = float.NaN,
                        MaxZ = float.NaN,
                        OriginalVertexCount = vertices.Count,
                        m_Vertices = null,
                        m_NonFinitePolygon = true,
                    };
                }

                if (cleaned.Count == 0 || (v - cleaned[cleaned.Count - 1]).LengthSquared() > 1e-6f)
                {
                    cleaned.Add(v);
                }
            }

            if (cleaned.Count > 1 && (cleaned[cleaned.Count - 1] - cleaned[0]).LengthSquared() <= 1e-6f)
            {
                cleaned.RemoveAt(cleaned.Count - 1);
            }

            int preCapCount = cleaned.Count;
            int effectiveMax = Math.Min(128, Math.Max(3, maxVertices));
            bool wasVertexLimitApplied = false;
            if (cleaned.Count > effectiveMax)
            {
                var simplified = new List<CoordXZ>(effectiveMax);
                SimplifyPolygonDouglasPeucker(cleaned, 0.05f, simplified, effectiveMax);
                cleaned = simplified;
                wasVertexLimitApplied = true;
            }

            if (cleaned.Count < 3)
            {
                CoordXZ first = cleaned.Count > 0 ? cleaned[0] : default(CoordXZ);
                return new MarqueeShapeXZ
                {
                    Mode = mode,
                    P0 = first,
                    Centroid = first,
                    OriginalVertexCount = preCapCount,
                    WasVertexLimitApplied = wasVertexLimitApplied,
                    m_Vertices = cleaned.ToArray(),
                    m_NonFinitePolygon = false,
                };
            }

            CoordXZ[] arr = cleaned.ToArray();
            float minX = arr[0].X;
            float maxX = arr[0].X;
            float minZ = arr[0].Z;
            float maxZ = arr[0].Z;
            float perimeter = 0f;
            double signedTwice = 0.0;
            double cxSum = 0.0;
            double czSum = 0.0;
            double avgX = 0.0;
            double avgZ = 0.0;

            int n = arr.Length;
            for (int i = 0; i < n; i++)
            {
                CoordXZ a = arr[i];
                CoordXZ b = arr[(i + 1) % n];

                if (a.X < minX) minX = a.X;
                if (a.X > maxX) maxX = a.X;
                if (a.Z < minZ) minZ = a.Z;
                if (a.Z > maxZ) maxZ = a.Z;

                perimeter += (b - a).Length();
                double cross = (double)a.X * b.Z - (double)b.X * a.Z;
                signedTwice += cross;
                cxSum += ((double)a.X + b.X) * cross;
                czSum += ((double)a.Z + b.Z) * cross;
                avgX += a.X;
                avgZ += a.Z;
            }

            float area = ComputePolygonOddEvenArea(arr, Math.Abs(signedTwice) * 0.5, out bool selfIntersecting);
            CoordXZ centroid = Math.Abs(signedTwice) > 1e-4
                ? new CoordXZ((float)(cxSum / (3.0 * signedTwice)), (float)(czSum / (3.0 * signedTwice)))
                : new CoordXZ((float)(avgX / n), (float)(avgZ / n));
            if (!IsFiniteCoord(centroid))
            {
                centroid = new CoordXZ((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
            }

            return new MarqueeShapeXZ
            {
                Mode = mode,
                P0 = arr[0],
                P1 = arr[1],
                P2 = arr[2],
                P3 = n > 3 ? arr[3] : arr[2],
                Right = new CoordXZ(1f, 0f),
                Forward = new CoordXZ(0f, 1f),
                MinX = minX,
                MaxX = maxX,
                MinZ = minZ,
                MaxZ = maxZ,
                Width = maxX - minX,
                Depth = maxZ - minZ,
                AreaSqMeters = area,
                PerimeterMeters = perimeter,
                Centroid = centroid,
                OriginalVertexCount = preCapCount,
                WasVertexLimitApplied = wasVertexLimitApplied,
                m_Vertices = arr,
                m_SelfIntersecting = selfIntersecting,
                m_NonFinitePolygon = false,
            };
        }

        public static MarqueeShapeXZ FromFreehandStroke(
            IReadOnlyList<CoordXZ> rawPoints,
            float simplifyToleranceMeters = 1.0f,
            int maxVertices = DefaultFreehandMaxVertices)
        {
            if (rawPoints == null || rawPoints.Count == 0)
            {
                return new MarqueeShapeXZ { Mode = MarqueeSelectionMode.Freehand };
            }

            for (int i = 0; i < rawPoints.Count; i++)
            {
                if (!IsFiniteCoord(rawPoints[i]))
                {
                    return new MarqueeShapeXZ
                    {
                        Mode = MarqueeSelectionMode.Freehand,
                        MinX = float.NaN,
                        MaxX = float.NaN,
                        MinZ = float.NaN,
                        MaxZ = float.NaN,
                        OriginalVertexCount = rawPoints.Count,
                        m_NonFinitePolygon = true,
                    };
                }
            }

            int effectiveMax = Math.Min(128, Math.Max(3, maxVertices));
            var simplified = new List<CoordXZ>(Math.Min(effectiveMax, rawPoints.Count));
            SimplifyPolygonDouglasPeucker(rawPoints, simplifyToleranceMeters, simplified, effectiveMax);
            MarqueeShapeXZ shape = FromPolygon(simplified, MarqueeSelectionMode.Freehand, effectiveMax);
            shape.OriginalVertexCount = rawPoints.Count;
            shape.WasVertexLimitApplied = shape.WasVertexLimitApplied || rawPoints.Count > effectiveMax;
            return shape;
        }

        public static void SimplifyPolygonDouglasPeucker(
            IReadOnlyList<CoordXZ> rawPoints,
            float toleranceMeters,
            List<CoordXZ> outSimplified,
            int maxVertices = DefaultFreehandMaxVertices)
        {
            if (outSimplified == null)
            {
                return;
            }

            outSimplified.Clear();
            if (rawPoints == null || rawPoints.Count == 0)
            {
                return;
            }

            var cleaned = new List<CoordXZ>(rawPoints.Count);
            for (int i = 0; i < rawPoints.Count; i++)
            {
                CoordXZ p = rawPoints[i];
                if (!IsFiniteCoord(p))
                {
                    return;
                }

                if (cleaned.Count == 0 || (p - cleaned[cleaned.Count - 1]).LengthSquared() > 1e-4f)
                {
                    cleaned.Add(p);
                }
            }

            if (cleaned.Count > 1 && (cleaned[cleaned.Count - 1] - cleaned[0]).LengthSquared() <= 1e-4f)
            {
                cleaned.RemoveAt(cleaned.Count - 1);
            }

            if (cleaned.Count <= 3)
            {
                for (int i = 0; i < cleaned.Count; i++)
                {
                    outSimplified.Add(cleaned[i]);
                }
                return;
            }

            // Split closed ring at point farthest from cleaned[0] so DP treats both halves symmetrically.
            int anchorB = 1;
            float bestDistSq = -1f;
            CoordXZ anchorA = cleaned[0];
            for (int i = 1; i < cleaned.Count; i++)
            {
                float dSq = (cleaned[i] - anchorA).LengthSquared();
                if (dSq > bestDistSq)
                {
                    bestDistSq = dSq;
                    anchorB = i;
                }
            }

            var half1 = new List<CoordXZ>(anchorB + 1);
            for (int i = 0; i <= anchorB; i++)
            {
                half1.Add(cleaned[i]);
            }

            var half2 = new List<CoordXZ>(cleaned.Count - anchorB + 1);
            for (int i = anchorB; i < cleaned.Count; i++)
            {
                half2.Add(cleaned[i]);
            }
            half2.Add(cleaned[0]);

            int targetMax = Math.Max(3, maxVertices);
            float tol = Math.Max(0.05f, toleranceMeters);
            var keep1 = new List<CoordXZ>();
            var keep2 = new List<CoordXZ>();

            for (int attempt = 0; attempt < 24; attempt++)
            {
                keep1.Clear();
                keep2.Clear();
                SimplifyOpenChain(half1, tol, keep1);
                SimplifyOpenChain(half2, tol, keep2);

                int combinedCount = Math.Max(0, keep1.Count - 1) + Math.Max(0, keep2.Count - 1);
                if (combinedCount <= targetMax)
                {
                    break;
                }

                tol *= 1.45f;
            }

            for (int i = 0; i < keep1.Count - 1; i++)
            {
                outSimplified.Add(keep1[i]);
            }
            for (int i = 0; i < keep2.Count - 1; i++)
            {
                outSimplified.Add(keep2[i]);
            }

            if (outSimplified.Count > targetMax)
            {
                int strideCount = outSimplified.Count;
                var decimated = new List<CoordXZ>(targetMax);
                for (int i = 0; i < targetMax; i++)
                {
                    int idx = (int)((long)i * strideCount / targetMax);
                    decimated.Add(outSimplified[idx]);
                }
                outSimplified.Clear();
                outSimplified.AddRange(decimated);
            }
        }

        private static void SimplifyOpenChain(List<CoordXZ> chain, float tolMeters, List<CoordXZ> output)
        {
            int count = chain.Count;
            if (count <= 2)
            {
                output.AddRange(chain);
                return;
            }

            bool[] keep = new bool[count];
            keep[0] = true;
            keep[count - 1] = true;
            float tolSq = tolMeters * tolMeters;

            var stack = new Stack<(int start, int end)>();
            stack.Push((0, count - 1));
            while (stack.Count > 0)
            {
                var (start, end) = stack.Pop();
                if (end - start <= 1)
                {
                    continue;
                }

                CoordXZ a = chain[start];
                CoordXZ b = chain[end];
                float maxDistSq = -1f;
                int maxIndex = -1;
                for (int i = start + 1; i < end; i++)
                {
                    float dSq = PointToSegmentDistSq(a, b, chain[i]);
                    if (dSq > maxDistSq)
                    {
                        maxDistSq = dSq;
                        maxIndex = i;
                    }
                }

                if (maxIndex > 0 && maxDistSq > tolSq)
                {
                    keep[maxIndex] = true;
                    stack.Push((start, maxIndex));
                    stack.Push((maxIndex, end));
                }
            }

            for (int i = 0; i < count; i++)
            {
                if (keep[i])
                {
                    output.Add(chain[i]);
                }
            }
        }

        public bool IsFinite()
        {
            if (IsBrush)
            {
                return Brush != null && IsFiniteCoord(new CoordXZ(Width, Depth));
            }

            if (m_NonFinitePolygon)
            {
                return false;
            }

            if (IsRectangleFastPath)
            {
                return IsFiniteCoord(P0) && IsFiniteCoord(P1) && IsFiniteCoord(P2) && IsFiniteCoord(P3)
                    && !float.IsNaN(Width) && !float.IsInfinity(Width)
                    && !float.IsNaN(Depth) && !float.IsInfinity(Depth);
            }

            return m_Vertices != null
                && !float.IsNaN(MinX) && !float.IsInfinity(MinX)
                && !float.IsNaN(MaxX) && !float.IsInfinity(MaxX)
                && !float.IsNaN(MinZ) && !float.IsInfinity(MinZ)
                && !float.IsNaN(MaxZ) && !float.IsInfinity(MaxZ);
        }
    }
}
