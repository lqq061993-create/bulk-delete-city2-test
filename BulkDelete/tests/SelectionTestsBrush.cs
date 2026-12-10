namespace BulkDelete
{
    internal static partial class Program
    {
        private static void TestBrushSelection()
        {
            var draft = new BrushDraft();
            draft.Start(default, BrushKind.Circle, 32);
            draft.Append(new CoordXZ(100, 0));
            MarqueeShapeXZ circle = draft.Finish();
            AssertTrue(circle.IsUsable(), "Brush.Circle sweep is a usable selection");
            AssertTrue(circle.ContainsPoint(new CoordXZ(50, 16)), "Brush.Circle covers the full sweep up to its radius");
            AssertTrue(!circle.ContainsPoint(new CoordXZ(-14, 14)), "Brush.Circle start cap excludes square corners");
            AssertTrue(circle.IntersectsSegment(new CoordXZ(50, -100), new CoordXZ(50, 100)), "Brush.Circle catches a crossing road without endpoints inside");
            AssertTrue(circle.IntersectsSegment(new CoordXZ(40, 16), new CoordXZ(60, 16)), "Brush.Circle catches a tangent road");
            AssertTrue(!circle.IntersectsSegment(new CoordXZ(40, 16.1f), new CoordXZ(60, 16.1f)), "Brush.Circle excludes parallel roads clear of the stroke");
            AssertTrue(circle.IntersectsTriangle(new CoordXZ(110, 10), new CoordXZ(130, 10), new CoordXZ(130, 30)), "Brush.Circle clips a triangle near the rounded cap");
            AssertTrue(!circle.IntersectsAabb(112, 130, 12, 30), "Brush.Circle rejects an AABB outside the rounded cap");

            draft.Start(default, BrushKind.Square, 32);
            draft.Append(new CoordXZ(100, 100));
            MarqueeShapeXZ square = draft.Finish();
            AssertTrue(square.ContainsPoint(new CoordXZ(60, 40)), "Brush.Square sweeps its corners along a diagonal");
            AssertTrue(!square.ContainsPoint(new CoordXZ(45, 80)), "Brush.Square does not fill the whole diagonal bounds");
            AssertTrue(square.IntersectsOrientedRect(new CoordXZ(60, 35), new CoordXZ(8, 8), new CoordXZ(-4, 4)), "Brush.Square catches a rotated footprint");

            draft.Start(default, BrushKind.Star, 32);
            MarqueeShapeXZ star = draft.Finish();
            AssertTrue(star.ContainsPoint(new CoordXZ(0, 15)), "Brush.Star paints the tip");
            AssertTrue(!star.IntersectsAabb(7, 8, 10, 11), "Brush.Star does not paint the notch");
            AssertTrue(star.IntersectsSegment(new CoordXZ(-15, 12), new CoordXZ(15, 12)), "Brush.Star catches a segment crossing the tip");
            draft.Start(default, BrushKind.Star, 32);
            draft.Append(new CoordXZ(100, 0));
            AssertTrue(draft.Finish().ContainsPoint(new CoordXZ(50, 15)), "Brush.Star sweeps its tip without gaps");

            draft.Start(new CoordXZ(250, 0), BrushKind.Star, 64);
            MarqueeShapeXZ both = circle.AppendBrushSelection(draft.Finish());
            AssertTrue(both.ContainsPoint(new CoordXZ(250, 30)) && both.ContainsPoint(new CoordXZ(50, 16)), "Brush.Successive strokes retain different shapes and sizes");
            AssertTrue(!both.ContainsPoint(new CoordXZ(175, 0)) && !circle.ContainsPoint(new CoordXZ(250, 0)), "Brush.Successive strokes leave a gap and preserve the prior selection");
            AssertTrue(!SelectionHistoryPolicy.IsEquivalent(in both, in circle), "Brush.History distinguishes different strokes");

            draft.Start(default, BrushKind.Circle, 16);
            draft.Append(new CoordXZ(48, 0));
            draft.Break();
            draft.Append(new CoordXZ(128, 0));
            MarqueeShapeXZ afterBreak = draft.Snapshot(2);
            AssertTrue(afterBreak.ContainsPoint(new CoordXZ(128, 0)) && !afterBreak.ContainsPoint(new CoordXZ(88, 0)),
                "Brush.Live preview starts a new stamp across a pointer gap");
            draft.Append(new CoordXZ(176, 0));
            MarqueeShapeXZ lastSweep = draft.Snapshot(3);
            AssertTrue(lastSweep.ContainsPoint(new CoordXZ(152, 0)) && !lastSweep.ContainsPoint(new CoordXZ(24, 0)),
                "Brush.Live preview includes the sweep from the previous sample across refreshes");
            AssertTrue(draft.IsActive && !afterBreak.ContainsPoint(new CoordXZ(176, 0)),
                "Brush.A preview keeps the draft active and leaves earlier snapshots unchanged");
            MarqueeShapeXZ fullSweep = draft.Finish();
            AssertTrue(fullSweep.ContainsPoint(new CoordXZ(24, 0)) && fullSweep.ContainsPoint(new CoordXZ(152, 0)) &&
                !fullSweep.ContainsPoint(new CoordXZ(88, 0)), "Brush.Release collects the full stroke with its gap intact");

            var session = new MarqueeToolSession();
            session.SetMode(MarqueeSelectionMode.Brush);
            var gate = new EscapeFrameGate();
            var input = MakeStepInput(gate, 1, 0);
            input.LeftPressedThisFrame = true;
            input.LeftStillPressed = true;
            input.BrushSize = 16;
            AssertEqual(ToolStepOutcome.BrushStrokeStarted, session.StepFrame(in input).Outcome, "Brush.Press starts a stroke");
            AssertTrue(session.IsMouseButtonActive, "Brush.Held mouse blocks selection confirmation");

            input = MakeStepInput(gate, 2, 0.1);
            input.LeftStillPressed = true;
            input.MouseOverUi = true;
            session.StepFrame(in input);
            input = MakeStepInput(gate, 3, 0.2);
            input.CursorWorldXZ = new CoordXZ(100, 0);
            input.HasPending = true;
            input.ConfirmActionPressed = true;
            ToolStepResult released = session.StepFrame(in input);
            AssertEqual(ToolStepOutcome.CompleteBrushStroke, released.Outcome, "Brush.Release completes selection without confirming");
            AssertTrue(!session.IsBusy && released.ClosedShape.ContainsPoint(default) && released.ClosedShape.ContainsPoint(input.CursorWorldXZ), "Brush.Release retains the stamps on both sides of UI");
            AssertTrue(!released.ClosedShape.ContainsPoint(new CoordXZ(50, 0)), "Brush.Moving across UI breaks the stroke");

            input = MakeStepInput(gate, 4, 0.3);
            input.LeftPressedThisFrame = true;
            input.LeftStillPressed = true;
            session.StepFrame(in input);
            input = MakeStepInput(gate, 5, 0.4);
            input.EscapePressedThisFrame = true;
            AssertEqual(ToolStepOutcome.CancelledActiveInteraction, session.StepFrame(in input).Outcome, "Brush.Escape cancels the draft");
            AssertTrue(!session.IsBusy, "Brush.Canceled draft is idle");

            input = MakeStepInput(gate, 6, 0.5);
            input.LeftPressedThisFrame = true;
            input.LeftStillPressed = true;
            session.StepFrame(in input);
            input = MakeStepInput(gate, 7, 0.6);
            input.AllowInput = false;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in input).Outcome, "Brush.Focus loss does not complete a stroke");
            AssertTrue(!session.IsBusy, "Brush.Focus loss clears the draft");

            input = MakeStepInput(gate, 8, 0.7);
            input.LeftPressedThisFrame = true;
            input.PressGroundWorldXZ = new CoordXZ(48, 0);
            input.BrushShape = (int)BrushKind.Square;
            input.BrushSize = 16;
            ToolStepResult tap = session.StepFrame(in input);
            AssertEqual(ToolStepOutcome.CompleteBrushStroke, tap.Outcome, "Brush.Press and release in the same frame paints one stamp");
            AssertTrue(tap.ClosedShape.ContainsPoint(new CoordXZ(56, 8)) && !tap.ClosedShape.ContainsPoint(default),
                "Brush.A quick tap uses its press location and configured footprint");
            AssertTrue(!session.IsBusy, "Brush.Single-frame tap keeps the tool idle");
        }
    }
}
