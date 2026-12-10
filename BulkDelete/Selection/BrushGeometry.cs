using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal readonly struct BrushBounds
    {
        internal readonly CoordXZ Min;
        internal readonly CoordXZ Max;
        private readonly bool m_HasBounds;

        internal BrushBounds(CoordXZ a, CoordXZ b, float expand = 0f)
        {
            Min = new CoordXZ(Math.Min(a.X, b.X) - expand, Math.Min(a.Z, b.Z) - expand);
            Max = new CoordXZ(Math.Max(a.X, b.X) + expand, Math.Max(a.Z, b.Z) + expand);
            m_HasBounds = MarqueeShapeXZ.IsFiniteCoord(Min) && MarqueeShapeXZ.IsFiniteCoord(Max);
        }

        internal BrushBounds Union(BrushBounds other)
        {
            if (!m_HasBounds) return other;
            if (!other.m_HasBounds) return this;
            return new BrushBounds(
                new CoordXZ(Math.Min(Min.X, other.Min.X), Math.Min(Min.Z, other.Min.Z)),
                new CoordXZ(Math.Max(Max.X, other.Max.X), Math.Max(Max.Z, other.Max.Z)));
        }

        internal bool Overlaps(in BrushBounds other)
        {
            const float tolerance = 1e-4f;
            return m_HasBounds && other.m_HasBounds &&
                   Min.X <= other.Max.X + tolerance && Max.X >= other.Min.X - tolerance &&
                   Min.Z <= other.Max.Z + tolerance && Max.Z >= other.Min.Z - tolerance;
        }
    }

    // A convex test shape with up to four corners. Point and segment probes use the same bounds tests.
    internal readonly struct BrushProbe
    {
        private readonly CoordXZ m_A, m_B, m_C, m_D;
        internal readonly int Count;
        internal readonly BrushBounds Bounds;
        internal int EdgeCount => Count == 2 ? 1 : (Count > 2 ? Count : 0);

        internal BrushProbe(CoordXZ a, CoordXZ b, CoordXZ c, CoordXZ d, int count)
        {
            m_A = a;
            m_B = b;
            m_C = c;
            m_D = d;
            Count = count;
            Bounds = count == 1 ? new BrushBounds(a, a) : new BrushBounds(a, b);
            if (count >= 3) Bounds = Bounds.Union(new BrushBounds(c, c));
            if (count == 4) Bounds = Bounds.Union(new BrushBounds(d, d));
        }

        internal CoordXZ Point(int index)
        {
            switch (index)
            {
                case 0: return m_A;
                case 1: return m_B;
                case 2: return m_C;
                default: return m_D;
            }
        }

        internal CoordXZ NextPoint(int index) => Point(index + 1 == Count ? 0 : index + 1);

        internal bool IntersectsSegment(CoordXZ a, CoordXZ b)
        {
            if (Count == 1) return MarqueeShapeXZ.SegmentsIntersect(a, b, m_A, m_A);
            if (Count >= 3 && (Contains(a) || Contains(b))) return true;
            for (int i = 0; i < EdgeCount; i++)
            {
                if (MarqueeShapeXZ.SegmentsIntersect(a, b, Point(i), NextPoint(i))) return true;
            }
            return false;
        }

        private bool Contains(CoordXZ point)
        {
            return MarqueeShapeXZ.PointInTriangle(point, m_A, m_B, m_C) ||
                   (Count == 4 && MarqueeShapeXZ.PointInTriangle(point, m_A, m_C, m_D));
        }
    }

    internal sealed class BrushFootprint
    {
        private readonly CoordXZ[] m_Outline;
        private readonly MarqueeShapeXZ m_Polygon;
        internal BrushKind Kind { get; }
        internal int Size { get; }
        internal float Radius => Size * 0.5f;
        internal IReadOnlyList<CoordXZ> Outline => m_Outline;

        internal BrushFootprint(BrushKind kind, int size)
        {
            Kind = kind;
            Size = size;
            float r = Radius;
            if (kind == BrushKind.Square)
            {
                m_Outline = new[] { new CoordXZ(-r, -r), new CoordXZ(r, -r), new CoordXZ(r, r), new CoordXZ(-r, r) };
            }
            else
            {
                int count = kind == BrushKind.Star ? 10 : 32;
                m_Outline = new CoordXZ[count];
                for (int i = 0; i < count; i++)
                {
                    double angle = i * 2 * Math.PI / count;
                    float length = kind == BrushKind.Star && i % 2 != 0 ? r * 0.45f : r;
                    m_Outline[i] = new CoordXZ(length * (float)Math.Sin(angle), length * (float)Math.Cos(angle));
                }
            }
            if (kind != BrushKind.Circle) m_Polygon = MarqueeShapeXZ.FromPolygon(m_Outline);
        }

        internal bool IntersectsSweep(CoordXZ from, CoordXZ to, in BrushProbe probe)
        {
            return Kind == BrushKind.Circle
                ? IntersectsCapsule(from, to, in probe)
                : IntersectsPolygonSweep(from, to, in probe);
        }

        private bool IntersectsCapsule(CoordXZ from, CoordXZ to, in BrushProbe probe)
        {
            float radiusSquared = Radius * Radius;
            for (int i = 0; i < probe.Count; i++)
            {
                if (MarqueeShapeXZ.PointToSegmentDistSq(from, to, probe.Point(i)) <= radiusSquared) return true;
            }
            if (probe.Count == 1) return false;
            if (probe.IntersectsSegment(from, to)) return true;

            for (int i = 0; i < probe.EdgeCount; i++)
            {
                CoordXZ a = probe.Point(i);
                CoordXZ b = probe.NextPoint(i);
                if (MarqueeShapeXZ.PointToSegmentDistSq(a, b, from) <= radiusSquared ||
                    MarqueeShapeXZ.PointToSegmentDistSq(a, b, to) <= radiusSquared) return true;
            }
            return false;
        }

        private bool IntersectsPolygonSweep(CoordXZ from, CoordXZ to, in BrushProbe probe)
        {
            // Test probe corners in the moving brush's coordinates. The rest of the swept
            // boundary consists of the end outlines and the paths of their vertices.
            for (int i = 0; i < probe.Count; i++)
            {
                CoordXZ point = probe.Point(i);
                if (m_Polygon.IntersectsSegment(point - from, point - to)) return true;
            }
            if (probe.Count == 1) return false;

            bool moving = (to - from).LengthSquared() > 0f;
            for (int i = 0; i < m_Outline.Length; i++)
            {
                CoordXZ vertex = m_Outline[i];
                CoordXZ next = m_Outline[(i + 1) % m_Outline.Length];
                if (probe.IntersectsSegment(from + vertex, from + next)) return true;
                if (moving && (probe.IntersectsSegment(to + vertex, to + next) ||
                               probe.IntersectsSegment(from + vertex, to + vertex))) return true;
            }
            return false;
        }
    }
}
