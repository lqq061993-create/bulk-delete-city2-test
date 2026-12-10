using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static int s_Passed;

        private static int s_Failed;

        private static void AssertTrue(bool condition, string name)
        {
            if (condition)
            {
                s_Passed++;
            }
            else
            {
                s_Failed++;
                Console.Error.WriteLine("[FAIL] " + name);
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string name)
        {
            if (EqualityComparer<T>.Default.Equals(expected, actual))
            {
                s_Passed++;
            }
            else
            {
                s_Failed++;
                Console.Error.WriteLine($"[FAIL] {name}: expected={expected}, actual={actual}");
            }
        }

        private static int Main()
        {
            TestAxisAlignedQuad();
            TestCameraAlignedQuad45Deg();
            TestQuadPreviewMovement();
            TestDegenerateAndInvalidQuads();
            TestSegmentAndTriangleIntersections();
            TestClassificationAndBug1Regression();
            TestMovingOwnerAllowedButStaticOwnerRejected();
            TestSafeVsUnsafeAreaAndSafetyProtections();
            TestElevationLayerIsolation();
            TestConfirmationPolicy();
            TestMarqueeQuadCells();
            TestBuildingZoneIndependentFiltering();
            TestImportantBuildingBreakdownAndConfirmation();
            TestOrientedRectIntersection();
            TestLocalizationSymmetry();
            TestPointerDragThresholdPromotion();
            TestEscapeResolutionAndEditRetention();
            TestSingleClickHiddenRetainedClearedByEscape();
            TestColorLibraryParsingAndTripleFallback();
            TestSelectionFillColor();
            TestAssetOverlayBudgetDecimationAndPerf();
            TestInvalidGeometryFallbackHighlights();
            TestFastDragReleaseAndRightClickUiGating();
            TestDragAbortOnFocusLossAndGuards();
            TestDragReleaseAcrossUi();
            TestMarqueeShapePolygonsAndFreehand();
            TestBatch5aModeSwitchAndPolygonStateMachine();
            TestBatch5bFreehandScanlineAndAllModeTransitions();
            TestBrushSelection();
            TestBrushOverlay();
            TestHotkeyBindingsLocalizationAndUiIcons();
            TestBatch6aPresetsNetSubfiltersAndMatchSimilar();
            TestRoadFacilitySelection();
            TestCaptureAndBridge();
            TestPartialUndoGate();
            TestBatch7PureLogicHistoryImpactSoloAndGates();
            TestOwnedSafeAreaAndMovingEvaluation();

            Console.WriteLine($"Unit tests finished: passed={s_Passed}, failed={s_Failed}");
            return s_Failed == 0 ? 0 : 1;
        }

        private static void TestRoadFacilitySelection()
        {
            var shape = MarqueeShapeXZ.FromPoints(new CoordXZ(-1, -1), new CoordXZ(1, 1), default, false);
            AssertEqual(RoadFacilitySide.Left, RoadFacilityPolicy.CrosswalkSlot(in shape, new CoordXZ(0, 0), true, true),
                "A visible, inverted crossing selects the left upgrade slot");
            AssertEqual(RoadFacilitySide.Right, RoadFacilityPolicy.CrosswalkSlot(in shape, new CoordXZ(0, 0), true, false),
                "A visible, non-inverted crossing selects the right upgrade slot");
            AssertEqual(RoadFacilitySide.None, RoadFacilityPolicy.CrosswalkSlot(in shape, new CoordXZ(80, 0), true, false),
                "One road endpoint in the selection keeps the opposite crossing outside the box");
            AssertEqual(RoadFacilitySide.None, RoadFacilityPolicy.CrosswalkSlot(in shape, new CoordXZ(0, 0), false, false),
                "An endpoint without a visible crosswalk cannot gain a removal override");
            AssertEqual(0x101u, RoadFacilityPolicy.WithRemovalOverride(0x81u, 0x80u, 0x100u),
                "An explicit removal override clears its opposite and preserves unrelated upgrades");
            AssertTrue(!RoadFacilityPolicy.IsIndependentCrosswalk(false, false, false, 2),
                "A shared mid-block crossing cannot be planned as one independent road end");
            AssertTrue(!RoadFacilityPolicy.IsIndependentCrosswalk(true, true, false, 3),
                "A median-break crossing cannot be planned as one independent road end");
            AssertTrue(!RoadFacilityPolicy.IsIndependentCrosswalk(true, false, true, 2),
                "Paths and one-way connections cannot count as two-way road approaches for signal preservation");
            AssertTrue(RoadFacilityPolicy.IsIndependentCrosswalk(true, false, true, 3),
                "An ordinary signalized intersection with three compatible two-way roads supports independent removal");
        }

        private static void TestAxisAlignedQuad()
        {
            MarqueeShapeXZ q = MarqueeShapeXZ.FromPoints(
                new CoordXZ(10f, 20f),
                new CoordXZ(30f, 60f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);

            AssertTrue(q.IsUsable(), "AxisQuad.IsUsable");
            AssertTrue(Math.Abs(q.Width - 20f) < 1e-3f, "AxisQuad.Width");
            AssertTrue(Math.Abs(q.Depth - 40f) < 1e-3f, "AxisQuad.Depth");
            AssertTrue(q.ContainsPoint(new CoordXZ(20f, 40f)), "AxisQuad.CenterInside");
            AssertTrue(q.ContainsPoint(new CoordXZ(10f, 20f)), "AxisQuad.CornerInside");
            AssertTrue(!q.ContainsPoint(new CoordXZ(9.9f, 40f)), "AxisQuad.LeftOutside");
            AssertTrue(!q.ContainsPoint(new CoordXZ(20f, 60.1f)), "AxisQuad.TopOutside");

            // Reverse drag direction
            MarqueeShapeXZ rev = MarqueeShapeXZ.FromPoints(
                new CoordXZ(30f, 60f),
                new CoordXZ(10f, 20f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);
            AssertTrue(rev.IsUsable(), "ReverseDrag.IsUsable");
            AssertTrue(rev.ContainsPoint(new CoordXZ(20f, 40f)), "ReverseDrag.CenterInside");
        }

        private static void TestCameraAlignedQuad45Deg()
        {
            // Camera looking NE (1, 1) -> normalized (0.707, 0.707)
            // Drag purely along camera right axis (u=20) and forward axis (v=10)
            float invSqrt2 = (float)(1.0 / Math.Sqrt(2.0));
            CoordXZ fwd = new CoordXZ(1f, 1f);
            CoordXZ a = new CoordXZ(0f, 0f);
            // Displacement along forward*(10) + right*(20), where right=(invSqrt2, -invSqrt2)
            CoordXZ b = new CoordXZ(
                invSqrt2 * 10f + invSqrt2 * 20f,
                invSqrt2 * 10f - invSqrt2 * 20f);

            MarqueeShapeXZ q = MarqueeShapeXZ.FromPoints(a, b, fwd, cameraAligned: true);
            AssertTrue(q.IsUsable(), "Cam45.IsUsable");
            AssertTrue(Math.Abs(q.Width - 20f) < 1e-2f, "Cam45.Width");
            AssertTrue(Math.Abs(q.Depth - 10f) < 1e-2f, "Cam45.Depth");

            // Center must be inside rotated box
            CoordXZ mid = new CoordXZ(b.X * 0.5f, b.Z * 0.5f);
            AssertTrue(q.ContainsPoint(mid), "Cam45.CenterInside");

            // Loose AABB corner that lies OUTSIDE the rotated rectangle must be rejected
            CoordXZ looseCorner = new CoordXZ(q.MinX + 0.05f, q.MaxZ - 0.05f);
            AssertTrue(!q.ContainsPoint(looseCorner), "Cam45.LooseAabbCornerRejected");

            // Straight top-down camera (pitch = 90 deg, forward=(0,-1,0)) must still recover yaw from right/up
            CoordXZ topDown45 = MarqueeShapeXZ.ResolveCameraForwardXZ(invSqrt2, -invSqrt2, 0f, 0f, invSqrt2, invSqrt2);
            AssertTrue(Math.Abs(topDown45.X - invSqrt2) < 1e-4f && Math.Abs(topDown45.Z - invSqrt2) < 1e-4f,
                "CamTopDown45.YawPreservedFromRight");
            CoordXZ topDownEast = MarqueeShapeXZ.ResolveCameraForwardXZ(0f, -1f, 0f, 0f, 1f, 0f);
            AssertTrue(Math.Abs(topDownEast.X - 1f) < 1e-4f && Math.Abs(topDownEast.Z) < 1e-4f,
                "CamTopDownEast.YawPreservedFromRight");
            CoordXZ fallbackUp = MarqueeShapeXZ.ResolveCameraForwardXZ(0f, 0f, 0f, 0f, -invSqrt2, invSqrt2);
            AssertTrue(Math.Abs(fallbackUp.X + invSqrt2) < 1e-4f && Math.Abs(fallbackUp.Z - invSqrt2) < 1e-4f,
                "CamTopDownFallbackUp.YawPreserved");
        }

        private static void TestQuadPreviewMovement()
        {
            var start = new CoordXZ(0f, 0f);
            var forward = new CoordXZ(0f, 1f);
            var end = new CoordXZ(20f, 20f);
            var quad = MarqueeShapeXZ.FromPoints(start, end, forward, cameraAligned: true);
            var slightMove = MarqueeShapeXZ.FromPoints(start, new CoordXZ(20.2f, 20f), forward, cameraAligned: true);
            var largerMove = MarqueeShapeXZ.FromPoints(start, new CoordXZ(20.7f, 20f), forward, cameraAligned: true);
            var rotated = MarqueeShapeXZ.FromPoints(start, end, new CoordXZ(0.3f, 1f), cameraAligned: true);

            AssertTrue(!quad.HasMovedFrom(in quad, 0.5f), "Preview does not scan a stationary box");
            AssertTrue(!slightMove.HasMovedFrom(in quad, 0.5f), "Preview tolerates minor pointer jitter");
            AssertTrue(largerMove.HasMovedFrom(in quad, 0.5f), "Preview refreshes after cumulative movement");
            AssertTrue(rotated.HasMovedFrom(in quad, 0.5f), "Preview refreshes when camera rotates the box");
        }

        private static void TestDegenerateAndInvalidQuads()
        {
            MarqueeShapeXZ zero = MarqueeShapeXZ.FromPoints(
                new CoordXZ(100f, 100f),
                new CoordXZ(100f, 100f),
                new CoordXZ(0f, 1f),
                cameraAligned: true);
            AssertTrue(!zero.IsUsable(), "ZeroQuad.NotUsable");
            AssertTrue(!zero.ContainsPoint(new CoordXZ(100f, 100f)), "ZeroQuad.NoContains");

            MarqueeShapeXZ tinyClick = MarqueeShapeXZ.FromPoints(
                new CoordXZ(0f, 0f),
                new CoordXZ(0.15f, 0.15f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);
            AssertTrue(!tinyClick.IsUsable(), "TinyClick.NotUsable");

            MarqueeShapeXZ nanQuad = MarqueeShapeXZ.FromPoints(
                new CoordXZ(float.NaN, 0f),
                new CoordXZ(10f, 10f),
                new CoordXZ(0f, 1f),
                cameraAligned: true);
            AssertTrue(!nanQuad.IsFinite(), "NanQuad.NotFinite");
            AssertTrue(!nanQuad.IsUsable(), "NanQuad.NotUsable");
            AssertTrue(!nanQuad.ContainsPoint(new CoordXZ(5f, 5f)), "NanQuad.NoContains");
        }

        private static void TestSegmentAndTriangleIntersections()
        {
            MarqueeShapeXZ q = MarqueeShapeXZ.FromPoints(
                new CoordXZ(0f, 0f),
                new CoordXZ(20f, 20f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);

            // Road crossing straight through center with both endpoints outside
            AssertTrue(
                q.IntersectsSegment(new CoordXZ(-50f, 10f), new CoordXZ(50f, 10f)),
                "Segment.CrossesMiddle");

            // Distant parallel road
            AssertTrue(
                !q.IntersectsSegment(new CoordXZ(-50f, 30f), new CoordXZ(50f, 30f)),
                "Segment.CompletelyOutside");

            // Large surface triangle completely covering marquee box
            AssertTrue(
                q.IntersectsTriangle(new CoordXZ(-100f, -100f), new CoordXZ(200f, -100f), new CoordXZ(10f, 200f)),
                "Triangle.EnclosesMarquee");

            // Small triangle inside
            AssertTrue(
                q.IntersectsTriangle(new CoordXZ(5f, 5f), new CoordXZ(8f, 5f), new CoordXZ(6f, 8f)),
                "Triangle.InsideMarquee");

            // Triangle outside
            AssertTrue(
                !q.IntersectsTriangle(new CoordXZ(30f, 30f), new CoordXZ(40f, 30f), new CoordXZ(35f, 40f)),
                "Triangle.OutsideMarquee");

            var diamond = MarqueeShapeXZ.FromPolygon(new[]
            {
                new CoordXZ(10, 0), new CoordXZ(20, 10),
                new CoordXZ(10, 20), new CoordXZ(0, 10)
            });
            var outsidePoint = new CoordXZ(1, 1);
            AssertTrue(!diamond.IntersectsTriangle(outsidePoint, outsidePoint, outsidePoint),
                "Triangle.DegenerateOutsideActualPolygon");
            var invalidPoint = new CoordXZ(float.NaN, float.NaN);
            AssertTrue(!q.IntersectsTriangle(invalidPoint, invalidPoint, invalidPoint),
                "Triangle.DoesNotMatchNonFiniteGeometry");
        }

        private static void TestClassificationAndBug1Regression()
        {
            SafetyOptions safety = SafetyOptions.Default;

            // BUG 1 check: Parent building (HasOwner == false; regardless of SubObject buffers in ECS) MUST be Accepted!
            EntityFlagsSnapshot parentBuilding = new EntityFlagsSnapshot
            {
                HasOwner = false,
                IsBuilding = true,
                IsObjectGeometry = true,
                HasObjectSurface = true,
            };
            FilterSkipReason r1 = SelectionClassifier.Evaluate(
                in parentBuilding,
                SelectionFilterMask.DefaultStatic,
                in safety,
                out SelectionCategory cat1);
            AssertEqual(FilterSkipReason.Accepted, r1, "ParentBuilding.Accepted");
            AssertEqual(SelectionCategory.Building, cat1, "ParentBuilding.Category");

            // Owned sub-object prop inside building MUST be skipped (Parent handles cascade)
            EntityFlagsSnapshot childProp = new EntityFlagsSnapshot
            {
                HasOwner = true,
                IsObjectGeometry = true,
                HasObjectSurface = true,
            };
            FilterSkipReason r2 = SelectionClassifier.Evaluate(
                in childProp,
                SelectionFilterMask.DefaultStatic,
                in safety,
                out _);
            AssertEqual(FilterSkipReason.HasOwnerChild, r2, "ChildProp.SkippedAsOwnerChild");

            // Tree vs Pillar
            EntityFlagsSnapshot tree = new EntityFlagsSnapshot { IsPlant = true, IsObjectGeometry = true };
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in tree, SelectionFilterMask.DefaultStatic, in safety, out SelectionCategory cTree),
                "Tree.Accepted");
            AssertEqual(SelectionCategory.Tree, cTree, "Tree.Category");

            EntityFlagsSnapshot pillarPlant = new EntityFlagsSnapshot { IsPlant = true, IsPillar = true, IsObjectGeometry = true };
            SelectionClassifier.Evaluate(in pillarPlant, SelectionFilterMask.DefaultStatic, in safety, out SelectionCategory cPillar);
            AssertEqual(SelectionCategory.Prop, cPillar, "PillarNotClassifiedAsTree");

            // Decal vs Prop
            EntityFlagsSnapshot decal = new EntityFlagsSnapshot { IsObjectGeometry = true, HasObjectSurface = false };
            SelectionClassifier.Evaluate(in decal, SelectionFilterMask.DefaultStatic, in safety, out SelectionCategory cDecal);
            AssertEqual(SelectionCategory.Decal, cDecal, "Decal.Category");
        }

        private static void TestMovingOwnerAllowedButStaticOwnerRejected()
        {
            SafetyOptions safety = SafetyOptions.Default;

            EntityFlagsSnapshot depotVehicle = new EntityFlagsSnapshot
            {
                HasOwner = true,
                IsMoving = true,
            };

            // Off by default in DefaultStatic
            AssertEqual(
                FilterSkipReason.FilteredOutByCategory,
                SelectionClassifier.Evaluate(in depotVehicle, SelectionFilterMask.DefaultStatic, in safety, out SelectionCategory catOff),
                "Vehicle.FilteredWhenOff");
            AssertEqual(SelectionCategory.Moving, catOff, "Vehicle.Category");

            // Included when Moving enabled even though vehicle has Owner pointing to depot
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in depotVehicle, SelectionFilterMask.DefaultStatic | SelectionFilterMask.Moving, in safety, out SelectionCategory catOn),
                "OwnedVehicle.AcceptedWhenMovingOn");
            AssertEqual(SelectionCategory.Moving, catOn, "OwnedVehicle.CategoryOn");
        }

        private static void TestSafeVsUnsafeAreaAndSafetyProtections()
        {
            SafetyOptions safety = SafetyOptions.Default;

            // MapTile and District MUST NEVER be deleted even if All mask is set
            EntityFlagsSnapshot mapTile = new EntityFlagsSnapshot { IsMapTile = true, IsSafeArea = false };
            AssertEqual(
                FilterSkipReason.UnsafeAreaType,
                SelectionClassifier.Evaluate(in mapTile, SelectionFilterMask.All, in safety, out _),
                "MapTile.AlwaysProtected");

            EntityFlagsSnapshot district = new EntityFlagsSnapshot { IsDistrict = true };
            AssertEqual(
                FilterSkipReason.UnsafeAreaType,
                SelectionClassifier.Evaluate(in district, SelectionFilterMask.All, in safety, out _),
                "District.AlwaysProtected");

            // Custom painted Surface/Space/Lot CAN be deleted when Areas enabled
            EntityFlagsSnapshot paintedSurface = new EntityFlagsSnapshot { IsSafeArea = true };
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in paintedSurface, SelectionFilterMask.Areas, in safety, out SelectionCategory areaCat),
                "SafeArea.AcceptedWhenEnabled");
            AssertEqual(SelectionCategory.Area, areaCat, "SafeArea.Category");

            // Outside connection protection
            EntityFlagsSnapshot outsideHighway = new EntityFlagsSnapshot { IsNetwork = true, IsOutsideConnection = true };
            AssertEqual(
                FilterSkipReason.ProtectedOutsideConnection,
                SelectionClassifier.Evaluate(in outsideHighway, SelectionFilterMask.All, in safety, out _),
                "OutsideConnection.Protected");

            SafetyOptions noProtect = new SafetyOptions { ProtectOutsideConnections = false, ProtectUniqueBuildings = true };
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in outsideHighway, SelectionFilterMask.All, in noProtect, out _),
                "OutsideConnection.AllowedWhenOptOff");

            // Unique building protection
            EntityFlagsSnapshot landmark = new EntityFlagsSnapshot { IsBuilding = true, IsUniqueObject = true };
            AssertEqual(
                FilterSkipReason.ProtectedUnique,
                SelectionClassifier.Evaluate(in landmark, SelectionFilterMask.All, in noProtect, out _),
                "UniqueBuilding.Protected");

            // Deleted / Hidden / Marker / Placeholder / Terrain
            EntityFlagsSnapshot deletedBuilding = new EntityFlagsSnapshot { IsBuilding = true, IsDeleted = true };
            AssertEqual(
                FilterSkipReason.InvalidOrInactive,
                SelectionClassifier.Evaluate(in deletedBuilding, SelectionFilterMask.All, in safety, out _),
                "Deleted.Skipped");

            EntityFlagsSnapshot hiddenProp = new EntityFlagsSnapshot { IsObjectGeometry = true, IsHidden = true };
            AssertEqual(
                FilterSkipReason.InvalidOrInactive,
                SelectionClassifier.Evaluate(in hiddenProp, SelectionFilterMask.All, in safety, out _),
                "Hidden.Skipped");
        }

        private static void TestElevationLayerIsolation()
        {
            SafetyOptions safety = SafetyOptions.Default;

            EntityFlagsSnapshot surfaceRoad = new EntityFlagsSnapshot
            {
                IsNetwork = true,
                IsUnderground = false,
            };
            EntityFlagsSnapshot undergroundTunnelOrPipe = new EntityFlagsSnapshot
            {
                IsNetwork = true,
                IsUnderground = true,
            };
            EntityFlagsSnapshot undergroundVehicle = new EntityFlagsSnapshot
            {
                HasOwner = true,
                IsMoving = true,
                IsUnderground = true,
            };

            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in surfaceRoad, SelectionFilterMask.All, in safety, undergroundView: false, out SelectionCategory cNet),
                "SurfaceRoad.AcceptedInGroundView");
            AssertEqual(SelectionCategory.Network, cNet, "SurfaceRoad.Category");

            AssertEqual(
                FilterSkipReason.WrongElevationLayer,
                SelectionClassifier.Evaluate(in surfaceRoad, SelectionFilterMask.All, in safety, undergroundView: true, out _),
                "SurfaceRoad.SkippedInUndergroundView");

            AssertEqual(
                FilterSkipReason.WrongElevationLayer,
                SelectionClassifier.Evaluate(in undergroundTunnelOrPipe, SelectionFilterMask.All, in safety, undergroundView: false, out _),
                "UndergroundNet.SkippedInGroundView");

            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in undergroundTunnelOrPipe, SelectionFilterMask.All, in safety, undergroundView: true, out _),
                "UndergroundNet.AcceptedInUndergroundView");

            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in undergroundVehicle, SelectionFilterMask.All, in safety, undergroundView: true, out SelectionCategory cMov),
                "UndergroundVehicle.AcceptedInUndergroundView");
            AssertEqual(SelectionCategory.Moving, cMov, "UndergroundVehicle.Category");
        }

        private static void TestConfirmationPolicy()
        {
            AssertTrue(!ConfirmationPolicy.ShouldAutoDelete(0, confirmBeforeDelete: false, 50), "AutoDelete.EmptyFalse");
            AssertTrue(!ConfirmationPolicy.ShouldAutoDelete(5, confirmBeforeDelete: true, 50), "AutoDelete.ConfirmModeFalse");
            AssertTrue(ConfirmationPolicy.ShouldAutoDelete(5, confirmBeforeDelete: false, 50), "AutoDelete.SmallImmediateTrue");
            AssertTrue(ConfirmationPolicy.ShouldAutoDelete(50, confirmBeforeDelete: false, 50), "AutoDelete.ExactThresholdTrue");
            // When confirmBeforeDelete is false, large selections auto-delete without being blocked by threshold
            AssertTrue(ConfirmationPolicy.ShouldAutoDelete(51, confirmBeforeDelete: false, 50), "AutoDelete.OverThresholdAllowedWhenConfirmOff");
            AssertTrue(ConfirmationPolicy.NeedsLargeSelectionWarning(51, 50), "Warning.OverThresholdTrue");
            AssertTrue(!ConfirmationPolicy.NeedsLargeSelectionWarning(50, 50), "Warning.AtThresholdFalse");

            // Even if cascade count is high, when confirmBeforeDelete is false and no important buildings, auto-delete succeeds
            AssertTrue(ConfirmationPolicy.ShouldAutoDelete(
                selectedCount: System.Math.Max(10, 60),
                importantBuildingCount: 0,
                confirmBeforeDelete: false,
                largeSelectionThreshold: 50), "AutoDelete.CascadeAllowedWhenConfirmOff");
        }

        private static void TestLocalizationSymmetry()
        {
            string baseDir = AppContext.BaseDirectory;
            string locPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir, "..", "..", "..", "..", "Core", "Localization.cs"));
            AssertTrue(System.IO.File.Exists(locPath), "Localization.FileExists");
            string src = ReadLocales(System.IO.Path.GetDirectoryName(locPath));

            int zhStart = src.IndexOf("public sealed class LocaleZH", StringComparison.Ordinal);
            AssertTrue(zhStart > 0, "Localization.LocaleZHFound");

            string enPart = src.Substring(0, zhStart);
            string zhPart = src.Substring(zhStart);

            var enMatches = System.Text.RegularExpressions.Regex.Matches(enPart, @"\{\s*([^,]+),\s*""[^""]*""\s*\}");
            var zhMatches = System.Text.RegularExpressions.Regex.Matches(zhPart, @"\{\s*([^,]+),\s*""[^""]*""\s*\}");

            var enKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (System.Text.RegularExpressions.Match m in enMatches)
            {
                enKeys.Add(System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim());
            }

            var zhKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (System.Text.RegularExpressions.Match m in zhMatches)
            {
                zhKeys.Add(System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim());
            }

            AssertTrue(enKeys.Count >= 40, "Localization.MinimumEntryCount");
            AssertEqual(enKeys.Count, zhKeys.Count, "Localization.EntryCountParity");

            foreach (string key in enKeys)
            {
                AssertTrue(zhKeys.Contains(key), "Localization.ZHContains(" + key + ")");
            }
        }

        private static void TestMarqueeQuadCells()
        {
            // 24m x 16m at 8m/cell => 3 x 2 cells = 6 cells
            MarqueeShapeXZ q24x16 = MarqueeShapeXZ.FromPoints(
                new CoordXZ(0f, 0f),
                new CoordXZ(24f, 16f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);

            AssertEqual(3, q24x16.WidthCells, "QuadCells.WidthCells_24m");
            AssertEqual(2, q24x16.DepthCells, "QuadCells.DepthCells_16m");
            AssertEqual(6, q24x16.AreaCells, "QuadCells.AreaCells_24x16");

            // 8m x 8m => 1 x 1 cell = 1 cell
            MarqueeShapeXZ q8x8 = MarqueeShapeXZ.FromPoints(
                new CoordXZ(10f, 10f),
                new CoordXZ(18f, 18f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);

            AssertEqual(1, q8x8.WidthCells, "QuadCells.WidthCells_8m");
            AssertEqual(1, q8x8.DepthCells, "QuadCells.DepthCells_8m");
            AssertEqual(1, q8x8.AreaCells, "QuadCells.AreaCells_8x8");

            // 40m x 32m => 5 x 4 cells = 20 cells
            MarqueeShapeXZ q40x32 = MarqueeShapeXZ.FromPoints(
                new CoordXZ(0f, 0f),
                new CoordXZ(40f, 32f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);

            AssertEqual(5, q40x32.WidthCells, "QuadCells.WidthCells_40m");
            AssertEqual(4, q40x32.DepthCells, "QuadCells.DepthCells_32m");
            AssertEqual(20, q40x32.AreaCells, "QuadCells.AreaCells_40x32");

            // Zero span quad => 0 cells
            MarqueeShapeXZ zero = MarqueeShapeXZ.FromPoints(
                new CoordXZ(5f, 5f),
                new CoordXZ(5f, 5f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);

            AssertEqual(0, zero.WidthCells, "QuadCells.ZeroWidth");
            AssertEqual(0, zero.DepthCells, "QuadCells.ZeroDepth");
            AssertEqual(0, zero.AreaCells, "QuadCells.ZeroArea");

            // Small span (> 0.01m but < 4m) clamps to minimum 1 cell
            MarqueeShapeXZ tiny = MarqueeShapeXZ.FromPoints(
                new CoordXZ(0f, 0f),
                new CoordXZ(2f, 3f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);

            AssertEqual(1, tiny.WidthCells, "QuadCells.TinyWidthClampedToOne");
            AssertEqual(1, tiny.DepthCells, "QuadCells.TinyDepthClampedToOne");
            AssertEqual(1, tiny.AreaCells, "QuadCells.TinyAreaClampedToOne");
        }

        private static void TestBuildingZoneIndependentFiltering()
        {
            SafetyOptions safety = SafetyOptions.Default;

            EntityFlagsSnapshot resBuilding = new EntityFlagsSnapshot { IsBuilding = true, ZoneType = BuildingZoneType.Residential };
            EntityFlagsSnapshot comBuilding = new EntityFlagsSnapshot { IsBuilding = true, ZoneType = BuildingZoneType.Commercial };
            EntityFlagsSnapshot indBuilding = new EntityFlagsSnapshot { IsBuilding = true, ZoneType = BuildingZoneType.Industrial };
            EntityFlagsSnapshot offBuilding = new EntityFlagsSnapshot { IsBuilding = true, ZoneType = BuildingZoneType.Office };
            EntityFlagsSnapshot othBuilding = new EntityFlagsSnapshot { IsBuilding = true, ZoneType = BuildingZoneType.Other };
            EntityFlagsSnapshot noneBuilding = new EntityFlagsSnapshot { IsBuilding = true, ZoneType = BuildingZoneType.None };

            // 1. DefaultStatic includes all zones and Buildings
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in resBuilding, SelectionFilterMask.DefaultStatic, in safety, out _),
                "ZoneFilter.DefaultStatic.ResAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in comBuilding, SelectionFilterMask.DefaultStatic, in safety, out _),
                "ZoneFilter.DefaultStatic.ComAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in indBuilding, SelectionFilterMask.DefaultStatic, in safety, out _),
                "ZoneFilter.DefaultStatic.IndAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in offBuilding, SelectionFilterMask.DefaultStatic, in safety, out _),
                "ZoneFilter.DefaultStatic.OffAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in othBuilding, SelectionFilterMask.DefaultStatic, in safety, out _),
                "ZoneFilter.DefaultStatic.OthAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in noneBuilding, SelectionFilterMask.DefaultStatic, in safety, out _),
                "ZoneFilter.DefaultStatic.NoneAccepted");

            // 2. Uncheck Residential only: Residential rejected, all other zones accepted
            SelectionFilterMask noRes = SelectionFilterMask.DefaultStatic & ~SelectionFilterMask.Residential;
            AssertEqual(
                FilterSkipReason.FilteredOutByCategory,
                SelectionClassifier.Evaluate(in resBuilding, noRes, in safety, out _),
                "ZoneFilter.NoRes.ResRejected");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in comBuilding, noRes, in safety, out _),
                "ZoneFilter.NoRes.ComAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in indBuilding, noRes, in safety, out _),
                "ZoneFilter.NoRes.IndAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in offBuilding, noRes, in safety, out _),
                "ZoneFilter.NoRes.OffAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in othBuilding, noRes, in safety, out _),
                "ZoneFilter.NoRes.OthAccepted");

            // 3. Uncheck Commercial only: Commercial rejected, all others accepted
            SelectionFilterMask noCom = SelectionFilterMask.DefaultStatic & ~SelectionFilterMask.Commercial;
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in resBuilding, noCom, in safety, out _),
                "ZoneFilter.NoCom.ResAccepted");
            AssertEqual(
                FilterSkipReason.FilteredOutByCategory,
                SelectionClassifier.Evaluate(in comBuilding, noCom, in safety, out _),
                "ZoneFilter.NoCom.ComRejected");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in indBuilding, noCom, in safety, out _),
                "ZoneFilter.NoCom.IndAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in offBuilding, noCom, in safety, out _),
                "ZoneFilter.NoCom.OffAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in othBuilding, noCom, in safety, out _),
                "ZoneFilter.NoCom.OthAccepted");

            // 4. Uncheck Industrial only: Industrial rejected, all others accepted
            SelectionFilterMask noInd = SelectionFilterMask.DefaultStatic & ~SelectionFilterMask.Industrial;
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in resBuilding, noInd, in safety, out _),
                "ZoneFilter.NoInd.ResAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in comBuilding, noInd, in safety, out _),
                "ZoneFilter.NoInd.ComAccepted");
            AssertEqual(
                FilterSkipReason.FilteredOutByCategory,
                SelectionClassifier.Evaluate(in indBuilding, noInd, in safety, out _),
                "ZoneFilter.NoInd.IndRejected");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in offBuilding, noInd, in safety, out _),
                "ZoneFilter.NoInd.OffAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in othBuilding, noInd, in safety, out _),
                "ZoneFilter.NoInd.OthAccepted");

            // 5. Uncheck Office only: Office rejected, all others accepted
            SelectionFilterMask noOff = SelectionFilterMask.DefaultStatic & ~SelectionFilterMask.Office;
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in resBuilding, noOff, in safety, out _),
                "ZoneFilter.NoOff.ResAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in comBuilding, noOff, in safety, out _),
                "ZoneFilter.NoOff.ComAccepted");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in indBuilding, noOff, in safety, out _),
                "ZoneFilter.NoOff.IndAccepted");
            AssertEqual(
                FilterSkipReason.FilteredOutByCategory,
                SelectionClassifier.Evaluate(in offBuilding, noOff, in safety, out _),
                "ZoneFilter.NoOff.OffRejected");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in othBuilding, noOff, in safety, out _),
                "ZoneFilter.NoOff.OthAccepted");

            // 6. Uncheck Buildings (master building filter): Other & None rejected
            SelectionFilterMask noBuildings = SelectionFilterMask.DefaultStatic & ~SelectionFilterMask.Buildings;
            AssertEqual(
                FilterSkipReason.FilteredOutByCategory,
                SelectionClassifier.Evaluate(in othBuilding, noBuildings, in safety, out _),
                "ZoneFilter.NoBuildings.OthRejected");
            AssertEqual(
                FilterSkipReason.FilteredOutByCategory,
                SelectionClassifier.Evaluate(in noneBuilding, noBuildings, in safety, out _),
                "ZoneFilter.NoBuildings.NoneRejected");
        }
    }
}
