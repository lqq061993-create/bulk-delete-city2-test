using System;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static void TestBrushOverlay()
        {
            var geometry = new BrushOverlayGeometry();
            var draft = new BrushDraft();
            draft.Start(default, BrushKind.Circle, 32);
            draft.Append(new CoordXZ(80, 0));

            AssertTrue(geometry.Update(null, draft), "Brush overlay builds a live sweep");
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(40, 14)), "Round brush fills the width along the sweep");
            AssertEqual(0, CountBrushFillAt(geometry, new CoordXZ(-14, 14)), "Round brush preserves its rounded cap");
            AssertEqual(0, CountBrushFillAt(geometry, new CoordXZ(40, 17)), "Round brush excludes points outside its radius");
            AssertTrue(!geometry.Update(null, draft), "An unchanged draft reuses the same overlay geometry");

            draft.Append(default);
            AssertTrue(!geometry.Update(null, draft), "Retracing the same sweep does not change unioned geometry");
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(40, 8)), "Overlapping sweeps do not double the fill");
            AssertTrue(!HasBrushOutlineNear(geometry, new CoordXZ(40, 8)), "Overlapping sweeps have no interior contour");

            draft.Break();
            draft.Append(new CoordXZ(160, 0));
            AssertTrue(geometry.Update(null, draft), "A stamp across UI updates the overlay");
            AssertEqual(0, CountBrushFillAt(geometry, new CoordXZ(120, 0)), "Inactive pointer samples leave a gap");
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(160, 0)), "A sample after the gap paints its full footprint");

            BrushSelection finished = draft.Finish().Brush;
            AssertTrue(geometry.Update(finished, null), "Release builds the retained brush area");
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(40, 14)), "The middle of the sweep survives release");
            AssertEqual(0, CountBrushFillAt(geometry, new CoordXZ(120, 0)), "The gap survives release");
            AssertTrue(!geometry.Update(finished, null), "An unchanged retained brush reuses the overlay");

            draft.Start(default, BrushKind.Square, 32);
            draft.Append(new CoordXZ(100, 100));
            geometry.Update(null, draft);
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(60, 40)), "Square brush sweeps its corners on a diagonal");
            AssertEqual(0, CountBrushFillAt(geometry, new CoordXZ(45, 80)), "A diagonal does not fill the square sweep's bounds");

            draft.Start(default, BrushKind.Star, 32);
            geometry.Update(null, draft);
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(0, 14)), "Star brush fills its tip");
            AssertEqual(0, CountBrushFillAt(geometry, new CoordXZ(7.5f, 10.5f)), "Star brush keeps its notch open");
            draft.Append(new CoordXZ(80, 0));
            geometry.Update(null, draft);
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(40, 14)), "The star's tip sweeps continuously");

            geometry.Update(finished, draft);
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(40, 8)), "Draft and retained coverage share a single fill");
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(160, 0)), "An earlier separate stamp stays visible");
            BrushSelection combined = finished.Append(draft.Finish().Brush);
            AssertTrue(geometry.Update(combined, null), "An appended immutable selection refreshes the cache key");
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(40, 8)), "Overlapping retained strokes share a single fill");
            AssertTrue(!HasBrushOutlineNear(geometry, new CoordXZ(40, 8)), "Overlapping retained strokes have no interior contour");
            AssertEqual(0, CountBrushFillAt(geometry, new CoordXZ(120, 0)), "A gap between retained strokes stays open");

            draft.Start(new CoordXZ(-12000f, -12000f), BrushKind.Star, 8);
            draft.Break();
            draft.Append(new CoordXZ(12000f, 12000f));
            geometry.Update(draft.Finish().Brush, null);
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(-12000f, -11997f)), "A far-separated minimum-size star retains its tip");
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(12000f, 12000f)), "The far-separated sample is visible");
            AssertEqual(0, CountBrushFillAt(geometry, default), "A map-wide gap creates no overlay in between");

            draft.Start(new CoordXZ(-900f, -900f), BrushKind.Circle, 8);
            draft.Append(new CoordXZ(900f, 900f));
            draft.Break();
            draft.Append(new CoordXZ(-1200f, 1248f));
            geometry.Update(draft.Finish().Brush, null);
            AssertEqual(1, CountBrushFillAt(geometry, default), "The smallest diagonal brush survives band coarsening");
            AssertEqual(1, CountBrushFillAt(geometry, new CoordXZ(-1200f, 1248f)), "A small isolated stamp survives band coarsening");
            AssertEqual(0, CountBrushFillAt(geometry, new CoordXZ(0f, 40f)), "Coarsening does not widen the diagonal sweep's bounds");
            AssertTrue(geometry.Update(null, null) && geometry.FillStrips.Count == 0 && geometry.OutlineSegments.Count == 0,
                "Clearing retained brush selection clears projected inputs");

            draft.Start(new CoordXZ(-600f, -600f), BrushKind.Circle, 8);
            draft.Append(new CoordXZ(600f, 600f));
            geometry.Update(draft.Finish().Brush, null);
            const int fillAllowance = 800;
            int visibleCount = geometry.FillStrips.Count;
            AssertTrue(visibleCount > fillAllowance, "A 1,200 m diagonal puts the brush overlay over budget");
            int first = BrushOverlayGeometry.SelectDrawIndex(0, fillAllowance, visibleCount);
            int middle = BrushOverlayGeometry.SelectDrawIndex(fillAllowance / 2, fillAllowance, visibleCount);
            int last = BrushOverlayGeometry.SelectDrawIndex(fillAllowance - 1, fillAllowance, visibleCount);
            AssertTrue(geometry.FillStrips[first].Center.A.Z < -598f, "The capped fill keeps the start of the diagonal");
            AssertTrue(Math.Abs(geometry.FillStrips[middle].Center.A.Z) < 4f, "The capped fill samples the middle of the diagonal");
            AssertTrue(geometry.FillStrips[last].Center.A.Z > 598f, "The capped fill keeps the end of the diagonal");
            AssertEqual(4, BrushOverlayGeometry.SelectDrawIndex(0, 1, 9), "One remaining draw samples the middle");
            AssertEqual(3, BrushOverlayGeometry.SelectDrawIndex(3, 4, 4), "Sufficient budget draws every visible primitive");
        }

        private static int CountBrushFillAt(BrushOverlayGeometry geometry, CoordXZ point)
        {
            int count = 0;
            foreach (BrushOverlayStrip strip in geometry.FillStrips)
            {
                CoordXZ a = strip.Center.A;
                CoordXZ b = strip.Center.B;
                float dx = a.X == b.X ? strip.Width * 0.5f : 0f;
                float dz = a.Z == b.Z ? strip.Width * 0.5f : 0f;
                if (point.X >= Math.Min(a.X, b.X) - dx && point.X < Math.Max(a.X, b.X) + dx &&
                    point.Z >= Math.Min(a.Z, b.Z) - dz && point.Z < Math.Max(a.Z, b.Z) + dz)
                {
                    count++;
                }
            }
            return count;
        }

        private static bool HasBrushOutlineNear(BrushOverlayGeometry geometry, CoordXZ point)
        {
            foreach (SegmentXZ edge in geometry.OutlineSegments)
            {
                if (MarqueeShapeXZ.PointToSegmentDistSq(edge.A, edge.B, point) < 0.25f) return true;
            }
            return false;
        }
    }
}
