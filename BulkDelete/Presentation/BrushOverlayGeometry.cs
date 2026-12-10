using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal readonly struct BrushOverlayStrip
    {
        internal readonly SegmentXZ Center;
        internal readonly float Width;

        internal BrushOverlayStrip(CoordXZ start, CoordXZ end, float width)
        {
            Center = new SegmentXZ(start, end);
            Width = width;
        }
    }

    // Projected game overlays can only fill circles and flat-ended lines. Sample the actual
    // sweeps in narrow Z bands and merge each band's spans before creating draw primitives.
    internal sealed class BrushOverlayGeometry
    {
        private readonly struct Interval
        {
            internal readonly float Min;
            internal readonly float Max;

            internal Interval(float min, float max)
            {
                Min = min;
                Max = max;
            }
        }

        private const int TargetBandCount = 384;
        private const float MinLineLength = 0.01f;
        private readonly SortedDictionary<int, List<Interval>> m_Bands = new SortedDictionary<int, List<Interval>>();
        private readonly List<float> m_Crossings = new List<float>(10);
        private BrushSelection m_Selection;
        private BrushFootprint m_DraftFootprint;
        private int m_DraftSampleCount;
        private float m_BandWidth = 1f;

        internal int SmallestBrushSize { get; private set; } = BrushSettings.DefaultSize;
        internal readonly List<BrushOverlayStrip> FillStrips = new List<BrushOverlayStrip>();
        internal readonly List<SegmentXZ> OutlineSegments = new List<SegmentXZ>();

        internal static int SelectDrawIndex(int drawIndex, int drawCount, int visibleCount)
        {
            if (drawCount == visibleCount) return drawIndex;
            if (drawCount == 1) return visibleCount / 2;
            // Sample the inclusive range so a capped draw keeps both ends of the area.
            return (int)((long)drawIndex * (visibleCount - 1) / (drawCount - 1));
        }

        internal bool Update(BrushSelection selection, BrushDraft draft)
        {
            BrushFootprint draftFootprint = draft?.Footprint;
            int sampleCount = draftFootprint == null ? 0 : draft.Samples.Count;
            bool reset = !ReferenceEquals(m_Selection, selection) || !ReferenceEquals(m_DraftFootprint, draftFootprint);
            if (!reset && sampleCount == m_DraftSampleCount) return false;

            if (reset)
            {
                m_Selection = selection;
                m_DraftFootprint = draftFootprint;
                int smallest = draftFootprint?.Size ?? BrushSettings.MaxSize;
                if (selection != null)
                {
                    foreach (BrushStroke stroke in selection.Strokes) smallest = Math.Min(smallest, stroke.Footprint.Size);
                }
                SmallestBrushSize = smallest;
                m_BandWidth = Math.Min(2f, smallest / 16f);
                RebuildCoverage(draft);
            }
            else if (!AppendSamples(draftFootprint, draft.Samples, m_DraftSampleCount))
            {
                m_DraftSampleCount = sampleCount;
                return false;
            }

            m_DraftSampleCount = sampleCount;
            // Keep at least six bands across the smallest brush, even for a map-wide sweep.
            while (m_Bands.Count > TargetBandCount && m_BandWidth * 2f <= SmallestBrushSize / 6f)
            {
                m_BandWidth *= 2f;
                RebuildCoverage(draft);
            }
            BuildPrimitives();
            return true;
        }

        private void RebuildCoverage(BrushDraft draft)
        {
            m_Bands.Clear();
            if (m_Selection != null)
            {
                foreach (BrushStroke stroke in m_Selection.Strokes) AppendSamples(stroke.Footprint, stroke.Samples, 0);
            }
            if (m_DraftFootprint != null) AppendSamples(m_DraftFootprint, draft.Samples, 0);
        }

        private bool AppendSamples(BrushFootprint footprint, IReadOnlyList<BrushSample> samples, int start)
        {
            bool changed = false;
            for (int i = start; i < samples.Count; i++)
            {
                CoordXZ to = samples[i].Point;
                CoordXZ from = i > 0 && samples[i].Connected ? samples[i - 1].Point : to;
                // Order the endpoints consistently so retracing a sweep gives the same spans.
                if (from.Z > to.Z || (from.Z == to.Z && from.X > to.X)) (from, to) = (to, from);
                switch (footprint.Kind)
                {
                    case BrushKind.Circle:
                        changed |= AddDisc(from, footprint.Radius);
                        CoordXZ move = to - from;
                        float length = move.Length();
                        if (length > 0f)
                        {
                            CoordXZ side = new CoordXZ(-move.Z, move.X) * (footprint.Radius / length);
                            changed |= AddDisc(to, footprint.Radius);
                            changed |= AddQuad(from - side, from + side, to + side, to - side);
                        }
                        break;
                    case BrushKind.Square:
                        changed |= AddSquareSweep(from, to, footprint.Radius);
                        break;
                    case BrushKind.Star:
                        changed |= AddStarSweep(from, to, footprint);
                        break;
                }
            }
            return changed;
        }

        private bool AddDisc(CoordXZ center, float radius)
        {
            bool changed = false;
            float radiusSquared = radius * radius;
            int last = RowAt(center.Z + radius);
            for (int row = RowAt(center.Z - radius); row <= last; row++)
            {
                float dz = RowCenter(row) - center.Z;
                float halfWidthSquared = radiusSquared - dz * dz;
                if (halfWidthSquared <= 0f) continue;
                float halfWidth = (float)Math.Sqrt(halfWidthSquared);
                changed |= AddInterval(row, center.X - halfWidth, center.X + halfWidth);
            }
            return changed;
        }

        private bool AddSquareSweep(CoordXZ from, CoordXZ to, float radius)
        {
            bool changed = false;
            float dx = to.X - from.X;
            float dz = to.Z - from.Z;
            int last = RowAt(to.Z + radius);
            for (int row = RowAt(from.Z - radius); row <= last; row++)
            {
                float z = RowCenter(row);
                if (z < from.Z - radius || z >= to.Z + radius) continue;
                float x0 = dz > 0f ? from.X + dx * Math.Max(0f, (z - radius - from.Z) / dz) : from.X;
                float x1 = dz > 0f ? from.X + dx * Math.Min(1f, (z + radius - from.Z) / dz) : to.X;
                changed |= AddInterval(row, Math.Min(x0, x1) - radius, Math.Max(x0, x1) + radius);
            }
            return changed;
        }

        private bool AddStarSweep(CoordXZ from, CoordXZ to, BrushFootprint footprint)
        {
            // A translating polygon covers its initial interior and the regions swept by its edges.
            IReadOnlyList<CoordXZ> ring = footprint.Outline;
            bool changed = false;
            int last = RowAt(from.Z + footprint.Radius);
            for (int row = RowAt(from.Z - footprint.Radius); row <= last; row++)
            {
                m_Crossings.Clear();
                float z = RowCenter(row);
                CoordXZ prev = from + ring[ring.Count - 1];
                for (int i = 0; i < ring.Count; i++)
                {
                    CoordXZ curr = from + ring[i];
                    if (TryCrossing(prev, curr, z, out float x)) m_Crossings.Add(x);
                    prev = curr;
                }
                m_Crossings.Sort();
                for (int i = 1; i < m_Crossings.Count; i += 2)
                {
                    changed |= AddInterval(row, m_Crossings[i - 1], m_Crossings[i]);
                }
            }

            CoordXZ move = to - from;
            if (move.LengthSquared() == 0f) return changed;
            CoordXZ a = from + ring[ring.Count - 1];
            for (int i = 0; i < ring.Count; i++)
            {
                CoordXZ b = from + ring[i];
                if (CoordXZ.Cross(b - a, move) != 0f) changed |= AddQuad(a, b, b + move, a + move);
                a = b;
            }
            return changed;
        }

        private bool AddQuad(CoordXZ a, CoordXZ b, CoordXZ c, CoordXZ d)
        {
            bool changed = false;
            int first = RowAt(Math.Min(Math.Min(a.Z, b.Z), Math.Min(c.Z, d.Z)));
            int last = RowAt(Math.Max(Math.Max(a.Z, b.Z), Math.Max(c.Z, d.Z)));
            for (int row = first; row <= last; row++)
            {
                float z = RowCenter(row);
                float min = float.PositiveInfinity;
                float max = float.NegativeInfinity;
                IncludeCrossing(a, b, z, ref min, ref max);
                IncludeCrossing(b, c, z, ref min, ref max);
                IncludeCrossing(c, d, z, ref min, ref max);
                IncludeCrossing(d, a, z, ref min, ref max);
                changed |= AddInterval(row, min, max);
            }
            return changed;
        }

        private static void IncludeCrossing(CoordXZ a, CoordXZ b, float z, ref float min, ref float max)
        {
            if (!TryCrossing(a, b, z, out float x)) return;
            min = Math.Min(min, x);
            max = Math.Max(max, x);
        }

        private static bool TryCrossing(CoordXZ a, CoordXZ b, float z, out float x)
        {
            if (a.Z > b.Z) (a, b) = (b, a);
            x = 0f;
            if (z < a.Z || z >= b.Z) return false;
            x = a.X + (b.X - a.X) * ((z - a.Z) / (b.Z - a.Z));
            return true;
        }

        private int RowAt(float z) => (int)Math.Floor(z / m_BandWidth);
        private float RowCenter(int row) => (row + 0.5f) * m_BandWidth;

        private bool AddInterval(int row, float min, float max)
        {
            if (max - min <= MinLineLength) return false;
            if (!m_Bands.TryGetValue(row, out List<Interval> intervals))
            {
                m_Bands[row] = new List<Interval>(1) { new Interval(min, max) };
                return true;
            }

            int first = 0;
            while (first < intervals.Count && intervals[first].Max < min) first++;
            if (first < intervals.Count && intervals[first].Min <= min && intervals[first].Max >= max) return false;

            int end = first;
            while (end < intervals.Count && intervals[end].Min <= max)
            {
                min = Math.Min(min, intervals[end].Min);
                max = Math.Max(max, intervals[end].Max);
                end++;
            }
            if (end == first)
            {
                intervals.Insert(first, new Interval(min, max));
            }
            else
            {
                intervals[first] = new Interval(min, max);
                intervals.RemoveRange(first + 1, end - first - 1);
            }
            return true;
        }

        private void BuildPrimitives()
        {
            FillStrips.Clear();
            OutlineSegments.Clear();
            List<Interval> previous = null;
            int first = 0;
            int last = 0;
            foreach (KeyValuePair<int, List<Interval>> band in m_Bands)
            {
                bool adjacent = previous != null && band.Key == last + 1;
                if (adjacent && SameIntervals(previous, band.Value))
                {
                    last = band.Key;
                    continue;
                }

                if (previous != null)
                {
                    AppendBandRun(previous, first * m_BandWidth, (last + 1) * m_BandWidth);
                    AppendExposedEdges(previous, adjacent ? band.Value : null, (last + 1) * m_BandWidth);
                }
                AppendExposedEdges(band.Value, adjacent ? previous : null, band.Key * m_BandWidth);
                previous = band.Value;
                first = last = band.Key;
            }
            if (previous == null) return;
            AppendBandRun(previous, first * m_BandWidth, (last + 1) * m_BandWidth);
            AppendExposedEdges(previous, null, (last + 1) * m_BandWidth);
        }

        private static bool SameIntervals(List<Interval> first, List<Interval> second)
        {
            if (first.Count != second.Count) return false;
            for (int i = 0; i < first.Count; i++)
            {
                if (first[i].Min != second[i].Min || first[i].Max != second[i].Max) return false;
            }
            return true;
        }

        private void AppendBandRun(List<Interval> intervals, float z0, float z1)
        {
            foreach (Interval interval in intervals)
            {
                float width = interval.Max - interval.Min;
                float depth = z1 - z0;
                if (depth > width)
                {
                    float x = (interval.Min + interval.Max) * 0.5f;
                    FillStrips.Add(new BrushOverlayStrip(new CoordXZ(x, z0), new CoordXZ(x, z1), width));
                }
                else
                {
                    float z = (z0 + z1) * 0.5f;
                    FillStrips.Add(new BrushOverlayStrip(new CoordXZ(interval.Min, z), new CoordXZ(interval.Max, z), depth));
                }
                OutlineSegments.Add(new SegmentXZ(new CoordXZ(interval.Min, z0), new CoordXZ(interval.Min, z1)));
                OutlineSegments.Add(new SegmentXZ(new CoordXZ(interval.Max, z0), new CoordXZ(interval.Max, z1)));
            }
        }

        private void AppendExposedEdges(List<Interval> spans, List<Interval> neighbors, float z)
        {
            int neighbor = 0;
            foreach (Interval span in spans)
            {
                float start = span.Min;
                if (neighbors != null)
                {
                    while (neighbor < neighbors.Count && neighbors[neighbor].Max <= start) neighbor++;
                    for (int i = neighbor; i < neighbors.Count && neighbors[i].Min < span.Max; i++)
                    {
                        Interval covered = neighbors[i];
                        if (covered.Min - start > MinLineLength)
                            OutlineSegments.Add(new SegmentXZ(new CoordXZ(start, z), new CoordXZ(covered.Min, z)));
                        start = Math.Max(start, covered.Max);
                    }
                }
                if (span.Max - start > MinLineLength)
                    OutlineSegments.Add(new SegmentXZ(new CoordXZ(start, z), new CoordXZ(span.Max, z)));
            }
        }
    }
}
