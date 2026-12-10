using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static void TestInvalidGeometryFallbackHighlights()
        {
            // 1. Direct invalid-geometry evaluation against real production AssetOverlayLogic helpers
            AssetRenderKind badCurveNan = AssetOverlayLogic.EvaluateCurveMarker(
                float.NaN, 0f, 0f,
                1f, 0f, 0f,
                2f, 0f, 0f,
                3f, 0f, 0f,
                1.5f, 0f, 0f,
                6f,
                out float widthNan);
            AssertTrue(badCurveNan == AssetRenderKind.None, "InvalidGeo.CurveNanIsRenderKindNone");
            AssertEqual(0f, widthNan, "InvalidGeo.CurveNanWidthZero");

            AssetRenderKind badCurveInf = AssetOverlayLogic.EvaluateCurveMarker(
                0f, 0f, 0f,
                1f, 0f, 0f,
                2f, float.PositiveInfinity, 0f,
                3f, 0f, 0f,
                1.5f, 0f, 0f,
                6f,
                out float _);
            AssertTrue(badCurveInf == AssetRenderKind.None, "InvalidGeo.CurveInfIsRenderKindNone");

            AssetRenderKind badCurveMid = AssetOverlayLogic.EvaluateCurveMarker(
                0f, 0f, 0f,
                1f, 0f, 0f,
                2f, 0f, 0f,
                3f, 0f, 0f,
                1.5f, float.NaN, 0f,
                6f,
                out float _);
            AssertTrue(badCurveMid == AssetRenderKind.None, "InvalidGeo.CurveBadMidIsRenderKindNone");

            AssetRenderKind badNetNode = AssetOverlayLogic.EvaluateNetworkNodeMarker(
                true,
                float.NegativeInfinity, 0f, 5f,
                out float netNodeDiameter);
            AssertTrue(badNetNode == AssetRenderKind.None, "InvalidGeo.NetNodeInfIsRenderKindNone");
            AssertEqual(0f, netNodeDiameter, "InvalidGeo.NetNodeInfDiameterZero");

            AssetRenderKind badObjMissing = AssetOverlayLogic.EvaluateObjectCircleMarker(false, 0f, 0f, 0f);
            AssetRenderKind badObjNan = AssetOverlayLogic.EvaluateObjectCircleMarker(true, 10f, float.NaN, 20f);
            AssetRenderKind badObjInf = AssetOverlayLogic.EvaluateObjectCircleMarker(true, 10f, 0f, float.PositiveInfinity);
            AssertTrue(badObjMissing == AssetRenderKind.None, "InvalidGeo.MissingTransformIsRenderKindNone");
            AssertTrue(badObjNan == AssetRenderKind.None, "InvalidGeo.TransformNanIsRenderKindNone");
            AssertTrue(badObjInf == AssetRenderKind.None, "InvalidGeo.TransformInfIsRenderKindNone");

            AssetRenderKind badAreaNoBuffer = AssetOverlayLogic.EvaluateAreaMarker(false, 0, 0, 0f, 0f, 0f, 0);
            AssetRenderKind badAreaEmpty = AssetOverlayLogic.EvaluateAreaMarker(true, 0, 0, 0f, 0f, 0f, 0);
            AssetRenderKind badAreaZeroFinite = AssetOverlayLogic.EvaluateAreaMarker(true, 4, 0, 0f, 0f, 0f, 0);
            AssetRenderKind badAreaBadCentroid = AssetOverlayLogic.EvaluateAreaMarker(true, 4, 4, float.PositiveInfinity, 0f, 0f, 4);
            AssetRenderKind smallFiniteArea = AssetOverlayLogic.EvaluateAreaMarker(true, 2, 2, 10f, 0f, 20f, 0);
            AssertTrue(badAreaNoBuffer == AssetRenderKind.None, "InvalidGeo.AreaNoBufferIsRenderKindNone");
            AssertTrue(badAreaEmpty == AssetRenderKind.None, "InvalidGeo.AreaEmptyNodesIsRenderKindNone");
            AssertTrue(badAreaZeroFinite == AssetRenderKind.None, "InvalidGeo.AreaZeroFiniteNodesIsRenderKindNone");
            AssertTrue(badAreaBadCentroid == AssetRenderKind.None, "InvalidGeo.AreaNonFiniteCentroidIsRenderKindNone");
            AssertTrue(smallFiniteArea == AssetRenderKind.Circle, "InvalidGeo.AreaTwoValidNodesFallsBackToCircle");

            // 2. End-to-end marker -> candidate -> budget allocation -> fallback set -> native Highlighted check
            AssetRenderKind validCurve = AssetOverlayLogic.EvaluateCurveMarker(
                0f, 0f, 0f,
                2f, 0f, 0f,
                4f, 0f, 0f,
                6f, 0f, 0f,
                3f, 0f, 0f,
                8f,
                out float validCurveWidth);
            AssertTrue(validCurve == AssetRenderKind.Curve, "InvalidGeo.ValidCurveKind");
            AssertTrue(validCurveWidth >= 1.2f && validCurveWidth <= 24.0f, "InvalidGeo.ValidCurveWidthClamped");

            AssetRenderKind validTree = AssetOverlayLogic.EvaluateObjectCircleMarker(true, 15f, 0f, 25f);
            AssertTrue(validTree == AssetRenderKind.Circle, "InvalidGeo.ValidTreeKind");

            AssetRenderKind validArea = AssetOverlayLogic.EvaluateAreaMarker(true, 4, 4, 30f, 0f, 40f, 4);
            AssertTrue(validArea == AssetRenderKind.AreaOutline, "InvalidGeo.ValidAreaKind");

            var markerIds = new List<int>
            {
                2001, // valid Curve
                1001, // invalid Curve (NaN Bezier)
                2002, // valid Tree Circle
                1002, // invalid Tree Transform (NaN position)
                2003, // valid AreaOutline (cost 4)
                1003, // invalid Area (0 valid nodes)
                1004, // invalid Net Node (-Infinity)
            };

            var candidates = new List<AssetBudgetCandidate>
            {
                AssetOverlayLogic.BuildCandidate(validCurve, 0, 3f, 0f, 9f, true),
                AssetOverlayLogic.BuildCandidate(badCurveNan, 0, float.NaN, 0f, 0f, false),
                AssetOverlayLogic.BuildCandidate(validTree, 0, 15f, 25f, 25f, true),
                AssetOverlayLogic.BuildCandidate(badObjNan, 0, 10f, float.NaN, 0f, false),
                AssetOverlayLogic.BuildCandidate(validArea, 4, 30f, 40f, 100f, true),
                AssetOverlayLogic.BuildCandidate(badAreaZeroFinite, 0, 0f, 0f, 0f, false),
                AssetOverlayLogic.BuildCandidate(badNetNode, 0, float.NegativeInfinity, 5f, 0f, false),
            };

            AssertEqual(0, candidates[1].PrimitiveCost, "InvalidGeo.BadCurveZeroCost");
            AssertTrue(!candidates[1].Valid, "InvalidGeo.BadCurveInvalidCandidate");
            AssertEqual(0, candidates[3].PrimitiveCost, "InvalidGeo.BadObjZeroCost");
            AssertTrue(!candidates[3].Valid, "InvalidGeo.BadObjInvalidCandidate");
            AssertEqual(0, candidates[5].PrimitiveCost, "InvalidGeo.BadAreaZeroCost");
            AssertTrue(!candidates[5].Valid, "InvalidGeo.BadAreaInvalidCandidate");
            AssertEqual(0, candidates[6].PrimitiveCost, "InvalidGeo.BadNetNodeZeroCost");
            AssertTrue(!candidates[6].Valid, "InvalidGeo.BadNetNodeInvalidCandidate");

            var scratchOrder = new List<int>();
            var projectedFlags = new List<bool>();
            var projectedIndices = new List<int>();
            int used = AssetOverlayLogic.AllocateProjectedBudget(
                candidates,
                AssetOverlayLogic.MaxAssetOverlayPrimitives,
                scratchOrder,
                projectedFlags,
                projectedIndices);

            // Only the 3 valid items consume primitives (1 + 1 + 4 = 6); invalid markers stay unprojected
            AssertEqual(6, used, "InvalidGeo.UsedPrimitivesOnlyValid");
            AssertEqual(3, projectedIndices.Count, "InvalidGeo.ProjectedCountExcludesInvalid");
            AssertTrue(!projectedFlags[1] && !projectedFlags[3] && !projectedFlags[5] && !projectedFlags[6], "InvalidGeo.InvalidMarkersNotProjected");

            var fallbackIds = new HashSet<int>();
            int fallbackCount = AssetOverlayLogic.BuildFallbackSet(markerIds, projectedFlags, fallbackIds);
            AssertEqual(4, fallbackCount, "InvalidGeo.FallbackSetCount");
            AssertTrue(!fallbackIds.Contains(2001) && !fallbackIds.Contains(2002) && !fallbackIds.Contains(2003), "InvalidGeo.ValidProjectedNotInFallback");
            AssertTrue(fallbackIds.Contains(1001) && fallbackIds.Contains(1002) && fallbackIds.Contains(1003) && fallbackIds.Contains(1004), "InvalidGeo.AllInvalidEntitiesInFallback");

            // Native Highlighted decision: all invalid-geometry non-building live entities get Highlighted, while buildings/deleted do not
            AssertTrue(AssetOverlayLogic.ShouldApplyNativeHighlight(SelectionCategory.Network, fallbackIds.Contains(1001), true), "InvalidGeo.NativeHighlightAppliedToBadCurve");
            AssertTrue(AssetOverlayLogic.ShouldApplyNativeHighlight(SelectionCategory.Tree, fallbackIds.Contains(1002), true), "InvalidGeo.NativeHighlightAppliedToBadObject");
            AssertTrue(AssetOverlayLogic.ShouldApplyNativeHighlight(SelectionCategory.Area, fallbackIds.Contains(1003), true), "InvalidGeo.NativeHighlightAppliedToBadArea");
            AssertTrue(AssetOverlayLogic.ShouldApplyNativeHighlight(SelectionCategory.Network, fallbackIds.Contains(1004), true), "InvalidGeo.NativeHighlightAppliedToBadNetNode");
            AssertTrue(!AssetOverlayLogic.ShouldApplyNativeHighlight(SelectionCategory.Network, fallbackIds.Contains(2001), true), "InvalidGeo.ValidProjectedSkipsNativeHighlight");
            AssertTrue(!AssetOverlayLogic.ShouldApplyNativeHighlight(SelectionCategory.Building, true, true), "InvalidGeo.BuildingsNeverGetAssetNativeHighlight");
            AssertTrue(!AssetOverlayLogic.ShouldApplyNativeHighlight(SelectionCategory.Tree, fallbackIds.Contains(1002), false), "InvalidGeo.DeletedEntitySkipsNativeHighlight");
        }

        private static void TestFastDragReleaseAndRightClickUiGating()
        {
            // 1. State machine for press -> release without intermediate stillPressed frame:
            // Helper simulating BulkDeleteToolSystem's press/drag/click transitions using real MarqueePointerLogic.
            static (bool didCompleteDrag, bool didSingleClick, MarqueeShapeXZ completedQuad) StepPressSequence(
                CoordXZ pressWorld,
                (float dx, float dy, bool stillPressed, CoordXZ cursorWorld)[] frames)
            {
                bool pointerPressed = true;
                bool dragging = false;
                bool completedDrag = false;
                bool singleClicked = false;
                MarqueeShapeXZ finalQuad = default(MarqueeShapeXZ);

                for (int i = 0; i < frames.Length; i++)
                {
                    var f = frames[i];
                    if (pointerPressed)
                    {
                        PointerPressOutcome outcome = MarqueePointerLogic.ResolvePressUpdate(f.dx, f.dy, f.stillPressed);
                        if (outcome == PointerPressOutcome.PromoteToDrag)
                        {
                            pointerPressed = false;
                            dragging = true;
                        }
                        else if (outcome == PointerPressOutcome.CompleteDragOnRelease)
                        {
                            pointerPressed = false;
                            dragging = false;
                            completedDrag = true;
                            finalQuad = MarqueeShapeXZ.FromPoints(pressWorld, f.cursorWorld, new CoordXZ(0f, 1f), false);
                            break;
                        }
                        else if (outcome == PointerPressOutcome.SingleClick)
                        {
                            pointerPressed = false;
                            singleClicked = true;
                            break;
                        }
                    }
                    else if (dragging && !f.stillPressed)
                    {
                        dragging = false;
                        completedDrag = true;
                        finalQuad = MarqueeShapeXZ.FromPoints(pressWorld, f.cursorWorld, new CoordXZ(0f, 1f), false);
                        break;
                    }
                }

                return (completedDrag, singleClicked, finalQuad);
            }

            // 1a. Fast swipe: Press -> next frame immediately released with >7px delta (no intermediate stillPressed frame)
            var fastSwipe = StepPressSequence(
                new CoordXZ(100f, 100f),
                new[] { (24f, -18f, false, new CoordXZ(135f, 128f)) });
            AssertTrue(fastSwipe.didCompleteDrag, "FastDrag.ImmediateReleaseOverThresholdCompletesDrag");
            AssertTrue(!fastSwipe.didSingleClick, "FastDrag.ImmediateReleaseDoesNotSingleClick");
            AssertTrue(fastSwipe.completedQuad.IsUsable(), "FastDrag.ProducesUsableSelectionQuad");

            // 1b. Small jitter click: Press -> immediate release within 7px -> single click (existing behavior preserved)
            var shortClick = StepPressSequence(
                new CoordXZ(100f, 100f),
                new[] { (4f, 5f, false, new CoordXZ(100.5f, 100.5f)) });
            AssertTrue(!shortClick.didCompleteDrag, "FastDrag.WithinThresholdDoesNotDrag");
            AssertTrue(shortClick.didSingleClick, "FastDrag.WithinThresholdTriggersSingleClick");

            // 1c. Multi-frame normal drag: Press -> StayPressed(<=7) -> PromoteToDrag(>7, held) -> Release -> CompleteDrag
            var normalDrag = StepPressSequence(
                new CoordXZ(50f, 50f),
                new[]
                {
                    (2f, 2f, true, new CoordXZ(51f, 51f)),
                    (15f, 12f, true, new CoordXZ(80f, 75f)),
                    (20f, 18f, false, new CoordXZ(90f, 85f)),
                });
            AssertTrue(normalDrag.didCompleteDrag && !normalDrag.didSingleClick, "FastDrag.NormalMultiFrameDragStillWorks");
            AssertTrue(normalDrag.completedQuad.IsUsable(), "FastDrag.NormalDragUsableQuad");

            // 2. Right-click UI gating: cancel modal/drag still wins over UI, while world remove / exit tool respect mouseOverUi.
            AssertEqual(
                RightCancelAction.CloseImportantModal,
                MarqueePointerLogic.ResolveRightCancelAction(true, true, mouseOverUi: true, importantModalOpen: true, dragging: false, pointerPressed: false, hasPending: true),
                "RightClick.ModalClosesEvenOverUi");
            AssertEqual(
                RightCancelAction.CancelPointerOrDrag,
                MarqueePointerLogic.ResolveRightCancelAction(true, true, mouseOverUi: true, importantModalOpen: false, dragging: true, pointerPressed: false, hasPending: true),
                "RightClick.ActiveDragCancelsEvenOverUi");
            AssertEqual(
                RightCancelAction.CancelPointerOrDrag,
                MarqueePointerLogic.ResolveRightCancelAction(true, true, mouseOverUi: true, importantModalOpen: false, dragging: false, pointerPressed: true, hasPending: false),
                "RightClick.PointerPressedCancelsEvenOverUi");
            AssertEqual(
                RightCancelAction.None,
                MarqueePointerLogic.ResolveRightCancelAction(true, true, mouseOverUi: true, importantModalOpen: false, dragging: false, pointerPressed: false, hasPending: true),
                "RightClick.BlockedOverUiWhenWouldRemoveWorldEntity");
            AssertEqual(
                RightCancelAction.None,
                MarqueePointerLogic.ResolveRightCancelAction(true, true, mouseOverUi: true, importantModalOpen: false, dragging: false, pointerPressed: false, hasPending: false),
                "RightClick.BlockedOverUiWhenWouldExitTool");
            AssertEqual(
                RightCancelAction.RemoveEntityAtCursor,
                MarqueePointerLogic.ResolveRightCancelAction(true, true, mouseOverUi: false, importantModalOpen: false, dragging: false, pointerPressed: false, hasPending: true),
                "RightClick.RemovesWorldEntityOffUi");
            AssertEqual(
                RightCancelAction.ExitTool,
                MarqueePointerLogic.ResolveRightCancelAction(true, true, mouseOverUi: false, importantModalOpen: false, dragging: false, pointerPressed: false, hasPending: false),
                "RightClick.ExitsToolOffUiWhenIdle");

            // 4. Panel hotkeys blocked while Color Palette modal is open, while ESC keeps closing the modal.
            AssertTrue(
                MarqueePointerLogic.CanUsePanelHotkeys(allowInput: true, toolOrBulldozeActive: true, pointerIdle: true, colorModalOpen: false),
                "PanelHotkeys.AllowedWhenColorModalClosed");
            AssertTrue(
                !MarqueePointerLogic.CanUsePanelHotkeys(allowInput: true, toolOrBulldozeActive: true, pointerIdle: true, colorModalOpen: true),
                "PanelHotkeys.BlockedWhenColorModalOpen");
            AssertTrue(
                MarqueePointerLogic.TryConsumeUiColorModalEscape(null, 1, canUse: true, colorModalOpen: true, importantModalOpen: false, allowInput: true, escapePressedThisFrame: true),
                "ColorModal.EscapeStillWorksWhenPanelHotkeysBlocked");

        }

        private static void TestDragAbortOnFocusLossAndGuards()
        {
            AssertTrue(
                MarqueePointerLogic.IsInputAllowed(appFocused: true, hasInputFieldFocus: false),
                "InputAllowed.FocusedAndNoTextField");
            AssertTrue(
                !MarqueePointerLogic.IsInputAllowed(appFocused: false, hasInputFieldFocus: false),
                "InputAllowed.BlockedWhenAltTabbed");
            AssertTrue(
                !MarqueePointerLogic.IsInputAllowed(appFocused: true, hasInputFieldFocus: true),
                "InputAllowed.BlockedWhenTextFieldFocused");

            // Alt-Tab / focus loss while dragging must Cancel (never Complete even if stillPressed became false)
            bool altTabAllow = MarqueePointerLogic.IsInputAllowed(appFocused: false, hasInputFieldFocus: false);
            AssertEqual(
                DragUpdateOutcome.Cancel,
                MarqueePointerLogic.ResolveDragUpdate(altTabAllow, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: false, stillPressed: false),
                "DragAbort.AltTabReleaseCancelsInsteadOfCompleting");
            AssertEqual(
                DragUpdateOutcome.Cancel,
                MarqueePointerLogic.ResolveDragUpdate(altTabAllow, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: false, stillPressed: true),
                "DragAbort.AltTabWhileHeldCancels");

            // Input field focus / important modal / active undo / queued deletion during drag also Cancel
            bool textFocusAllow = MarqueePointerLogic.IsInputAllowed(appFocused: true, hasInputFieldFocus: true);
            AssertEqual(
                DragUpdateOutcome.Cancel,
                MarqueePointerLogic.ResolveDragUpdate(textFocusAllow, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: false, stillPressed: false),
                "DragAbort.TextFieldFocusCancels");
            AssertEqual(
                DragUpdateOutcome.Cancel,
                MarqueePointerLogic.ResolveDragUpdate(allowInput: true, importantModalOpen: true, hasActiveUndo: false, queuedDeletion: false, stillPressed: false),
                "DragAbort.ImportantModalCancels");
            AssertEqual(
                DragUpdateOutcome.Cancel,
                MarqueePointerLogic.ResolveDragUpdate(allowInput: true, importantModalOpen: false, hasActiveUndo: true, queuedDeletion: false, stillPressed: false),
                "DragAbort.ActiveUndoCancels");
            AssertEqual(
                DragUpdateOutcome.Cancel,
                MarqueePointerLogic.ResolveDragUpdate(allowInput: true, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: true, stillPressed: false),
                "DragAbort.QueuedDeletionCancels");

            // Normal focused drag continues while held and completes only when released with all guards clear
            bool focusedAllow = MarqueePointerLogic.IsInputAllowed(appFocused: true, hasInputFieldFocus: false);
            AssertEqual(
                DragUpdateOutcome.Continue,
                MarqueePointerLogic.ResolveDragUpdate(focusedAllow, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: false, stillPressed: true),
                "DragAbort.FocusedHeldContinues");
            AssertEqual(
                DragUpdateOutcome.Complete,
                MarqueePointerLogic.ResolveDragUpdate(focusedAllow, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: false, stillPressed: false),
                "DragAbort.FocusedReleaseCompletes");

            // Fast drag release (CompleteDragOnRelease) must also obey ResolveDragUpdate guards and abort instead of completing
            static (bool completed, bool cancelled) StepFastReleaseWithGuards(
                float dx,
                float dy,
                bool allowInputAtRelease,
                bool importantModalOpen,
                bool hasActiveUndo,
                bool queuedDeletion)
            {
                PointerPressOutcome pressOutcome = MarqueePointerLogic.ResolvePressUpdate(dx, dy, stillPressed: false);
                if (pressOutcome == PointerPressOutcome.CompleteDragOnRelease)
                {
                    if (MarqueePointerLogic.ResolveDragUpdate(
                            allowInputAtRelease,
                            importantModalOpen,
                            hasActiveUndo,
                            queuedDeletion,
                            stillPressed: false) == DragUpdateOutcome.Cancel)
                    {
                        return (false, true);
                    }
                    return (true, false);
                }
                return (false, false);
            }

            var fastReleaseLostFocus = StepFastReleaseWithGuards(24f, -18f, allowInputAtRelease: false, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: false);
            AssertTrue(!fastReleaseLostFocus.completed && fastReleaseLostFocus.cancelled, "CompleteDragOnRelease.FocusLossCancelsInsteadOfCompleting");
            var fastReleaseModal = StepFastReleaseWithGuards(24f, -18f, allowInputAtRelease: true, importantModalOpen: true, hasActiveUndo: false, queuedDeletion: false);
            AssertTrue(!fastReleaseModal.completed && fastReleaseModal.cancelled, "CompleteDragOnRelease.ImportantModalCancels");
            var fastReleaseUndo = StepFastReleaseWithGuards(24f, -18f, allowInputAtRelease: true, importantModalOpen: false, hasActiveUndo: true, queuedDeletion: false);
            AssertTrue(!fastReleaseUndo.completed && fastReleaseUndo.cancelled, "CompleteDragOnRelease.ActiveUndoCancels");
            var fastReleaseQueued = StepFastReleaseWithGuards(24f, -18f, allowInputAtRelease: true, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: true);
            AssertTrue(!fastReleaseQueued.completed && fastReleaseQueued.cancelled, "CompleteDragOnRelease.QueuedDeletionCancels");
            var fastReleaseAllowed = StepFastReleaseWithGuards(24f, -18f, allowInputAtRelease: true, importantModalOpen: false, hasActiveUndo: false, queuedDeletion: false);
            AssertTrue(fastReleaseAllowed.completed && !fastReleaseAllowed.cancelled, "CompleteDragOnRelease.AllowedCompletesNormally");
        }

        private static void TestMarqueeShapePolygonsAndFreehand()
        {
            // 1. Concave L-shape polygon: (0,0)-(40,0)-(40,16)-(16,16)-(16,40)-(0,40)
            // Area = 40*16 + 16*24 = 1024 m2, Perimeter = 40+16+24+24+16+40 = 160m
            var lVerts = new[]
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(40f, 0f),
                new CoordXZ(40f, 16f),
                new CoordXZ(16f, 16f),
                new CoordXZ(16f, 40f),
                new CoordXZ(0f, 40f),
            };
            MarqueeShapeXZ lShape = MarqueeShapeXZ.FromPolygon(lVerts, MarqueeSelectionMode.Polygon);
            AssertTrue(lShape.IsUsable(), "ShapeL.IsUsable");
            AssertTrue(!lShape.IsRectangleFastPath, "ShapeL.NotRectFastPath");
            AssertEqual(MarqueeSelectionMode.Polygon, lShape.Mode, "ShapeL.Mode");
            AssertEqual(6, lShape.VertexCount, "ShapeL.VertexCount");
            AssertTrue(Math.Abs(lShape.AreaSqMeters - 1024f) < 1f, "ShapeL.AreaSqMeters");
            AssertTrue(Math.Abs(lShape.PerimeterMeters - 160f) < 0.5f, "ShapeL.PerimeterMeters");
            AssertEqual(16, lShape.EquivalentCells, "ShapeL.EquivalentCells");
            AssertEqual(16, lShape.AreaCells, "ShapeL.AreaCellsMatchesEquivalent");

            // Point containment: inside both arms, OUTSIDE concave notch (28, 28)
            AssertTrue(lShape.ContainsPoint(new CoordXZ(8f, 8f)), "ShapeL.InsideCornerArm");
            AssertTrue(lShape.ContainsPoint(new CoordXZ(32f, 8f)), "ShapeL.InsideRightArm");
            AssertTrue(lShape.ContainsPoint(new CoordXZ(8f, 32f)), "ShapeL.InsideTopArm");
            AssertTrue(!lShape.ContainsPoint(new CoordXZ(28f, 28f)), "ShapeL.NotchExcluded");

            // AABB vs actual notch: AABB cleanly outside at (28, 28) with +/-4 fits in notch (24..32) without hitting walls
            AssertTrue(!lShape.IntersectsAabb(24f, 32f, 24f, 32f), "ShapeL.AabbInsideNotchExcluded");
            AssertTrue(lShape.IntersectsAabb(14f, 20f, 14f, 20f), "ShapeL.AabbOverlappingInnerCornerIncluded");

            // Segment completely inside notch misses; segment bridging across notch between arms hits
            AssertTrue(!lShape.IntersectsSegment(new CoordXZ(22f, 22f), new CoordXZ(35f, 35f)), "ShapeL.SegmentInNotchExcluded");
            AssertTrue(lShape.IntersectsSegment(new CoordXZ(10f, 30f), new CoordXZ(30f, 10f)), "ShapeL.SegmentBridgingArmsHits");

            // Rotated OBB inside notch misses; rotated OBB touching arm hits
            float invSqrt2 = (float)(1.0 / Math.Sqrt(2.0));
            AssertTrue(!lShape.IntersectsOrientedRect(new CoordXZ(28f, 28f), new CoordXZ(3f * invSqrt2, 3f * invSqrt2), new CoordXZ(-3f * invSqrt2, 3f * invSqrt2)), "ShapeL.RotatedObbInsideNotchExcluded");
            AssertTrue(lShape.IntersectsOrientedRect(new CoordXZ(18f, 24f), new CoordXZ(5f * invSqrt2, 5f * invSqrt2), new CoordXZ(-2f * invSqrt2, 2f * invSqrt2)), "ShapeL.RotatedObbTouchingArmHits");

            // Triangle enclosed wholly inside L arm hits; triangle inside notch misses; giant enclosing triangle hits
            AssertTrue(lShape.IntersectsTriangle(new CoordXZ(4f, 4f), new CoordXZ(12f, 4f), new CoordXZ(8f, 12f)), "ShapeL.TriInsideArmHits");
            AssertTrue(!lShape.IntersectsTriangle(new CoordXZ(24f, 24f), new CoordXZ(36f, 24f), new CoordXZ(30f, 36f)), "ShapeL.TriInsideNotchExcluded");
            AssertTrue(lShape.IntersectsTriangle(new CoordXZ(-50f, -50f), new CoordXZ(120f, -50f), new CoordXZ(20f, 120f)), "ShapeL.GiantEnclosingTriangleHits");

            // 2. Concave U-shape polygon: notch open at top
            var uVerts = new[]
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(30f, 0f),
                new CoordXZ(30f, 30f),
                new CoordXZ(20f, 30f),
                new CoordXZ(20f, 10f),
                new CoordXZ(10f, 10f),
                new CoordXZ(10f, 30f),
                new CoordXZ(0f, 30f),
            };
            MarqueeShapeXZ uShape = MarqueeShapeXZ.FromPolygon(uVerts);
            AssertTrue(uShape.IsUsable(), "ShapeU.IsUsable");
            AssertTrue(!uShape.ContainsPoint(new CoordXZ(15f, 20f)), "ShapeU.CenterPocketExcluded");
            AssertTrue(uShape.ContainsPoint(new CoordXZ(5f, 25f)), "ShapeU.LeftProngInside");
            AssertTrue(uShape.ContainsPoint(new CoordXZ(25f, 25f)), "ShapeU.RightProngInside");
            AssertTrue(uShape.ContainsPoint(new CoordXZ(15f, 5f)), "ShapeU.BaseInside");

            // 3. Self-intersecting bowtie (figure-8) must use Odd-Even rule robustly
            // (0,0)-(20,20)-(0,20)-(20,0): crossing at (10,10); left lobe x<10,z near 10? Wait:
            // Edge order: (0,0)->(20,20) diag1, (20,20)->(0,20) top, (0,20)->(20,0) diag2, (20,0)->(0,0) bottom.
            // Top & bottom triangles meet at (10,10): bottom triangle around (10,3), top around (10,17); left/right around (3,10),(17,10) are OUTSIDE.
            var bowtie = MarqueeShapeXZ.FromPolygon(new[]
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(20f, 20f),
                new CoordXZ(0f, 20f),
                new CoordXZ(20f, 0f),
            });
            AssertTrue(!bowtie.IsUsable(), "Crossing polygon requires a new selection");
            AssertTrue(!MarqueeShapeXZ.FromPolygon(new[] { bowtie.GetVertex(0), bowtie.GetVertex(1), bowtie.GetVertex(2), bowtie.GetVertex(3) }, MarqueeSelectionMode.Freehand).IsUsable(), "Crossing freehand stroke requires a new selection");
            AssertTrue(bowtie.ContainsPoint(new CoordXZ(10f, 3f)), "Bowtie.BottomLobeInside");
            AssertTrue(bowtie.ContainsPoint(new CoordXZ(10f, 17f)), "Bowtie.TopLobeInside");
            AssertTrue(!bowtie.ContainsPoint(new CoordXZ(3f, 10f)), "Bowtie.LeftGapOutside");
            AssertTrue(!bowtie.ContainsPoint(new CoordXZ(17f, 10f)), "Bowtie.RightGapOutside");
            // Two triangles each of base 20, height 10 => 2 * (0.5 * 20 * 10) = 200 m2
            AssertTrue(Math.Abs(bowtie.AreaSqMeters - 200f) < 5f, "Bowtie.OddEvenAreaPositiveAndApprox200");

            // 4. Douglas-Peucker simplification + Freehand 64-vertex cap + invalid input guards
            var denseCircle = new System.Collections.Generic.List<CoordXZ>();
            for (int i = 0; i < 200; i++)
            {
                double ang = (2.0 * Math.PI * i) / 200.0;
                denseCircle.Add(new CoordXZ((float)(50.0 + 30.0 * Math.Cos(ang)), (float)(50.0 + 30.0 * Math.Sin(ang))));
            }
            MarqueeShapeXZ freehand = MarqueeShapeXZ.FromFreehandStroke(denseCircle, simplifyToleranceMeters: 0.6f, maxVertices: 64);
            AssertTrue(freehand.IsUsable(), "Freehand.IsUsable");
            AssertEqual(MarqueeSelectionMode.Freehand, freehand.Mode, "Freehand.Mode");
            AssertTrue(freehand.VertexCount >= 12 && freehand.VertexCount <= 64, "Freehand.SimplifiedAndCappedTo64");
            AssertTrue(freehand.ContainsPoint(new CoordXZ(50f, 50f)), "Freehand.CenterInside");
            AssertTrue(!freehand.ContainsPoint(new CoordXZ(90f, 50f)), "Freehand.OutsideRejected");
            AssertTrue(freehand.AreaSqMeters > 2400f && freehand.AreaSqMeters < 3000f, "Freehand.CircleAreaApproxPiR2");

            // Collinear/tiny polygon (< 1 m2 area) or <3 vertices or NaN rejected
            AssertTrue(!MarqueeShapeXZ.FromPolygon(new[] { new CoordXZ(0f, 0f), new CoordXZ(10f, 0f) }).IsUsable(), "Polygon.TwoVerticesInvalid");
            AssertTrue(!MarqueeShapeXZ.FromPolygon(new[] { new CoordXZ(0f, 0f), new CoordXZ(10f, 0f), new CoordXZ(5f, 0.05f) }).IsUsable(), "Polygon.Sub1SqmRejected");
            AssertTrue(!MarqueeShapeXZ.FromPolygon(new[] { new CoordXZ(0f, 0f), new CoordXZ(float.NaN, 0f), new CoordXZ(10f, 10f) }).IsFinite(), "Polygon.NaNNotFinite");

            // 5. Rectangle fast-path vs 4-vertex polygon equivalence
            MarqueeShapeXZ rectFast = MarqueeShapeXZ.FromPoints(new CoordXZ(0f, 0f), new CoordXZ(40f, 24f), new CoordXZ(0f, 1f), cameraAligned: false);
            MarqueeShapeXZ rectPoly = MarqueeShapeXZ.FromPolygon(new[]
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(40f, 0f),
                new CoordXZ(40f, 24f),
                new CoordXZ(0f, 24f),
            });
            for (float px = -8f; px <= 48f; px += 7f)
            {
                for (float pz = -8f; pz <= 32f; pz += 6f)
                {
                    var p = new CoordXZ(px, pz);
                    AssertEqual(rectFast.ContainsPoint(p), rectPoly.ContainsPoint(p), $"RectVsPoly.Point({px},{pz})");
                    AssertEqual(
                        rectFast.IntersectsOrientedRect(p, new CoordXZ(5f, 2f), new CoordXZ(-2f, 5f)),
                        rectPoly.IntersectsOrientedRect(p, new CoordXZ(5f, 2f), new CoordXZ(-2f, 5f)),
                        $"RectVsPoly.OBB({px},{pz})");
                    AssertEqual(
                        rectFast.IntersectsAabb(px - 3f, px + 3f, pz - 3f, pz + 3f),
                        rectPoly.IntersectsAabb(px - 3f, px + 3f, pz - 3f, pz + 3f),
                        $"RectVsPoly.AABB({px},{pz})");
                    AssertEqual(
                        rectFast.IntersectsSegment(p, new CoordXZ(px + 11f, pz - 9f)),
                        rectPoly.IntersectsSegment(p, new CoordXZ(px + 11f, pz - 9f)),
                        $"RectVsPoly.Seg({px},{pz})");
                    AssertEqual(
                        rectFast.IntersectsTriangle(p, new CoordXZ(px + 7f, pz + 2f), new CoordXZ(px + 2f, pz + 9f)),
                        rectPoly.IntersectsTriangle(p, new CoordXZ(px + 7f, pz + 2f), new CoordXZ(px + 2f, pz + 9f)),
                        $"RectVsPoly.Tri({px},{pz})");
                }
            }

            // 6. ShapeMetricsSnapshot compatibility: Rectangle keeps W/D cells+meters; Polygon/Freehand zero W/D & report Area/Perim/Verts/EquivCells
            ShapeMetricsSnapshot rectSnap = rectFast.GetMetricsSnapshot();
            AssertTrue(rectSnap.IsUsable && rectSnap.IsRectangle, "Snapshot.RectFlags");
            AssertEqual(MarqueeSelectionMode.Rectangle, rectSnap.Mode, "Snapshot.RectMode");
            AssertEqual(5, rectSnap.WidthCells, "Snapshot.RectWidthCells");
            AssertEqual(3, rectSnap.DepthCells, "Snapshot.RectDepthCells");
            AssertEqual(40, rectSnap.WidthMeters, "Snapshot.RectWidthMeters");
            AssertEqual(24, rectSnap.DepthMeters, "Snapshot.RectDepthMeters");
            AssertEqual(15, rectSnap.EquivalentCells, "Snapshot.RectEquivCells");
            AssertEqual(960, rectSnap.AreaSqMeters, "Snapshot.RectAreaSqMeters");

            ShapeMetricsSnapshot polySnap = lShape.GetMetricsSnapshot();
            AssertTrue(polySnap.IsUsable && !polySnap.IsRectangle, "Snapshot.PolyFlags");
            AssertEqual(MarqueeSelectionMode.Polygon, polySnap.Mode, "Snapshot.PolyMode");
            AssertEqual(0, polySnap.WidthCells, "Snapshot.PolyZerosWidthCells");
            AssertEqual(0, polySnap.DepthCells, "Snapshot.PolyZerosDepthCells");
            AssertEqual(0, polySnap.WidthMeters, "Snapshot.PolyZerosWidthMeters");
            AssertEqual(0, polySnap.DepthMeters, "Snapshot.PolyZerosDepthMeters");
            AssertEqual(1024, polySnap.AreaSqMeters, "Snapshot.PolyAreaSqMeters");
            AssertEqual(160, polySnap.PerimeterMeters, "Snapshot.PolyPerimeterMeters");
            AssertEqual(6, polySnap.VertexCount, "Snapshot.PolyVertexCount");
            AssertEqual(16, polySnap.EquivalentCells, "Snapshot.PolyEquivCells");
            AssertTrue(!polySnap.WasVertexLimitApplied, "Snapshot.PolyNotSimplified");
            AssertEqual(6, polySnap.OriginalVertexCount, "Snapshot.PolyOriginalVertexCount");

            // 7. GPTb regression: 129-vertex self-intersecting bowtie (4 bowtie corners + 125 collinear points along closing bottom edge)
            // Construction enforces MaxPolygonVertices (64) via Douglas-Peucker instead of silently failing or dropping crossing Z-levels > 128.
            var bowtie129 = new System.Collections.Generic.List<CoordXZ>(129)
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(20f, 20f),
                new CoordXZ(0f, 20f),
                new CoordXZ(20f, 0f),
            };
            for (int k = 1; k <= 125; k++)
            {
                float t = k / 126f;
                bowtie129.Add(new CoordXZ(20f * (1f - t), 0f));
            }
            AssertEqual(129, bowtie129.Count, "Bowtie129.InputCount");
            MarqueeShapeXZ bowtie129Shape = MarqueeShapeXZ.FromPolygon(bowtie129, MarqueeSelectionMode.Polygon);
            AssertTrue(!bowtie129Shape.IsUsable(), "Bowtie129.IsUsable");
            AssertTrue(bowtie129Shape.VertexCount <= MarqueeShapeXZ.MaxPolygonVertices, "Bowtie129.CappedAt64");
            AssertTrue(bowtie129Shape.WasVertexLimitApplied, "Bowtie129.WasVertexLimitAppliedMarked");
            AssertEqual(129, bowtie129Shape.OriginalVertexCount, "Bowtie129.OriginalVertexCountPreserved");
            AssertTrue(Math.Abs(bowtie129Shape.AreaSqMeters - 200f) < 5f, "Bowtie129.OddEvenAreaIs200NotZero");
            AssertTrue(bowtie129Shape.ContainsPoint(new CoordXZ(10f, 3f)), "Bowtie129.BottomLobeInside");
            AssertTrue(bowtie129Shape.ContainsPoint(new CoordXZ(10f, 17f)), "Bowtie129.TopLobeInside");
            AssertTrue(!bowtie129Shape.ContainsPoint(new CoordXZ(3f, 10f)), "Bowtie129.LeftOutside");

            ShapeMetricsSnapshot capSnap = bowtie129Shape.GetMetricsSnapshot();
            AssertTrue(capSnap.WasVertexLimitApplied, "Snapshot.Bowtie129SimplifiedFlag");
            AssertEqual(129, capSnap.OriginalVertexCount, "Snapshot.Bowtie129OriginalCount");

            // 8. Non-collinear 130-vertex self-intersecting bowtie (small zig-zag perturbation) still simplifies <= 64 and computes ~200 m2
            var bowtiePerturbed130 = new System.Collections.Generic.List<CoordXZ>(130)
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(20f, 20f),
                new CoordXZ(0f, 20f),
                new CoordXZ(20f, 0f),
            };
            for (int k = 1; k <= 126; k++)
            {
                float t = k / 127f;
                float zJitter = (k % 2 == 0) ? 0.08f : -0.08f;
                bowtiePerturbed130.Add(new CoordXZ(20f * (1f - t), zJitter));
            }
            MarqueeShapeXZ bowtiePerturbedShape = MarqueeShapeXZ.FromPolygon(bowtiePerturbed130, MarqueeSelectionMode.Polygon);
            AssertTrue(!bowtiePerturbedShape.IsUsable(), "BowtiePerturbed130.IsUsable");
            AssertTrue(bowtiePerturbedShape.VertexCount <= MarqueeShapeXZ.MaxPolygonVertices, "BowtiePerturbed130.CappedAt64");
            AssertTrue(bowtiePerturbedShape.WasVertexLimitApplied, "BowtiePerturbed130.WasVertexLimitApplied");
            AssertEqual(130, bowtiePerturbedShape.OriginalVertexCount, "BowtiePerturbed130.OriginalCount");
            AssertTrue(Math.Abs(bowtiePerturbedShape.AreaSqMeters - 200f) < 10f, "BowtiePerturbed130.AreaApprox200");
            AssertTrue(bowtiePerturbedShape.ContainsPoint(new CoordXZ(10f, 3f)), "BowtiePerturbed130.BottomLobeInside");
            AssertTrue(bowtiePerturbedShape.ContainsPoint(new CoordXZ(10f, 17f)), "BowtiePerturbed130.TopLobeInside");

            // 9. Empty / null / small-array Mode metadata consistency
            MarqueeShapeXZ emptyPoly = MarqueeShapeXZ.FromPolygon(Array.Empty<CoordXZ>(), MarqueeSelectionMode.Polygon);
            AssertEqual(MarqueeSelectionMode.Polygon, emptyPoly.Mode, "EmptyPoly.ModePreserved");
            AssertTrue(!emptyPoly.IsUsable(), "EmptyPoly.NotUsable");
            MarqueeShapeXZ nullFreehandPoly = MarqueeShapeXZ.FromPolygon(null, MarqueeSelectionMode.Freehand);
            AssertEqual(MarqueeSelectionMode.Freehand, nullFreehandPoly.Mode, "NullPolyFreehand.ModePreserved");
            AssertTrue(!nullFreehandPoly.IsUsable(), "NullPolyFreehand.NotUsable");
            MarqueeShapeXZ emptyFreehand = MarqueeShapeXZ.FromFreehandStroke(Array.Empty<CoordXZ>());
            AssertEqual(MarqueeSelectionMode.Freehand, emptyFreehand.Mode, "EmptyFreehand.ModePreserved");
            AssertTrue(!emptyFreehand.IsUsable(), "EmptyFreehand.NotUsable");
        }

        private static ToolStepInput MakeStepInput(
            EscapeFrameGate gate,
            int frame,
            double timeSec,
            bool allowInput = true,
            bool hasCursorWorld = true)
        {
            return new ToolStepInput
            {
                EscapeGate = gate,
                FrameCount = frame,
                TimeSeconds = timeSec,
                AllowInput = allowInput,
                HasCursorWorld = hasCursorWorld,
                CursorWorldXZ = new CoordXZ(0f, 0f),
                PressGroundWorldXZ = new CoordXZ(0f, 0f),
            };
        }
    }
}
