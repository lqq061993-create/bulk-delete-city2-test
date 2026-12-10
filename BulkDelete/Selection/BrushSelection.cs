using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal enum BrushKind
    {
        Circle = 0,
        Square = 1,
        Star = 2,
    }

    internal static class BrushSettings
    {
        internal const int DefaultSize = 32;
        internal const int MinSize = 8;
        internal const int MaxSize = 128;
        internal const int Step = 8;

        internal static BrushKind GetKind(int value)
        {
            return value >= (int)BrushKind.Circle && value <= (int)BrushKind.Star
                ? (BrushKind)value : BrushKind.Circle;
        }

        internal static int GetSize(int value)
        {
            if (value <= 0) return DefaultSize;
            int clamped = Math.Min(MaxSize, Math.Max(MinSize, value));
            return (clamped + Step / 2) / Step * Step;
        }
    }

    internal readonly struct BrushSample
    {
        internal readonly CoordXZ Point;
        internal readonly bool Connected;

        internal BrushSample(CoordXZ point, bool connected)
        {
            Point = point;
            Connected = connected;
        }
    }

    internal sealed class BrushDraft
    {
        private readonly List<BrushSample> m_Samples = new List<BrushSample>();
        private bool m_ConnectNext;

        internal BrushFootprint Footprint { get; private set; }
        internal bool IsActive => Footprint != null;
        internal IReadOnlyList<BrushSample> Samples => m_Samples;

        internal bool Start(CoordXZ point, BrushKind kind, int size)
        {
            Reset();
            if (!MarqueeShapeXZ.IsFiniteCoord(point)) return false;

            Footprint = new BrushFootprint(kind, BrushSettings.GetSize(size));
            Append(point);
            return true;
        }

        internal void Append(CoordXZ point)
        {
            if (!MarqueeShapeXZ.IsFiniteCoord(point))
            {
                Break();
                return;
            }

            const float minMoveSquared = 0.05f * 0.05f;
            if (m_ConnectNext && (point - m_Samples[m_Samples.Count - 1].Point).LengthSquared() < minMoveSquared)
            {
                return;
            }

            m_Samples.Add(new BrushSample(point, m_ConnectNext));
            m_ConnectNext = true;
        }

        internal void Break() => m_ConnectNext = false;

        internal MarqueeShapeXZ Snapshot(int firstNewSample = 0)
        {
            if (!IsActive || firstNewSample >= m_Samples.Count) return default;

            // Carry the preceding stamp only when this sample continues the same sweep.
            int first = m_Samples[firstNewSample].Connected ? firstNewSample - 1 : firstNewSample;
            var samples = new BrushSample[m_Samples.Count - first];
            m_Samples.CopyTo(first, samples, 0, samples.Length);
            samples[0] = new BrushSample(samples[0].Point, false);
            return MarqueeShapeXZ.FromBrush(new BrushSelection(new BrushStroke(Footprint, samples)));
        }

        internal MarqueeShapeXZ Finish()
        {
            MarqueeShapeXZ shape = Snapshot();
            Reset();
            return shape;
        }

        internal void Reset()
        {
            Footprint = null;
            m_Samples.Clear();
            m_ConnectNext = false;
        }
    }

    internal sealed class BrushStroke
    {
        private readonly BrushSample[] m_Samples;
        private readonly BrushBounds[] m_Tree;
        private readonly int m_FirstLeaf;

        internal BrushFootprint Footprint { get; }
        internal IReadOnlyList<BrushSample> Samples => m_Samples;
        internal BrushBounds Bounds => m_Tree[1];

        internal BrushStroke(BrushFootprint footprint, BrushSample[] samples)
        {
            Footprint = footprint;
            m_Samples = samples;
            // Index contiguous portions of the captured stroke for geometric searches.
            m_FirstLeaf = 1;
            while (m_FirstLeaf < samples.Length) m_FirstLeaf *= 2;
            m_Tree = new BrushBounds[2 * m_FirstLeaf];
            for (int i = 0; i < samples.Length; i++)
            {
                m_Tree[m_FirstLeaf + i] = new BrushBounds(GetStart(i), samples[i].Point, footprint.Radius);
            }
            for (int i = m_FirstLeaf - 1; i > 0; i--)
            {
                m_Tree[i] = m_Tree[2 * i].Union(m_Tree[2 * i + 1]);
            }
        }

        private CoordXZ GetStart(int i) => m_Samples[i].Connected ? m_Samples[i - 1].Point : m_Samples[i].Point;

        internal bool Intersects(in BrushProbe probe) => IntersectsNode(1, in probe);

        private bool IntersectsNode(int index, in BrushProbe probe)
        {
            if (!m_Tree[index].Overlaps(in probe.Bounds)) return false;
            if (index < m_FirstLeaf)
            {
                return IntersectsNode(index * 2, in probe) || IntersectsNode(index * 2 + 1, in probe);
            }

            int sample = index - m_FirstLeaf;
            return Footprint.IntersectsSweep(GetStart(sample), m_Samples[sample].Point, in probe);
        }
    }

    internal sealed class BrushSelection
    {
        private readonly BrushStroke[] m_Strokes;
        internal IReadOnlyList<BrushStroke> Strokes => m_Strokes;
        internal BrushBounds Bounds { get; }

        internal BrushSelection(BrushStroke stroke) : this(new[] { stroke }, stroke.Bounds) { }

        private BrushSelection(BrushStroke[] strokes, BrushBounds bounds)
        {
            m_Strokes = strokes;
            Bounds = bounds;
        }

        internal BrushSelection Append(BrushSelection added)
        {
            var strokes = new BrushStroke[m_Strokes.Length + added.m_Strokes.Length];
            m_Strokes.CopyTo(strokes, 0);
            added.m_Strokes.CopyTo(strokes, m_Strokes.Length);
            return new BrushSelection(strokes, Bounds.Union(added.Bounds));
        }

        internal bool Intersects(in BrushProbe probe)
        {
            if (!Bounds.Overlaps(in probe.Bounds)) return false;
            foreach (BrushStroke stroke in m_Strokes)
            {
                if (stroke.Intersects(in probe)) return true;
            }
            return false;
        }
    }

    public partial struct MarqueeShapeXZ
    {
        internal bool IsBrush => Mode == MarqueeSelectionMode.Brush;

        internal static MarqueeShapeXZ FromBrush(BrushSelection selection)
        {
            BrushBounds bounds = selection.Bounds;
            return new MarqueeShapeXZ
            {
                Mode = MarqueeSelectionMode.Brush,
                Brush = selection,
                MinX = bounds.Min.X,
                MinZ = bounds.Min.Z,
                MaxX = bounds.Max.X,
                MaxZ = bounds.Max.Z,
                Width = bounds.Max.X - bounds.Min.X,
                Depth = bounds.Max.Z - bounds.Min.Z,
                Centroid = (bounds.Min + bounds.Max) * 0.5f,
            };
        }

        internal MarqueeShapeXZ AppendBrushSelection(in MarqueeShapeXZ added)
        {
            if (added.Brush == null) return this;
            return Brush == null ? added : FromBrush(Brush.Append(added.Brush));
        }
    }
}
