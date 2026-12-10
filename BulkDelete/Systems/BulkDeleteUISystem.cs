using System;
using System.Collections.Generic;
using Game;
using Game.Input;
using Game.SceneFlow;
using Game.UI;

namespace BulkDelete
{
    public sealed partial class BulkDeleteUISystem : UISystemBase
    {
        private const string Group = "bulkdelete";

        private struct OptionHotkeyEntry
        {
            public ProxyAction Action;
            public string Key;
            public Func<Settings, bool> Getter;
        }

        private BulkDeleteToolSystem m_Tool;
        private ProxyAction m_ToggleAction;
        private ProxyAction m_SwitchModeAction;
        private ProxyAction m_CycleSelectionModeAction;
        private ProxyAction m_ToggleUndergroundAction;
        private ProxyAction m_SelectAllFiltersAction;
        private ProxyAction m_ResetDefaultFiltersAction;
        private ProxyAction m_ClearAllFiltersAction;
        private ProxyAction m_PickSimilarAction;
        private readonly List<OptionHotkeyEntry> m_OptionHotkeys = new List<OptionHotkeyEntry>(14);
        private Settings m_SubscribedSettings;
        private bool m_Dirty = true;
        private bool m_LastCanUse;
        private bool m_LastActive;
        private bool m_LastBulldozeActive;
        private bool m_LastUnderground;
        private bool m_LastColorModalOpen;
        private int m_LastSelectionMode;
        private int m_LastPolygonVertexCount;
        private bool m_LastPolygonSnapActive;
        private bool m_LastPolygonVertexLimitReached;
        private bool m_LastFreehandDrawing;
        private bool m_LastBrushDrawing;
        private bool m_LastShapeInvalid;
        private bool m_LastPickSimilarArmed;
        private bool m_ColorPaletteDirty;
        private int m_LastPushedColorRevision = int.MinValue;

        private float m_LastWidthLabelX = -999f;
        private float m_LastWidthLabelY = -999f;
        private float m_LastDepthLabelX = -999f;
        private float m_LastDepthLabelY = -999f;
        private int m_LastBoxWidthMeters = -1;
        private int m_LastBoxDepthMeters = -1;
        private bool m_LastDragging;
        private bool m_LastPending;
        private bool m_LastDrawingOrDrafting;
        private string m_LastNotice = string.Empty;
        private bool m_LastImportantModalOpen;
        private int m_LastSelectionHistoryCount = -1;
        private int m_LastInterruptedDeletionCount;
        private int m_LastInterruptedUnitCount;
        private int m_LastInterruptedLargestUnit;
        private bool m_LastReviewingInterruptedDeletion;
        private int m_LastResultRevision = -1;
        private int m_LastShapeRevision = -1;

        private ProxyAction m_RestoreSelectionHistoryAction;
        private bool m_ImpactReportOpen;
        private float m_RestoreNoticeUntil;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Tool = World.GetOrCreateSystemManaged<BulkDeleteToolSystem>();
            RegisterBindings();
            EnsureSettingsSubscription();
            CacheHotkeyActions();
            SyncBindings();
        }

        private void CacheHotkeyActions()
        {
            Settings s = Mod.Settings;
            if (s == null)
            {
                return;
            }

            m_ToggleAction = s.GetAction(Settings.ToggleActionName);
            m_SwitchModeAction = s.GetAction(Settings.SwitchModeActionName);
            m_CycleSelectionModeAction = s.GetAction(Settings.CycleSelectionModeActionName);
            m_ToggleUndergroundAction = s.GetAction(Settings.ToggleUndergroundActionName);
            m_SelectAllFiltersAction = s.GetAction(Settings.SelectAllFiltersActionName);
            m_ResetDefaultFiltersAction = s.GetAction(Settings.ResetDefaultFiltersActionName);
            m_ClearAllFiltersAction = s.GetAction(Settings.ClearAllFiltersActionName);
            m_PickSimilarAction = s.GetAction(Settings.PickSimilarActionName);
            m_RestoreSelectionHistoryAction = s.GetAction(Settings.RestoreSelectionHistoryActionName);

            m_OptionHotkeys.Clear();
            AddOptionHotkey(s, Settings.ToggleCameraAlignActionName, "cameraAlign", x => x.CameraAlignedMarquee);
            AddOptionHotkey(s, Settings.ToggleConfirmModeActionName, "confirm", x => x.ConfirmBeforeDelete);
            AddOptionHotkey(s, Settings.ToggleProtectOutsideActionName, "protectOutside", x => x.ProtectOutsideConnections);
            AddOptionHotkey(s, Settings.FilterBuildingsActionName, "buildings", x => x.DeleteBuildings);
            AddOptionHotkey(s, Settings.FilterResidentialActionName, "residential", x => x.DeleteResidential);
            AddOptionHotkey(s, Settings.FilterCommercialActionName, "commercial", x => x.DeleteCommercial);
            AddOptionHotkey(s, Settings.FilterIndustrialActionName, "industrial", x => x.DeleteIndustrial);
            AddOptionHotkey(s, Settings.FilterOfficeActionName, "office", x => x.DeleteOffice);
            AddOptionHotkey(s, Settings.FilterTreesActionName, "trees", x => x.DeleteTrees);
            AddOptionHotkey(s, Settings.FilterPropsActionName, "props", x => x.DeleteProps);
            AddOptionHotkey(s, Settings.FilterDecalsActionName, "decals", x => x.DeleteDecals);
            AddOptionHotkey(s, Settings.FilterMovingActionName, "moving", x => x.DeleteMoving);
            AddOptionHotkey(s, Settings.FilterNetworksActionName, "networks", x => x.DeleteNetworks);
            AddOptionHotkey(s, Settings.FilterAreasActionName, "areas", x => x.DeleteAreas);
        }

        private void AddOptionHotkey(Settings settings, string actionName, string key, Func<Settings, bool> getter)
        {
            ProxyAction action = settings.GetAction(actionName);
            if (action != null)
            {
                m_OptionHotkeys.Add(new OptionHotkeyEntry { Action = action, Key = key, Getter = getter });
            }
        }

        protected override void OnDestroy()
        {
            FlushPendingColorSave();
            if (m_SubscribedSettings != null)
            {
                m_SubscribedSettings.OnChanged -= OnSettingsChanged;
                m_SubscribedSettings = null;
            }
            base.OnDestroy();
        }

        private void EnsureSettingsSubscription()
        {
            Settings current = Mod.Settings;
            if (current == m_SubscribedSettings)
            {
                return;
            }

            if (m_SubscribedSettings != null)
            {
                m_SubscribedSettings.OnChanged -= OnSettingsChanged;
            }

            m_SubscribedSettings = current;
            if (m_SubscribedSettings != null)
            {
                m_SubscribedSettings.OnChanged += OnSettingsChanged;
                m_Dirty = true;
            }
        }

        private void OnSettingsChanged()
        {
            m_Dirty = true;
            m_ColorPaletteDirty = true;
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            EnsureSettingsSubscription();

            Mod.ColorSaveCoordinator.Tick(UnityEngine.Time.unscaledDeltaTime);

            bool canUse = CanUseTool();
            if (!canUse)
            {
                if (m_Tool != null && m_Tool.ColorModalOpen)
                {
                    m_Tool.SetColorModalOpen(false);
                    m_Dirty = true;
                }
            }
            if (m_ColorPaletteDirty)
            {
                SyncColorPaletteBinding(force: false);
            }

            bool allowInput = canUse &&
                              InputManager.instance != null &&
                              MarqueePointerLogic.IsInputAllowed(
                                  UnityEngine.Application.isFocused,
                                  InputManager.instance.hasInputFieldFocus);
            bool escapePressedThisFrame = UnityEngine.InputSystem.Keyboard.current != null &&
                                          UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame;
            if (m_Tool != null && MarqueePointerLogic.TryConsumeUiColorModalEscape(
                    m_Tool.EscapeGate,
                    UnityEngine.Time.frameCount,
                    canUse: canUse,
                    colorModalOpen: m_Tool.ColorModalOpen,
                    importantModalOpen: m_Tool.ImportantModalOpen,
                    allowInput: allowInput,
                    escapePressedThisFrame: escapePressedThisFrame))
            {
                m_Tool.CloseColorModalFromUi();
                m_Dirty = true;
            }
            bool colorModalOpen = canUse && m_Tool != null && m_Tool.ColorModalOpen;
            if (m_ToggleAction != null)
            {
                bool canToggleTool = allowInput && !colorModalOpen;
                m_ToggleAction.shouldBeEnabled = canToggleTool;
                if (canToggleTool && m_ToggleAction.WasPressedThisFrame() && m_Tool != null)
                {
                    m_Tool.ToggleTool();
                    m_Dirty = true;
                }
            }

            bool active = canUse && m_Tool != null && m_Tool.IsToolActive;
            bool bulldozeActive = canUse && m_Tool != null && m_Tool.IsBulldozeActive;
            bool pointerBusy = active && m_Tool.IsPointerBusy;
            bool mouseButtonBusy = active && m_Tool.IsMouseButtonBusy;
            bool underground = m_Tool != null && m_Tool.EffectiveUnderground;
            int selectionMode = (canUse && Mod.Settings != null) ? (int)Mod.Settings.GetSelectionMode() : 0;
            int polygonVertexCount = active ? m_Tool.PolygonDraftVertexCount : 0;
            bool polygonSnapActive = active && m_Tool.IsPolygonSnapActive;
            bool polygonVertexLimitReached = active && m_Tool.IsPolygonVertexLimitReached;
            bool freehandDrawing = active && m_Tool.IsFreehandDrawing;
            bool brushDrawing = active && m_Tool.IsBrushDrawing;
            bool shapeInvalid = active && m_Tool.LastClosedShapeInvalid;
            bool pickSimilarArmed = active && m_Tool.PickSimilarArmed;
            colorModalOpen = canUse && m_Tool != null && m_Tool.ColorModalOpen;
            bool undoBusy = canUse && m_Tool != null && m_Tool.HasActiveUndo;
            SyncDeletionControls(canUse, active, undoBusy);

            // Skip selection metrics and panel hotkeys while both tools are inactive.
            bool isIdleUnchanged = !m_Dirty &&
                                   canUse == m_LastCanUse &&
                                   !active && !m_LastActive &&
                                   !bulldozeActive && !m_LastBulldozeActive &&
                                   !colorModalOpen && !m_LastColorModalOpen &&
                                   m_RestoreNoticeUntil <= 0f;
            if (isIdleUnchanged)
            {
                return;
            }

            bool canCycleSelectionMode = m_Tool != null && MarqueePointerLogic.CanCycleSelectionMode(
                allowInput: allowInput,
                toolOrBulldozeActive: active || bulldozeActive,
                mouseButtonBusy: mouseButtonBusy,
                colorModalOpen: colorModalOpen,
                importantModalOpen: m_Tool.ImportantModalOpen,
                hasActiveUndo: undoBusy);
            SetActionEnabled(m_CycleSelectionModeAction, canCycleSelectionMode);
            if (canCycleSelectionMode && m_CycleSelectionModeAction != null && m_CycleSelectionModeAction.WasPressedThisFrame())
            {
                OnCycleSelectionMode();
            }

            bool canPickSimilar = m_Tool != null && allowInput && active && !mouseButtonBusy &&
                                  !colorModalOpen && !m_Tool.ImportantModalOpen &&
                                  !undoBusy && m_Tool.HasPending;
            SetActionEnabled(m_PickSimilarAction, canPickSimilar);
            if (canPickSimilar && m_PickSimilarAction != null && m_PickSimilarAction.WasPressedThisFrame())
            {
                OnTogglePickSimilar();
            }

            if (m_RestoreNoticeUntil > 0f && (!active || UnityEngine.Time.unscaledTime >= m_RestoreNoticeUntil))
            {
                m_RestoreNoticeUntil = 0f;
                m_RestoreNoticeBinding.Update(string.Empty);
            }

            bool canAttemptRestore = allowInput && active && !colorModalOpen && !m_Tool.ImportantModalOpen;
            SetActionEnabled(m_RestoreSelectionHistoryAction, canAttemptRestore);
            if (canAttemptRestore && m_RestoreSelectionHistoryAction != null && m_RestoreSelectionHistoryAction.WasPressedThisFrame())
            {
                OnRestoreLastSelection();
            }

            ProcessPanelHotkeys(
                MarqueePointerLogic.CanUsePanelHotkeys(allowInput, active || bulldozeActive, !pointerBusy, colorModalOpen));

            bool dragging = active && m_Tool.IsDragging;
            bool drawingOrDrafting = active && m_Tool.IsDrawingOrDraftingShape;
            bool pending = active && m_Tool.HasPending;
            int resultRevision = active && m_Tool != null ? m_Tool.ResultRevision : 0;
            int shapeRevision = active && m_Tool != null ? m_Tool.ShapeRevision : 0;
            string notice = active && !dragging ? (m_Tool.SelectionNotice ?? string.Empty) : string.Empty;
            bool importantModalOpen = active && m_Tool.ImportantModalOpen;
            int historyCount = active ? m_Tool.SelectionHistoryCount : 0;
            int interruptedCount = active ? m_Tool.InterruptedDeletionCount : 0;
            int interruptedUnitCount = active && m_Tool != null ? m_Tool.InterruptedDeletionUnitCount : 0;
            int interruptedLargestUnit = active && m_Tool != null ? m_Tool.InterruptedDeletionLargestUnit : 0;
            bool reviewingInterrupted = active && m_Tool.IsReviewingInterruptedDeletion;

            ShapeMetricsSnapshot metrics = (active && m_Tool != null)
                ? m_Tool.ActiveShape.GetMetricsSnapshot()
                : default(ShapeMetricsSnapshot);
            bool showShapeSize = (drawingOrDrafting || pending) && metrics.IsUsable;
            Unity.Mathematics.float2 wPos = showShapeSize ? m_Tool.WidthLabelViewportPos : new Unity.Mathematics.float2(0.5f, 0.5f);
            Unity.Mathematics.float2 dPos = showShapeSize ? m_Tool.DepthLabelViewportPos : new Unity.Mathematics.float2(0.5f, 0.5f);
            float screenW = UnityEngine.Screen.width > 0 ? UnityEngine.Screen.width : 1920f;
            float screenH = UnityEngine.Screen.height > 0 ? UnityEngine.Screen.height : 1080f;
            float deadzoneX = 1.5f / screenW;
            float deadzoneY = 1.5f / screenH;
            bool coordsExceedDeadzone = (System.Math.Abs(wPos.x - m_LastWidthLabelX) > deadzoneX) ||
                                       (System.Math.Abs(wPos.y - m_LastWidthLabelY) > deadzoneY) ||
                                       (System.Math.Abs(dPos.x - m_LastDepthLabelX) > deadzoneX) ||
                                       (System.Math.Abs(dPos.y - m_LastDepthLabelY) > deadzoneY);

            int widthM = showShapeSize ? metrics.WidthMeters : 0;
            int depthM = showShapeSize ? metrics.DepthMeters : 0;
            bool sizeExceedDeadzone = (widthM == 0 != (m_LastBoxWidthMeters == 0)) ||
                                      (depthM == 0 != (m_LastBoxDepthMeters == 0)) ||
                                      System.Math.Abs(widthM - m_LastBoxWidthMeters) >= (int)MarqueeShapeXZ.CellSizeMeters ||
                                      System.Math.Abs(depthM - m_LastBoxDepthMeters) >= (int)MarqueeShapeXZ.CellSizeMeters;

            bool finishedDrawingOrDragging = (m_LastDragging && !dragging) || (m_LastDrawingOrDrafting && !drawingOrDrafting);

            bool stateChanged = m_Dirty ||
                canUse != m_LastCanUse ||
                active != m_LastActive ||
                bulldozeActive != m_LastBulldozeActive ||
                underground != m_LastUnderground ||
                colorModalOpen != m_LastColorModalOpen ||
                importantModalOpen != m_LastImportantModalOpen ||
                selectionMode != m_LastSelectionMode ||
                polygonVertexCount != m_LastPolygonVertexCount ||
                polygonSnapActive != m_LastPolygonSnapActive ||
                polygonVertexLimitReached != m_LastPolygonVertexLimitReached ||
                freehandDrawing != m_LastFreehandDrawing ||
                brushDrawing != m_LastBrushDrawing ||
                shapeInvalid != m_LastShapeInvalid ||
                pickSimilarArmed != m_LastPickSimilarArmed ||
                dragging != m_LastDragging ||
                drawingOrDrafting != m_LastDrawingOrDrafting ||
                pending != m_LastPending ||
                notice != m_LastNotice ||
                historyCount != m_LastSelectionHistoryCount ||
                interruptedCount != m_LastInterruptedDeletionCount ||
                interruptedUnitCount != m_LastInterruptedUnitCount ||
                interruptedLargestUnit != m_LastInterruptedLargestUnit ||
                reviewingInterrupted != m_LastReviewingInterruptedDeletion ||
                resultRevision != m_LastResultRevision ||
                shapeRevision != m_LastShapeRevision ||
                finishedDrawingOrDragging;

            if (!stateChanged && !coordsExceedDeadzone && !sizeExceedDeadzone)
            {
                return;
            }

            SyncBindings();
        }

        private void ProcessPanelHotkeys(bool panelAllowInput)
        {
            SetActionEnabled(m_SwitchModeAction, panelAllowInput);
            if (panelAllowInput && m_SwitchModeAction != null && m_SwitchModeAction.WasPressedThisFrame())
            {
                OnSwitchFromBulldoze();
            }

            SetActionEnabled(m_ToggleUndergroundAction, panelAllowInput);
            if (panelAllowInput && m_ToggleUndergroundAction != null && m_ToggleUndergroundAction.WasPressedThisFrame() && m_Tool != null)
            {
                m_Tool.SetUnderground(!m_Tool.EffectiveUnderground);
                m_Dirty = true;
            }

            SetActionEnabled(m_SelectAllFiltersAction, panelAllowInput);
            if (panelAllowInput && m_SelectAllFiltersAction != null && m_SelectAllFiltersAction.WasPressedThisFrame())
            {
                OnSetAllFilters(true);
            }

            SetActionEnabled(m_ResetDefaultFiltersAction, panelAllowInput);
            if (panelAllowInput && m_ResetDefaultFiltersAction != null && m_ResetDefaultFiltersAction.WasPressedThisFrame())
            {
                OnSetAllFilters(false);
            }

            SetActionEnabled(m_ClearAllFiltersAction, panelAllowInput);
            if (panelAllowInput && m_ClearAllFiltersAction != null && m_ClearAllFiltersAction.WasPressedThisFrame())
            {
                OnClearAllFilters();
            }

            Settings s = Mod.Settings;
            for (int i = 0; i < m_OptionHotkeys.Count; i++)
            {
                OptionHotkeyEntry entry = m_OptionHotkeys[i];
                SetActionEnabled(entry.Action, panelAllowInput);
                if (panelAllowInput && s != null && entry.Action.WasPressedThisFrame())
                {
                    OnSetOption(entry.Key, !entry.Getter(s));
                }
            }
        }

        private static void SetActionEnabled(ProxyAction action, bool enabled)
        {
            if (action != null)
            {
                action.shouldBeEnabled = enabled;
            }
        }

        private bool CanUseTool()
        {
            if (!Mod.RuntimeActive || Mod.Settings == null || !Mod.Settings.Enabled ||
                !Compatibility.IsGroupAvailable(CompatibilityGroup.UIAccess))
            {
                return false;
            }

            GameMode mode = GameManager.instance != null ? GameManager.instance.gameMode : GameMode.None;
            return (mode & GameMode.GameOrEditor) != 0;
        }

        private void OnToggle()
        {
            if (m_Tool == null || !CanUseTool())
            {
                return;
            }

            m_Tool.ToggleTool();
            SyncBindings();
        }

        private void OnSwitchFromBulldoze()
        {
            if (m_Tool == null || !CanUseTool())
            {
                return;
            }

            if (m_Tool.IsToolActive)
            {
                m_Tool.SwitchToBulldoze();
            }
            else
            {
                m_Tool.SetToolActive(true);
            }
            SyncBindings();
        }

        private void OnToggleUnderground()
        {
            if (m_Tool == null || !CanUseTool())
            {
                return;
            }

            m_Tool.SetUnderground(!m_Tool.EffectiveUnderground);
            m_Dirty = true;
            SyncBindings();
        }

        private void OnToggleRoadFacilityMode(int mode)
        {
            if (m_Tool != null && CanUseTool() && (mode == 1 || mode == 2) &&
                m_Tool.ToggleRoadFacilityMode((RoadFacilityMode)mode))
                SyncBindings();
        }

        private void OnSetSelectionMode(int rawMode)
        {
            if (m_Tool == null || !CanUseTool() || m_Tool.HasActiveUndo || m_Tool.ImportantModalOpen || m_Tool.ColorModalOpen)
            {
                return;
            }

            m_Tool.SetSelectionMode(MarqueePointerLogic.SanitizeSelectionMode(rawMode));
            m_Dirty = true;
            SyncBindings();
        }

        private void OnCycleSelectionMode()
        {
            if (m_Tool == null || !CanUseTool() || m_Tool.HasActiveUndo || m_Tool.ImportantModalOpen || m_Tool.ColorModalOpen)
            {
                return;
            }

            m_Tool.CycleSelectionMode();
            m_Dirty = true;
            SyncBindings();
        }

        private bool CanChangeBrush() =>
            CanUseTool() && Mod.Settings?.GetSelectionMode() == MarqueeSelectionMode.Brush &&
            m_Tool != null && !m_Tool.IsMouseButtonBusy && !m_Tool.HasQueuedDeletion && !m_Tool.HasActiveUndo &&
            !m_Tool.ImportantModalOpen && !m_Tool.ColorModalOpen;

        private void OnSetBrushShape(int value)
        {
            if (!CanChangeBrush() || value < (int)BrushKind.Circle || value > (int)BrushKind.Star ||
                Mod.Settings.BrushShape == value) return;

            Mod.Settings.BrushShape = value;
            Mod.Settings.ApplyAndSave();
            SyncBindings();
        }

        private void OnAdjustBrushSize(int direction)
        {
            if (!CanChangeBrush() || (direction != -1 && direction != 1)) return;

            int current = BrushSettings.GetSize(Mod.Settings.BrushSize);
            int size = System.Math.Min(BrushSettings.MaxSize, System.Math.Max(BrushSettings.MinSize, current + direction * BrushSettings.Step));
            if (size == current) return;
            Mod.Settings.BrushSize = size;
            Mod.Settings.ApplyAndSave();
            SyncBindings();
        }

        private void OnRestoreLastSelection()
        {
            if (!CanUseTool() || m_Tool == null || !m_Tool.IsToolActive) return;

            string notice = m_Tool.RestoreLastSelection();
            m_RestoreNoticeBinding.Update(notice);
            m_RestoreNoticeUntil = notice.Length == 0 ? 0f : UnityEngine.Time.unscaledTime + 3f;
            if (notice.Length == 0)
            {
                m_Dirty = true;
                SyncBindings();
            }
        }

        private void OnReviewInterruptedDeletion()
        {
            if (!CanUseTool() || m_Tool == null || !m_Tool.IsToolActive) return;

            m_Tool.ReviewInterruptedDeletion();
            SyncBindings();
        }

        private void OnContinueInterruptedDeletion()
        {
            if (!CanSubmitFromUi()) return;

            m_Tool.ContinueInterruptedDeletion(skipRevalidation: true);
            SyncBindings();
        }

        private void OnDiscardInterruptedDeletion()
        {
            if (!CanUseTool() || m_Tool == null || !m_Tool.IsToolActive) return;

            m_Tool.DiscardInterruptedDeletion();
            SyncBindings();
        }

        private void OnSetImpactReportOpen(bool open)
        {
            m_ImpactReportOpen = open;
            UpdateImpactReport(CanUseTool() && m_Tool != null && m_Tool.IsToolActive && m_Tool.HasPending);
        }

        private void UpdateImpactReport(bool pending)
        {
            m_ImpactReportOpen &= pending;
            m_ImpactReportRawBinding.Update(m_ImpactReportOpen ? m_Tool.ImpactReportRaw : string.Empty);
        }

        private void OnTogglePickSimilar()
        {
            if (m_Tool == null || !CanUseTool())
            {
                return;
            }

            m_Tool.TogglePickSimilar();
            SyncBindings();
        }

        private bool CanSubmitFromUi() =>
            CanUseTool() && m_Tool != null && m_Tool.IsToolActive &&
            BulkDeleteToolSystem.CanSubmitDeletionNow && !m_Tool.HasActiveUndo && !m_Tool.IsBrushDrawing;

        private void OnConfirmImportant()
        {
            if (!CanSubmitFromUi()) return;

            m_Tool.ForceConfirmPendingDeletion();
            SyncBindings();
        }

        private void OnExcludeImportant()
        {
            if (m_Tool != null && m_Tool.IsToolActive && m_Tool.ExcludeImportantBuildings())
            {
                SyncBindings();
            }
        }

        private void OnCancelImportantModal()
        {
            if (m_Tool != null)
            {
                m_Tool.CancelImportantModal();
                SyncBindings();
            }
        }

        private void OnConfirm()
        {
            if (!CanSubmitFromUi()) return;

            m_Tool.ConfirmPendingDeletion();
            SyncBindings();
        }

        private void OnConfirmSkipReview()
        {
            if (!CanSubmitFromUi()) return;

            m_Tool.ConfirmPendingDeletion(forceSkipRevalidation: true);
            SyncBindings();
        }

        private void OnConfirmPartialUndo(int selectionRevision)
        {
            if (!CanSubmitFromUi()) return;
            m_Tool.ConfirmPartialUndoDeletion(selectionRevision);
            SyncBindings();
        }

        private void OnClear()
        {
            if (m_Tool == null || m_Tool.IsBrushDrawing)
            {
                return;
            }

            m_Tool.ClearPending();
            SyncBindings();
        }

        private void OnExit()
        {
            if (m_Tool == null)
            {
                return;
            }

            m_Tool.ClearPending();
            m_Tool.SetToolActive(false);
            SyncBindings();
        }
    }
}
