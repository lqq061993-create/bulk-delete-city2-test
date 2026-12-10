using System;
using System.Collections.Generic;

namespace BulkDelete
{
    /// </summary>
    public sealed class MarqueeToolSession
    {
        public MarqueeSelectionMode Mode { get; private set; } = MarqueeSelectionMode.Rectangle;
        public bool PointerPressed { get; set; }
        public bool Dragging { get; set; }
        public bool FreehandDrawing { get; private set; }
        public bool PickSimilarArmed { get; set; }
        public float PressScreenX { get; set; }
        public float PressScreenY { get; set; }
        public CoordXZ PressWorldXZ { get; set; }
        public float PressWorldY { get; set; }
        public CoordXZ DragStartXZ { get; set; }
        public float DragStartY { get; set; }
        public CoordXZ DragEndXZ { get; set; }
        public float DragEndY { get; set; }
        public PolygonDraftSession PolygonDraft { get; } = new PolygonDraftSession();
        public FreehandDraftSession FreehandDraft { get; } = new FreehandDraftSession();
        internal BrushDraft BrushDraft { get; } = new BrushDraft();

        public bool HasPolygonDraft => PolygonDraft.HasDraft;
        public bool HasFreehandDraft => FreehandDraft.HasDraft;
        public bool IsMouseButtonActive => PointerPressed || Dragging || FreehandDrawing || BrushDraft.IsActive;
        public bool IsBusy => IsMouseButtonActive || PolygonDraft.HasDraft || FreehandDraft.HasDraft;

        public bool SetMode(MarqueeSelectionMode targetMode)
        {
            MarqueeSelectionMode clean = MarqueePointerLogic.SanitizeSelectionMode((int)targetMode);
            bool changed = Mode != clean;
            CancelActiveInteraction();
            PickSimilarArmed = false;
            Mode = clean;
            return changed;
        }

        public MarqueeSelectionMode CycleMode()
        {
            MarqueeSelectionMode next = MarqueePointerLogic.CycleSelectionMode(Mode);
            SetMode(next);
            return next;
        }

        public void CancelActiveInteraction()
        {
            CancelMouseButtonOnly();
            PolygonDraft.Reset();
            FreehandDraft.Reset();
        }

        public void CancelMouseButtonOnly()
        {
            PointerPressed = false;
            Dragging = false;
            FreehandDrawing = false;
            BrushDraft.Reset();
        }

        public void OnPermissionOrModalInterruption(bool abortPolygonDraft)
        {
            CancelMouseButtonOnly();
            FreehandDraft.Reset();
            if (abortPolygonDraft)
            {
                PolygonDraft.Reset();
            }
            else
            {
                PolygonDraft.InvalidateDoubleClick();
            }
        }

        public ToolStepResult StepFrame(in ToolStepInput input)
        {
            var res = default(ToolStepResult);

            ApplySafetyAndInterruptionGuards(in input, ref res);

            if (TryHandleHotkeysEscapeAndRightCancel(in input, ref res))
            {
                return res;
            }

            if (PointerPressed)
            {
                StepRectanglePress(in input, ref res);
                return res;
            }

            if (Dragging)
            {
                StepRectangleDrag(in input, ref res);
                return res;
            }

            if (FreehandDrawing)
            {
                StepFreehandDraw(in input, ref res);
                return res;
            }

            if (BrushDraft.IsActive)
            {
                StepBrushDraw(in input, ref res);
                return res;
            }

            if (!input.HasActiveUndo && input.AllowInput && !input.ColorModalOpen && !input.MouseOverUi &&
                !input.ImportantModalOpen && !input.HasQueuedDeletion &&
                input.LeftPressedThisFrame && (PickSimilarArmed || input.HasCursorWorld))
            {
                StepPrimaryPressByMode(in input, ref res);
            }

            return res;
        }

        private void ApplySafetyAndInterruptionGuards(in ToolStepInput input, ref ToolStepResult res)
        {
            if (input.HasActiveUndo && IsBusy)
            {
                CancelActiveInteraction();
                res.ShouldResetHighlights = true;
            }

            if (input.HasActiveUndo || !input.AllowInput || input.ColorModalOpen || input.ImportantModalOpen ||
                !input.HasPending || PolygonDraft.HasDraft || FreehandDraft.HasDraft || FreehandDrawing || Dragging || BrushDraft.IsActive)
            {
                PickSimilarArmed = false;
            }

            if (!input.AllowInput || input.ColorModalOpen || input.ImportantModalOpen)
            {
                if (IsMouseButtonActive || FreehandDraft.HasDraft)
                {
                    CancelMouseButtonOnly();
                    FreehandDraft.Reset();
                    res.ShouldResetHighlights = true;
                }
                if (PolygonDraft.HasDraft)
                {
                    PolygonDraft.InvalidateDoubleClick();
                }
            }
        }

        private bool TryHandleHotkeysEscapeAndRightCancel(in ToolStepInput input, ref ToolStepResult res)
        {
            bool hasPolygonDraft = PolygonDraft.HasDraft;
            bool pointerIdle = !IsBusy;
            bool toolHotkeysAllowed = input.AllowInput && !input.ColorModalOpen;

            res.ToolHotkeysAllowed = toolHotkeysAllowed;
            res.CanConfirmPending = !input.HasActiveUndo && input.HasPending && pointerIdle &&
                                    toolHotkeysAllowed && !input.ImportantModalOpen && !input.PendingAffectsProtected;
            res.CanClosePolygonByEnter = toolHotkeysAllowed && !input.HasActiveUndo && !input.ImportantModalOpen &&
                                         !input.HasQueuedDeletion &&
                                         Mode == MarqueeSelectionMode.Polygon &&
                                         PolygonDraft.Count >= 3;
            res.CanForceConfirm = toolHotkeysAllowed && !input.HasActiveUndo && pointerIdle && !input.HasQueuedDeletion &&
                                  input.HasPending && input.ImportantModalOpen && !input.PendingAffectsProtected;
            res.CanExcludeImportant = toolHotkeysAllowed && !input.HasActiveUndo && pointerIdle && !input.HasQueuedDeletion &&
                                      input.HasPending && input.ImportantModalOpen;
            res.CanClear = MarqueePointerLogic.CanClearSelection(
                toolHotkeysAllowed,
                pointerIdle,
                input.ImportantModalOpen,
                input.HasPending,
                input.HasRetainedEdits);

            if (res.CanExcludeImportant && input.ExcludeImportantPressed)
            {
                res.Outcome = ToolStepOutcome.ExcludeImportant;
                return true;
            }

            if (res.CanForceConfirm && input.ForceConfirmImportantPressed)
            {
                res.Outcome = ToolStepOutcome.ForceConfirmImportant;
                return true;
            }

            if (res.CanClear && input.ClearSelectionPressed)
            {
                res.Outcome = input.ImportantModalOpen
                    ? ToolStepOutcome.CloseImportantModalWithSound
                    : ToolStepOutcome.ClearSelectionWithSound;
                return true;
            }

            if (res.CanClosePolygonByEnter && (input.ConfirmActionPressed || input.EnterKeyPressed))
            {
                if (PolygonDraft.TryClose(out MarqueeShapeXZ closedShape))
                {
                    res.ClosedShape = closedShape;
                    res.Outcome = ToolStepOutcome.CompletePolygonShape;
                    return true;
                }
            }

            if (res.CanConfirmPending && input.ConfirmActionPressed)
            {
                res.Outcome = ToolStepOutcome.ConfirmPending;
                return true;
            }

            if (PickSimilarArmed && input.AllowInput && !input.ColorModalOpen && !input.ImportantModalOpen)
            {
                if (input.EscapePressedThisFrame &&
                    (input.EscapeGate == null || input.EscapeGate.TryConsume(input.FrameCount)))
                {
                    PickSimilarArmed = false;
                    res.Outcome = ToolStepOutcome.CancelPickSimilarWithSound;
                    return true;
                }

                if (input.RightPressedThisFrame && !input.MouseOverUi)
                {
                    PickSimilarArmed = false;
                    res.Outcome = ToolStepOutcome.CancelPickSimilarWithSound;
                    return true;
                }
            }

            bool hasActiveStrokeOrDrag = Dragging || FreehandDrawing || FreehandDraft.HasDraft || BrushDraft.IsActive;
            EscapeAction escapeAction = MarqueePointerLogic.TryConsumeToolEscape(
                input.EscapeGate,
                input.FrameCount,
                input.AllowInput,
                input.EscapePressedThisFrame,
                input.ImportantModalOpen,
                input.ColorModalOpen,
                hasActiveStrokeOrDrag,
                PointerPressed,
                hasPolygonDraft,
                input.HasPending,
                input.HasRetainedEdits);

            if (escapeAction != EscapeAction.None)
            {
                switch (escapeAction)
                {
                    case EscapeAction.CloseColorModal:
                        res.Outcome = ToolStepOutcome.DeferredToUiColorModalEscape;
                        break;
                    case EscapeAction.CloseImportantModal:
                        res.Outcome = ToolStepOutcome.CloseImportantModalWithSound;
                        break;
                    case EscapeAction.CancelPointerOrDrag:
                        CancelActiveInteraction();
                        res.ShouldResetHighlights = true;
                        res.Outcome = ToolStepOutcome.CancelledActiveInteraction;
                        break;
                    case EscapeAction.ClearSelection:
                        res.Outcome = ToolStepOutcome.ClearSelectionWithSound;
                        break;
                }
                return true;
            }

            RightCancelAction rightCancel = input.ColorModalOpen
                ? RightCancelAction.None
                : MarqueePointerLogic.ResolveRightCancelAction(
                    input.AllowInput,
                    input.RightPressedThisFrame,
                    input.MouseOverUi,
                    input.ImportantModalOpen,
                    hasActiveStrokeOrDrag,
                    PointerPressed,
                    hasPolygonDraft,
                    input.HasPending);

            if (rightCancel != RightCancelAction.None)
            {
                switch (rightCancel)
                {
                    case RightCancelAction.CloseImportantModal:
                        res.Outcome = ToolStepOutcome.CloseImportantModalWithSound;
                        break;
                    case RightCancelAction.CancelPointerOrDrag:
                        CancelActiveInteraction();
                        res.ShouldResetHighlights = true;
                        res.Outcome = ToolStepOutcome.CancelledActiveInteraction;
                        break;
                    case RightCancelAction.RemoveLastPolygonVertex:
                        PolygonDraft.RemoveLastVertex();
                        res.Outcome = ToolStepOutcome.RemovedPolygonVertex;
                        break;
                    case RightCancelAction.RemoveEntityAtCursor:
                        res.Outcome = ToolStepOutcome.RemoveEntityAtCursor;
                        break;
                    case RightCancelAction.ExitTool:
                        res.Outcome = ToolStepOutcome.ExitTool;
                        break;
                }
                return true;
            }

            return false;
        }

        private void StepPrimaryPressByMode(in ToolStepInput input, ref ToolStepResult res)
        {
            if (PickSimilarArmed)
            {
                PickSimilarArmed = false;
                res.Outcome = ToolStepOutcome.PickSimilarAtCursor;
                return;
            }

            if (Mode == MarqueeSelectionMode.Polygon)
            {
                PolygonClickOutcome clickOutcome = PolygonDraft.HandleLeftClick(
                    input.PressGroundWorldXZ,
                    input.PressGroundWorldY,
                    input.CursorScreenX,
                    input.CursorScreenY,
                    input.HasStartScreen,
                    input.StartScreenX,
                    input.StartScreenY,
                    input.TimeSeconds,
                    out MarqueeShapeXZ closedShape);

                switch (clickOutcome)
                {
                    case PolygonClickOutcome.AddedVertex:
                        res.Outcome = ToolStepOutcome.PolygonAddedVertex;
                        break;
                    case PolygonClickOutcome.ClosedBySnap:
                    case PolygonClickOutcome.ClosedByDoubleClick:
                        res.ClosedShape = closedShape;
                        res.Outcome = ToolStepOutcome.CompletePolygonShape;
                        break;
                    case PolygonClickOutcome.VertexLimitReached:
                        res.Outcome = ToolStepOutcome.PolygonVertexLimitReached;
                        break;
                }
                return;
            }

            if (Mode == MarqueeSelectionMode.Freehand)
            {
                if (FreehandDraft.Start(input.PressGroundWorldXZ, input.PressGroundWorldY))
                {
                    FreehandDrawing = true;
                    res.ShouldClearEmptyNotice = !input.HasPending;
                    res.Outcome = ToolStepOutcome.FreehandStrokeStarted;
                }
                return;
            }

            if (Mode == MarqueeSelectionMode.Brush)
            {
                if (BrushDraft.Start(input.PressGroundWorldXZ, BrushSettings.GetKind(input.BrushShape), input.BrushSize))
                {
                    res.ShouldClearEmptyNotice = !input.HasPending;
                    if (input.LeftStillPressed)
                    {
                        res.Outcome = ToolStepOutcome.BrushStrokeStarted;
                    }
                    else
                    {
                        res.ClosedShape = BrushDraft.Finish();
                        res.Outcome = ToolStepOutcome.CompleteBrushStroke;
                    }
                }
                return;
            }

            if (Mode == MarqueeSelectionMode.Rectangle)
            {
                PointerPressed = true;
                PressScreenX = input.CursorScreenX;
                PressScreenY = input.CursorScreenY;
                PressWorldXZ = input.PressGroundWorldXZ;
                PressWorldY = input.PressGroundWorldY;
                res.Outcome = ToolStepOutcome.RectanglePressStarted;
            }
        }

        private void StepRectanglePress(in ToolStepInput input, ref ToolStepResult res)
        {
            if (input.HasActiveUndo || !input.AllowInput || input.ColorModalOpen ||
                input.ImportantModalOpen || input.HasQueuedDeletion)
            {
                PointerPressed = false;
                res.Outcome = ToolStepOutcome.RectanglePressCleared;
                return;
            }

            float dx = input.CursorScreenX - PressScreenX;
            float dy = input.CursorScreenY - PressScreenY;
            PointerPressOutcome pressOutcome = MarqueePointerLogic.ResolvePressUpdate(dx, dy, input.LeftStillPressed);

            bool hasMapPoint = input.HasCursorWorld && !input.MouseOverUi;
            if (pressOutcome == PointerPressOutcome.PromoteToDrag)
            {
                if (!hasMapPoint) return;
                PointerPressed = false;
                Dragging = true;
                DragStartXZ = PressWorldXZ;
                DragStartY = PressWorldY;
                DragEndXZ = input.CursorWorldXZ;
                DragEndY = input.CursorWorldY;
                res.ShouldClearEmptyNotice = !input.HasPending;
                res.Outcome = ToolStepOutcome.RectanglePromotedToDrag;
            }
            else if (pressOutcome == PointerPressOutcome.CompleteDragOnRelease)
            {
                PointerPressed = false;
                if (!hasMapPoint)
                {
                    CancelActiveInteraction();
                    res.ShouldResetHighlights = true;
                    res.Outcome = ToolStepOutcome.CancelledActiveInteraction;
                    return;
                }

                DragStartXZ = PressWorldXZ;
                DragStartY = PressWorldY;
                DragEndXZ = input.CursorWorldXZ;
                DragEndY = input.CursorWorldY;
                res.ShouldClearEmptyNotice = !input.HasPending;
                res.Outcome = ToolStepOutcome.RectangleCompleteDrag;
            }
            else if (pressOutcome == PointerPressOutcome.SingleClick)
            {
                PointerPressed = false;
                res.Outcome = input.MouseOverUi ? ToolStepOutcome.RectanglePressCleared : ToolStepOutcome.RectangleSingleClickAdd;
            }
        }

        private void StepRectangleDrag(in ToolStepInput input, ref ToolStepResult res)
        {
            DragUpdateOutcome dragOutcome = MarqueePointerLogic.ResolveDragUpdate(
                input.AllowInput && !input.ColorModalOpen,
                input.ImportantModalOpen,
                input.HasActiveUndo,
                input.HasQueuedDeletion,
                input.LeftStillPressed);

            if (dragOutcome == DragUpdateOutcome.Cancel)
            {
                CancelActiveInteraction();
                res.ShouldResetHighlights = true;
                res.Outcome = ToolStepOutcome.CancelledActiveInteraction;
                return;
            }

            if (input.HasCursorWorld && !input.MouseOverUi)
            {
                DragEndXZ = input.CursorWorldXZ;
                DragEndY = input.CursorWorldY;
            }

            res.Outcome = dragOutcome == DragUpdateOutcome.Continue
                ? ToolStepOutcome.RectangleContinueDrag
                : ToolStepOutcome.RectangleCompleteDrag;
            if (dragOutcome != DragUpdateOutcome.Continue)
            {
                Dragging = false;
            }
        }

        private void StepFreehandDraw(in ToolStepInput input, ref ToolStepResult res)
        {
            DragUpdateOutcome drawOutcome = MarqueePointerLogic.ResolveDragUpdate(
                input.AllowInput && !input.ColorModalOpen,
                input.ImportantModalOpen,
                input.HasActiveUndo,
                input.HasQueuedDeletion,
                input.LeftStillPressed);

            if (drawOutcome == DragUpdateOutcome.Cancel)
            {
                CancelActiveInteraction();
                res.ShouldResetHighlights = true;
                res.Outcome = ToolStepOutcome.CancelledActiveInteraction;
                return;
            }

            if (input.HasCursorWorld && !input.MouseOverUi)
            {
                FreehandDraft.AppendPointIfFarEnough(input.CursorWorldXZ, input.CursorWorldY);
            }

            if (drawOutcome == DragUpdateOutcome.Continue)
            {
                res.Outcome = ToolStepOutcome.FreehandStrokeContinue;
                return;
            }

            FreehandDrawing = false;
            FreehandDraft.FinishAndSimplify(out MarqueeShapeXZ closedShape);
            res.ClosedShape = closedShape;
            res.Outcome = ToolStepOutcome.CompleteFreehandShape;
        }

        private void StepBrushDraw(in ToolStepInput input, ref ToolStepResult res)
        {
            DragUpdateOutcome outcome = MarqueePointerLogic.ResolveDragUpdate(
                input.AllowInput && !input.ColorModalOpen,
                input.ImportantModalOpen, input.HasActiveUndo, input.HasQueuedDeletion, input.LeftStillPressed);

            if (outcome == DragUpdateOutcome.Cancel)
            {
                BrushDraft.Reset();
                res.ShouldResetHighlights = true;
                res.Outcome = ToolStepOutcome.CancelledActiveInteraction;
                return;
            }

            if (input.HasCursorWorld && !input.MouseOverUi)
                BrushDraft.Append(input.CursorWorldXZ);
            else
                BrushDraft.Break();

            if (outcome == DragUpdateOutcome.Complete)
            {
                res.ClosedShape = BrushDraft.Finish();
                res.Outcome = ToolStepOutcome.CompleteBrushStroke;
            }
        }
    }

    public enum ToolStepOutcome : byte
    {
        None = 0,
        ExcludeImportant = 1,
        ForceConfirmImportant = 2,
        CloseImportantModalWithSound = 3,
        ClearSelectionWithSound = 4,
        ConfirmPending = 5,
        DeferredToUiColorModalEscape = 6,
        CancelledActiveInteraction = 7,
        RemovedPolygonVertex = 8,
        RemoveEntityAtCursor = 9,
        ExitTool = 10,
        PolygonAddedVertex = 11,
        PolygonVertexLimitReached = 12,
        CompletePolygonShape = 13,
        RectanglePressStarted = 14,
        RectanglePressCleared = 15,
        RectanglePromotedToDrag = 16,
        RectangleContinueDrag = 17,
        RectangleCompleteDrag = 18,
        RectangleSingleClickAdd = 19,
        FreehandStrokeStarted = 20,
        FreehandStrokeContinue = 21,
        CompleteFreehandShape = 22,
        PickSimilarAtCursor = 23,
        CancelPickSimilarWithSound = 24,
        BrushStrokeStarted = 25,
        CompleteBrushStroke = 26,
    }

    public struct ToolStepInput
    {
        public EscapeFrameGate EscapeGate;
        public int FrameCount;
        public double TimeSeconds;
        public bool AllowInput;
        public bool MouseOverUi;
        public bool ImportantModalOpen;
        public bool ColorModalOpen;
        public bool HasActiveUndo;
        public bool HasQueuedDeletion;
        public bool HasPending;
        public bool PendingAffectsProtected;
        public bool HasRetainedEdits;
        public bool ExcludeImportantPressed;
        public bool ForceConfirmImportantPressed;
        public bool ClearSelectionPressed;
        public bool ConfirmActionPressed;
        public bool EnterKeyPressed;
        public bool EscapePressedThisFrame;
        public bool RightPressedThisFrame;
        public bool LeftPressedThisFrame;
        public bool LeftStillPressed;
        public int BrushShape;
        public int BrushSize;
        public bool HasCursorWorld;
        public CoordXZ CursorWorldXZ;
        public float CursorWorldY;
        public CoordXZ PressGroundWorldXZ;
        public float PressGroundWorldY;
        public float CursorScreenX;
        public float CursorScreenY;
        public bool HasStartScreen;
        public float StartScreenX;
        public float StartScreenY;
    }

    public struct ToolStepResult
    {
        public ToolStepOutcome Outcome;
        public bool ToolHotkeysAllowed;
        public bool CanConfirmPending;
        public bool CanClosePolygonByEnter;
        public bool CanForceConfirm;
        public bool CanExcludeImportant;
        public bool CanClear;
        public bool ShouldResetHighlights;
        public bool ShouldClearEmptyNotice;
        public MarqueeShapeXZ ClosedShape;
    }
}
