using Unity.Mathematics;

namespace BulkDelete
{
    public sealed partial class BulkDeleteToolSystem
    {
        private const int LivePreviewCandidateLimit = 1500;
        private bool m_DisplayingLivePreview;
        private bool m_PreviewDirty;
        private bool m_ReevaluatePendingAfterDraft;
        private float m_NextPreviewTime;
        private int m_LastPreviewDraftRevision;
        private MarqueeShapeXZ m_LastPreviewShape;
        private SelectionResult m_PreviewResult;

        internal bool IsLiveSelectionPreview =>
            m_Dragging || m_Session.HasPolygonDraft || m_Session.FreehandDrawing || IsBrushDrawing;

        internal int LivePreviewStatus => !IsLiveSelectionPreview || m_PreviewResult == null
            ? 0 : m_PreviewResult.PreviewLimited ? 2 : 1;

        private SelectionResult AppendableBrushSelection =>
            m_PendingResult?.Shape.IsBrush == true && !IsReviewingInterruptedDeletion ? m_PendingResult : null;

        private void UpdateLiveSelectionPreview(float now, bool allowCollection)
        {
            if (!IsLiveSelectionPreview)
            {
                if (ResetLiveSelectionPreview()) RestorePendingAfterPreview();
                return;
            }

            bool entered = !m_DisplayingLivePreview;
            m_DisplayingLivePreview = true;
            bool refreshAll = entered || m_PreviewDirty;
            if (!allowCollection || (!refreshAll && now < m_NextPreviewTime))
            {
                if (entered)
                {
                    m_PreviewDirty = true;
                    PublishLiveSelectionPreview(null);
                }
                return;
            }

            int draftRevision = IsBrushDrawing ? m_Session.BrushDraft.Samples.Count
                : m_Session.FreehandDrawing ? m_Session.FreehandDraft.Revision
                : m_Session.PolygonDraft.Revision;
            if (!refreshAll && !m_Dragging && draftRevision == m_LastPreviewDraftRevision) return;

            float started = UnityEngine.Time.realtimeSinceStartup;
            bool incrementalBrush = IsBrushDrawing && !IsEditingRoadFacilities;
            MarqueeShapeXZ shape = IsBrushDrawing
                ? m_Session.BrushDraft.Snapshot(incrementalBrush && !refreshAll ? m_LastPreviewDraftRevision : 0)
                : ActiveShape;
            if (!shape.IsUsable())
            {
                m_LastPreviewDraftRevision = draftRevision;
                m_PreviewDirty = false;
                if (entered || m_PreviewResult != null) PublishLiveSelectionPreview(null);
                return;
            }
            if (m_Dragging && !refreshAll && m_PreviewResult != null && !shape.HasMovedFrom(in m_LastPreviewShape, 0.5f))
                return;

            SelectionResult previousBrush = incrementalBrush ? AppendableBrushSelection : null;
            SelectionResult preview = Collect(shape, includeCascade: false, excluded: previousBrush?.ManuallyExcluded,
                previewCandidateLimit: LivePreviewCandidateLimit);
            if (incrementalBrush)
            {
                // New paint takes priority while earlier paint and locked brush assets fill the remaining space.
                SelectionResult earlier = !refreshAll ? m_PreviewResult : m_ReevaluatePendingAfterDraft ? null : previousBrush;
                SelectionCollector.AddEarlierBrushPreviewItems(EntityManager, preview, earlier, LivePreviewCandidateLimit);
            }

            m_LastPreviewDraftRevision = draftRevision;
            m_LastPreviewShape = shape;
            m_PreviewDirty = false;
            if (m_Dragging) m_ShapeRevision++;
            PublishLiveSelectionPreview(preview);

            float elapsed = UnityEngine.Time.realtimeSinceStartup - started;
            float interval = elapsed > 0.025f || preview.PreviewLimited
                ? math.clamp(elapsed * 5f, 0.30f, 0.50f)
                : elapsed > 0.010f ? 0.20f : 0.12f;
            m_NextPreviewTime = now + interval;
        }

        private void PublishLiveSelectionPreview(SelectionResult preview)
        {
            m_PreviewResult = preview;
            m_Revisions.ChangePreview();
            SyncHighlights(preview);
        }

        private bool ResetLiveSelectionPreview()
        {
            bool wasDisplaying = m_DisplayingLivePreview;
            m_DisplayingLivePreview = false;
            m_PreviewDirty = false;
            m_PreviewResult = null;
            m_NextPreviewTime = 0f;
            m_LastPreviewDraftRevision = 0;
            m_LastPreviewShape = default;
            if (wasDisplaying) m_Revisions.ChangePreview();
            return wasDisplaying;
        }

        private void RestorePendingAfterPreview()
        {
            bool refreshPending = m_ReevaluatePendingAfterDraft;
            m_ReevaluatePendingAfterDraft = false;
            if (refreshPending && m_PendingResult != null)
            {
                ReevaluatePending();
                return;
            }
            SyncHighlights(m_PendingResult);
        }
    }
}
