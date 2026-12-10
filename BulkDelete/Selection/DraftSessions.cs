using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public enum EscapeAction
    {
        None = 0,
        CloseImportantModal = 1,
        CloseColorModal = 2,
        CancelPointerOrDrag = 3,
        ClearSelection = 4,
    }

    /// <summary>
    /// Shared bidirectional gate guaranteeing a single ESC keypress is consumed at most
    /// once per frame across ToolUpdate and UIUpdate regardless of phase execution order.
    /// </summary>
    public sealed class EscapeFrameGate
    {
        public int ConsumedFrame { get; private set; } = -1;

        public bool IsConsumedThisFrame(int frameCount)
        {
            return ConsumedFrame == frameCount;
        }

        public bool TryConsume(int frameCount)
        {
            if (ConsumedFrame == frameCount)
            {
                return false;
            }

            ConsumedFrame = frameCount;
            return true;
        }

        public void Reset()
        {
            ConsumedFrame = -1;
        }
    }

    public enum PointerPressOutcome : byte
    {
        StayPressed = 0,
        PromoteToDrag = 1,
        CompleteDragOnRelease = 2,
        SingleClick = 3,
    }

    public enum DragUpdateOutcome : byte
    {
        Continue = 0,
        Complete = 1,
        Cancel = 2,
    }

    public enum RightCancelAction : byte
    {
        None = 0,
        CloseImportantModal = 1,
        CancelPointerOrDrag = 2,
        RemoveEntityAtCursor = 3,
        ExitTool = 4,
        RemoveLastPolygonVertex = 5,
    }

    public enum PolygonClickOutcome : byte
    {
        None = 0,
        AddedVertex = 1,
        ClosedBySnap = 2,
        ClosedByDoubleClick = 3,
        IgnoredTooClose = 4,
        VertexLimitReached = 5,
        IgnoredInvalid = 6,
    }

    /// <summary>
    /// Stateful in-progress polygon drafting session shared between ToolSystem and tests.
    /// Owns vertex accumulation, &lt;0.8m debounce, 14px start-vertex snap, double-click close,
    /// Enter close, and right-click vertex unwind.
    /// </summary>
    public sealed class PolygonDraftSession
    {
        public const float MinVertexDistanceMeters = 0.8f;
        public const float StartSnapRadiusPx = 14f;
        public const double DoubleClickMaxSeconds = 0.35;
        public const float DoubleClickMaxScreenPx = 12f;

        private readonly List<CoordXZ> m_Vertices = new List<CoordXZ>(16);
        private readonly List<float> m_Heights = new List<float>(16);
        private double m_LastClickTime = double.NegativeInfinity;
        private float m_LastClickScreenX;
        private float m_LastClickScreenY;
        private bool m_HasLastClick;

        public int Count => m_Vertices.Count;
        public bool HasDraft => m_Vertices.Count > 0;
        public int Revision { get; private set; }
        public int MaxVertices { get; set; } = MarqueeShapeXZ.MaxPolygonVertices;
        public IReadOnlyList<CoordXZ> Vertices => m_Vertices;
        public IReadOnlyList<float> VertexHeights => m_Heights;

        public CoordXZ StartVertexXZ => m_Vertices.Count > 0 ? m_Vertices[0] : default(CoordXZ);
        public float StartVertexY => m_Heights.Count > 0 ? m_Heights[0] : 0f;

        public void Reset()
        {
            if (m_Vertices.Count > 0)
            {
                m_Vertices.Clear();
                m_Heights.Clear();
                Revision++;
            }
            InvalidateDoubleClick();
        }

        public void InvalidateDoubleClick()
        {
            m_HasLastClick = false;
            m_LastClickTime = double.NegativeInfinity;
            m_LastClickScreenX = 0f;
            m_LastClickScreenY = 0f;
        }

        public bool IsSnapToStart(
            float cursorScreenX,
            float cursorScreenY,
            bool hasStartScreen,
            float startScreenX,
            float startScreenY)
        {
            if (m_Vertices.Count < 3 || !hasStartScreen)
            {
                return false;
            }

            if (float.IsNaN(cursorScreenX) || float.IsNaN(cursorScreenY) ||
                float.IsNaN(startScreenX) || float.IsNaN(startScreenY))
            {
                return false;
            }

            float dx = cursorScreenX - startScreenX;
            float dy = cursorScreenY - startScreenY;
            return (dx * dx + dy * dy) <= (StartSnapRadiusPx * StartSnapRadiusPx);
        }

        public PolygonClickOutcome HandleLeftClick(
            CoordXZ worldXZ,
            float worldY,
            float cursorScreenX,
            float cursorScreenY,
            bool hasStartScreen,
            float startScreenX,
            float startScreenY,
            double timeSeconds,
            out MarqueeShapeXZ closedShape)
        {
            closedShape = default(MarqueeShapeXZ);
            if (float.IsNaN(worldXZ.X) || float.IsInfinity(worldXZ.X) ||
                float.IsNaN(worldXZ.Z) || float.IsInfinity(worldXZ.Z))
            {
                return PolygonClickOutcome.IgnoredInvalid;
            }

            if (IsSnapToStart(cursorScreenX, cursorScreenY, hasStartScreen, startScreenX, startScreenY))
            {
                TryClose(out closedShape);
                return PolygonClickOutcome.ClosedBySnap;
            }

            if (m_Vertices.Count >= 3 && m_HasLastClick &&
                !double.IsNaN(timeSeconds) && !double.IsInfinity(timeSeconds))
            {
                double dt = timeSeconds - m_LastClickTime;
                if (dt >= 0.0 && dt <= DoubleClickMaxSeconds)
                {
                    float sdx = cursorScreenX - m_LastClickScreenX;
                    float sdy = cursorScreenY - m_LastClickScreenY;
                    if (!float.IsNaN(sdx) && !float.IsNaN(sdy) &&
                        (sdx * sdx + sdy * sdy) <= (DoubleClickMaxScreenPx * DoubleClickMaxScreenPx))
                    {
                        TryClose(out closedShape);
                        return PolygonClickOutcome.ClosedByDoubleClick;
                    }
                }
            }

            float minDistSq = MinVertexDistanceMeters * MinVertexDistanceMeters;
            if (m_Vertices.Count > 0)
            {
                CoordXZ prev = m_Vertices[m_Vertices.Count - 1];
                if ((worldXZ - prev).LengthSquared() < minDistSq)
                {
                    return PolygonClickOutcome.IgnoredTooClose;
                }

                // When only 2 points exist, avoid placing a 3rd point almost on top of vertex 0 before snap unlocks.
                if (m_Vertices.Count == 2 && (worldXZ - m_Vertices[0]).LengthSquared() < minDistSq)
                {
                    return PolygonClickOutcome.IgnoredTooClose;
                }
            }

            int effectiveCap = Math.Min(128, Math.Max(3, MaxVertices));
            if (m_Vertices.Count >= effectiveCap)
            {
                return PolygonClickOutcome.VertexLimitReached;
            }

            float safeY = (float.IsNaN(worldY) || float.IsInfinity(worldY)) ? 0f : worldY;
            m_Vertices.Add(worldXZ);
            m_Heights.Add(safeY);
            Revision++;
            if (!double.IsNaN(timeSeconds) && !double.IsInfinity(timeSeconds))
            {
                m_HasLastClick = true;
                m_LastClickTime = timeSeconds;
                m_LastClickScreenX = cursorScreenX;
                m_LastClickScreenY = cursorScreenY;
            }
            return PolygonClickOutcome.AddedVertex;
        }

        public bool RemoveLastVertex()
        {
            if (m_Vertices.Count == 0)
            {
                return false;
            }

            int last = m_Vertices.Count - 1;
            m_Vertices.RemoveAt(last);
            m_Heights.RemoveAt(last);
            Revision++;
            InvalidateDoubleClick();
            return true;
        }

        public bool TryClose(out MarqueeShapeXZ closedShape)
        {
            if (m_Vertices.Count < 3)
            {
                closedShape = new MarqueeShapeXZ { Mode = MarqueeSelectionMode.Polygon };
                return false;
            }

            closedShape = MarqueeShapeXZ.FromPolygon(m_Vertices, MarqueeSelectionMode.Polygon, MaxVertices);
            Reset();
            return true;
        }
    }

    /// <summary>
    /// Stateful freehand stroke capture session shared between ToolSystem and tests.
    /// Samples points along world step >= 2.5m and auto-closes + simplifies on release.
    /// </summary>
    public sealed class FreehandDraftSession
    {
        public const float MinStepMeters = 2.5f;
        public const float DefaultSimplifyToleranceMeters = 1.0f;

        private readonly List<CoordXZ> m_Points = new List<CoordXZ>(128);
        private readonly List<float> m_Heights = new List<float>(128);

        public int Count => m_Points.Count;
        public bool HasDraft => m_Points.Count > 0;
        public int Revision { get; private set; }
        public IReadOnlyList<CoordXZ> Points => m_Points;
        public IReadOnlyList<float> PointHeights => m_Heights;

        public CoordXZ StartPointXZ => m_Points.Count > 0 ? m_Points[0] : default(CoordXZ);
        public float StartPointY => m_Heights.Count > 0 ? m_Heights[0] : 0f;

        public void Reset()
        {
            if (m_Points.Count > 0)
            {
                m_Points.Clear();
                m_Heights.Clear();
                Revision++;
            }
        }

        public bool Start(CoordXZ worldXZ, float worldY)
        {
            if (float.IsNaN(worldXZ.X) || float.IsNaN(worldXZ.Z) ||
                float.IsInfinity(worldXZ.X) || float.IsInfinity(worldXZ.Z))
            {
                return false;
            }

            m_Points.Clear();
            m_Heights.Clear();
            m_Points.Add(worldXZ);
            float safeY = (float.IsNaN(worldY) || float.IsInfinity(worldY)) ? 0f : worldY;
            m_Heights.Add(safeY);
            Revision++;
            return true;
        }

        public bool AppendPointIfFarEnough(CoordXZ worldXZ, float worldY)
        {
            if (float.IsNaN(worldXZ.X) || float.IsNaN(worldXZ.Z) ||
                float.IsInfinity(worldXZ.X) || float.IsInfinity(worldXZ.Z))
            {
                return false;
            }

            if (m_Points.Count == 0)
            {
                return Start(worldXZ, worldY);
            }

            CoordXZ prev = m_Points[m_Points.Count - 1];
            if ((worldXZ - prev).LengthSquared() < (MinStepMeters * MinStepMeters))
            {
                return false;
            }

            float safeY = (float.IsNaN(worldY) || float.IsInfinity(worldY)) ? 0f : worldY;
            m_Points.Add(worldXZ);
            m_Heights.Add(safeY);
            Revision++;
            return true;
        }

        public bool FinishAndSimplify(out MarqueeShapeXZ closedShape)
        {
            closedShape = MarqueeShapeXZ.FromFreehandStroke(
                m_Points,
                DefaultSimplifyToleranceMeters,
                MarqueeShapeXZ.DefaultFreehandMaxVertices);
            Reset();
            return closedShape.IsUsable();
        }
    }
}
