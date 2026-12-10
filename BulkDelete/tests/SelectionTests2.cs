using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static void TestImportantBuildingBreakdownAndConfirmation()
        {
            // 1. Breakdown counting
            SelectionBreakdown b = default;

            b.Add(SelectionCategory.Building, BuildingZoneType.Residential, ImportantBuildingKind.None);
            b.Add(SelectionCategory.Building, BuildingZoneType.Commercial, ImportantBuildingKind.Service);
            b.Add(SelectionCategory.Building, BuildingZoneType.Industrial, ImportantBuildingKind.Unique);
            b.Add(SelectionCategory.Building, BuildingZoneType.Office, ImportantBuildingKind.Signature);
            b.Add(SelectionCategory.Building, BuildingZoneType.Other, ImportantBuildingKind.Service | ImportantBuildingKind.Signature);
            b.Add(SelectionCategory.Tree, BuildingZoneType.None, ImportantBuildingKind.None);

            AssertEqual(5, b.Buildings, "Breakdown.Buildings");
            AssertEqual(1, b.Residential, "Breakdown.Residential");
            AssertEqual(1, b.Commercial, "Breakdown.Commercial");
            AssertEqual(1, b.Industrial, "Breakdown.Industrial");
            AssertEqual(1, b.Office, "Breakdown.Office");
            AssertEqual(1, b.OtherBuildings, "Breakdown.OtherBuildings");
            AssertEqual(4, b.ImportantBuildings, "Breakdown.ImportantBuildings");
            AssertEqual(2, b.ServiceBuildings, "Breakdown.ServiceBuildings");
            AssertEqual(1, b.UniqueBuildings, "Breakdown.UniqueBuildings");
            AssertEqual(2, b.SignatureBuildings, "Breakdown.SignatureBuildings");
            AssertEqual(1, b.Trees, "Breakdown.Trees");
            AssertEqual(6, b.Total, "Breakdown.Total");

            // 2. ConfirmationPolicy: ShouldAutoDelete returns false whenever importantBuildingCount > 0
            AssertTrue(
                ConfirmationPolicy.ShouldAutoDelete(selectedCount: 5, importantBuildingCount: 0, confirmBeforeDelete: false, largeSelectionThreshold: 50),
                "AutoDelete.NoImportant_AutoDeleteAllowed");

            AssertTrue(
                !ConfirmationPolicy.ShouldAutoDelete(selectedCount: 5, importantBuildingCount: 1, confirmBeforeDelete: false, largeSelectionThreshold: 50),
                "AutoDelete.WithOneImportant_Blocked");

            AssertTrue(
                !ConfirmationPolicy.ShouldAutoDelete(selectedCount: 1, importantBuildingCount: 1, confirmBeforeDelete: false, largeSelectionThreshold: 50),
                "AutoDelete.SingleImportant_Blocked");

            AssertTrue(
                !ConfirmationPolicy.ShouldAutoDelete(selectedCount: 10, importantBuildingCount: 3, confirmBeforeDelete: false, largeSelectionThreshold: 50),
                "AutoDelete.MultipleImportant_Blocked");

            // 3. NeedsImportantConfirmation
            AssertTrue(!ConfirmationPolicy.NeedsImportantConfirmation(0), "NeedsImportant.ZeroFalse");
            AssertTrue(ConfirmationPolicy.NeedsImportantConfirmation(1), "NeedsImportant.OneTrue");
            AssertTrue(ConfirmationPolicy.NeedsImportantConfirmation(5), "NeedsImportant.FiveTrue");

            // 4. Unique / Signature building safety protection
            SafetyOptions protectUnique = new SafetyOptions { ProtectUniqueBuildings = true, ProtectOutsideConnections = true };
            SafetyOptions noProtectUnique = new SafetyOptions { ProtectUniqueBuildings = false, ProtectOutsideConnections = true };

            EntityFlagsSnapshot serviceBld = new EntityFlagsSnapshot
            {
                IsBuilding = true,
                ZoneType = BuildingZoneType.Other,
                ImportantKind = ImportantBuildingKind.Service
            };
            EntityFlagsSnapshot uniqueBld = new EntityFlagsSnapshot
            {
                IsBuilding = true,
                ZoneType = BuildingZoneType.Other,
                ImportantKind = ImportantBuildingKind.Unique
            };
            EntityFlagsSnapshot signatureBld = new EntityFlagsSnapshot
            {
                IsBuilding = true,
                ZoneType = BuildingZoneType.Residential,
                ImportantKind = ImportantBuildingKind.Signature
            };

            // Service buildings are not blocked by ProtectUniqueBuildings
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in serviceBld, SelectionFilterMask.DefaultStatic, in protectUnique, out _),
                "Safety.ServiceNotBlockedByProtectUnique");

            // Unique and Signature are blocked when ProtectUniqueBuildings is on
            AssertEqual(
                FilterSkipReason.ProtectedUnique,
                SelectionClassifier.Evaluate(in uniqueBld, SelectionFilterMask.DefaultStatic, in protectUnique, out _),
                "Safety.UniqueBlockedWhenProtected");
            AssertEqual(
                FilterSkipReason.ProtectedUnique,
                SelectionClassifier.Evaluate(in signatureBld, SelectionFilterMask.DefaultStatic, in protectUnique, out _),
                "Safety.SignatureBlockedWhenProtected");

            // Unique and Signature are accepted when ProtectUniqueBuildings is off
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in uniqueBld, SelectionFilterMask.DefaultStatic, in noProtectUnique, out _),
                "Safety.UniqueAllowedWhenNotProtected");
            AssertEqual(
                FilterSkipReason.Accepted,
                SelectionClassifier.Evaluate(in signatureBld, SelectionFilterMask.DefaultStatic, in noProtectUnique, out _),
                "Safety.SignatureAllowedWhenNotProtected");
        }

        private static void TestOrientedRectIntersection()
        {
            MarqueeShapeXZ axisQuad = MarqueeShapeXZ.FromPoints(
                new CoordXZ(0f, 0f),
                new CoordXZ(20f, 20f),
                new CoordXZ(0f, 1f),
                cameraAligned: false);

            // Center outside marquee (25, 10), half-width=8 -> reaches x=17 (inside [0, 20])
            AssertTrue(
                axisQuad.IntersectsOrientedRect(new CoordXZ(25f, 10f), new CoordXZ(8f, 0f), new CoordXZ(0f, 4f)),
                "Obb.CornerOverlapFromOutsideCenter");

            // Center outside (25, 10), half-width=4 -> x in [21, 29], disjoint from [0, 20]
            AssertTrue(
                !axisQuad.IntersectsOrientedRect(new CoordXZ(25f, 10f), new CoordXZ(4f, 0f), new CoordXZ(0f, 4f)),
                "Obb.DisjointAxisAligned");

            // Long strip crossing marquee horizontally without any corner inside marquee
            AssertTrue(
                axisQuad.IntersectsOrientedRect(new CoordXZ(10f, 10f), new CoordXZ(40f, 0f), new CoordXZ(0f, 2f)),
                "Obb.WideStripCrossingWithoutInsideCorners");

            // Rotated 45deg building whose AABB overlaps (0,20) corner but SAT separates cleanly
            float invSqrt2 = (float)(1.0 / Math.Sqrt(2.0));
            CoordXZ u45 = new CoordXZ(invSqrt2 * 10f, invSqrt2 * 10f);
            CoordXZ v45 = new CoordXZ(-invSqrt2 * 2f, invSqrt2 * 2f);
            AssertTrue(
                !axisQuad.IntersectsOrientedRect(new CoordXZ(-5f, 25f), u45, v45),
                "Obb.RotatedDiagonalAabbOverlapButSatSeparated");

            // Camera-aligned 45deg marquee: diamond (0,0)-(10.6,-10.6)-(21.2,0)-(10.6,10.6)
            MarqueeShapeXZ camQuad = MarqueeShapeXZ.FromPoints(
                new CoordXZ(0f, 0f),
                new CoordXZ(invSqrt2 * 30f, 0f),
                new CoordXZ(invSqrt2, invSqrt2),
                cameraAligned: true);
            float bottomVertexX = invSqrt2 * 15f;
            float bottomVertexZ = -invSqrt2 * 15f;
            AssertTrue(
                camQuad.IntersectsOrientedRect(new CoordXZ(bottomVertexX, bottomVertexZ - 2f), new CoordXZ(2f, 0f), new CoordXZ(0f, 3f)),
                "Obb.CameraAlignedEdgeHit");
            AssertTrue(
                !camQuad.IntersectsOrientedRect(new CoordXZ(2f, -9f), new CoordXZ(1f, 0f), new CoordXZ(0f, 1f)),
                "Obb.CameraAlignedDiamondMissInsideAabb");
        }

        private static byte ClampByte(int value)
        {
            if (value < 0) return 0;
            if (value > 255) return 255;
            return (byte)value;
        }

        private static void TestPointerDragThresholdPromotion()
        {
            AssertTrue(!MarqueePointerLogic.ShouldPromoteToDrag(0f, 0f), "Pointer.Zero stays click");
            AssertTrue(!MarqueePointerLogic.ShouldPromoteToDrag(7f, 0f), "Pointer.ExactThreshold stays click");
            AssertTrue(!MarqueePointerLogic.ShouldPromoteToDrag(-4f, 5f), "Pointer.Within7px stays click (4^2+5^2=41<=49)");
            AssertTrue(MarqueePointerLogic.ShouldPromoteToDrag(-5f, 5f), "Pointer.Above7px promotes to drag (5^2+5^2=50>49)");
            AssertTrue(MarqueePointerLogic.ShouldPromoteToDrag(0f, 7.1f), "Pointer.YAbove7px promotes to drag");
            AssertTrue(!MarqueePointerLogic.ShouldPromoteToDrag(float.NaN, 10f), "Pointer.NaN guarded");
            AssertTrue(!MarqueePointerLogic.ShouldPromoteToDrag(10f, float.PositiveInfinity), "Pointer.Infinity guarded");
        }

        private static void TestEscapeResolutionAndEditRetention()
        {
            // Single backend ESC priority: Modal -> Drag/PointerPressed -> Pending/RetainedBox -> None.
            AssertEqual(
                EscapeAction.CloseImportantModal,
                MarqueePointerLogic.ResolveEscapeAction(true, true, true, true, true),
                "Escape.ModalTakesHighestPriority");
            AssertEqual(
                EscapeAction.CloseImportantModal,
                MarqueePointerLogic.ResolveEscapeAction(true, true, true, true, true, true),
                "Escape.ImportantModalBeatsColorModal");
            AssertEqual(
                EscapeAction.CloseColorModal,
                MarqueePointerLogic.ResolveEscapeAction(false, true, true, true, true, true),
                "Escape.ColorModalClosesWithoutClearingSelectionOrDrag");

            // Cross-system ESC order tests using real EscapeFrameGate + TryConsumeToolEscape + TryConsumeUiColorModalEscape.
            // 1a. UIUpdate -> ToolUpdate with ColorModalOpen + HasPending (dragging=false):
            var gate = new EscapeFrameGate();
            bool colorModalOpen = true;
            bool importantModalOpen = false;
            bool hasPending = true;
            bool dragging = false;
            AssertTrue(
                MarqueePointerLogic.TryConsumeUiColorModalEscape(gate, 100, true, colorModalOpen, importantModalOpen, true, true),
                "Escape.UiToTool_Pending_UiClosesColorModal");
            colorModalOpen = false;
            AssertEqual(
                EscapeAction.None,
                MarqueePointerLogic.TryConsumeToolEscape(gate, 100, true, true, importantModalOpen, colorModalOpen, dragging, false, hasPending, false),
                "Escape.UiToTool_Pending_ToolSkipsAlreadyConsumedFrame");
            AssertTrue(hasPending, "Escape.UiToTool_PendingPreserved");
            AssertEqual(
                EscapeAction.ClearSelection,
                MarqueePointerLogic.TryConsumeToolEscape(gate, 101, true, true, importantModalOpen, colorModalOpen, dragging, false, hasPending, false),
                "Escape.UiToTool_NextFrameClearsPending");

            // 1b. UIUpdate -> ToolUpdate with ColorModalOpen + Dragging:
            gate.Reset();
            colorModalOpen = true;
            dragging = true;
            hasPending = true;
            AssertTrue(
                MarqueePointerLogic.TryConsumeUiColorModalEscape(gate, 200, true, colorModalOpen, false, true, true),
                "Escape.UiToTool_Dragging_UiClosesColorModal");
            colorModalOpen = false;
            AssertEqual(
                EscapeAction.None,
                MarqueePointerLogic.TryConsumeToolEscape(gate, 200, true, true, false, colorModalOpen, dragging, false, hasPending, false),
                "Escape.UiToTool_Dragging_ToolDoesNotCancelDrag");
            AssertEqual(
                EscapeAction.CancelPointerOrDrag,
                MarqueePointerLogic.TryConsumeToolEscape(gate, 201, true, true, false, colorModalOpen, dragging, false, hasPending, false),
                "Escape.UiToTool_NextFrameCancelsDrag");

            // 2a. ToolUpdate -> UIUpdate with ImportantModalOpen + ColorModalOpen (+ Pending):
            gate.Reset();
            importantModalOpen = true;
            colorModalOpen = true;
            dragging = false;
            hasPending = true;
            AssertEqual(
                EscapeAction.CloseImportantModal,
                MarqueePointerLogic.TryConsumeToolEscape(gate, 300, true, true, importantModalOpen, colorModalOpen, dragging, false, hasPending, false),
                "Escape.ToolToUi_ToolClosesImportantModalFirst");
            importantModalOpen = false;
            AssertTrue(
                !MarqueePointerLogic.TryConsumeUiColorModalEscape(gate, 300, true, colorModalOpen, importantModalOpen, true, true),
                "Escape.ToolToUi_UiDoesNotAlsoCloseColorModalSameFrame");
            AssertTrue(colorModalOpen, "Escape.ToolToUi_ColorModalStaysOpenSameFrame");
            AssertTrue(
                MarqueePointerLogic.TryConsumeUiColorModalEscape(gate, 301, true, colorModalOpen, importantModalOpen, true, true),
                "Escape.ToolToUi_NextFrameClosesColorModal");

            // 2b. ToolUpdate -> UIUpdate when Tool defers CloseColorModal (+ Pending & + Dragging):
            gate.Reset();
            colorModalOpen = true;
            AssertEqual(
                EscapeAction.CloseColorModal,
                MarqueePointerLogic.TryConsumeToolEscape(gate, 400, true, true, false, colorModalOpen, true, false, true, false),
                "Escape.ToolToUi_ToolDefersCloseColorModalWhileDragging");
            AssertTrue(!gate.IsConsumedThisFrame(400), "Escape.ToolToUi_DeferDoesNotPreConsumeGate");
            AssertTrue(
                MarqueePointerLogic.TryConsumeUiColorModalEscape(gate, 400, true, colorModalOpen, false, true, true),
                "Escape.ToolToUi_UiClosesColorModalAfterDefer");
            AssertTrue(gate.IsConsumedThisFrame(400), "Escape.ToolToUi_ActualCloserRegistersGate");

            // 3. Vanilla Bulldoze (only UI runs):
            gate.Reset();
            AssertTrue(
                MarqueePointerLogic.TryConsumeUiColorModalEscape(gate, 500, true, true, false, true, true),
                "Escape.VanillaBulldozeClosesColorModal");
            AssertTrue(
                !MarqueePointerLogic.TryConsumeUiColorModalEscape(gate, 501, false, true, false, true, true),
                "Escape.BlockedWhenCannotUseTool");
            AssertEqual(
                EscapeAction.CancelPointerOrDrag,
                MarqueePointerLogic.ResolveEscapeAction(false, false, true, true, true),
                "Escape.PointerPressedDoesNotClearExistingPending");
            AssertEqual(
                EscapeAction.CancelPointerOrDrag,
                MarqueePointerLogic.ResolveEscapeAction(false, true, false, true, true),
                "Escape.DraggingCancelsDragFirst");
            AssertEqual(
                EscapeAction.ClearSelection,
                MarqueePointerLogic.ResolveEscapeAction(false, false, false, true, false),
                "Escape.PendingClearsSelection");
            AssertEqual(
                EscapeAction.ClearSelection,
                MarqueePointerLogic.ResolveEscapeAction(false, false, false, false, true),
                "Escape.RetainedHiddenEditsClearsSelection");
            AssertEqual(
                EscapeAction.None,
                MarqueePointerLogic.ResolveEscapeAction(false, false, false, false, false),
                "Escape.IdlePassesThrough");
            AssertTrue(
                MarqueePointerLogic.CanClearSelection(true, true, false, false, true),
                "CanClear.TrueForHiddenRetainedEdits");
            AssertTrue(
                !MarqueePointerLogic.CanClearSelection(false, true, false, false, true),
                "CanClear.BlockedDuringInputFieldFocus");

            // Filtered-out edit state retention: 0 visible items must still retain locked box or manual click-adds.
            AssertTrue(
                MarqueePointerLogic.ShouldRetainFilteredSelection(0, hasUsableQuad: false, manuallyAddedCount: 1),
                "Retain.ZeroVisibleWithManualAddsPreserved");
            AssertTrue(
                MarqueePointerLogic.ShouldRetainFilteredSelection(0, hasUsableQuad: true, manuallyAddedCount: 0),
                "Retain.ZeroVisibleWithUsableQuadPreserved");
            AssertTrue(
                MarqueePointerLogic.ShouldRetainFilteredSelection(2, hasUsableQuad: false, manuallyAddedCount: 0),
                "Retain.VisibleItemsPreserved");
            AssertTrue(
                !MarqueePointerLogic.ShouldRetainFilteredSelection(0, hasUsableQuad: false, manuallyAddedCount: 0),
                "Retain.CompletelyEmptyDropped");
            AssertEqual(
                "hidden_retained|2",
                MarqueePointerLogic.ComputeHiddenRetainedNotice(0, hasUsableQuad: false, manuallyAddedCount: 2),
                "Retain.NoticeShowsManualCountWhenHidden");
            AssertEqual(
                "hidden_box",
                MarqueePointerLogic.ComputeHiddenRetainedNotice(0, hasUsableQuad: true, manuallyAddedCount: 0),
                "Retain.NoticeShowsBoxWhenHidden");
            AssertEqual(
                string.Empty,
                MarqueePointerLogic.ComputeHiddenRetainedNotice(1, hasUsableQuad: false, manuallyAddedCount: 1),
                "Retain.NoticeEmptyWhenVisible");
        }

        private static void TestSingleClickHiddenRetainedClearedByEscape()
        {
            // Flow: pure single-click add (no quad) -> all filtered out -> ESC clears -> re-enabling filter does not bring it back.
            bool hasUsableQuad = false;
            int manuallyAdded = 1;
            int visibleCount = 1;

            bool hasPending = visibleCount > 0;
            bool hasRetainedEdits = MarqueePointerLogic.ShouldRetainFilteredSelection(visibleCount, hasUsableQuad, manuallyAdded);
            AssertTrue(hasPending && hasRetainedEdits, "Flow.Step1.SingleClickAddedActive");

            // Step 2: filter hides the manually added item (visible becomes 0, no box).
            visibleCount = 0;
            hasPending = visibleCount > 0;
            hasRetainedEdits = MarqueePointerLogic.ShouldRetainFilteredSelection(visibleCount, hasUsableQuad, manuallyAdded);
            AssertTrue(!hasPending && hasRetainedEdits, "Flow.Step2.ZeroVisibleRetainsManualAdd");
            AssertEqual(
                "hidden_retained|1",
                MarqueePointerLogic.ComputeHiddenRetainedNotice(visibleCount, hasUsableQuad, manuallyAdded),
                "Flow.Step2.NoticeReportsHiddenManualAdd");
            AssertTrue(
                MarqueePointerLogic.CanClearSelection(true, true, false, hasPending, hasRetainedEdits),
                "Flow.Step2.CustomClearHotkeyEnabled");

            // Step 3: press ESC -> clears retained pending selection.
            EscapeAction esc = MarqueePointerLogic.ResolveEscapeAction(
                importantModalOpen: false,
                dragging: false,
                pointerPressed: false,
                hasPending: hasPending,
                hasRetainedEdits: hasRetainedEdits);
            AssertEqual(EscapeAction.ClearSelection, esc, "Flow.Step3.EscapeClearsRetainedManualAdd");
            if (esc == EscapeAction.ClearSelection)
            {
                manuallyAdded = 0;
                hasUsableQuad = false;
                visibleCount = 0;
            }

            // Step 4: re-enable filter -> no pending/retained record remains, so item does not reappear.
            hasRetainedEdits = MarqueePointerLogic.ShouldRetainFilteredSelection(visibleCount, hasUsableQuad, manuallyAdded);
            AssertTrue(!hasRetainedEdits, "Flow.Step4.DoesNotReappearAfterFilterRestored");
            AssertEqual(
                string.Empty,
                MarqueePointerLogic.ComputeHiddenRetainedNotice(visibleCount, hasUsableQuad, manuallyAdded),
                "Flow.Step4.NoticeCleared");
            AssertEqual(
                EscapeAction.None,
                MarqueePointerLogic.ResolveEscapeAction(false, false, false, false, hasRetainedEdits),
                "Flow.Step4.SubsequentEscapePassesThrough");
        }

        private static void TestColorLibraryParsingAndTripleFallback()
        {
            // Valid hex parsing + uppercase normalization + explicit pure black preserved.
            AssertTrue(ColorLibrary.TryParseHexRgb("#1a2b3c", out Rgb24 rgb1), "Color.LowercaseHexValid");
            AssertEqual("#1A2B3C", rgb1.ToHex(), "Color.NormalizedUppercase");
            AssertTrue(ColorLibrary.TryParseHexRgb("  #000000 ", out Rgb24 black), "Color.ExplicitBlackAllowed");
            AssertEqual(new Rgb24(0, 0, 0), black, "Color.ExplicitBlackRgb");

            // Invalid/missing/corrupt hex falls back cleanly to defaults.
            AssertEqual(ColorLibrary.DefaultBuildingResidential, ColorLibrary.NormalizeHex(null, ColorLibrary.DefaultBuildingResidential), "Color.NullFallsBack");
            AssertEqual(ColorLibrary.DefaultBuildingResidential, ColorLibrary.NormalizeHex("", ColorLibrary.DefaultBuildingResidential), "Color.EmptyFallsBack");
            AssertEqual(ColorLibrary.DefaultBuildingResidential, ColorLibrary.NormalizeHex("#123", ColorLibrary.DefaultBuildingResidential), "Color.ShortHexFallsBack");
            AssertEqual(ColorLibrary.DefaultBuildingResidential, ColorLibrary.NormalizeHex("#GGGGGG", ColorLibrary.DefaultBuildingResidential), "Color.NonHexFallsBack");
            AssertEqual(ColorLibrary.DefaultBuildingResidential, ColorLibrary.NormalizeHex("#FF00FFAA", ColorLibrary.DefaultBuildingResidential), "Color.EightHexRejected");
            AssertEqual(ColorLibrary.DefaultBuildingResidential, ColorLibrary.NormalizeHex("FF00FF", ColorLibrary.DefaultBuildingResidential), "Color.MissingHashRejected");

            // Alpha fallback rules: NaN / Infinity / negative / >1.0001 corrupt -> fallback; explicit 0f preserved for outline hide.
            AssertEqual(ColorLibrary.DefaultAlphaOutline, ColorLibrary.NormalizeAlpha(float.NaN, ColorLibrary.DefaultAlphaOutline), "Alpha.NaNFallsBack");
            AssertEqual(ColorLibrary.DefaultAlphaOutline, ColorLibrary.NormalizeAlpha(float.PositiveInfinity, ColorLibrary.DefaultAlphaOutline), "Alpha.InfFallsBack");
            AssertEqual(ColorLibrary.DefaultAlphaOutline, ColorLibrary.NormalizeAlpha(-0.5f, ColorLibrary.DefaultAlphaOutline), "Alpha.NegativeFallsBack");
            AssertEqual(ColorLibrary.DefaultAlphaOutline, ColorLibrary.NormalizeAlpha(50f, ColorLibrary.DefaultAlphaOutline), "Alpha.CorruptLargeFallsBack");
            AssertEqual(0f, ColorLibrary.NormalizeAlpha(0f, ColorLibrary.DefaultAlphaOutline), "Alpha.ZeroAllowedForOutlineHide");

            // Simulated legacy config upgrade (missing/null/corrupt fields on deserialized palette): Sanitize restores all defaults.
            var legacy = new ColorPaletteData
            {
                MarqueeGroundBorder = null,
                MarqueeGroundFill = "",
                MarqueeUndergroundBorder = "bad",
                MarqueeUndergroundFill = "#12",
                BuildingResidential = null,
                BuildingCommercial = "#GGGGGG",
                BuildingIndustrial = null,
                BuildingOffice = "   ",
                BuildingService = "#12345678",
                WarningPulseStart = null,
                WarningPulseEnd = "invalid",
                AssetNetwork = null,
                AssetTree = "",
                AssetProp = null,
                AssetDecal = null,
                AssetArea = null,
                AssetMoving = null,
                DarkOutline = null,
                AlphaMarqueeFill = float.NaN,
                AlphaBuildingFill = -1f,
                AlphaOutline = float.NegativeInfinity,
            };
            ColorLibrary.Sanitize(legacy);
            ColorPaletteData defaults = ColorLibrary.CreateDefaultPalette();
            AssertEqual(defaults.MarqueeGroundBorder, legacy.MarqueeGroundBorder, "Legacy.GroundBorderRestored");
            AssertEqual(defaults.MarqueeUndergroundFill, legacy.MarqueeUndergroundFill, "Legacy.UndergroundFillRestored");
            AssertEqual(defaults.BuildingResidential, legacy.BuildingResidential, "Legacy.BuildingResRestored");
            AssertEqual(defaults.BuildingService, legacy.BuildingService, "Legacy.BuildingServiceRestored");
            AssertEqual(defaults.WarningPulseStart, legacy.WarningPulseStart, "Legacy.WarningStartRestored");
            AssertEqual(defaults.AssetNetwork, legacy.AssetNetwork, "Legacy.AssetNetworkRestored");
            AssertEqual(defaults.DarkOutline, legacy.DarkOutline, "Legacy.DarkOutlineRestored");
            AssertEqual(defaults.AlphaMarqueeFill, legacy.AlphaMarqueeFill, "Legacy.AlphaMarqueeRestored");
            AssertEqual(defaults.AlphaBuildingFill, legacy.AlphaBuildingFill, "Legacy.AlphaBuildingRestored");
            AssertEqual(defaults.AlphaOutline, legacy.AlphaOutline, "Legacy.AlphaOutlineRestored");

            // Key mutation + JSON output preserves valid edits & rejects corrupt values.
            AssertTrue(ColorLibrary.SetColorByKey(legacy, "buildingResidential", "#00ff88"), "Color.SetValidKey");
            AssertTrue(!ColorLibrary.SetColorByKey(legacy, "buildingResidential", "badhex"), "Color.RejectInvalidKeyUpdate");
            AssertEqual("#00FF88", legacy.BuildingResidential, "Color.NormalizedKeyAfterUpdate");
            AssertTrue(ColorLibrary.SetAlphaByKey(legacy, "alphaOutline", 0f), "Alpha.SetZeroOutline");
            string json = ColorLibrary.ToJson(legacy);
            AssertTrue(json.Contains("\"buildingResidential\":\"#00FF88\""), "Color.JsonContainsUpdatedColor");
            AssertTrue(json.Contains("\"alphaOutline\":0"), "Color.JsonContainsOutlineZero");

            // Presets: all 4 preset IDs resolve to valid sanitized palettes; unknown rejected; colorblind avoids red/green.
            string[] presetIds = { "classic", "neon", "colorblind", "pastel" };
            for (int i = 0; i < presetIds.Length; i++)
            {
                AssertTrue(ColorLibrary.TryGetPreset(presetIds[i], out ColorPaletteData preset), "Preset.Exists_" + presetIds[i]);
                string beforeJson = ColorLibrary.ToJson(preset);
                ColorLibrary.Sanitize(preset);
                AssertEqual(beforeJson, ColorLibrary.ToJson(preset), "Preset.AlreadyCanonical_" + presetIds[i]);
            }
            AssertTrue(!ColorLibrary.TryGetPreset("nonexistent", out ColorPaletteData missingPreset) && missingPreset == null, "Preset.UnknownRejected");

            AssertTrue(ColorLibrary.TryGetPreset("colorblind", out ColorPaletteData cb), "Preset.ColorblindLoaded");
            AssertTrue(ColorLibrary.TryParseHexRgb(cb.BuildingResidential, out Rgb24 cbRes), "Preset.ColorblindResRgb");
            AssertTrue(ColorLibrary.TryParseHexRgb(cb.BuildingService, out Rgb24 cbSrv), "Preset.ColorblindServiceRgb");
            AssertTrue(ColorLibrary.TryParseHexRgb(cb.MarqueeGroundBorder, out Rgb24 cbBorder), "Preset.ColorblindBorderRgb");
            // Residential uses Sky Blue (B dominant), Ground Border uses Amber (no green-vs-red clash).
            AssertTrue(cbRes.B > cbRes.R && cbRes.B > cbRes.G, "Preset.ColorblindResNotGreen");
            AssertTrue(cbBorder.R > cbBorder.B && cbBorder.G > 100, "Preset.ColorblindBorderAmberNotPureRed");
            AssertTrue(!cbRes.Equals(cbSrv) && !cbRes.Equals(cbBorder), "Preset.ColorblindKeyColorsDistinct");

            // DeferredSaveCoordinator: verifies both shutdown orders prevent losing the last 0.25s color edit.
            var coordinator = new DeferredSaveCoordinator();
            var paletteTarget = ColorLibrary.CreateDefaultPalette();
            int savedCount = 0;
            string savedHex = null;
            Action<ColorPaletteData> saveTarget = p =>
            {
                savedCount++;
                savedHex = p.BuildingResidential;
            };

            // Order A: Mod.OnDispose() flushes BEFORE Settings reference is cleared, then UISystem.OnDestroy() runs.
            ColorPaletteData simulatedGlobalSettings = paletteTarget;
            ColorLibrary.SetColorByKey(simulatedGlobalSettings, "buildingResidential", "#AA1122");
            coordinator.Schedule(simulatedGlobalSettings, saveTarget, 0.25f);
            AssertTrue(!coordinator.Tick(0.10f), "DeferredSave.DoesNotFlushEarly");
            AssertEqual(0, savedCount, "DeferredSave.StillWaitingWithinDebounce");
            // Simulate Mod.OnDispose() flushing BEFORE clearing global Settings:
            AssertTrue(coordinator.Flush(), "DeferredSave.OnDisposeFlushesPending");
            simulatedGlobalSettings = null;
            // Subsequent UISystem.OnDestroy() flush is an idempotent no-op:
            AssertTrue(!coordinator.Flush(), "DeferredSave.SubsequentOnDestroyNoDuplicate");
            AssertEqual(1, savedCount, "DeferredSave.SavedOnceBeforeDisposeClear");
            AssertEqual("#AA1122", savedHex, "DeferredSave.OrderAPersistedHex");

            // Order B: Global reference already nulled BEFORE UISystem.OnDestroy() Flush() runs -> captured target still saves!
            simulatedGlobalSettings = paletteTarget;
            ColorLibrary.SetColorByKey(simulatedGlobalSettings, "buildingResidential", "#33CCFF");
            coordinator.Schedule(simulatedGlobalSettings, saveTarget, 0.25f);
            simulatedGlobalSettings = null; // cleared without calling OnDispose flush first
            AssertTrue(coordinator.Flush(), "DeferredSave.CapturedTargetStillFlushesWhenGlobalNulled");
            AssertEqual(2, savedCount, "DeferredSave.OrderBSavedOnce");
            AssertEqual("#33CCFF", savedHex, "DeferredSave.OrderBPersistedLastEdit");

            // Debounce timer expiry & SaveNow cancellation:
            ColorLibrary.SetColorByKey(paletteTarget, "buildingResidential", "#44EE55");
            coordinator.Schedule(paletteTarget, saveTarget, 0.25f);
            AssertTrue(coordinator.Tick(0.25f), "DeferredSave.TickExpiresAndFlushes");
            AssertEqual(3, savedCount, "DeferredSave.TickSavedOnce");
            ColorLibrary.SetColorByKey(paletteTarget, "buildingResidential", "#998877");
            coordinator.Schedule(paletteTarget, saveTarget, 0.25f);
            coordinator.SaveNow(paletteTarget, saveTarget);
            AssertTrue(!coordinator.HasPending && !coordinator.Flush(), "DeferredSave.SaveNowClearsPending");
            AssertEqual(4, savedCount, "DeferredSave.SaveNowCountExact");
            AssertEqual("#998877", savedHex, "DeferredSave.SaveNowPersisted");

            // Single-target contract: scheduling a DIFFERENT instance flushes prior target first instead of dropping it.
            var otherTarget = ColorLibrary.CreateDefaultPalette();
            ColorLibrary.SetColorByKey(paletteTarget, "buildingResidential", "#101010");
            ColorLibrary.SetColorByKey(otherTarget, "buildingResidential", "#202020");
            coordinator.Schedule(paletteTarget, saveTarget, 0.25f);
            coordinator.Schedule(otherTarget, saveTarget, 0.25f);
            AssertEqual(5, savedCount, "DeferredSave.SwitchingTargetFlushesPriorTarget");
            AssertEqual("#101010", savedHex, "DeferredSave.PriorTargetSavedBeforeOverwrite");
            AssertTrue(coordinator.Flush(), "DeferredSave.NewTargetStillPendingUntilFlushed");
            AssertEqual(6, savedCount, "DeferredSave.NewTargetFlushed");
            AssertEqual("#202020", savedHex, "DeferredSave.NewTargetPersisted");
        }

        private static void TestAssetOverlayBudgetDecimationAndPerf()
        {
            // 1. Area polygon decimation bounds & strict monotonicity
            var idx = new List<int>();
            AssetOverlayLogic.DecimatePolygonIndices(1, AssetOverlayLogic.MaxEdgesPerArea, idx);
            AssertEqual(0, idx.Count, "AreaDecimate.SingleNodeEmpty");
            AssetOverlayLogic.DecimatePolygonIndices(12, AssetOverlayLogic.MaxEdgesPerArea, idx);
            AssertEqual(12, idx.Count, "AreaDecimate.UnderCapKeepsAll");
            AssetOverlayLogic.DecimatePolygonIndices(400, AssetOverlayLogic.MaxEdgesPerArea, idx);
            AssertEqual(AssetOverlayLogic.MaxEdgesPerArea, idx.Count, "AreaDecimate.HugePastureCappedAt20Edges");
            for (int i = 1; i < idx.Count; i++)
            {
                AssertTrue(idx[i] > idx[i - 1], "AreaDecimate.StrictlyIncreasingIndices");
            }
            AssertEqual(0, idx[0], "AreaDecimate.StartsAtVertexZero");
            AssertTrue(idx[idx.Count - 1] < 400, "AreaDecimate.WithinBounds");

            // 2. Network width scaling & clamp fallbacks
            AssertEqual(3.2f, AssetOverlayLogic.ClampNetWidth(float.NaN), "NetWidth.NaNFallback");
            AssertEqual(3.2f, AssetOverlayLogic.ClampNetWidth(0f), "NetWidth.ZeroFallback");
            AssertEqual(1.2f, AssetOverlayLogic.ClampNetWidth(0.5f), "NetWidth.SmallPipeMinClamp");
            AssertEqual(13.6f, AssetOverlayLogic.ClampNetWidth(16f), "NetWidth.AvenueScaled");
            AssertEqual(24.0f, AssetOverlayLogic.ClampNetWidth(40f), "NetWidth.HighwayMaxClamp");

            // 3. Budget allocation: <=1600 fast path admits all (including 1000 trees)
            var candidates = new List<AssetBudgetCandidate>(2600);
            var scratchOrder = new List<int>(2600);
            var projectedFlags = new List<bool>(2600);
            var projectedIndices = new List<int>(2600);

            for (int i = 0; i < 1000; i++)
            {
                candidates.Add(new AssetBudgetCandidate
                {
                    WorldX = i * 2f,
                    WorldZ = 0f,
                    DistSqToCursor = i * 4f,
                    PrimitiveCost = 1,
                    InViewport = i < 500,
                    Valid = true,
                });
            }
            int used1k = AssetOverlayLogic.AllocateProjectedBudget(
                candidates, AssetOverlayLogic.MaxAssetOverlayPrimitives,
                scratchOrder, projectedFlags, projectedIndices);
            AssertEqual(1000, used1k, "AssetBudget.FastPathAll1000Projected");
            AssertEqual(1000, projectedIndices.Count, "AssetBudget.FastPathAll1000Indices");

            // 4. Budget allocation: >1600 viewport culling first
            candidates.Clear();
            for (int i = 0; i < 2500; i++)
            {
                bool inView = i >= 1000 && i < 2200; // 1200 in viewport, 1300 offscreen
                candidates.Add(new AssetBudgetCandidate
                {
                    WorldX = i,
                    WorldZ = 0f,
                    DistSqToCursor = i * (float)i,
                    PrimitiveCost = 1,
                    InViewport = inView,
                    Valid = true,
                });
            }
            int usedView = AssetOverlayLogic.AllocateProjectedBudget(
                candidates, AssetOverlayLogic.MaxAssetOverlayPrimitives,
                scratchOrder, projectedFlags, projectedIndices);
            AssertEqual(1200, usedView, "AssetBudget.ViewportOnly1200WhenOffscreenPushesOver1600");
            AssertTrue(!projectedFlags[0], "AssetBudget.OffscreenFallsBackToNativeHighlight");
            AssertTrue(projectedFlags[1500], "AssetBudget.InViewportProjected");

            // 5. Budget allocation: >1600 in-viewport -> nearest to cursor wins, rest fallback
            candidates.Clear();
            for (int i = 0; i < 2400; i++)
            {
                // Reverse distance order so furthest items appear earliest in input list
                float distSq = (2399 - i) * (2399 - i);
                candidates.Add(new AssetBudgetCandidate
                {
                    WorldX = i,
                    WorldZ = 0f,
                    DistSqToCursor = distSq,
                    PrimitiveCost = 1,
                    InViewport = true,
                    Valid = true,
                });
            }
            int usedProximity = AssetOverlayLogic.AllocateProjectedBudget(
                candidates, AssetOverlayLogic.MaxAssetOverlayPrimitives,
                scratchOrder, projectedFlags, projectedIndices);
            AssertEqual(1600, usedProximity, "AssetBudget.CappedAtExact1600");
            AssertTrue(!projectedFlags[0], "AssetBudget.FarthestFallsBackToNativeHighlight");
            AssertTrue(projectedFlags[2399], "AssetBudget.NearestToCursorPrioritized");

            // 6. Mixed area outlines (cost 20) + single primitives obey <=1600 hard ceiling without partial polygon
            candidates.Clear();
            for (int i = 0; i < 1590; i++)
            {
                candidates.Add(new AssetBudgetCandidate { DistSqToCursor = i, PrimitiveCost = 1, InViewport = true, Valid = true });
            }
            candidates.Add(new AssetBudgetCandidate { DistSqToCursor = 1595f, PrimitiveCost = 20, InViewport = true, Valid = true }); // doesn't fit cleanly (only 10 left)
            candidates.Add(new AssetBudgetCandidate { DistSqToCursor = 1600f, PrimitiveCost = 1, InViewport = true, Valid = true });  // fits in remaining 10
            int usedMixed = AssetOverlayLogic.AllocateProjectedBudget(
                candidates, AssetOverlayLogic.MaxAssetOverlayPrimitives,
                scratchOrder, projectedFlags, projectedIndices);
            AssertEqual(1591, usedMixed, "AssetBudget.AreaOverRemainingFallsBackWholeAndAdmitsFittingItem");
            AssertTrue(!projectedFlags[1590], "AssetBudget.OversizedAreaFallsBackInsteadOfHalfDrawn");
            AssertTrue(projectedFlags[1591], "AssetBudget.SubsequentSmallItemAdmitted");

            // 7. Offline CPU throughput benchmark for 1000-tree & 2500-mixed overflow scenarios (200 iterations each)
            var bench1k = new List<AssetBudgetCandidate>(1000);
            for (int i = 0; i < 1000; i++)
            {
                bench1k.Add(new AssetBudgetCandidate { WorldX = i * 3f, WorldZ = i * 1.5f, DistSqToCursor = i, PrimitiveCost = 1, InViewport = true, Valid = true });
            }
            // Warmup JIT
            AssetOverlayLogic.AllocateProjectedBudget(bench1k, AssetOverlayLogic.MaxAssetOverlayPrimitives, scratchOrder, projectedFlags, projectedIndices);
            var sw1k = System.Diagnostics.Stopwatch.StartNew();
            for (int iter = 0; iter < 200; iter++)
            {
                AssetOverlayLogic.AllocateProjectedBudget(bench1k, AssetOverlayLogic.MaxAssetOverlayPrimitives, scratchOrder, projectedFlags, projectedIndices);
            }
            sw1k.Stop();

            var benchOverflow = new List<AssetBudgetCandidate>(2500);
            var decIndices = new List<int>(20);
            for (int i = 0; i < 2500; i++)
            {
                benchOverflow.Add(new AssetBudgetCandidate
                {
                    WorldX = i * 2f,
                    WorldZ = (i % 50) * 4f,
                    DistSqToCursor = ((i * 7919) % 2500) + 1f,
                    PrimitiveCost = (i % 50 == 0) ? 20 : 1,
                    InViewport = true,
                    Valid = true,
                });
            }
            AssetOverlayLogic.AllocateProjectedBudget(benchOverflow, AssetOverlayLogic.MaxAssetOverlayPrimitives, scratchOrder, projectedFlags, projectedIndices);
            var swOverflow = System.Diagnostics.Stopwatch.StartNew();
            for (int iter = 0; iter < 200; iter++)
            {
                AssetOverlayLogic.AllocateProjectedBudget(benchOverflow, AssetOverlayLogic.MaxAssetOverlayPrimitives, scratchOrder, projectedFlags, projectedIndices);
                AssetOverlayLogic.DecimatePolygonIndices(400, AssetOverlayLogic.MaxEdgesPerArea, decIndices);
            }
            swOverflow.Stop();

            double us1k = (sw1k.Elapsed.TotalMilliseconds * 1000.0) / 200.0;
            double usOverflow = (swOverflow.Elapsed.TotalMilliseconds * 1000.0) / 200.0;
            AssertTrue(usOverflow < 10000.0, "AssetBudget.PerfUnder10msPerRefresh");
            Console.WriteLine($"AssetOverlay CPU bench (200 runs avg): 1k_fast={us1k:F1} us/refresh, 2.5k_overflow_sort+decimate={usOverflow:F1} us/refresh.");
        }
    }
}
