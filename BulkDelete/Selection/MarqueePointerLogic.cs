using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public static class MarqueePointerLogic
    {
        public const float DefaultDragThresholdPx = 7f;

        public static bool ShouldPromoteToDrag(float dx, float dy, float thresholdPx = DefaultDragThresholdPx)
        {
            if (float.IsNaN(dx) || float.IsNaN(dy) || float.IsInfinity(dx) || float.IsInfinity(dy) ||
                float.IsNaN(thresholdPx) || thresholdPx <= 0f)
            {
                return false;
            }

            return (dx * dx + dy * dy) > (thresholdPx * thresholdPx);
        }

        public static PointerPressOutcome ResolvePressUpdate(
            float dx,
            float dy,
            bool stillPressed,
            float thresholdPx = DefaultDragThresholdPx)
        {
            bool exceededThreshold = ShouldPromoteToDrag(dx, dy, thresholdPx);
            if (stillPressed)
            {
                return exceededThreshold ? PointerPressOutcome.PromoteToDrag : PointerPressOutcome.StayPressed;
            }

            return exceededThreshold ? PointerPressOutcome.CompleteDragOnRelease : PointerPressOutcome.SingleClick;
        }

        public static bool IsInputAllowed(bool appFocused, bool hasInputFieldFocus)
        {
            return appFocused && !hasInputFieldFocus;
        }

        public static DragUpdateOutcome ResolveDragUpdate(
            bool allowInput,
            bool importantModalOpen,
            bool hasActiveUndo,
            bool queuedDeletion,
            bool stillPressed)
        {
            if (!allowInput || importantModalOpen || hasActiveUndo || queuedDeletion)
            {
                return DragUpdateOutcome.Cancel;
            }

            return stillPressed ? DragUpdateOutcome.Continue : DragUpdateOutcome.Complete;
        }

        public static MarqueeSelectionMode SanitizeSelectionMode(int rawMode)
        {
            return (rawMode >= (int)MarqueeSelectionMode.Rectangle && rawMode <= (int)MarqueeSelectionMode.Brush)
                ? (MarqueeSelectionMode)rawMode
                : MarqueeSelectionMode.Rectangle;
        }

        public static MarqueeSelectionMode CycleSelectionMode(MarqueeSelectionMode current)
        {
            switch (current)
            {
                case MarqueeSelectionMode.Rectangle:
                    return MarqueeSelectionMode.Polygon;
                case MarqueeSelectionMode.Polygon:
                    return MarqueeSelectionMode.Freehand;
                case MarqueeSelectionMode.Freehand:
                    return MarqueeSelectionMode.Brush;
                default:
                    return MarqueeSelectionMode.Rectangle;
            }
        }

        public static bool CanCycleSelectionMode(
            bool allowInput,
            bool toolOrBulldozeActive,
            bool mouseButtonBusy,
            bool colorModalOpen,
            bool importantModalOpen,
            bool hasActiveUndo)
        {
            return allowInput &&
                   toolOrBulldozeActive &&
                   !mouseButtonBusy &&
                   !colorModalOpen &&
                   !importantModalOpen &&
                   !hasActiveUndo;
        }

        public static RightCancelAction ResolveRightCancelAction(
            bool allowInput,
            bool cancelPressedThisFrame,
            bool mouseOverUi,
            bool importantModalOpen,
            bool dragging,
            bool pointerPressed,
            bool hasPending)
        {
            return ResolveRightCancelAction(
                allowInput,
                cancelPressedThisFrame,
                mouseOverUi,
                importantModalOpen,
                dragging,
                pointerPressed,
                hasPolygonDraft: false,
                hasPending: hasPending);
        }

        public static RightCancelAction ResolveRightCancelAction(
            bool allowInput,
            bool cancelPressedThisFrame,
            bool mouseOverUi,
            bool importantModalOpen,
            bool dragging,
            bool pointerPressed,
            bool hasPolygonDraft,
            bool hasPending)
        {
            if (!allowInput || !cancelPressedThisFrame)
            {
                return RightCancelAction.None;
            }

            if (importantModalOpen)
            {
                return RightCancelAction.CloseImportantModal;
            }

            if (dragging || pointerPressed)
            {
                return RightCancelAction.CancelPointerOrDrag;
            }

            if (hasPolygonDraft)
            {
                return RightCancelAction.RemoveLastPolygonVertex;
            }

            if (mouseOverUi)
            {
                return RightCancelAction.None;
            }

            return hasPending ? RightCancelAction.RemoveEntityAtCursor : RightCancelAction.ExitTool;
        }

        public static bool CanUsePanelHotkeys(
            bool allowInput,
            bool toolOrBulldozeActive,
            bool pointerIdle,
            bool colorModalOpen)
        {
            return allowInput && toolOrBulldozeActive && pointerIdle && !colorModalOpen;
        }

        /// <summary>
        /// Decides what a single ESC press should dismiss/cancel in priority order.
        /// Evaluated in one place (backend) to avoid double-consumption with UI DOM listeners.
        /// </summary>
        public static EscapeAction ResolveEscapeAction(
            bool importantModalOpen,
            bool dragging,
            bool pointerPressed,
            bool hasPending,
            bool hasRetainedEdits)
        {
            return ResolveEscapeAction(
                importantModalOpen,
                colorModalOpen: false,
                dragging: dragging,
                pointerPressed: pointerPressed,
                hasPending: hasPending,
                hasRetainedEdits: hasRetainedEdits);
        }

        public static EscapeAction ResolveEscapeAction(
            bool importantModalOpen,
            bool colorModalOpen,
            bool dragging,
            bool pointerPressed,
            bool hasPending,
            bool hasRetainedEdits)
        {
            return ResolveEscapeAction(
                importantModalOpen,
                colorModalOpen,
                dragging,
                pointerPressed,
                hasPolygonDraft: false,
                hasPending: hasPending,
                hasRetainedEdits: hasRetainedEdits);
        }

        public static EscapeAction ResolveEscapeAction(
            bool importantModalOpen,
            bool colorModalOpen,
            bool dragging,
            bool pointerPressed,
            bool hasPolygonDraft,
            bool hasPending,
            bool hasRetainedEdits)
        {
            if (importantModalOpen)
            {
                return EscapeAction.CloseImportantModal;
            }

            if (colorModalOpen)
            {
                return EscapeAction.CloseColorModal;
            }

            if (dragging || pointerPressed || hasPolygonDraft)
            {
                return EscapeAction.CancelPointerOrDrag;
            }

            if (hasPending || hasRetainedEdits)
            {
                return EscapeAction.ClearSelection;
            }

            return EscapeAction.None;
        }

        /// <summary>
        /// Tool-side unified ESC dispatch. Skips if already consumed on this frame (e.g., by UIUpdate).
        /// When CloseColorModal wins, intentionally defers consumption to the UI handler that
        /// actually closes the panel while still blocking drag/selection cancellation for this frame.
        /// </summary>
        public static EscapeAction TryConsumeToolEscape(
            EscapeFrameGate gate,
            int frameCount,
            bool allowInput,
            bool escapePressedThisFrame,
            bool importantModalOpen,
            bool colorModalOpen,
            bool dragging,
            bool pointerPressed,
            bool hasPending,
            bool hasRetainedEdits)
        {
            return TryConsumeToolEscape(
                gate,
                frameCount,
                allowInput,
                escapePressedThisFrame,
                importantModalOpen,
                colorModalOpen,
                dragging: dragging,
                pointerPressed: pointerPressed,
                hasPolygonDraft: false,
                hasPending: hasPending,
                hasRetainedEdits: hasRetainedEdits);
        }

        public static EscapeAction TryConsumeToolEscape(
            EscapeFrameGate gate,
            int frameCount,
            bool allowInput,
            bool escapePressedThisFrame,
            bool importantModalOpen,
            bool colorModalOpen,
            bool dragging,
            bool pointerPressed,
            bool hasPolygonDraft,
            bool hasPending,
            bool hasRetainedEdits)
        {
            if (!allowInput || !escapePressedThisFrame || (gate != null && gate.IsConsumedThisFrame(frameCount)))
            {
                return EscapeAction.None;
            }

            EscapeAction action = ResolveEscapeAction(
                importantModalOpen,
                colorModalOpen,
                dragging,
                pointerPressed,
                hasPolygonDraft,
                hasPending,
                hasRetainedEdits);

            if (action == EscapeAction.None ||
                action == EscapeAction.CloseColorModal)
            {
                return action;
            }

            if (gate != null && !gate.TryConsume(frameCount))
            {
                return EscapeAction.None;
            }

            return action;
        }

        /// <summary>
        /// UI-side unified ESC dispatch for the persistent Color Palette modal. Uses the same
        /// EscapeFrameGate so closing the modal registers the frame (blocking ToolUpdate from
        /// double-consuming if UIUpdate runs first) and skips if ToolUpdate already consumed ESC.
        /// </summary>
        public static bool TryConsumeUiColorModalEscape(
            EscapeFrameGate gate,
            int frameCount,
            bool canUse,
            bool colorModalOpen,
            bool importantModalOpen,
            bool allowInput,
            bool escapePressedThisFrame)
        {
            if (!canUse ||
                !colorModalOpen ||
                importantModalOpen ||
                !allowInput ||
                !escapePressedThisFrame)
            {
                return false;
            }

            return gate == null || gate.TryConsume(frameCount);
        }

        public static bool CanClearSelection(
            bool allowInput,
            bool pointerIdle,
            bool importantModalOpen,
            bool hasPending,
            bool hasRetainedEdits)
        {
            return allowInput && pointerIdle && (importantModalOpen || hasPending || hasRetainedEdits);
        }

        /// <summary>
        /// True when a re-evaluated selection still holds active items or user edit state
        /// (a locked box or manually click-added entities) that must survive filter toggles.
        /// </summary>
        public static bool ShouldRetainFilteredSelection(
            int visibleCount,
            bool hasUsableQuad,
            int manuallyAddedCount)
        {
            return visibleCount > 0 || hasUsableQuad || manuallyAddedCount > 0;
        }

        public static string ComputeHiddenRetainedNotice(
            int visibleCount,
            bool hasUsableQuad,
            int manuallyAddedCount)
        {
            if (visibleCount > 0)
            {
                return string.Empty;
            }

            if (manuallyAddedCount > 0)
            {
                return $"hidden_retained|{manuallyAddedCount}";
            }

            if (hasUsableQuad)
            {
                return "hidden_box";
            }

            return string.Empty;
        }
    }
}
