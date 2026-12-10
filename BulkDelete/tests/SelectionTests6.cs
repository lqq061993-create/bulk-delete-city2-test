using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static void TestBatch7PureLogicHistoryImpactSoloAndGates()
        {
            // 1. SelectionHistoryPolicy.IsEquivalent: Rectangles at different locations with same dimensions
            var rect1 = MarqueeShapeXZ.FromPoints(new CoordXZ(0f, 0f), new CoordXZ(10f, 10f), new CoordXZ(0f, 1f), false);
            var rect2 = MarqueeShapeXZ.FromPoints(new CoordXZ(100f, 100f), new CoordXZ(110f, 110f), new CoordXZ(0f, 1f), false);
            AssertTrue(!SelectionHistoryPolicy.IsEquivalent(rect1, rect2), "History.DiffLocationSameSizeNotEquivalent");

            var rect3 = MarqueeShapeXZ.FromPoints(new CoordXZ(0f, 0f), new CoordXZ(10f, 10f), new CoordXZ(0f, 1f), false);
            AssertTrue(SelectionHistoryPolicy.IsEquivalent(rect1, rect3), "History.SameLocationIsEquivalent");

            // Opposite drag direction (p0=start, p2=end)
            var rectOpposite = MarqueeShapeXZ.FromPoints(new CoordXZ(10f, 10f), new CoordXZ(0f, 0f), new CoordXZ(0f, 1f), false);
            AssertTrue(SelectionHistoryPolicy.IsEquivalent(rect1, rectOpposite), "History.OppositeDragDirectionEquivalent");

            // 2. Polygon equivalence with cyclic shifts and reverse winding
            var poly1 = MarqueeShapeXZ.FromPolygon(new[]
            {
                new CoordXZ(0f, 0f), new CoordXZ(10f, 0f), new CoordXZ(10f, 10f), new CoordXZ(0f, 10f)
            }, MarqueeSelectionMode.Polygon);
            var poly2 = MarqueeShapeXZ.FromPolygon(new[]
            {
                new CoordXZ(50f, 50f), new CoordXZ(60f, 50f), new CoordXZ(60f, 60f), new CoordXZ(50f, 60f)
            }, MarqueeSelectionMode.Polygon);
            AssertTrue(!SelectionHistoryPolicy.IsEquivalent(poly1, poly2), "History.DiffLocationPolygonsNotEquivalent");

            var polyShift = MarqueeShapeXZ.FromPolygon(new[]
            {
                new CoordXZ(10f, 0f), new CoordXZ(10f, 10f), new CoordXZ(0f, 10f), new CoordXZ(0f, 0f)
            }, MarqueeSelectionMode.Polygon);
            AssertTrue(SelectionHistoryPolicy.IsEquivalent(poly1, polyShift), "History.CyclicShiftPolygonEquivalent");

            // 3. SelectionHistoryPolicy.PushHistory: 5 cap limit and deduplication
            var history = new List<MarqueeShapeXZ>();
            for (int i = 0; i < 6; i++)
            {
                var s = MarqueeShapeXZ.FromPoints(new CoordXZ(i * 20f, 0f), new CoordXZ(i * 20f + 10f, 10f), new CoordXZ(0f, 1f), false);
                SelectionHistoryPolicy.PushHistory(history, s, 5);
            }
            AssertEqual(5, history.Count, "History.MaxCap5");
            AssertTrue(history[0].MinX >= 19f && history[0].MinX <= 21f, "History.Oldest0Dropped");
            AssertTrue(history[4].MinX >= 99f && history[4].MinX <= 101f, "History.Newest5AtEnd");

            var duplicate = history[1]; // X around 40
            SelectionHistoryPolicy.PushHistory(history, duplicate, 5);
            AssertEqual(5, history.Count, "History.DedupMaintainsCap5");
            AssertTrue(SelectionHistoryPolicy.IsEquivalent(duplicate, history[4]), "History.DuplicatePromotedToTop");

            // 4. RestoreSelectionGate.CanRestore permission gate & execution policy
            AssertTrue(RestoreSelectionGate.CanRestore(true, false, false, false, false, false, false, false, 3), "Gate.Valid");
            AssertTrue(!RestoreSelectionGate.CanRestore(false, false, false, false, false, false, false, false, 3), "Gate.ToolInactiveRejected");
            AssertTrue(!RestoreSelectionGate.CanRestore(true, false, false, false, false, false, false, false, 0), "Gate.HistoryEmptyRejected");
            AssertTrue(!RestoreSelectionGate.CanRestore(true, true, false, false, false, false, false, false, 3), "Gate.ActiveUndoRejected");
            AssertTrue(!RestoreSelectionGate.CanRestore(true, false, true, false, false, false, false, false, 3), "Gate.PointerBusyRejected");
            AssertTrue(!RestoreSelectionGate.CanRestore(true, false, false, true, false, false, false, false, 3), "Gate.MouseButtonBusyRejected");
            AssertTrue(!RestoreSelectionGate.CanRestore(true, false, false, false, true, false, false, false, 3), "Gate.ImportantModalRejected");
            AssertTrue(!RestoreSelectionGate.CanRestore(true, false, false, false, false, true, false, false, 3), "Gate.ColorModalRejected");
            AssertTrue(!RestoreSelectionGate.CanRestore(true, false, false, false, false, false, true, false, 3), "Gate.ActiveDraftRejected");
            AssertTrue(!RestoreSelectionGate.CanRestore(true, false, false, false, false, false, false, true, 3), "Gate.QueuedDeletionRejected");

            // Regression test: restoring history must NEVER auto-delete objects even when confirmBeforeDelete is false and count <= threshold
            AssertTrue(!SelectionRestoreExecutionPolicy.ShouldExecuteAutoDelete(allowAutoDelete: false, count: 5, importantCount: 0, confirmBeforeDelete: false, threshold: 50), "HistoryRestore.AutoDeleteDisabled");
            AssertTrue(!SelectionRestoreExecutionPolicy.ShouldExecuteAutoDelete(allowAutoDelete: false, count: 1, importantCount: 0, confirmBeforeDelete: false, threshold: 50), "HistoryRestore.SingleItemNeverAutoDeleted");
            AssertTrue(SelectionRestoreExecutionPolicy.ShouldExecuteAutoDelete(allowAutoDelete: true, count: 5, importantCount: 0, confirmBeforeDelete: false, threshold: 50), "DrawingComplete.AutoDeleteAllowed");
            AssertTrue(!SelectionRestoreExecutionPolicy.ShouldExecuteAutoDelete(allowAutoDelete: true, count: 5, importantCount: 0, confirmBeforeDelete: true, threshold: 50), "DrawingComplete.ConfirmModeBlocksAutoDelete");

            // 5. ImpactReportLogic.BuildReport: sorting, ties, and >12 truncation
            AssertEqual(string.Empty, ImpactReportLogic.BuildReport(null), "Impact.NullInputEmpty");
            AssertEqual(string.Empty, ImpactReportLogic.BuildReport(new Dictionary<string, int>()), "Impact.EmptyDictEmpty");

            var smallGroup = new Dictionary<string, int>
            {
                { "OakTree", 5 },
                { "PineTree", 12 },
                { "AppleTree", 5 },
            };
            string rep = ImpactReportLogic.BuildReport(smallGroup);
            AssertEqual("PineTree|12\nAppleTree|5\nOakTree|5", rep, "Impact.SortedDescThenAlpha");

            var bigGroup = new Dictionary<string, int>();
            for (int i = 1; i <= 15; i++)
            {
                bigGroup[$"Prefab_{i:D2}"] = i;
            }
            string bigRep = ImpactReportLogic.BuildReport(bigGroup, 12);
            string[] lines = bigRep.Split('\n');
            AssertEqual(13, lines.Length, "Impact.Top12PlusMoreCount");
            AssertEqual("Prefab_15|15", lines[0], "Impact.HighestFirst");
            // Items 01 (1) + 02 (2) + 03 (3) = 6
            AssertEqual("MORE|6", lines[12], "Impact.MoreSumCorrect");

            // 6. SoloFilterPolicy.CalculateSolo
            var soloRes = SoloFilterPolicy.CalculateSolo("residential");
            AssertTrue(soloRes.Residential && !soloRes.Commercial && !soloRes.Trees && !soloRes.Networks, "Solo.ResOnly");

            var soloTrees = SoloFilterPolicy.CalculateSolo("trees");
            AssertTrue(soloTrees.Trees && !soloTrees.Residential && !soloTrees.Props, "Solo.TreesOnly");

            var soloRoads = SoloFilterPolicy.CalculateSolo("netroads");
            AssertTrue(soloRoads.Networks && soloRoads.NetRoads && !soloRoads.NetTracks && !soloRoads.NetPipelines, "Solo.NetRoadsEnablesNetworks");

            var soloTracks = SoloFilterPolicy.CalculateSolo("nettracks");
            AssertTrue(soloTracks.Networks && soloTracks.NetTracks && !soloTracks.NetRoads, "Solo.NetTracksEnablesNetworks");

            var soloPipes = SoloFilterPolicy.CalculateSolo("netpipelines");
            AssertTrue(soloPipes.Networks && soloPipes.NetPipelines && !soloPipes.NetRoads, "Solo.NetPipelinesEnablesNetworks");

            var soloPower = SoloFilterPolicy.CalculateSolo("netpowerlines");
            AssertTrue(soloPower.Networks && soloPower.NetPowerLines && !soloPower.NetRoads, "Solo.NetPowerLinesEnablesNetworks");

            var soloOther = SoloFilterPolicy.CalculateSolo("netother");
            AssertTrue(soloOther.Networks && soloOther.NetOther && !soloOther.NetRoads, "Solo.NetOtherEnablesNetworks");

            var soloBuildings = SoloFilterPolicy.CalculateSolo("buildings");
            AssertTrue(soloBuildings.Buildings && !soloBuildings.Residential, "Solo.BuildingsOnly");

            var soloNone = SoloFilterPolicy.CalculateSolo(null);
            AssertTrue(!soloNone.Residential && !soloNone.Networks && !soloNone.Trees, "Solo.NullAllOff");

        }

        private static void TestOwnedSafeAreaAndMovingEvaluation()
        {
            SafetyOptions safety = SafetyOptions.Default;

            // 1. ShouldAllowOwnedSafeArea mask combinations
            AssertTrue(SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.Areas),
                "OwnedSafeArea.AreasOnlyAllowed");
            AssertTrue(SelectionClassifier.ShouldAllowOwnedSafeArea(
                    SelectionFilterMask.Areas | SelectionFilterMask.Trees | SelectionFilterMask.Props | SelectionFilterMask.Decals | SelectionFilterMask.Moving | SelectionFilterMask.Networks),
                "OwnedSafeArea.AreasWithNonBuildingFiltersAllowed");
            AssertTrue(SelectionClassifier.ShouldAllowOwnedSafeArea(FilterPresetValues.CreateSurfacesOnly().BuildFilterMask()),
                "OwnedSafeArea.SurfacesPresetAllowed");
            AssertTrue(!SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.Areas | SelectionFilterMask.Buildings),
                "OwnedSafeArea.BlockedWithBuildings");
            AssertTrue(!SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.Areas | SelectionFilterMask.Residential),
                "OwnedSafeArea.BlockedWithResidentialZone");
            AssertTrue(!SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.Areas | SelectionFilterMask.Commercial),
                "OwnedSafeArea.BlockedWithCommercialZone");
            AssertTrue(!SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.Areas | SelectionFilterMask.Industrial),
                "OwnedSafeArea.BlockedWithIndustrialZone");
            AssertTrue(!SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.Areas | SelectionFilterMask.Office),
                "OwnedSafeArea.BlockedWithOfficeZone");
            AssertTrue(!SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.DefaultStatic),
                "OwnedSafeArea.BlockedInDefaultStatic");
            AssertTrue(!SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.All),
                "OwnedSafeArea.BlockedInAll");
            AssertTrue(!SelectionClassifier.ShouldAllowOwnedSafeArea(SelectionFilterMask.None),
                "OwnedSafeArea.BlockedInNone");

            // 2. SelectionClassifier.Evaluate on owned SafeArea
            var ownedSurface = new EntityFlagsSnapshot { IsSafeArea = true, HasOwner = true };
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in ownedSurface, SelectionFilterMask.Areas, in safety, out SelectionCategory ownedAreaCat),
                "OwnedSafeArea.AcceptedWhenAreasOnly");
            AssertEqual(SelectionCategory.Area, ownedAreaCat, "OwnedSafeArea.CategoryArea");

            AssertEqual(
                FilterSkipReason.HasOwnerChild,
                SelectionClassifier.Evaluate(in ownedSurface, SelectionFilterMask.Areas | SelectionFilterMask.Buildings, in safety, out _),
                "OwnedSafeArea.RejectedWhenBuildingsAlsoEnabled");
            AssertEqual(
                FilterSkipReason.HasOwnerChild,
                SelectionClassifier.Evaluate(in ownedSurface, SelectionFilterMask.Areas | SelectionFilterMask.AllZones, in safety, out _),
                "OwnedSafeArea.RejectedWhenZonesAlsoEnabled");
            AssertEqual(
                FilterSkipReason.HasOwnerChild,
                SelectionClassifier.Evaluate(in ownedSurface, SelectionFilterMask.Trees, in safety, out _),
                "OwnedSafeArea.RejectedWhenAreasDisabled");

            // MapTile and District remain strictly protected even if HasOwner/IsSafeArea were somehow set
            var ownedMapTile = new EntityFlagsSnapshot { IsMapTile = true, IsSafeArea = true, HasOwner = true };
            AssertEqual(
                FilterSkipReason.UnsafeAreaType,
                SelectionClassifier.Evaluate(in ownedMapTile, SelectionFilterMask.Areas, in safety, out _),
                "OwnedMapTile.StillUnsafeAreaType");
            var ownedDistrict = new EntityFlagsSnapshot { IsDistrict = true, IsSafeArea = true, HasOwner = true };
            AssertEqual(
                FilterSkipReason.UnsafeAreaType,
                SelectionClassifier.Evaluate(in ownedDistrict, SelectionFilterMask.Areas, in safety, out _),
                "OwnedDistrict.StillUnsafeAreaType");

            // Terrain/Elevation/OutsideConnection guards still apply before owned SafeArea
            var terrainSafeArea = new EntityFlagsSnapshot { IsTerrain = true, IsSafeArea = true, HasOwner = true };
            AssertEqual(
                FilterSkipReason.InvalidOrInactive,
                SelectionClassifier.Evaluate(in terrainSafeArea, SelectionFilterMask.Areas, in safety, out _),
                "OwnedTerrainArea.InvalidOrInactive");

            var undergroundOwnedArea = new EntityFlagsSnapshot { IsSafeArea = true, HasOwner = true, IsUnderground = true };
            AssertEqual(
                FilterSkipReason.WrongElevationLayer,
                SelectionClassifier.Evaluate(in undergroundOwnedArea, SelectionFilterMask.Areas, in safety, undergroundView: false, out _),
                "OwnedUndergroundArea.WrongElevationLayer");

            var outsideOwnedArea = new EntityFlagsSnapshot { IsSafeArea = true, HasOwner = true, IsOutsideConnection = true };
            AssertEqual(
                FilterSkipReason.ProtectedOutsideConnection,
                SelectionClassifier.Evaluate(in outsideOwnedArea, SelectionFilterMask.Areas, in safety, out _),
                "OwnedOutsideConnectionArea.Protected");

            // 3. Moving entities (owned and unowned)
            var ownedMoving = new EntityFlagsSnapshot { IsMoving = true, HasOwner = true };
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in ownedMoving, SelectionFilterMask.Moving, in safety, out SelectionCategory movCat),
                "MovingOwned.AcceptedWhenMovingEnabled");
            AssertEqual(SelectionCategory.Moving, movCat, "MovingOwned.CategoryMoving");

            var unownedMoving = new EntityFlagsSnapshot { IsMoving = true, HasOwner = false };
            AssertEqual(
                FilterSkipReason.FilteredOutByCategory,
                SelectionClassifier.Evaluate(in unownedMoving, SelectionFilterMask.DefaultStatic, in safety, out _),
                "MovingUnowned.FilteredWhenMovingDisabled");

            // 4. Decal / large prop edge intersection when center is outside marquee
            var box = MarqueeShapeXZ.FromPoints(new CoordXZ(10f, 10f), new CoordXZ(20f, 20f), default, false);
            var outsideCenter = new CoordXZ(5f, 15f);
            AssertTrue(!box.ContainsPoint(outsideCenter), "LargePropDecal.CenterOutsideBox");
            AssertTrue(box.IntersectsOrientedRect(outsideCenter, new CoordXZ(6f, 0f), new CoordXZ(0f, 2f)),
                "LargePropDecal.EdgeClipsInsideBox");
            AssertTrue(!box.IntersectsOrientedRect(outsideCenter, new CoordXZ(3f, 0f), new CoordXZ(0f, 2f)),
                "LargePropDecal.NonIntersectingRemainsExcluded");

            // 5. 1.7.0f1 Park Adventures overlay district protection & roadside-snapped fence selection
            var parkDistrict = new EntityFlagsSnapshot { IsSafeArea = true, IsOverlayDistrict = true };
            AssertEqual(
                FilterSkipReason.UnsafeAreaType,
                SelectionClassifier.Evaluate(in parkDistrict, SelectionFilterMask.All, in safety, out _),
                "ParkOverlayDistrict.AlwaysProtected");

            var attachedFence = new EntityFlagsSnapshot
            {
                IsNetwork = true,
                IsFence = true,
                HasAttachedParent = true,
                NetworkKind = NetworkSubKind.Other,
            };
            SelectionFilterMask fenceMask = SelectionFilterMask.Networks | SelectionFilterMask.NetworkSubfiltersSpecified | SelectionFilterMask.NetworkOther;
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in attachedFence, fenceMask, in safety, out SelectionCategory fenceCat),
                "RoadsideAttachedFence.AcceptedUnderOtherNetworks");
            AssertEqual(SelectionCategory.Network, fenceCat, "RoadsideAttachedFence.CategoryNetwork");

            var attachedNonFenceNet = new EntityFlagsSnapshot
            {
                IsNetwork = true,
                IsFence = false,
                HasAttachedParent = true,
                NetworkKind = NetworkSubKind.Other,
            };
            AssertEqual(
                FilterSkipReason.AttachedChild,
                SelectionClassifier.Evaluate(in attachedNonFenceNet, fenceMask, in safety, out _),
                "AttachedNonFenceNetwork.RemainsSkipped");
        }
    }
}
