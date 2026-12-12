using Colossal.UI.Binding;

namespace BulkDelete
{
    public sealed partial class BulkDeleteUISystem
    {
        private ValueBinding<bool> m_CanUseBinding;
        private ValueBinding<bool> m_ActiveBinding;
        private ValueBinding<bool> m_DraggingBinding;
        private ValueBinding<bool> m_PendingBinding;
        private ValueBinding<int> m_LivePreviewStatusBinding;
        private ValueBinding<int> m_CountBinding;
        private ValueBinding<int> m_CascadeCountBinding;
        private ValueBinding<int> m_ThresholdBinding;
        private ValueBinding<bool> m_OverThresholdBinding;
        private ValueBinding<string> m_SelectionNoticeBinding;
        private ValueBinding<bool> m_ModConflict;
        private ValueBinding<bool> m_FacilityHistory;
        private ValueBinding<string> m_CoverageEstimate;
        private ValueBinding<string> m_DeletionResult;

        private ValueBinding<int> m_CountBuildingsBinding;
        private ValueBinding<int> m_CountTreesBinding;
        private ValueBinding<int> m_CountPropsBinding;
        private ValueBinding<int> m_CountDecalsBinding;
        private ValueBinding<int> m_CountMovingBinding;
        private ValueBinding<int> m_CountNetworksBinding;
        private ValueBinding<int> m_CountAreasBinding;

        private ValueBinding<bool> m_FilterBuildingsBinding;
        private ValueBinding<bool> m_FilterTreesBinding;
        private ValueBinding<bool> m_FilterPropsBinding;
        private ValueBinding<bool> m_FilterDecalsBinding;
        private ValueBinding<bool> m_FilterMovingBinding;
        private ValueBinding<bool> m_FilterNetworksBinding;
        private ValueBinding<bool> m_FilterNetRoadsBinding;
        private ValueBinding<bool> m_FilterNetTracksBinding;
        private ValueBinding<bool> m_FilterNetPipelinesBinding;
        private ValueBinding<bool> m_FilterNetPowerLinesBinding;
        private ValueBinding<bool> m_FilterNetOtherBinding;
        private ValueBinding<bool> m_FilterAreasBinding;
        private ValueBinding<string> m_ActiveFilterPresetBinding;
        private ValueBinding<bool> m_CustomPreset1SavedBinding;
        private ValueBinding<bool> m_CustomPreset2SavedBinding;
        private ValueBinding<bool> m_CustomPreset3SavedBinding;
        private ValueBinding<bool> m_PickSimilarArmedBinding;

        private ValueBinding<bool> m_OptConfirmBinding;
        private ValueBinding<bool> m_OptSkipReviewBinding;
        private ValueBinding<bool> m_OptPanelGlowBinding;
        private ValueBinding<bool> m_GameStyleBinding;
        private ValueBinding<bool> m_WhiteGlassBinding;
        private ValueBinding<bool> m_OptCameraAlignBinding;
        private ValueBinding<bool> m_OptProtectOutsideBinding;
        private ValueBinding<bool> m_UndergroundBinding;
        private ValueBinding<string> m_CompatTierBinding;
        private ValueBinding<bool> m_CompatCanSubmitBinding;
        private ValueBinding<bool> m_ImpactCalculatingBinding;

        private ValueBinding<int> m_BoxWidthCellsBinding;
        private ValueBinding<int> m_BoxDepthCellsBinding;
        private ValueBinding<int> m_BoxWidthMetersBinding;
        private ValueBinding<int> m_BoxDepthMetersBinding;
        private ValueBinding<int> m_ShapeModeBinding;
        private ValueBinding<int> m_ShapeAreaSqMetersBinding;
        private ValueBinding<int> m_ShapePerimeterMetersBinding;
        private ValueBinding<int> m_ShapeVertexCountBinding;
        private ValueBinding<int> m_ShapeEquivalentCellsBinding;
        private ValueBinding<int> m_ShapeOriginalVertexCountBinding;
        private ValueBinding<bool> m_ShapeSimplifiedBinding;
        private ValueBinding<int> m_SelectionModeBinding;
        private ValueBinding<int> m_RoadFacilityModeBinding;
        private ValueBinding<bool> m_RoadFacilitiesBusyBinding;
        private ValueBinding<int> m_PolygonVertexCountBinding;
        private ValueBinding<bool> m_PolygonSnapActiveBinding;
        private ValueBinding<bool> m_PolygonVertexLimitReachedBinding;
        private ValueBinding<bool> m_FreehandDrawingBinding;
        private ValueBinding<bool> m_BrushDrawingBinding;
        private ValueBinding<int> m_BrushShapeBinding;
        private ValueBinding<int> m_BrushSizeBinding;
        private ValueBinding<bool> m_ShapeInvalidBinding;
        private ValueBinding<int> m_CountResidentialBinding;
        private ValueBinding<int> m_CountCommercialBinding;
        private ValueBinding<int> m_CountIndustrialBinding;
        private ValueBinding<int> m_CountOfficeBinding;
        private ValueBinding<int> m_CountImportantBinding;
        private ValueBinding<int> m_CountServiceBinding;
        private ValueBinding<int> m_CountUniqueBinding;
        private ValueBinding<int> m_CountSignatureBinding;
        private ValueBinding<bool> m_ImportantModalOpenBinding;
        private ValueBinding<string> m_ImportantListRawBinding;
        private ValueBinding<float> m_WidthLabelXBinding;
        private ValueBinding<float> m_WidthLabelYBinding;
        private ValueBinding<float> m_DepthLabelXBinding;
        private ValueBinding<float> m_DepthLabelYBinding;
        private ValueBinding<bool> m_FilterResidentialBinding;
        private ValueBinding<bool> m_FilterCommercialBinding;
        private ValueBinding<bool> m_FilterIndustrialBinding;
        private ValueBinding<bool> m_FilterOfficeBinding;
        private ValueBinding<bool> m_SelectionProtectedBinding;
        private ValueBinding<bool> m_HasRetainedSelectionBinding;
        private ValueBinding<bool> m_InterruptedReviewRequiredBinding;
        private ValueBinding<bool> m_UndoBusyBinding;
        private ValueBinding<bool> m_UndoCaptureAvailableBinding;
        private ValueBinding<bool> m_PartialUndoRequiredBinding;
        private ValueBinding<int> m_PartialUndoRevisionBinding;
        private ValueBinding<int> m_PartialUndoCapturedCountBinding;
        private ValueBinding<int> m_PartialUndoUncapturedCountBinding;
        private ValueBinding<string> m_PartialUndoReasonBinding;

        private ValueBinding<bool> m_ColorModalOpenBinding;
        private ValueBinding<string> m_ColorPaletteJsonBinding;
        private ValueBinding<string> m_ImpactReportRawBinding;
        private ValueBinding<string> m_RestoreNoticeBinding;
        private ValueBinding<int> m_SelectionHistoryCountBinding;
        private ValueBinding<int> m_InterruptedDeletionCountBinding;
        private ValueBinding<int> m_InterruptedUnitCountBinding;
        private ValueBinding<int> m_InterruptedLargestUnitBinding;
        private ValueBinding<bool> m_ReviewingInterruptedDeletionBinding;
        private ValueBinding<int> m_PolygonVertexLimitBinding;

        private void RegisterBindings()
        {
            AddBinding(m_ImpactReportRawBinding = new ValueBinding<string>(Group, "impactReportRaw", string.Empty));
            AddBinding(new TriggerBinding<bool>(Group, "setImpactReportOpen", OnSetImpactReportOpen));
            AddBinding(m_RestoreNoticeBinding = new ValueBinding<string>(Group, "restoreNotice", string.Empty));
            AddBinding(m_SelectionHistoryCountBinding = new ValueBinding<int>(Group, "selectionHistoryCount", 0));
            AddBinding(m_InterruptedDeletionCountBinding = new ValueBinding<int>(Group, "interruptedDeletionCount", 0));
            AddBinding(m_InterruptedUnitCountBinding = new ValueBinding<int>(Group, "interruptedUnitCount", 0));
            AddBinding(m_InterruptedLargestUnitBinding = new ValueBinding<int>(Group, "interruptedLargestUnit", 0));
            AddBinding(m_ReviewingInterruptedDeletionBinding = new ValueBinding<bool>(Group, "reviewingInterruptedDeletion", false));
            AddBinding(new TriggerBinding(Group, "reviewInterruptedDeletion", OnReviewInterruptedDeletion));
            AddBinding(new TriggerBinding(Group, "continueInterruptedDeletion", OnContinueInterruptedDeletion));
            AddBinding(new TriggerBinding(Group, "discardInterruptedDeletion", OnDiscardInterruptedDeletion));
            AddBinding(m_PolygonVertexLimitBinding = new ValueBinding<int>(Group, "polygonVertexLimit", 64));
            AddBinding(new TriggerBinding(Group, "restoreLastSelection", OnRestoreLastSelection));

            AddBinding(m_CanUseBinding = new ValueBinding<bool>(Group, "canUse", false));
            AddBinding(m_ActiveBinding = new ValueBinding<bool>(Group, "active", false));
            AddBinding(m_DraggingBinding = new ValueBinding<bool>(Group, "dragging", false));
            AddBinding(m_PendingBinding = new ValueBinding<bool>(Group, "pending", false));
            AddBinding(m_LivePreviewStatusBinding = new ValueBinding<int>(Group, "livePreviewStatus", 0));
            AddBinding(m_CountBinding = new ValueBinding<int>(Group, "count", 0));
            AddBinding(m_CascadeCountBinding = new ValueBinding<int>(Group, "cascadeCount", 0));
            AddBinding(m_ThresholdBinding = new ValueBinding<int>(Group, "threshold", 50));
            AddBinding(m_OverThresholdBinding = new ValueBinding<bool>(Group, "overThreshold", false));
            AddBinding(m_ModConflict = new ValueBinding<bool>(Group, "modConflict", false));
            AddBinding(m_FacilityHistory = new ValueBinding<bool>(Group, "facilityHistory", false));
            AddBinding(m_CoverageEstimate = new ValueBinding<string>(Group, "coverageEstimate", string.Empty));
            AddBinding(m_DeletionResult = new ValueBinding<string>(Group, "deletionResult", string.Empty));
            AddBinding(m_SelectionNoticeBinding = new ValueBinding<string>(Group, "selectionNotice", string.Empty));

            AddBinding(m_CountBuildingsBinding = new ValueBinding<int>(Group, "countBuildings", 0));
            AddBinding(m_CountTreesBinding = new ValueBinding<int>(Group, "countTrees", 0));
            AddBinding(m_CountPropsBinding = new ValueBinding<int>(Group, "countProps", 0));
            AddBinding(m_CountDecalsBinding = new ValueBinding<int>(Group, "countDecals", 0));
            AddBinding(m_CountMovingBinding = new ValueBinding<int>(Group, "countMoving", 0));
            AddBinding(m_CountNetworksBinding = new ValueBinding<int>(Group, "countNetworks", 0));
            AddBinding(m_CountAreasBinding = new ValueBinding<int>(Group, "countAreas", 0));

            AddBinding(m_FilterBuildingsBinding = new ValueBinding<bool>(Group, "filterBuildings", true));
            AddBinding(m_FilterTreesBinding = new ValueBinding<bool>(Group, "filterTrees", true));
            AddBinding(m_FilterPropsBinding = new ValueBinding<bool>(Group, "filterProps", true));
            AddBinding(m_FilterDecalsBinding = new ValueBinding<bool>(Group, "filterDecals", true));
            AddBinding(m_FilterMovingBinding = new ValueBinding<bool>(Group, "filterMoving", false));
            AddBinding(m_FilterNetworksBinding = new ValueBinding<bool>(Group, "filterNetworks", false));
            AddBinding(m_FilterNetRoadsBinding = new ValueBinding<bool>(Group, "filterNetRoads", true));
            AddBinding(m_FilterNetTracksBinding = new ValueBinding<bool>(Group, "filterNetTracks", true));
            AddBinding(m_FilterNetPipelinesBinding = new ValueBinding<bool>(Group, "filterNetPipelines", true));
            AddBinding(m_FilterNetPowerLinesBinding = new ValueBinding<bool>(Group, "filterNetPowerLines", true));
            AddBinding(m_FilterNetOtherBinding = new ValueBinding<bool>(Group, "filterNetOther", true));
            AddBinding(m_FilterAreasBinding = new ValueBinding<bool>(Group, "filterAreas", false));
            AddBinding(m_ActiveFilterPresetBinding = new ValueBinding<string>(Group, "activeFilterPreset", string.Empty));
            AddBinding(m_CustomPreset1SavedBinding = new ValueBinding<bool>(Group, "customPreset1Saved", false));
            AddBinding(m_CustomPreset2SavedBinding = new ValueBinding<bool>(Group, "customPreset2Saved", false));
            AddBinding(m_CustomPreset3SavedBinding = new ValueBinding<bool>(Group, "customPreset3Saved", false));
            AddBinding(m_PickSimilarArmedBinding = new ValueBinding<bool>(Group, "pickSimilarArmed", false));

            AddBinding(m_OptConfirmBinding = new ValueBinding<bool>(Group, "optConfirm", true));
            AddBinding(m_OptSkipReviewBinding = new ValueBinding<bool>(Group, "optSkipReview", false));
            AddBinding(m_OptPanelGlowBinding = new ValueBinding<bool>(Group, "optPanelGlow", false));
            AddBinding(m_WhiteGlassBinding = new ValueBinding<bool>(Group, "whiteGlass", Mod.Settings?.UseWhiteGlass ?? true));
            AddBinding(m_GameStyleBinding = new ValueBinding<bool>(Group, "gameStyle", Mod.Settings?.UseGameStyleUi ?? false));
            AddBinding(m_OptCameraAlignBinding = new ValueBinding<bool>(Group, "optCameraAlign", true));
            AddBinding(m_OptProtectOutsideBinding = new ValueBinding<bool>(Group, "optProtectOutside", true));
            AddBinding(m_UndergroundBinding = new ValueBinding<bool>(Group, "underground", false));
            AddBinding(m_CompatTierBinding = new ValueBinding<string>(Group, "compatTier", "unavailable"));
            AddBinding(m_CompatCanSubmitBinding = new ValueBinding<bool>(Group, "compatCanSubmit", false));
            AddBinding(m_ImpactCalculatingBinding = new ValueBinding<bool>(Group, "impactCalculating", false));

            AddBinding(m_BoxWidthCellsBinding = new ValueBinding<int>(Group, "boxWidthCells", 0));
            AddBinding(m_BoxDepthCellsBinding = new ValueBinding<int>(Group, "boxDepthCells", 0));
            AddBinding(m_BoxWidthMetersBinding = new ValueBinding<int>(Group, "boxWidthMeters", 0));
            AddBinding(m_BoxDepthMetersBinding = new ValueBinding<int>(Group, "boxDepthMeters", 0));
            AddBinding(m_ShapeModeBinding = new ValueBinding<int>(Group, "shapeMode", 0));
            AddBinding(m_ShapeAreaSqMetersBinding = new ValueBinding<int>(Group, "shapeAreaSqMeters", 0));
            AddBinding(m_ShapePerimeterMetersBinding = new ValueBinding<int>(Group, "shapePerimeterMeters", 0));
            AddBinding(m_ShapeVertexCountBinding = new ValueBinding<int>(Group, "shapeVertexCount", 0));
            AddBinding(m_ShapeEquivalentCellsBinding = new ValueBinding<int>(Group, "shapeEquivalentCells", 0));
            AddBinding(m_ShapeOriginalVertexCountBinding = new ValueBinding<int>(Group, "shapeOriginalVertexCount", 0));
            AddBinding(m_ShapeSimplifiedBinding = new ValueBinding<bool>(Group, "shapeSimplified", false));
            AddBinding(m_SelectionModeBinding = new ValueBinding<int>(Group, "selectionMode", 0));
            AddBinding(m_RoadFacilityModeBinding = new ValueBinding<int>(Group, "roadFacilityMode", 0));
            AddBinding(m_RoadFacilitiesBusyBinding = new ValueBinding<bool>(Group, "roadFacilitiesBusy", false));
            AddBinding(m_PolygonVertexCountBinding = new ValueBinding<int>(Group, "polygonVertexCount", 0));
            AddBinding(m_PolygonSnapActiveBinding = new ValueBinding<bool>(Group, "polygonSnapActive", false));
            AddBinding(m_PolygonVertexLimitReachedBinding = new ValueBinding<bool>(Group, "polygonVertexLimitReached", false));
            AddBinding(m_FreehandDrawingBinding = new ValueBinding<bool>(Group, "freehandDrawing", false));
            AddBinding(m_BrushDrawingBinding = new ValueBinding<bool>(Group, "brushDrawing", false));
            AddBinding(m_BrushShapeBinding = new ValueBinding<int>(Group, "brushShape", (int)BrushKind.Circle));
            AddBinding(m_BrushSizeBinding = new ValueBinding<int>(Group, "brushSize", BrushSettings.DefaultSize));
            AddBinding(m_ShapeInvalidBinding = new ValueBinding<bool>(Group, "shapeInvalid", false));
            AddBinding(m_CountResidentialBinding = new ValueBinding<int>(Group, "countResidential", 0));
            AddBinding(m_CountCommercialBinding = new ValueBinding<int>(Group, "countCommercial", 0));
            AddBinding(m_CountIndustrialBinding = new ValueBinding<int>(Group, "countIndustrial", 0));
            AddBinding(m_CountOfficeBinding = new ValueBinding<int>(Group, "countOffice", 0));
            AddBinding(m_CountImportantBinding = new ValueBinding<int>(Group, "countImportant", 0));
            AddBinding(m_CountServiceBinding = new ValueBinding<int>(Group, "countService", 0));
            AddBinding(m_CountUniqueBinding = new ValueBinding<int>(Group, "countUnique", 0));
            AddBinding(m_CountSignatureBinding = new ValueBinding<int>(Group, "countSignature", 0));
            AddBinding(m_ImportantModalOpenBinding = new ValueBinding<bool>(Group, "importantModalOpen", false));
            AddBinding(m_ImportantListRawBinding = new ValueBinding<string>(Group, "importantListRaw", string.Empty));
            AddBinding(m_WidthLabelXBinding = new ValueBinding<float>(Group, "widthLabelX", 0.5f));
            AddBinding(m_WidthLabelYBinding = new ValueBinding<float>(Group, "widthLabelY", 0.5f));
            AddBinding(m_DepthLabelXBinding = new ValueBinding<float>(Group, "depthLabelX", 0.5f));
            AddBinding(m_DepthLabelYBinding = new ValueBinding<float>(Group, "depthLabelY", 0.5f));
            AddBinding(m_FilterResidentialBinding = new ValueBinding<bool>(Group, "filterResidential", true));
            AddBinding(m_FilterCommercialBinding = new ValueBinding<bool>(Group, "filterCommercial", true));
            AddBinding(m_FilterIndustrialBinding = new ValueBinding<bool>(Group, "filterIndustrial", true));
            AddBinding(m_FilterOfficeBinding = new ValueBinding<bool>(Group, "filterOffice", true));
            AddBinding(m_SelectionProtectedBinding = new ValueBinding<bool>(Group, "selectionProtected", false));
            AddBinding(m_HasRetainedSelectionBinding = new ValueBinding<bool>(Group, "hasRetainedSelection", false));
            AddBinding(m_InterruptedReviewRequiredBinding = new ValueBinding<bool>(Group, "interruptedReviewRequired", false));
            AddBinding(m_UndoBusyBinding = new ValueBinding<bool>(Group, "undoBusy", false));
            AddBinding(m_UndoCaptureAvailableBinding = new ValueBinding<bool>(Group, "undoCaptureAvailable", false));
            AddBinding(m_PartialUndoRequiredBinding = new ValueBinding<bool>(Group, "partialUndoRequired", false));
            AddBinding(m_PartialUndoRevisionBinding = new ValueBinding<int>(Group, "partialUndoRevision", -1));
            AddBinding(m_PartialUndoCapturedCountBinding = new ValueBinding<int>(Group, "partialUndoCapturedCount", 0));
            AddBinding(m_PartialUndoUncapturedCountBinding = new ValueBinding<int>(Group, "partialUndoUncapturedCount", 0));
            AddBinding(m_PartialUndoReasonBinding = new ValueBinding<string>(Group, "partialUndoReason", string.Empty));

            AddBinding(m_ColorModalOpenBinding = new ValueBinding<bool>(Group, "colorModalOpen", false));
            AddBinding(m_ColorPaletteJsonBinding = new ValueBinding<string>(Group, "colorPaletteJson", BuildCurrentColorPaletteJson()));
            m_LastPushedColorRevision = Mod.Settings != null ? Mod.Settings.GetColorRevision() : int.MinValue;

            AddBinding(new TriggerBinding(Group, "toggle", OnToggle));
            AddBinding(new TriggerBinding(Group, "switchFromBulldoze", OnSwitchFromBulldoze));
            AddBinding(new TriggerBinding(Group, "toggleUnderground", OnToggleUnderground));
            AddBinding(new TriggerBinding<int>(Group, "setSelectionMode", OnSetSelectionMode));
            AddBinding(new TriggerBinding<int>(Group, "setBrushShape", OnSetBrushShape));
            AddBinding(new TriggerBinding<int>(Group, "adjustBrushSize", OnAdjustBrushSize));
            AddBinding(new TriggerBinding<int>(Group, "toggleRoadFacilityMode", OnToggleRoadFacilityMode));
            AddBinding(new TriggerBinding(Group, "cycleSelectionMode", OnCycleSelectionMode));
            AddBinding(new TriggerBinding(Group, "confirm", OnConfirm));
            AddBinding(new TriggerBinding(Group, "confirmSkipReview", OnConfirmSkipReview));
            AddBinding(new TriggerBinding<int>(Group, "confirmPartialUndo", OnConfirmPartialUndo));
            AddBinding(new TriggerBinding(Group, "clear", OnClear));
            AddBinding(new TriggerBinding(Group, "exit", OnExit));
            AddBinding(new TriggerBinding(Group, "confirmImportant", OnConfirmImportant));
            AddBinding(new TriggerBinding(Group, "excludeImportant", OnExcludeImportant));
            AddBinding(new TriggerBinding(Group, "cancelImportantModal", OnCancelImportantModal));
            AddBinding(new TriggerBinding<bool>(Group, "setAllFilters", OnSetAllFilters));
            AddBinding(new TriggerBinding(Group, "clearAllFilters", OnClearAllFilters));
            AddBinding(new TriggerBinding<string>(Group, "applyFilterPreset", OnApplyFilterPreset));
            AddBinding(new TriggerBinding<int>(Group, "saveCustomPreset", OnSaveCustomPreset));
            AddBinding(new TriggerBinding<int>(Group, "clearCustomPreset", OnClearCustomPreset));
            AddBinding(new TriggerBinding(Group, "togglePickSimilar", OnTogglePickSimilar));
            AddBinding(new TriggerBinding<string, bool>(Group, "setOption", OnSetOption));
            AddBinding(new TriggerBinding<bool>(Group, "setGameStyle", enabled => SetInterfaceStyle(enabled, false)));
            AddBinding(new TriggerBinding(Group, "setWhiteGlass", () => SetInterfaceStyle(false, true)));
            AddBinding(new TriggerBinding<bool>(Group, "setColorModalOpen", OnSetColorModalOpen));
            AddBinding(new TriggerBinding<string, string>(Group, "setColor", OnSetColor));
            AddBinding(new TriggerBinding<string, float>(Group, "setAlpha", OnSetAlpha));
            AddBinding(new TriggerBinding(Group, "resetColors", OnResetColors));
            AddBinding(new TriggerBinding<string>(Group, "applyColorPreset", OnApplyColorPreset));
            AddBinding(new TriggerBinding<string>(Group, "soloFilter", OnSoloFilter));
        }

        private void SyncBindings()
        {
            bool canUse = CanUseTool();
            bool active = canUse && m_Tool != null && m_Tool.IsToolActive;
            bool bulldozeActive = canUse && m_Tool != null && m_Tool.IsBulldozeActive;
            bool dragging = active && m_Tool.IsDragging;
            bool drawingOrDrafting = active && m_Tool.IsDrawingOrDraftingShape;
            bool pending = active && m_Tool.HasPending;

            ShapeMetricsSnapshot metrics = (active && m_Tool != null)
                ? m_Tool.ActiveShape.GetMetricsSnapshot()
                : default(ShapeMetricsSnapshot);
            bool showShapeSize = (drawingOrDrafting || pending) && metrics.IsUsable;

            bool forceExactDimensions = !dragging && !drawingOrDrafting;

            int newWidthMeters = showShapeSize ? metrics.WidthMeters : 0;
            int newDepthMeters = showShapeSize ? metrics.DepthMeters : 0;
            if (forceExactDimensions || m_LastBoxWidthMeters < 0 || (newWidthMeters == 0 != (m_LastBoxWidthMeters == 0)) ||
                System.Math.Abs(newWidthMeters - m_LastBoxWidthMeters) >= (int)MarqueeShapeXZ.CellSizeMeters)
            {
                m_LastBoxWidthMeters = newWidthMeters;
                m_BoxWidthMetersBinding.Update(newWidthMeters);
                m_BoxWidthCellsBinding.Update(showShapeSize ? metrics.WidthCells : 0);
            }
            if (forceExactDimensions || m_LastBoxDepthMeters < 0 || (newDepthMeters == 0 != (m_LastBoxDepthMeters == 0)) ||
                System.Math.Abs(newDepthMeters - m_LastBoxDepthMeters) >= (int)MarqueeShapeXZ.CellSizeMeters)
            {
                m_LastBoxDepthMeters = newDepthMeters;
                m_BoxDepthMetersBinding.Update(newDepthMeters);
                m_BoxDepthCellsBinding.Update(showShapeSize ? metrics.DepthCells : 0);
            }

            m_ShapeModeBinding.Update(showShapeSize ? (int)metrics.Mode : 0);
            m_ShapeAreaSqMetersBinding.Update(showShapeSize ? metrics.AreaSqMeters : 0);
            m_ShapePerimeterMetersBinding.Update(showShapeSize ? metrics.PerimeterMeters : 0);
            m_ShapeVertexCountBinding.Update(showShapeSize ? metrics.VertexCount : 0);
            m_ShapeEquivalentCellsBinding.Update(showShapeSize ? metrics.EquivalentCells : 0);
            m_ShapeOriginalVertexCountBinding.Update(showShapeSize ? metrics.OriginalVertexCount : 0);
            m_ShapeSimplifiedBinding.Update(showShapeSize && metrics.WasVertexLimitApplied);
            int selectionMode = (canUse && Mod.Settings != null) ? (int)Mod.Settings.GetSelectionMode() : 0;
            int polygonVertexCount = active ? m_Tool.PolygonDraftVertexCount : 0;
            bool polygonSnapActive = active && m_Tool.IsPolygonSnapActive;
            bool polygonVertexLimitReached = active && m_Tool.IsPolygonVertexLimitReached;
            bool freehandDrawing = active && m_Tool.IsFreehandDrawing;
            bool brushDrawing = active && m_Tool.IsBrushDrawing;
            bool shapeInvalid = active && m_Tool.LastClosedShapeInvalid;
            m_SelectionModeBinding.Update(selectionMode);
            m_RoadFacilityModeBinding.Update(active ? (int)m_Tool.FacilityMode : 0);
            m_RoadFacilitiesBusyBinding.Update(active && m_Tool.RoadFacilitiesBusy);
            m_PolygonVertexCountBinding.Update(polygonVertexCount);
            m_PolygonSnapActiveBinding.Update(polygonSnapActive);
            m_PolygonVertexLimitReachedBinding.Update(polygonVertexLimitReached);
            m_FreehandDrawingBinding.Update(freehandDrawing);
            m_BrushDrawingBinding.Update(brushDrawing);
            m_BrushShapeBinding.Update((int)BrushSettings.GetKind(Mod.Settings?.BrushShape ?? 0));
            m_BrushSizeBinding.Update(BrushSettings.GetSize(Mod.Settings?.BrushSize ?? 0));
            m_ShapeInvalidBinding.Update(shapeInvalid);

            Unity.Mathematics.float2 wPos = showShapeSize ? m_Tool.WidthLabelViewportPos : new Unity.Mathematics.float2(0.5f, 0.5f);
            Unity.Mathematics.float2 dPos = showShapeSize ? m_Tool.DepthLabelViewportPos : new Unity.Mathematics.float2(0.5f, 0.5f);
            float screenW = UnityEngine.Screen.width > 0 ? UnityEngine.Screen.width : 1920f;
            float screenH = UnityEngine.Screen.height > 0 ? UnityEngine.Screen.height : 1080f;
            float deadzoneX = 1.5f / screenW;
            float deadzoneY = 1.5f / screenH;

            if (forceExactDimensions || m_LastWidthLabelX < -900f || !showShapeSize ||
                System.Math.Abs(wPos.x - m_LastWidthLabelX) > deadzoneX ||
                System.Math.Abs(wPos.y - m_LastWidthLabelY) > deadzoneY)
            {
                m_LastWidthLabelX = wPos.x;
                m_LastWidthLabelY = wPos.y;
                m_WidthLabelXBinding.Update(wPos.x);
                m_WidthLabelYBinding.Update(wPos.y);
            }

            if (forceExactDimensions || m_LastDepthLabelX < -900f || !showShapeSize ||
                System.Math.Abs(dPos.x - m_LastDepthLabelX) > deadzoneX ||
                System.Math.Abs(dPos.y - m_LastDepthLabelY) > deadzoneY)
            {
                m_LastDepthLabelX = dPos.x;
                m_LastDepthLabelY = dPos.y;
                m_DepthLabelXBinding.Update(dPos.x);
                m_DepthLabelYBinding.Update(dPos.y);
            }

            SelectionResult res = active ? m_Tool.CurrentResult : null;
            int count = res != null ? res.Count : 0;
            int cascade = res != null ? res.CascadeTotalCount : 0;
            SelectionBreakdown bd = res != null ? res.Breakdown : default(SelectionBreakdown);

            int threshold = Mod.Settings != null ? Mod.Settings.LargeSelectionThreshold : 50;
            int effectiveCount = System.Math.Max(count, cascade);
            bool overThreshold = ConfirmationPolicy.NeedsLargeSelectionWarning(effectiveCount, threshold);

            m_CanUseBinding.Update(canUse);
            m_ActiveBinding.Update(active);
            m_DraggingBinding.Update(dragging);
            m_PendingBinding.Update(pending);
            m_LivePreviewStatusBinding.Update(active ? m_Tool.LivePreviewStatus : 0);
            m_CountBinding.Update(count);
            m_CascadeCountBinding.Update(cascade);
            m_ThresholdBinding.Update(threshold);
            m_OverThresholdBinding.Update(overThreshold);
            m_SelectionNoticeBinding.Update(active && !dragging ? (m_Tool.SelectionNotice ?? string.Empty) : string.Empty);

            m_CountResidentialBinding.Update(bd.Residential);
            m_CountCommercialBinding.Update(bd.Commercial);
            m_CountIndustrialBinding.Update(bd.Industrial);
            m_CountOfficeBinding.Update(bd.Office);
            m_CountBuildingsBinding.Update(bd.OtherBuildings);
            m_CountTreesBinding.Update(bd.Trees);
            m_CountPropsBinding.Update(bd.Props);
            m_CountDecalsBinding.Update(bd.Decals);
            m_CountMovingBinding.Update(bd.Moving);
            m_CountNetworksBinding.Update(bd.Networks);
            m_CountAreasBinding.Update(bd.Areas);

            m_CountImportantBinding.Update(bd.ImportantBuildings);
            m_CountServiceBinding.Update(bd.ServiceBuildings);
            m_CountUniqueBinding.Update(bd.UniqueBuildings);
            m_CountSignatureBinding.Update(bd.SignatureBuildings);

            m_ImportantModalOpenBinding.Update(active && m_Tool != null && m_Tool.ImportantModalOpen);
            m_ImportantListRawBinding.Update((active && m_Tool != null) ? m_Tool.ImportantListRaw : string.Empty);

            bool underground = m_Tool != null && m_Tool.EffectiveUnderground;
            bool colorModalOpen = canUse && m_Tool != null && m_Tool.ColorModalOpen;
            bool pickSimilarArmed = active && m_Tool.PickSimilarArmed;

            if (Mod.Settings != null)
            {
                m_FilterBuildingsBinding.Update(Mod.Settings.DeleteBuildings);
                m_FilterTreesBinding.Update(Mod.Settings.DeleteTrees);
                m_FilterPropsBinding.Update(Mod.Settings.DeleteProps);
                m_FilterDecalsBinding.Update(Mod.Settings.DeleteDecals);
                m_FilterMovingBinding.Update(Mod.Settings.DeleteMoving);
                m_FilterNetworksBinding.Update(Mod.Settings.DeleteNetworks);
                m_FilterNetRoadsBinding.Update(Mod.Settings.DeleteNetRoads);
                m_FilterNetTracksBinding.Update(Mod.Settings.DeleteNetTracks);
                m_FilterNetPipelinesBinding.Update(Mod.Settings.DeleteNetPipelines);
                m_FilterNetPowerLinesBinding.Update(Mod.Settings.DeleteNetPowerLines);
                m_FilterNetOtherBinding.Update(Mod.Settings.DeleteNetOther);
                m_FilterAreasBinding.Update(Mod.Settings.DeleteAreas);
                m_FilterResidentialBinding.Update(Mod.Settings.DeleteResidential);
                m_FilterCommercialBinding.Update(Mod.Settings.DeleteCommercial);
                m_FilterIndustrialBinding.Update(Mod.Settings.DeleteIndustrial);
                m_FilterOfficeBinding.Update(Mod.Settings.DeleteOffice);
                m_OptConfirmBinding.Update(Mod.Settings.ConfirmBeforeDelete);
                m_OptSkipReviewBinding.Update(Mod.Settings.SkipBatchRevalidation);
                m_OptPanelGlowBinding.Update(Mod.Settings.EnablePanelGlow);
                m_GameStyleBinding.Update(Mod.Settings.UseGameStyleUi);
                m_WhiteGlassBinding.Update(Mod.Settings.UseWhiteGlass);
                m_OptCameraAlignBinding.Update(Mod.Settings.CameraAlignedMarquee);
                m_OptProtectOutsideBinding.Update(Mod.Settings.ProtectOutsideConnections);

                m_ActiveFilterPresetBinding.Update(ResolveActivePresetId(Mod.Settings, underground));
                m_CustomPreset1SavedBinding.Update(Mod.Settings.TryGetCustomFilterPreset(1, out _));
                m_CustomPreset2SavedBinding.Update(Mod.Settings.TryGetCustomFilterPreset(2, out _));
                m_CustomPreset3SavedBinding.Update(Mod.Settings.TryGetCustomFilterPreset(3, out _));
            }

            m_UndergroundBinding.Update(underground);
            var submitTier = Compatibility.GetTier(CompatibilityGroup.DeletionSubmit);
            string tierStr = submitTier == CompatibilityTier.Verified ? "verified" : (submitTier == CompatibilityTier.PreviewOnly ? "preview_only" : "unavailable");
            m_CompatTierBinding.Update(tierStr);
            m_CompatCanSubmitBinding.Update(canUse && BulkDeleteToolSystem.CanSubmitDeletionNow);
            SyncDeletionControls(canUse, active, canUse && m_Tool != null && m_Tool.HasActiveUndo);
            bool isCalculating = active && !dragging && !pending && m_Tool != null && m_Tool.IsDrawingOrDraftingShape;
            m_ImpactCalculatingBinding.Update(isCalculating);
            m_ColorModalOpenBinding?.Update(colorModalOpen);
            m_PickSimilarArmedBinding.Update(pickSimilarArmed);

            UpdateImpactReport(pending);
            m_SelectionHistoryCountBinding.Update(active && m_Tool != null ? m_Tool.SelectionHistoryCount : 0);
            m_LastInterruptedDeletionCount = active ? m_Tool.InterruptedDeletionCount : 0;
            m_LastInterruptedUnitCount = active && m_Tool != null ? m_Tool.InterruptedDeletionUnitCount : 0;
            m_LastInterruptedLargestUnit = active && m_Tool != null ? m_Tool.InterruptedDeletionLargestUnit : 0;
            m_LastReviewingInterruptedDeletion = active && m_Tool.IsReviewingInterruptedDeletion;
            m_InterruptedDeletionCountBinding.Update(m_LastInterruptedDeletionCount);
            m_InterruptedUnitCountBinding.Update(m_LastInterruptedUnitCount);
            m_InterruptedLargestUnitBinding.Update(m_LastInterruptedLargestUnit);
            m_ReviewingInterruptedDeletionBinding.Update(m_LastReviewingInterruptedDeletion);
            m_PolygonVertexLimitBinding.Update(Mod.Settings != null ? System.Math.Min(128, System.Math.Max(16, Mod.Settings.MaxPolygonVertices)) : 64);

            m_LastResultRevision = active && m_Tool != null ? m_Tool.ResultRevision : 0;
            m_LastShapeRevision = active && m_Tool != null ? m_Tool.ShapeRevision : 0;

            m_LastDragging = dragging;
            m_LastDrawingOrDrafting = drawingOrDrafting;
            m_LastPending = pending;
            m_LastNotice = active && !dragging ? (m_Tool.SelectionNotice ?? string.Empty) : string.Empty;
            m_LastImportantModalOpen = active && m_Tool != null && m_Tool.ImportantModalOpen;
            m_LastSelectionHistoryCount = active && m_Tool != null ? m_Tool.SelectionHistoryCount : 0;

            m_LastCanUse = canUse;
            m_LastActive = active;
            m_LastBulldozeActive = bulldozeActive;
            m_LastUnderground = underground;
            m_LastColorModalOpen = colorModalOpen;
            m_LastSelectionMode = selectionMode;
            m_LastPolygonVertexCount = polygonVertexCount;
            m_LastPolygonSnapActive = polygonSnapActive;
            m_LastPolygonVertexLimitReached = polygonVertexLimitReached;
            m_LastFreehandDrawing = freehandDrawing;
            m_LastBrushDrawing = brushDrawing;
            m_LastShapeInvalid = shapeInvalid;
            m_LastPickSimilarArmed = pickSimilarArmed;
            m_Dirty = false;
        }

        private void SyncDeletionControls(bool canUse, bool active, bool undoBusy)
        {
            m_SelectionProtectedBinding.Update(active && m_Tool.SelectionProtected);
            m_HasRetainedSelectionBinding.Update(active && m_Tool.HasRetainedSelection);
            m_InterruptedReviewRequiredBinding.Update(active && m_Tool.InterruptedReviewRequired);
            m_ModConflict.Update(active && LoadedMods.HasConflict);
            m_FacilityHistory.Update(active && m_Tool.FacilityRecording);
            m_CoverageEstimate.Update(active && m_Tool.HasPending ? m_Tool.CoverageEstimate : string.Empty);
            m_DeletionResult.Update(active ? m_Tool.DeletionResult : string.Empty);
            m_UndoBusyBinding.Update(undoBusy);
            m_UndoCaptureAvailableBinding.Update(canUse && m_Tool != null && m_Tool.UndoCaptureAvailable);

            bool partialUndoRequired = active && m_Tool.PartialUndoRequired;
            m_PartialUndoRevisionBinding.Update(partialUndoRequired ? m_Tool.PartialUndoRevision : -1);
            m_PartialUndoCapturedCountBinding.Update(partialUndoRequired ? m_Tool.PartialUndoCapturedCount : 0);
            m_PartialUndoUncapturedCountBinding.Update(partialUndoRequired ? m_Tool.PartialUndoUncapturedCount : 0);
            m_PartialUndoReasonBinding.Update(partialUndoRequired ? (m_Tool.PartialUndoReason ?? string.Empty) : string.Empty);
            m_PartialUndoRequiredBinding.Update(partialUndoRequired);
        }
    }
}
