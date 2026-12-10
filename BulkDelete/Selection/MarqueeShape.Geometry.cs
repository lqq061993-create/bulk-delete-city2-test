using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public partial struct MarqueeShapeXZ
    {
        public bool IsUsable(float minSpanMeters = 0.5f)
        {
            if (!IsFinite())
            {
                return false;
            }

            if (IsBrush) return Math.Min(Width, Depth) >= minSpanMeters;

            if (IsRectangleFastPath)
            {
                float minSide = Math.Max(0.25f, minSpanMeters * 0.6f);
                float diag = (float)Math.Sqrt(Width * Width + Depth * Depth);
                return Math.Min(Width, Depth) >= minSide && diag >= minSpanMeters;
            }

            return m_Vertices != null
                && m_Vertices.Length >= 3
                && !m_SelfIntersecting
                && Math.Max(Width, Depth) >= minSpanMeters
                && AreaSqMeters >= MinPolygonAreaSqMeters;
        }

        internal bool HasMovedFrom(in MarqueeShapeXZ previous, float minMeters)
        {
            if (IsBrush) return !ReferenceEquals(Brush, previous.Brush);

            if (Mode != previous.Mode || VertexCount != previous.VertexCount)
            {
                return true;
            }

            float limit = minMeters * minMeters;
            if (IsRectangleFastPath)
            {
                return (P0 - previous.P0).LengthSquared() >= limit ||
                       (P1 - previous.P1).LengthSquared() >= limit ||
                       (P2 - previous.P2).LengthSquared() >= limit ||
                       (P3 - previous.P3).LengthSquared() >= limit;
            }

            if (m_Vertices == null || previous.m_Vertices == null)
            {
                return m_Vertices != previous.m_Vertices;
            }

            for (int i = 0; i < m_Vertices.Length; i++)
            {
                if ((m_Vertices[i] - previous.m_Vertices[i]).LengthSquared() >= limit)
                {
                    return true;
                }
            }
            return false;
        }

        public bool ContainsPoint(CoordXZ p)
        {
            if (IsBrush) return Brush != null && Brush.Intersects(new BrushProbe(p, default, default, default, 1));

            if (IsRectangleFastPath)
            {
                return ContainsPointFastRect(p);
            }

            return ContainsPointPolygon(p);
        }

        private bool ContainsPointFastRect(CoordXZ p)
        {
            if (!IsFinite())
            {
                return false;
            }

            if (p.X < MinX - 1e-4f || p.X > MaxX + 1e-4f || p.Z < MinZ - 1e-4f || p.Z > MaxZ + 1e-4f)
            {
                return false;
            }

            float areaTwice = Math.Abs(CoordXZ.Cross(P1 - P0, P3 - P0));
            if (areaTwice < 1e-5f)
            {
                return false;
            }

            float eps = Math.Max(1e-4f, areaTwice * 1e-5f);
            float c0 = CoordXZ.Cross(P1 - P0, p - P0);
            float c1 = CoordXZ.Cross(P2 - P1, p - P1);
            float c2 = CoordXZ.Cross(P3 - P2, p - P2);
            float c3 = CoordXZ.Cross(P0 - P3, p - P3);

            bool allNonNeg = c0 >= -eps && c1 >= -eps && c2 >= -eps && c3 >= -eps;
            bool allNonPos = c0 <= eps && c1 <= eps && c2 <= eps && c3 <= eps;
            return allNonNeg || allNonPos;
        }

        private bool ContainsPointPolygon(CoordXZ p)
        {
            if (!IsFinite() || m_Vertices == null || m_Vertices.Length < 3 || AreaSqMeters < 1e-4f)
            {
                return false;
            }

            if (p.X < MinX - 1e-4f || p.X > MaxX + 1e-4f || p.Z < MinZ - 1e-4f || p.Z > MaxZ + 1e-4f)
            {
                return false;
            }

            int n = m_Vertices.Length;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                CoordXZ a = m_Vertices[j];
                CoordXZ b = m_Vertices[i];

                if (PointToSegmentDistSq(a, b, p) <= 1e-6f)
                {
                    return true;
                }

                if ((a.Z > p.Z) != (b.Z > p.Z))
                {
                    float xCross = a.X + (p.Z - a.Z) * (b.X - a.X) / (b.Z - a.Z);
                    if (p.X < xCross)
                    {
                        inside = !inside;
                    }
                }
            }

            return inside;
        }

        public bool IntersectsSegment(CoordXZ a, CoordXZ b)
        {
            if (IsBrush)
            {
                return Brush != null && IsFiniteCoord(a) && IsFiniteCoord(b) &&
                       Brush.Intersects(new BrushProbe(a, b, default, default, 2));
            }

            if (!IsFinite())
            {
                return false;
            }

            if (Math.Max(a.X, b.X) < MinX - 1e-4f || Math.Min(a.X, b.X) > MaxX + 1e-4f ||
                Math.Max(a.Z, b.Z) < MinZ - 1e-4f || Math.Min(a.Z, b.Z) > MaxZ + 1e-4f)
            {
                return false;
            }

            if (IsRectangleFastPath)
            {
                if (ContainsPointFastRect(a) || ContainsPointFastRect(b) ||
                    ContainsPointFastRect(new CoordXZ((a.X + b.X) * 0.5f, (a.Z + b.Z) * 0.5f)))
                {
                    return true;
                }

                return SegmentsIntersect(a, b, P0, P1)
                    || SegmentsIntersect(a, b, P1, P2)
                    || SegmentsIntersect(a, b, P2, P3)
                    || SegmentsIntersect(a, b, P3, P0);
            }

            if (ContainsPointPolygon(a) || ContainsPointPolygon(b) ||
                ContainsPointPolygon(new CoordXZ((a.X + b.X) * 0.5f, (a.Z + b.Z) * 0.5f)))
            {
                return true;
            }

            if (m_Vertices == null || m_Vertices.Length < 3 || AreaSqMeters < 1e-4f)
            {
                return false;
            }

            int n = m_Vertices.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                if (SegmentsIntersect(a, b, m_Vertices[j], m_Vertices[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public bool IntersectsAabb(float minX, float maxX, float minZ, float maxZ)
        {
            if (IsBrush)
            {
                return Brush != null && minX <= maxX && minZ <= maxZ &&
                       IsFiniteCoord(new CoordXZ(minX, minZ)) && IsFiniteCoord(new CoordXZ(maxX, maxZ)) &&
                       Brush.Intersects(new BrushProbe(new CoordXZ(minX, minZ), new CoordXZ(maxX, minZ),
                           new CoordXZ(maxX, maxZ), new CoordXZ(minX, maxZ), 4));
            }

            if (!IsFinite() || maxX < MinX || minX > MaxX || maxZ < MinZ || minZ > MaxZ)
            {
                return false;
            }

            if (IsRectangleFastPath)
            {
                if (ContainsPointFastRect(new CoordXZ(minX, minZ)) || ContainsPointFastRect(new CoordXZ(maxX, minZ))
                    || ContainsPointFastRect(new CoordXZ(maxX, maxZ)) || ContainsPointFastRect(new CoordXZ(minX, maxZ))
                    || ContainsPointFastRect(new CoordXZ((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f)))
                {
                    return true;
                }

                if (PointInAabb(P0, minX, maxX, minZ, maxZ) || PointInAabb(P1, minX, maxX, minZ, maxZ)
                    || PointInAabb(P2, minX, maxX, minZ, maxZ) || PointInAabb(P3, minX, maxX, minZ, maxZ))
                {
                    return true;
                }

                CoordXZ r0 = new CoordXZ(minX, minZ);
                CoordXZ r1 = new CoordXZ(maxX, minZ);
                CoordXZ r2 = new CoordXZ(maxX, maxZ);
                CoordXZ r3 = new CoordXZ(minX, maxZ);
                return IntersectsSegment(r0, r1) || IntersectsSegment(r1, r2)
                    || IntersectsSegment(r2, r3) || IntersectsSegment(r3, r0);
            }

            if (m_Vertices == null || m_Vertices.Length < 3 || AreaSqMeters < 1e-4f)
            {
                return false;
            }

            if (ContainsPointPolygon(new CoordXZ(minX, minZ)) || ContainsPointPolygon(new CoordXZ(maxX, minZ))
                || ContainsPointPolygon(new CoordXZ(maxX, maxZ)) || ContainsPointPolygon(new CoordXZ(minX, maxZ))
                || ContainsPointPolygon(new CoordXZ((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f)))
            {
                return true;
            }

            int n = m_Vertices.Length;
            for (int i = 0; i < n; i++)
            {
                if (PointInAabb(m_Vertices[i], minX, maxX, minZ, maxZ))
                {
                    return true;
                }
            }

            CoordXZ a0 = new CoordXZ(minX, minZ);
            CoordXZ a1 = new CoordXZ(maxX, minZ);
            CoordXZ a2 = new CoordXZ(maxX, maxZ);
            CoordXZ a3 = new CoordXZ(minX, maxZ);
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                CoordXZ va = m_Vertices[j];
                CoordXZ vb = m_Vertices[i];
                if (SegmentsIntersect(va, vb, a0, a1) ||
                    SegmentsIntersect(va, vb, a1, a2) ||
                    SegmentsIntersect(va, vb, a2, a3) ||
                    SegmentsIntersect(va, vb, a3, a0))
                {
                    return true;
                }
            }

            return false;
        }

        public bool IntersectsTriangle(CoordXZ t0, CoordXZ t1, CoordXZ t2)
        {
            if (!IsFinite() || !IsFiniteCoord(t0) || !IsFiniteCoord(t1) || !IsFiniteCoord(t2))
            {
                return false;
            }

            if (IsBrush) return Brush.Intersects(new BrushProbe(t0, t1, t2, default, 3));

            float tMinX = Math.Min(t0.X, Math.Min(t1.X, t2.X));
            float tMaxX = Math.Max(t0.X, Math.Max(t1.X, t2.X));
            float tMinZ = Math.Min(t0.Z, Math.Min(t1.Z, t2.Z));
            float tMaxZ = Math.Max(t0.Z, Math.Max(t1.Z, t2.Z));
            if (tMaxX < MinX || tMinX > MaxX || tMaxZ < MinZ || tMinZ > MaxZ)
            {
                return false;
            }

            if (IsRectangleFastPath)
            {
                if (ContainsPointFastRect(t0) || ContainsPointFastRect(t1) || ContainsPointFastRect(t2))
                {
                    return true;
                }

                if (PointInTriangle(P0, t0, t1, t2) || PointInTriangle(P1, t0, t1, t2)
                    || PointInTriangle(P2, t0, t1, t2) || PointInTriangle(P3, t0, t1, t2))
                {
                    return true;
                }

                return IntersectsSegment(t0, t1) || IntersectsSegment(t1, t2) || IntersectsSegment(t2, t0);
            }

            if (m_Vertices == null || m_Vertices.Length < 3 || AreaSqMeters < 1e-4f)
            {
                return false;
            }

            if (ContainsPointPolygon(t0) || ContainsPointPolygon(t1) || ContainsPointPolygon(t2))
            {
                return true;
            }

            int n = m_Vertices.Length;
            for (int i = 0; i < n; i++)
            {
                if (PointInTriangle(m_Vertices[i], t0, t1, t2))
                {
                    return true;
                }
            }

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                CoordXZ va = m_Vertices[j];
                CoordXZ vb = m_Vertices[i];
                if (SegmentsIntersect(va, vb, t0, t1) ||
                    SegmentsIntersect(va, vb, t1, t2) ||
                    SegmentsIntersect(va, vb, t2, t0))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Tests overlap between this marquee shape and an oriented 2D box/parallelogram
        /// centered at <paramref name="center"/> with half-extent vectors <paramref name="halfU"/> and <paramref name="halfV"/>.
        /// Rectangle mode executes the exact O(1) 4-axis SAT fast path; general polygons use
        /// O(N) Odd-Even containment + boundary segment intersection (supports concave & figure-8 shapes).
        /// </summary>
        public bool IntersectsOrientedRect(CoordXZ center, CoordXZ halfU, CoordXZ halfV)
        {
            if (!IsFinite() || !IsFiniteCoord(center) || !IsFiniteCoord(halfU) || !IsFiniteCoord(halfV))
            {
                return false;
            }

            if (IsBrush)
            {
                return Brush.Intersects(new BrushProbe(center - halfU - halfV, center + halfU - halfV,
                    center + halfU + halfV, center - halfU + halfV, 4));
            }

            float extX = Math.Abs(halfU.X) + Math.Abs(halfV.X);
            float extZ = Math.Abs(halfU.Z) + Math.Abs(halfV.Z);
            if (center.X + extX < MinX - 1e-4f || center.X - extX > MaxX + 1e-4f ||
                center.Z + extZ < MinZ - 1e-4f || center.Z - extZ > MaxZ + 1e-4f)
            {
                return false;
            }

            if (IsRectangleFastPath)
            {
                float areaTwice = Math.Abs(CoordXZ.Cross(P1 - P0, P3 - P0));
                if (areaTwice < 1e-5f)
                {
                    return false;
                }

                CoordXZ qRight = Right;
                CoordXZ qForward = Forward;
                if (qRight.LengthSquared() < 1e-6f || qForward.LengthSquared() < 1e-6f)
                {
                    CoordXZ e0 = P1 - P0;
                    CoordXZ e1 = P3 - P0;
                    float l0 = e0.Length();
                    float l1 = e1.Length();
                    if (l0 < 1e-5f || l1 < 1e-5f)
                    {
                        return false;
                    }
                    qRight = e0 * (1f / l0);
                    qForward = e1 * (1f / l1);
                }

                CoordXZ qCenter = new CoordXZ((P0.X + P2.X) * 0.5f, (P0.Z + P2.Z) * 0.5f);
                CoordXZ diff = center - qCenter;
                float halfW = Width * 0.5f;
                float halfD = Depth * 0.5f;

                if (IsSeparatedOnAxis(diff, qRight, qRight, qForward, halfW, halfD, halfU, halfV)) return false;
                if (IsSeparatedOnAxis(diff, qForward, qRight, qForward, halfW, halfD, halfU, halfV)) return false;
                if (IsSeparatedOnAxis(diff, new CoordXZ(-halfU.Z, halfU.X), qRight, qForward, halfW, halfD, halfU, halfV)) return false;
                if (IsSeparatedOnAxis(diff, new CoordXZ(-halfV.Z, halfV.X), qRight, qForward, halfW, halfD, halfU, halfV)) return false;

                return true;
            }

            if (m_Vertices == null || m_Vertices.Length < 3 || AreaSqMeters < 1e-4f)
            {
                return false;
            }

            CoordXZ c0 = center - halfU - halfV;
            CoordXZ c1 = center + halfU - halfV;
            CoordXZ c2 = center + halfU + halfV;
            CoordXZ c3 = center - halfU + halfV;

            if (ContainsPointPolygon(center) ||
                ContainsPointPolygon(c0) ||
                ContainsPointPolygon(c1) ||
                ContainsPointPolygon(c2) ||
                ContainsPointPolygon(c3))
            {
                return true;
            }

            int n = m_Vertices.Length;
            for (int i = 0; i < n; i++)
            {
                CoordXZ v = m_Vertices[i];
                if (PointInTriangle(v, c0, c1, c2) || PointInTriangle(v, c0, c2, c3))
                {
                    return true;
                }
            }

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                CoordXZ va = m_Vertices[j];
                CoordXZ vb = m_Vertices[i];
                if (SegmentsIntersect(va, vb, c0, c1) ||
                    SegmentsIntersect(va, vb, c1, c2) ||
                    SegmentsIntersect(va, vb, c2, c3) ||
                    SegmentsIntersect(va, vb, c3, c0))
                {
                    return true;
                }
            }

            return false;
        }

        private static float ComputePolygonOddEvenArea(CoordXZ[] verts, double absSignedArea, out bool hasSelfIntersection)
        {
            int n = verts.Length;
            hasSelfIntersection = false;
            if (n < 3)
            {
                return 0f;
            }

            // Detect any non-adjacent proper or touching segment crossings; simple polygons use fast shoelace directly.
            if (n <= 128)
            {
                for (int i = 0; i < n && !hasSelfIntersection; i++)
                {
                    CoordXZ a1 = verts[i];
                    CoordXZ a2 = verts[(i + 1) % n];
                    for (int k = i + 2; k < n; k++)
                    {
                        if (i == 0 && k == n - 1)
                        {
                            continue;
                        }

                        CoordXZ b1 = verts[k];
                        CoordXZ b2 = verts[(k + 1) % n];
                        if (SegmentsIntersect(a1, a2, b1, b2))
                        {
                            hasSelfIntersection = true;
                            break;
                        }
                    }
                }
            }
            else
            {
                hasSelfIntersection = true;
            }

            if (!hasSelfIntersection)
            {
                return (float)absSignedArea;
            }

            // Exact Odd-Even slab integral over unique sorted Zs (vertices + crossings) for self-intersecting rings.
            var zLevels = new List<double>(n * 2);
            for (int i = 0; i < n; i++)
            {
                zLevels.Add(verts[i].Z);
            }

            if (n <= 128)
            {
                for (int i = 0; i < n; i++)
                {
                    CoordXZ a1 = verts[i];
                    CoordXZ a2 = verts[(i + 1) % n];
                    for (int k = i + 2; k < n; k++)
                    {
                        if (i == 0 && k == n - 1)
                        {
                            continue;
                        }

                        if (TrySegmentIntersectionZ(a1, a2, verts[k], verts[(k + 1) % n], out double zCross))
                        {
                            zLevels.Add(zCross);
                        }
                    }
                }
            }

            zLevels.Sort();
            var uniqueZ = new List<double>(zLevels.Count);
            for (int i = 0; i < zLevels.Count; i++)
            {
                if (uniqueZ.Count == 0 || zLevels[i] - uniqueZ[uniqueZ.Count - 1] > 1e-6)
                {
                    uniqueZ.Add(zLevels[i]);
                }
            }

            double totalArea = 0.0;
            var xCrossings = new List<double>(16);
            for (int s = 0; s + 1 < uniqueZ.Count; s++)
            {
                double dz = uniqueZ[s + 1] - uniqueZ[s];
                if (dz <= 1e-6)
                {
                    continue;
                }

                double zMid = 0.5 * (uniqueZ[s] + uniqueZ[s + 1]);
                xCrossings.Clear();
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    double z0 = verts[j].Z;
                    double z1 = verts[i].Z;
                    if ((z0 > zMid) != (z1 > zMid))
                    {
                        double x = verts[j].X + (zMid - z0) * (verts[i].X - verts[j].X) / (z1 - z0);
                        xCrossings.Add(x);
                    }
                }

                xCrossings.Sort();
                for (int m = 0; m + 1 < xCrossings.Count; m += 2)
                {
                    totalArea += (xCrossings[m + 1] - xCrossings[m]) * dz;
                }
            }

            return (float)totalArea;
        }

        private static bool TrySegmentIntersectionZ(CoordXZ a, CoordXZ b, CoordXZ c, CoordXZ d, out double zCross)
        {
            zCross = 0.0;
            double bax = b.X - a.X;
            double baz = b.Z - a.Z;
            double dcx = d.X - c.X;
            double dcz = d.Z - c.Z;
            double denom = bax * dcz - baz * dcx;
            if (Math.Abs(denom) < 1e-9)
            {
                return false;
            }

            double cax = c.X - a.X;
            double caz = c.Z - a.Z;
            double t = (cax * dcz - caz * dcx) / denom;
            double u = (cax * baz - caz * bax) / denom;
            if (t >= -1e-6 && t <= 1.0 + 1e-6 && u >= -1e-6 && u <= 1.0 + 1e-6)
            {
                zCross = a.Z + t * baz;
                return !double.IsNaN(zCross) && !double.IsInfinity(zCross);
            }

            return false;
        }

        internal static float PointToSegmentDistSq(CoordXZ a, CoordXZ b, CoordXZ p)
        {
            float abx = b.X - a.X;
            float abz = b.Z - a.Z;
            float lenSq = abx * abx + abz * abz;
            if (lenSq <= 1e-8f)
            {
                return (p - a).LengthSquared();
            }

            float t = ((p.X - a.X) * abx + (p.Z - a.Z) * abz) / lenSq;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;

            float dx = (a.X + t * abx) - p.X;
            float dz = (a.Z + t * abz) - p.Z;
            return dx * dx + dz * dz;
        }

        private static bool IsSeparatedOnAxis(
            CoordXZ diff,
            CoordXZ axis,
            CoordXZ qRight,
            CoordXZ qForward,
            float halfW,
            float halfD,
            CoordXZ halfU,
            CoordXZ halfV)
        {
            float lenSq = axis.LengthSquared();
            if (lenSq < 1e-8f)
            {
                return false;
            }

            CoordXZ n = axis * (1f / (float)Math.Sqrt(lenSq));
            float dist = Math.Abs(CoordXZ.Dot(diff, n));
            float qProj = halfW * Math.Abs(CoordXZ.Dot(qRight, n)) + halfD * Math.Abs(CoordXZ.Dot(qForward, n));
            float bProj = Math.Abs(CoordXZ.Dot(halfU, n)) + Math.Abs(CoordXZ.Dot(halfV, n));
            return dist > qProj + bProj + 1e-4f;
        }

        internal static bool IsFiniteCoord(CoordXZ p)
        {
            return !float.IsNaN(p.X) && !float.IsInfinity(p.X) && !float.IsNaN(p.Z) && !float.IsInfinity(p.Z);
        }

        private static bool PointInAabb(CoordXZ p, float minX, float maxX, float minZ, float maxZ)
        {
            return p.X >= minX && p.X <= maxX && p.Z >= minZ && p.Z <= maxZ;
        }

        internal static bool PointInTriangle(CoordXZ p, CoordXZ a, CoordXZ b, CoordXZ c)
        {
            // Degenerate triangles can still intersect along their edges.
            if (Math.Abs(CoordXZ.Cross(b - a, c - a)) <= 1e-6f)
            {
                return false;
            }

            float d0 = CoordXZ.Cross(b - a, p - a);
            float d1 = CoordXZ.Cross(c - b, p - b);
            float d2 = CoordXZ.Cross(a - c, p - c);
            bool hasNeg = d0 < -1e-5f || d1 < -1e-5f || d2 < -1e-5f;
            bool hasPos = d0 > 1e-5f || d1 > 1e-5f || d2 > 1e-5f;
            return !(hasNeg && hasPos);
        }

        internal static bool SegmentsIntersect(CoordXZ a, CoordXZ b, CoordXZ c, CoordXZ d)
        {
            if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) || Math.Max(c.X, d.X) < Math.Min(a.X, b.X) ||
                Math.Max(a.Z, b.Z) < Math.Min(c.Z, d.Z) || Math.Max(c.Z, d.Z) < Math.Min(a.Z, b.Z))
            {
                return false;
            }

            float d1 = CoordXZ.Cross(b - a, c - a);
            float d2 = CoordXZ.Cross(b - a, d - a);
            float d3 = CoordXZ.Cross(d - c, a - c);
            float d4 = CoordXZ.Cross(d - c, b - c);

            if (((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) &&
                ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f)))
            {
                return true;
            }

            const float eps = 1e-5f;
            return (Math.Abs(d1) <= eps && OnSegment(a, b, c))
                || (Math.Abs(d2) <= eps && OnSegment(a, b, d))
                || (Math.Abs(d3) <= eps && OnSegment(c, d, a))
                || (Math.Abs(d4) <= eps && OnSegment(c, d, b));
        }

        private static bool OnSegment(CoordXZ a, CoordXZ b, CoordXZ p)
        {
            return p.X >= Math.Min(a.X, b.X) - 1e-5f && p.X <= Math.Max(a.X, b.X) + 1e-5f
                && p.Z >= Math.Min(a.Z, b.Z) - 1e-5f && p.Z <= Math.Max(a.Z, b.Z) + 1e-5f;
        }
    }
}
