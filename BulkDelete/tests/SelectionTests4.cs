using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static void TestBatch5aModeSwitchAndPolygonStateMachine()
        {
            // 1. SelectionMode sanitize, cycle, CanCycleSelectionMode
            AssertEqual(MarqueeSelectionMode.Rectangle, MarqueePointerLogic.SanitizeSelectionMode(-1), "Mode.SanitizeNegative");
            AssertEqual(MarqueeSelectionMode.Rectangle, MarqueePointerLogic.SanitizeSelectionMode(0), "Mode.Sanitize0");
            AssertEqual(MarqueeSelectionMode.Polygon, MarqueePointerLogic.SanitizeSelectionMode(1), "Mode.Sanitize1");
            AssertEqual(MarqueeSelectionMode.Freehand, MarqueePointerLogic.SanitizeSelectionMode(2), "Mode.Sanitize2");
            AssertEqual(MarqueeSelectionMode.Brush, MarqueePointerLogic.SanitizeSelectionMode(3), "Mode.Sanitize3");
            AssertEqual(MarqueeSelectionMode.Rectangle, MarqueePointerLogic.SanitizeSelectionMode(99), "Mode.SanitizeOverflow");

            AssertEqual(MarqueeSelectionMode.Polygon, MarqueePointerLogic.CycleSelectionMode(MarqueeSelectionMode.Rectangle), "Mode.CycleRectToPoly");
            AssertEqual(MarqueeSelectionMode.Freehand, MarqueePointerLogic.CycleSelectionMode(MarqueeSelectionMode.Polygon), "Mode.CyclePolyToFreehand");
            AssertEqual(MarqueeSelectionMode.Brush, MarqueePointerLogic.CycleSelectionMode(MarqueeSelectionMode.Freehand), "Mode.CycleFreehandToBrush");
            AssertEqual(MarqueeSelectionMode.Rectangle, MarqueePointerLogic.CycleSelectionMode(MarqueeSelectionMode.Brush), "Mode.CycleBrushToRect");

            AssertTrue(MarqueePointerLogic.CanCycleSelectionMode(true, true, false, false, false, false), "Mode.CanCycleIdle");
            AssertTrue(!MarqueePointerLogic.CanCycleSelectionMode(false, true, false, false, false, false), "Mode.BlockCycleNoInput");
            AssertTrue(!MarqueePointerLogic.CanCycleSelectionMode(true, false, false, false, false, false), "Mode.BlockCycleToolInactive");
            AssertTrue(!MarqueePointerLogic.CanCycleSelectionMode(true, true, true, false, false, false), "Mode.BlockCycleMouseBusy");
            AssertTrue(!MarqueePointerLogic.CanCycleSelectionMode(true, true, false, true, false, false), "Mode.BlockCycleColorModal");
            AssertTrue(!MarqueePointerLogic.CanCycleSelectionMode(true, true, false, false, true, false), "Mode.BlockCycleImportantModal");
            AssertTrue(!MarqueePointerLogic.CanCycleSelectionMode(true, true, false, false, false, true), "Mode.BlockCycleActiveUndo");

            // 2. Mode switching clears open draft / drag cleanly while session stays valid
            var gate = new EscapeFrameGate();
            var session = new MarqueeToolSession();
            int frame = 100;
            AssertEqual(MarqueeSelectionMode.Rectangle, session.Mode, "Session.InitialModeRect");
            session.SetMode(MarqueeSelectionMode.Polygon);
            AssertEqual(MarqueeSelectionMode.Polygon, session.Mode, "Session.SetPolygon");

            var pClick = MakeStepInput(gate, ++frame, 1.0);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            pClick.CursorScreenX = 500f;
            pClick.CursorScreenY = 500f;
            ToolStepResult r0 = session.StepFrame(in pClick);
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, r0.Outcome, "Poly.AddV0");
            AssertEqual(1, session.PolygonDraft.Count, "Poly.Count1");

            pClick = MakeStepInput(gate, ++frame, 1.8);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(10f, 0f);
            pClick.CursorScreenX = 550f;
            pClick.CursorScreenY = 500f;
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, session.StepFrame(in pClick).Outcome, "Poly.AddV1");
            AssertEqual(2, session.PolygonDraft.Count, "Poly.Count2");

            // Switch Polygon -> Freehand clears open draft
            AssertEqual(MarqueeSelectionMode.Freehand, session.CycleMode(), "Mode.CycleToFreehand");
            AssertEqual(0, session.PolygonDraft.Count, "Mode.CycleClearsPolyDraft");
            AssertTrue(!session.IsBusy, "Mode.CycleNotBusy");

            // Switch back to Rectangle -> press/promote -> switch cancels drag
            AssertEqual(MarqueeSelectionMode.Brush, session.CycleMode(), "Mode.CycleToBrush");
            AssertEqual(MarqueeSelectionMode.Rectangle, session.CycleMode(), "Mode.CycleToRect");
            var rPress = MakeStepInput(gate, ++frame, 2.5);
            rPress.LeftPressedThisFrame = true;
            rPress.PressGroundWorldXZ = new CoordXZ(10f, 10f);
            rPress.CursorScreenX = 100f;
            rPress.CursorScreenY = 100f;
            AssertEqual(ToolStepOutcome.RectanglePressStarted, session.StepFrame(in rPress).Outcome, "Rect.PressStartBeforeSwitch");
            AssertTrue(session.PointerPressed, "Rect.PointerPressedBeforeSwitch");
            session.SetMode(MarqueeSelectionMode.Polygon);
            AssertTrue(!session.PointerPressed && !session.Dragging && !session.IsBusy, "Mode.SwitchClearsRectPress");

            // 3. Polygon placement, < 0.8m debounce, < 3 no-close, 14px snap, 15px no-snap, double-click, Enter
            // Click 0: (0,0)
            pClick = MakeStepInput(gate, ++frame, 3.0);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            pClick.CursorScreenX = 200f;
            pClick.CursorScreenY = 200f;
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, session.StepFrame(in pClick).Outcome, "Poly2.AddV0");

            // Too close (< 0.8m) even > 0.35s later -> debounced
            pClick = MakeStepInput(gate, ++frame, 3.6);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(0.5f, 0.5f); // ~0.707m < 0.8m
            pClick.CursorScreenX = 201f;
            pClick.CursorScreenY = 201f;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in pClick).Outcome, "Poly2.Debounce07m");
            AssertEqual(1, session.PolygonDraft.Count, "Poly2.Still1AfterDebounce");

            // Click 1: (20,0)
            pClick = MakeStepInput(gate, ++frame, 4.2);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(20f, 0f);
            pClick.CursorScreenX = 300f;
            pClick.CursorScreenY = 200f;
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, session.StepFrame(in pClick).Outcome, "Poly2.AddV1");
            AssertEqual(2, session.PolygonDraft.Count, "Poly2.Count2");

            // With Count == 2, fast double-click (<0.35s, <=12px) or snap near v0 must NOT close (< 3 vertices)
            pClick = MakeStepInput(gate, ++frame, 4.35);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(20.1f, 0.1f);
            pClick.CursorScreenX = 302f;
            pClick.CursorScreenY = 201f;
            pClick.HasStartScreen = true;
            pClick.StartScreenX = 200f;
            pClick.StartScreenY = 200f;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in pClick).Outcome, "Poly2.DoubleClickCount2DoesNotClose");
            AssertEqual(2, session.PolygonDraft.Count, "Poly2.CountStill2");

            // Enter with Count == 2 must NOT close
            var enterStep = MakeStepInput(gate, ++frame, 4.9);
            enterStep.EnterKeyPressed = true;
            enterStep.ConfirmActionPressed = true;
            enterStep.HasPending = true;
            ToolStepResult enterTooFew = session.StepFrame(in enterStep);
            AssertTrue(!enterTooFew.CanClosePolygonByEnter, "Poly2.EnterDisabledAt2");
            AssertTrue(!enterTooFew.CanConfirmPending, "Poly2.ConfirmBlockedWhileDraftActive");
            AssertEqual(ToolStepOutcome.None, enterTooFew.Outcome, "Poly2.EnterNoOpAt2");

            // Click 2: (20,20) -> Count == 3
            pClick = MakeStepInput(gate, ++frame, 5.5);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(20f, 20f);
            pClick.CursorScreenX = 300f;
            pClick.CursorScreenY = 300f;
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, session.StepFrame(in pClick).Outcome, "Poly2.AddV2");
            AssertEqual(3, session.PolygonDraft.Count, "Poly2.Count3");

            // At 15px (>14px) from start screen (200,200) -> adds vertex 3 instead of snapping
            pClick = MakeStepInput(gate, ++frame, 6.2);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(0f, 20f);
            pClick.CursorScreenX = 215f;
            pClick.CursorScreenY = 200f;
            pClick.HasStartScreen = true;
            pClick.StartScreenX = 200f;
            pClick.StartScreenY = 200f;
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, session.StepFrame(in pClick).Outcome, "Poly2.15pxAddsV3NotSnap");
            AssertEqual(4, session.PolygonDraft.Count, "Poly2.Count4");

            // At 14px (<=14px) from start screen -> snaps & closes!
            pClick = MakeStepInput(gate, ++frame, 7.0);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(1f, 1f);
            pClick.CursorScreenX = 214f;
            pClick.CursorScreenY = 200f;
            pClick.HasStartScreen = true;
            pClick.StartScreenX = 200f;
            pClick.StartScreenY = 200f;
            ToolStepResult snapClose = session.StepFrame(in pClick);
            AssertEqual(ToolStepOutcome.CompletePolygonShape, snapClose.Outcome, "Poly2.Snap14pxCloses");
            AssertEqual(MarqueeSelectionMode.Polygon, snapClose.ClosedShape.Mode, "Poly2.ClosedModePolygon");
            AssertTrue(snapClose.ClosedShape.IsUsable(), "Poly2.ClosedUsable");
            AssertTrue(Math.Abs(snapClose.ClosedShape.AreaSqMeters - 400f) < 1f, "Poly2.ClosedArea400");
            AssertEqual(0, session.PolygonDraft.Count, "Poly2.DraftResetAfterSnapClose");
            AssertTrue(!session.IsBusy, "Poly2.NotBusyAfterClose");

            // Immediate click after closure starts Polygon #3 cleanly with no stale double-click or snap
            pClick = MakeStepInput(gate, ++frame, 7.1); // 0.1s after close!
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            pClick.CursorScreenX = 214f;
            pClick.CursorScreenY = 200f;
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, session.StepFrame(in pClick).Outcome, "Poly3.ImmediateStartAfterClose");
            AssertEqual(1, session.PolygonDraft.Count, "Poly3.Count1");

            // Add V1, V2, then double-click to close
            pClick = MakeStepInput(gate, ++frame, 7.8);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(10f, 0f);
            pClick.CursorScreenX = 280f;
            pClick.CursorScreenY = 200f;
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, session.StepFrame(in pClick).Outcome, "Poly3.AddV1");

            pClick = MakeStepInput(gate, ++frame, 8.4);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(10f, 10f);
            pClick.CursorScreenX = 280f;
            pClick.CursorScreenY = 280f;
            AssertEqual(ToolStepOutcome.PolygonAddedVertex, session.StepFrame(in pClick).Outcome, "Poly3.AddV2");

            // Double-click within 0.35s & 12px closes without requiring snap-to-start
            pClick = MakeStepInput(gate, ++frame, 8.65);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(10.2f, 10.2f);
            pClick.CursorScreenX = 288f;
            pClick.CursorScreenY = 286f; // sqrt(64+36)=10 <= 12
            pClick.HasStartScreen = true;
            pClick.StartScreenX = 214f;
            pClick.StartScreenY = 200f;
            ToolStepResult dblClose = session.StepFrame(in pClick);
            AssertEqual(ToolStepOutcome.CompletePolygonShape, dblClose.Outcome, "Poly3.DoubleClickCloses");
            AssertTrue(Math.Abs(dblClose.ClosedShape.AreaSqMeters - 50f) < 1f, "Poly3.ClosedArea50");
            AssertEqual(0, session.PolygonDraft.Count, "Poly3.DraftResetAfterDoubleClick");

            // 4. Enter closure with HasPending == true: closes polygon ONLY, does not ConfirmPending same frame!
            for (int v = 0; v < 3; v++)
            {
                pClick = MakeStepInput(gate, ++frame, 10.0 + v);
                pClick.LeftPressedThisFrame = true;
                pClick.HasPending = true;
                pClick.PressGroundWorldXZ = v == 0 ? new CoordXZ(0f, 0f) : (v == 1 ? new CoordXZ(12f, 0f) : new CoordXZ(0f, 12f));
                pClick.CursorScreenX = 100f + v * 50f;
                pClick.CursorScreenY = 100f;
                session.StepFrame(in pClick);
            }
            enterStep = MakeStepInput(gate, ++frame, 13.5);
            enterStep.HasPending = true;
            enterStep.ConfirmActionPressed = true;
            enterStep.EnterKeyPressed = true;
            ToolStepResult enterClose = session.StepFrame(in enterStep);
            AssertEqual(ToolStepOutcome.CompletePolygonShape, enterClose.Outcome, "Poly4.EnterClosesWithoutConfirmingPending");
            AssertTrue(enterClose.CanClosePolygonByEnter, "Poly4.CanCloseTrue");
            AssertTrue(!enterClose.CanConfirmPending, "Poly4.CanConfirmFalseDuringDraft");
            AssertEqual(0, session.PolygonDraft.Count, "Poly4.ResetAfterEnterClose");

            // Next idle frame with HasPending: ConfirmAction confirms Pending normally
            enterStep = MakeStepInput(gate, ++frame, 14.0);
            enterStep.HasPending = true;
            enterStep.ConfirmActionPressed = true;
            enterStep.EnterKeyPressed = true;
            AssertEqual(ToolStepOutcome.ConfirmPending, session.StepFrame(in enterStep).Outcome, "Poly4.NextFrameEnterConfirmsPending");

            // 5. Invalid (< 1m^2 collinear) closure leaves draft reset cleanly
            for (int v = 0; v < 3; v++)
            {
                pClick = MakeStepInput(gate, ++frame, 15.0 + v);
                pClick.LeftPressedThisFrame = true;
                pClick.PressGroundWorldXZ = new CoordXZ(v * 10f, 0f);
                pClick.CursorScreenX = 100f + v * 40f;
                pClick.CursorScreenY = 100f;
                session.StepFrame(in pClick);
            }
            enterStep = MakeStepInput(gate, ++frame, 18.5);
            enterStep.EnterKeyPressed = true;
            ToolStepResult invalidClose = session.StepFrame(in enterStep);
            AssertEqual(ToolStepOutcome.CompletePolygonShape, invalidClose.Outcome, "PolyInvalid.ClosesForFinalizeValidation");
            AssertTrue(!invalidClose.ClosedShape.IsUsable(), "PolyInvalid.ShapeNotUsable");
            AssertEqual(0, session.PolygonDraft.Count, "PolyInvalid.DraftCleanlyReset");

            // 6. 64-vertex cap + VertexLimitReached + Enter still closes all 64
            for (int i = 0; i < MarqueeShapeXZ.MaxPolygonVertices; i++)
            {
                double ang = (2.0 * Math.PI * i) / MarqueeShapeXZ.MaxPolygonVertices;
                pClick = MakeStepInput(gate, ++frame, 20.0 + i * 0.6);
                pClick.LeftPressedThisFrame = true;
                pClick.PressGroundWorldXZ = new CoordXZ((float)(30.0 * Math.Cos(ang)), (float)(30.0 * Math.Sin(ang)));
                pClick.CursorScreenX = 400f + (float)(120.0 * Math.Cos(ang));
                pClick.CursorScreenY = 400f + (float)(120.0 * Math.Sin(ang));
                ToolStepResult add64 = session.StepFrame(in pClick);
                AssertEqual(ToolStepOutcome.PolygonAddedVertex, add64.Outcome, "PolyCap.Add" + i);
            }
            AssertEqual(MarqueeShapeXZ.MaxPolygonVertices, session.PolygonDraft.Count, "PolyCap.Count64");

            pClick = MakeStepInput(gate, ++frame, 99.0);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            pClick.CursorScreenX = 350f; // > 14px away from start screen (520,400)
            pClick.CursorScreenY = 350f;
            pClick.HasStartScreen = true;
            pClick.StartScreenX = 520f;
            pClick.StartScreenY = 400f;
            AssertEqual(ToolStepOutcome.PolygonVertexLimitReached, session.StepFrame(in pClick).Outcome, "PolyCap.65thBlocked");
            AssertEqual(MarqueeShapeXZ.MaxPolygonVertices, session.PolygonDraft.Count, "PolyCap.Still64");

            enterStep = MakeStepInput(gate, ++frame, 100.0);
            enterStep.EnterKeyPressed = true;
            ToolStepResult capClose = session.StepFrame(in enterStep);
            AssertEqual(ToolStepOutcome.CompletePolygonShape, capClose.Outcome, "PolyCap.EnterCloses64");
            AssertEqual(MarqueeShapeXZ.MaxPolygonVertices, capClose.ClosedShape.VertexCount, "PolyCap.Closed64Vertices");
            AssertTrue(capClose.ClosedShape.IsUsable(), "PolyCap.ClosedUsable");

            // 7. RMB unwind chain (3 -> 2 -> 1 -> 0 -> RemoveEntityAtCursor -> ExitTool) + MouseOverUI
            for (int v = 0; v < 3; v++)
            {
                pClick = MakeStepInput(gate, ++frame, 110.0 + v);
                pClick.LeftPressedThisFrame = true;
                pClick.PressGroundWorldXZ = new CoordXZ(v == 1 ? 10f : 0f, v == 2 ? 10f : 0f);
                pClick.CursorScreenX = 100f + v * 50f;
                pClick.CursorScreenY = 100f;
                session.StepFrame(in pClick);
            }
            AssertEqual(3, session.PolygonDraft.Count, "Rmb.StartWith3");

            // Modal blocks RMB vertex unwind first
            var rmb = MakeStepInput(gate, ++frame, 115.0);
            rmb.RightPressedThisFrame = true;
            rmb.ImportantModalOpen = true;
            rmb.HasPending = true;
            AssertEqual(ToolStepOutcome.CloseImportantModalWithSound, session.StepFrame(in rmb).Outcome, "Rmb.ImportantModalFirst");
            AssertEqual(3, session.PolygonDraft.Count, "Rmb.ModalPreservedVertices");

            // Unwind 3 -> 2 -> 1 -> 0 (even when MouseOverUi is true, active draft still unwinds)
            rmb = MakeStepInput(gate, ++frame, 115.5);
            rmb.RightPressedThisFrame = true;
            rmb.MouseOverUi = true;
            rmb.HasPending = true;
            AssertEqual(ToolStepOutcome.RemovedPolygonVertex, session.StepFrame(in rmb).Outcome, "Rmb.Unwind3To2");
            AssertEqual(2, session.PolygonDraft.Count, "Rmb.Count2");

            rmb = MakeStepInput(gate, ++frame, 116.0);
            rmb.RightPressedThisFrame = true;
            rmb.HasPending = true;
            AssertEqual(ToolStepOutcome.RemovedPolygonVertex, session.StepFrame(in rmb).Outcome, "Rmb.Unwind2To1");
            AssertEqual(1, session.PolygonDraft.Count, "Rmb.Count1");

            rmb = MakeStepInput(gate, ++frame, 116.5);
            rmb.RightPressedThisFrame = true;
            rmb.HasPending = true;
            AssertEqual(ToolStepOutcome.RemovedPolygonVertex, session.StepFrame(in rmb).Outcome, "Rmb.Unwind1To0");
            AssertEqual(0, session.PolygonDraft.Count, "Rmb.Count0");

            // Idle RMB over UI is ignored (neither removes entity nor exits tool)
            rmb = MakeStepInput(gate, ++frame, 117.0);
            rmb.RightPressedThisFrame = true;
            rmb.MouseOverUi = true;
            rmb.HasPending = true;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in rmb).Outcome, "Rmb.OverUiIgnoredWhenIdle");

            // Idle RMB with Pending -> RemoveEntityAtCursor
            rmb = MakeStepInput(gate, ++frame, 117.5);
            rmb.RightPressedThisFrame = true;
            rmb.HasPending = true;
            AssertEqual(ToolStepOutcome.RemoveEntityAtCursor, session.StepFrame(in rmb).Outcome, "Rmb.IdleWithPendingRemovesEntity");

            // Idle RMB without Pending -> ExitTool
            rmb = MakeStepInput(gate, ++frame, 118.0);
            rmb.RightPressedThisFrame = true;
            rmb.HasPending = false;
            AssertEqual(ToolStepOutcome.ExitTool, session.StepFrame(in rmb).Outcome, "Rmb.IdleWithoutPendingExits");

            // 8. ESC priority chain, ColorModal + EscapeFrameGate, Focus Loss, Active Undo
            for (int v = 0; v < 3; v++)
            {
                pClick = MakeStepInput(gate, ++frame, 120.0 + v);
                pClick.LeftPressedThisFrame = true;
                pClick.PressGroundWorldXZ = new CoordXZ(v == 1 ? 10f : 0f, v == 2 ? 10f : 0f);
                pClick.CursorScreenX = 100f + v * 50f;
                pClick.CursorScreenY = 100f;
                session.StepFrame(in pClick);
            }

            // Focus loss (!AllowInput): ESC ignored AND PolygonDraft preserved
            var esc = MakeStepInput(gate, ++frame, 125.0, allowInput: false);
            esc.EscapePressedThisFrame = true;
            esc.HasPending = true;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in esc).Outcome, "Esc.FocusLossBlocked");
            AssertEqual(3, session.PolygonDraft.Count, "Esc.FocusLossPreservesPolyDraft");

            // ColorModal open + ESC: defers to UI without clearing PolygonDraft; EscapeFrameGate blocks double consume
            esc = MakeStepInput(gate, ++frame, 126.0);
            esc.EscapePressedThisFrame = true;
            esc.ColorModalOpen = true;
            esc.HasPending = true;
            AssertEqual(ToolStepOutcome.DeferredToUiColorModalEscape, session.StepFrame(in esc).Outcome, "Esc.DefersToColorModal");
            AssertEqual(3, session.PolygonDraft.Count, "Esc.ColorModalPreservesPolyDraft");

            AssertTrue(MarqueePointerLogic.TryConsumeUiColorModalEscape(gate, frame, true, true, false, true, true), "Esc.UiConsumesColorModal");
            esc = MakeStepInput(gate, frame, 126.0); // same frame after UI consumed
            esc.EscapePressedThisFrame = true;
            esc.ColorModalOpen = false;
            esc.HasPending = true;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in esc).Outcome, "Esc.SameFrameBlockedByGate");
            AssertEqual(3, session.PolygonDraft.Count, "Esc.SameFrameGatePreservesPolyDraft");

            // Next frame ESC clears ENTIRE PolygonDraft, preserving Pending
            esc = MakeStepInput(gate, ++frame, 127.0);
            esc.EscapePressedThisFrame = true;
            esc.HasPending = true;
            ToolStepResult escCancelPoly = session.StepFrame(in esc);
            AssertEqual(ToolStepOutcome.CancelledActiveInteraction, escCancelPoly.Outcome, "Esc.CancelsWholePolyDraft");
            AssertTrue(escCancelPoly.ShouldResetHighlights, "Esc.ResetsHighlights");
            AssertEqual(0, session.PolygonDraft.Count, "Esc.ClearsAllPolyVertices");

            // Second ESC clears Pending
            esc = MakeStepInput(gate, ++frame, 128.0);
            esc.EscapePressedThisFrame = true;
            esc.HasPending = true;
            AssertEqual(ToolStepOutcome.ClearSelectionWithSound, session.StepFrame(in esc).Outcome, "Esc.SecondEscClearsPending");

            // ActiveUndo aborts existing PolygonDraft AND blocks new clicks
            pClick = MakeStepInput(gate, ++frame, 130.0);
            pClick.LeftPressedThisFrame = true;
            pClick.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            session.StepFrame(in pClick);
            AssertEqual(1, session.PolygonDraft.Count, "UndoAbort.PolyDraft1");

            var undoStep = MakeStepInput(gate, ++frame, 131.0);
            undoStep.HasActiveUndo = true;
            undoStep.LeftPressedThisFrame = true;
            undoStep.PressGroundWorldXZ = new CoordXZ(10f, 0f);
            ToolStepResult undoRes = session.StepFrame(in undoStep);
            AssertEqual(ToolStepOutcome.None, undoRes.Outcome, "UndoAbort.BlocksNewClick");
            AssertTrue(undoRes.ShouldResetHighlights, "UndoAbort.ResetsHighlights");
            AssertEqual(0, session.PolygonDraft.Count, "UndoAbort.ClearsPolyDraft");

            // 9. Rectangle mode parity through real StepFrame (press/single-click/drag/fast-release/focus-abort)
            session.SetMode(MarqueeSelectionMode.Rectangle);
            var rectStep = MakeStepInput(gate, ++frame, 140.0);
            rectStep.LeftPressedThisFrame = true;
            rectStep.PressGroundWorldXZ = new CoordXZ(5f, 5f);
            rectStep.CursorScreenX = 300f;
            rectStep.CursorScreenY = 300f;
            AssertEqual(ToolStepOutcome.RectanglePressStarted, session.StepFrame(in rectStep).Outcome, "RectStep.PressStart");

            rectStep = MakeStepInput(gate, ++frame, 140.05);
            rectStep.CursorScreenX = 303f;
            rectStep.CursorScreenY = 303f;
            rectStep.LeftStillPressed = false; // 4.2px release -> single click add!
            AssertEqual(ToolStepOutcome.RectangleSingleClickAdd, session.StepFrame(in rectStep).Outcome, "RectStep.SingleClickAdd");
            AssertTrue(!session.IsBusy, "RectStep.IdleAfterSingleClick");

            // Press -> Fast release (> 7px on release frame) -> RectangleCompleteDrag
            rectStep = MakeStepInput(gate, ++frame, 141.0);
            rectStep.LeftPressedThisFrame = true;
            rectStep.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            rectStep.CursorScreenX = 100f;
            rectStep.CursorScreenY = 100f;
            AssertEqual(ToolStepOutcome.RectanglePressStarted, session.StepFrame(in rectStep).Outcome, "RectStep.FastPressStart");

            rectStep = MakeStepInput(gate, ++frame, 141.02);
            rectStep.CursorScreenX = 115f;
            rectStep.CursorScreenY = 100f;
            rectStep.LeftStillPressed = false;
            rectStep.CursorWorldXZ = new CoordXZ(25f, 25f);
            ToolStepResult fastReleaseRes = session.StepFrame(in rectStep);
            AssertEqual(ToolStepOutcome.RectangleCompleteDrag, fastReleaseRes.Outcome, "RectStep.FastReleaseCompletesDrag");
            AssertTrue(fastReleaseRes.ShouldClearEmptyNotice, "RectStep.FastReleaseClearsEmptyNotice");
            AssertTrue(!session.Dragging && !session.PointerPressed, "RectStep.FastReleaseEndsIdle");
            AssertEqual(25f, session.DragEndXZ.X, "RectStep.FastReleaseDragEndSynced");

            // Press -> Promote (>7px while held) -> Continue -> Cancel via focus loss -> ResetHighlights
            rectStep = MakeStepInput(gate, ++frame, 142.0);
            rectStep.LeftPressedThisFrame = true;
            rectStep.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            rectStep.CursorScreenX = 100f;
            rectStep.CursorScreenY = 100f;
            session.StepFrame(in rectStep);

            rectStep = MakeStepInput(gate, ++frame, 142.1);
            rectStep.CursorScreenX = 120f;
            rectStep.CursorScreenY = 120f;
            rectStep.LeftStillPressed = true;
            rectStep.CursorWorldXZ = new CoordXZ(15f, 15f);
            AssertEqual(ToolStepOutcome.RectanglePromotedToDrag, session.StepFrame(in rectStep).Outcome, "RectStep.Promoted");
            AssertTrue(session.Dragging, "RectStep.IsDragging");

            rectStep = MakeStepInput(gate, ++frame, 142.2);
            rectStep.AllowInput = false;
            rectStep.LeftStillPressed = true;
            ToolStepResult rectAbort = session.StepFrame(in rectStep);
            AssertTrue(rectAbort.ShouldResetHighlights, "RectStep.FocusLossResetsHighlights");
            AssertTrue(!session.Dragging && !session.PointerPressed, "RectStep.FocusLossStopsDrag");
        }

        private static void TestDragReleaseAcrossUi()
        {
            var gate = new EscapeFrameGate();
            var session = new MarqueeToolSession();
            var press = MakeStepInput(gate, 1, 100.0);
            press.LeftPressedThisFrame = true;
            press.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            AssertEqual(ToolStepOutcome.RectanglePressStarted, session.StepFrame(in press).Outcome,
                "DragAcrossUi.StartOnMap");

            var drag = MakeStepInput(gate, 2, 100.1);
            drag.LeftStillPressed = true;
            drag.CursorScreenX = press.CursorScreenX + 25f;
            drag.CursorWorldXZ = new CoordXZ(25f, 30f);
            AssertEqual(ToolStepOutcome.RectanglePromotedToDrag, session.StepFrame(in drag).Outcome,
                "DragAcrossUi.ValidMapDrag");

            var release = MakeStepInput(gate, 3, 100.2);
            release.MouseOverUi = true;
            release.CursorWorldXZ = new CoordXZ(400f, 500f);
            AssertEqual(ToolStepOutcome.RectangleCompleteDrag, session.StepFrame(in release).Outcome,
                "DragAcrossUi.ReleaseClosesCurrentRectangle");
            AssertEqual(drag.CursorWorldXZ, session.DragEndXZ, "DragAcrossUi.PreservesLastMapPoint");

            session.StepFrame(in press);
            release.CursorScreenX = press.CursorScreenX + 25f;
            AssertEqual(ToolStepOutcome.CancelledActiveInteraction, session.StepFrame(in release).Outcome,
                "DragAcrossUi.FastReleaseWithoutAMapEndpointDoesNotReplaceSelection");

            session.SetMode(MarqueeSelectionMode.Freehand);
            session.StepFrame(in press);
            session.StepFrame(in drag);
            int knownPoints = session.FreehandDraft.Count;
            drag.MouseOverUi = true;
            drag.CursorWorldXZ = new CoordXZ(400f, 500f);
            session.StepFrame(in drag);
            AssertEqual(knownPoints, session.FreehandDraft.Count, "DragAcrossUi.DoesNotRecordFreehandPointUnderPanel");
        }
    }
}
