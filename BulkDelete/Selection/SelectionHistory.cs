using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public static class SelectionHistoryPolicy
    {
        public const int MaxHistoryCount = 5;
        public const float VertexToleranceMeters = 0.15f;
        public const float AreaToleranceSqMeters = 0.5f;

        public static bool IsEquivalent(in MarqueeShapeXZ a, in MarqueeShapeXZ b, float vertexTolerance = VertexToleranceMeters)
        {
            if (a.Mode != b.Mode)
            {
                return false;
            }

            if (a.IsBrush) return a.Brush != null && ReferenceEquals(a.Brush, b.Brush);

            if (System.Math.Abs(a.AreaSqMeters - b.AreaSqMeters) > AreaToleranceSqMeters)
            {
                return false;
            }

            int countA = a.VertexCount;
            int countB = b.VertexCount;
            if (countA != countB || countA < 3)
            {
                return false;
            }

            float tolSq = vertexTolerance * vertexTolerance;

            // Direct comparison
            bool match = true;
            for (int i = 0; i < countA; i++)
            {
                if ((a.GetVertex(i) - b.GetVertex(i)).LengthSquared() > tolSq)
                {
                    match = false;
                    break;
                }
            }
            if (match) return true;

            // Cyclic shifts
            for (int shift = 1; shift < countA; shift++)
            {
                bool shiftMatch = true;
                for (int i = 0; i < countA; i++)
                {
                    if ((a.GetVertex((i + shift) % countA) - b.GetVertex(i)).LengthSquared() > tolSq)
                    {
                        shiftMatch = false;
                        break;
                    }
                }
                if (shiftMatch) return true;
            }

            // Reverse cyclic shifts
            for (int shift = 0; shift < countA; shift++)
            {
                bool revMatch = true;
                for (int i = 0; i < countA; i++)
                {
                    int revIdx = (countA - 1 - i + shift) % countA;
                    if ((a.GetVertex(revIdx) - b.GetVertex(i)).LengthSquared() > tolSq)
                    {
                        revMatch = false;
                        break;
                    }
                }
                if (revMatch) return true;
            }

            return false;
        }

        public static bool PushHistory(List<MarqueeShapeXZ> history, in MarqueeShapeXZ shape, int maxCount = MaxHistoryCount)
        {
            if (history == null || !shape.IsUsable())
            {
                return false;
            }

            for (int i = 0; i < history.Count; i++)
            {
                if (IsEquivalent(history[i], shape))
                {
                    history.RemoveAt(i);
                    break;
                }
            }

            while (history.Count >= maxCount)
            {
                history.RemoveAt(0);
            }

            history.Add(shape);
            return true;
        }
    }

    public static class RestoreSelectionGate
    {
        public static bool CanRestore(
            bool isToolActive,
            bool hasActiveUndo,
            bool isPointerBusy,
            bool isMouseButtonBusy,
            bool importantModalOpen,
            bool colorModalOpen,
            bool hasActiveDraft,
            bool hasQueuedDeletion,
            int historyCount)
        {
            if (!isToolActive) return false;
            if (historyCount <= 0) return false;
            if (hasActiveUndo) return false;
            if (isPointerBusy || isMouseButtonBusy) return false;
            if (importantModalOpen || colorModalOpen) return false;
            if (hasActiveDraft) return false;
            if (hasQueuedDeletion) return false;
            return true;
        }
    }

    public static class SelectionRestoreExecutionPolicy
    {
        public static bool ShouldExecuteAutoDelete(bool allowAutoDelete, int count, int importantCount, bool confirmBeforeDelete, int threshold)
        {
            if (!allowAutoDelete) return false;
            return ConfirmationPolicy.ShouldAutoDelete(count, importantCount, confirmBeforeDelete, threshold);
        }
    }
}
