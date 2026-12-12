using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Collections;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Audio;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Game.UI;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BulkDelete
{
    public sealed partial class BulkDeleteToolSystem : ToolBaseSystem
    {
        public override string toolID => "Bulk Delete";

        public override bool allowUnderground => true;

        private OverlayRenderSystem m_OverlayRenderSystem;

        private TerrainSystem m_TerrainSystem;

        private CameraUpdateSystem m_CameraUpdateSystem;

        private bool m_InToolUpdate;

        private AudioManager m_AudioManager;

        private BulldozeToolSystem m_BulldozeToolSystem;

        private EntityQuery m_SoundQuery;

        private ProxyAction m_ConfirmAction;

        private ProxyAction m_ForceConfirmImportantAction;

        private ProxyAction m_ExcludeImportantAction;

        private ProxyAction m_ClearSelectionAction;

        private NameSystem m_NameSystem;

        private bool m_ImportantModalOpen;

        private string m_ImportantListRaw = string.Empty;

        private readonly MarqueeToolSession m_Session = new MarqueeToolSession();

        private readonly PresetViewLinkTracker m_PresetViewTracker = new PresetViewLinkTracker();

        private bool m_Underground;

        private Entity m_PressHitEntity;

        private CoordXZ m_RectangleForwardXZ = new CoordXZ(0f, 1f);

        private bool m_RectangleCameraAligned;

        private bool m_PolygonSnapActive;

        private bool m_PolygonVertexCapWarned;

        private bool m_LastClosedShapeInvalid;

        private MarqueeSelectionMode m_InvalidShapeMode;

        private uint m_ClosedShapeVersion;

        private float2 m_LastTerrainHeightScaleOffset;

        private bool m_HasLastTerrainHeightScaleOffset;

        private MarqueeShapeXZ m_CachedDraftMetricsShape;

        private MarqueeSelectionMode m_CachedDraftMetricsMode;

        private int m_CachedDraftMetricsRevision = -1;

        private readonly CachedShapeOverlay m_ClosedOverlayCache = new CachedShapeOverlay();

        private readonly CachedShapeOverlay m_DraftOverlayCache = new CachedShapeOverlay();

        private bool m_HasCursorWorld;

        private float3 m_CursorWorld;

        private Entity m_CursorHitEntity;

        private SelectionResult m_PendingResult;

        private SelectionResult m_QueuedDeletion;

        private ToolOutputBarrier m_DeletionBarrier;

        private readonly HashSet<Entity> m_Highlighted = new HashSet<Entity>();

        private readonly HashSet<Entity> m_OwnedHighlights = new HashSet<Entity>();

        private readonly HashSet<Entity> m_DesiredHighlights = new HashSet<Entity>();

        private readonly List<Entity> m_ToRemoveHighlights = new List<Entity>();

        private readonly EscapeFrameGate m_EscapeGate = new EscapeFrameGate();

        private readonly List<MarqueeShapeXZ> m_SelectionHistory = new List<MarqueeShapeXZ>(SelectionHistoryPolicy.MaxHistoryCount);

        public int SelectionHistoryCount => m_SelectionHistory.Count;

        private readonly SelectionRevisions m_Revisions = new SelectionRevisions();

        private int m_ShapeRevision;

        public int ResultRevision => m_Revisions.Displayed;

        public int ShapeRevision => m_ShapeRevision +
            (m_Session.Mode == MarqueeSelectionMode.Polygon ? m_Session.PolygonDraft.Revision :
            (m_Session.Mode == MarqueeSelectionMode.Freehand && m_Session.FreehandDrawing ? m_Session.FreehandDraft.Revision : 0));

        private string m_CachedImpactReport;

        private int m_CachedImpactRevision = -1;

        private bool m_SuppressHistoryPush;

        private float2 m_WidthLabelViewportPos = new float2(0.5f, 0.5f);

        private float2 m_DepthLabelViewportPos = new float2(0.5f, 0.5f);

        public MarqueeSelectionMode CurrentSelectionMode => m_Session.Mode;

        public bool HasPolygonDraft => m_Session.HasPolygonDraft;

        public int PolygonDraftVertexCount => m_Session.PolygonDraft.Count;

        public bool IsPolygonSnapActive => m_PolygonSnapActive;

        public bool IsPolygonVertexLimitReached => m_Session.Mode == MarqueeSelectionMode.Polygon &&
                                                   (m_Session.PolygonDraft.Count >= (Mod.Settings != null ? System.Math.Min(128, System.Math.Max(16, Mod.Settings.MaxPolygonVertices)) : MarqueeShapeXZ.MaxPolygonVertices) || m_PolygonVertexCapWarned);

        public bool IsFreehandDrawing => m_Session.FreehandDrawing;
        internal bool IsBrushDrawing => m_Session.BrushDraft.IsActive;

        public bool IsDrawingOrDraftingShape => m_Dragging ||
                                                (m_Session.Mode == MarqueeSelectionMode.Polygon && m_Session.PolygonDraft.Count >= 3) ||
                                                (m_Session.FreehandDrawing && m_Session.FreehandDraft.Count >= 3);

        public bool LastClosedShapeInvalid => m_LastClosedShapeInvalid;

        public MarqueeSelectionMode InvalidShapeMode => m_InvalidShapeMode;

        public bool IsToolActive => m_ToolSystem != null && m_ToolSystem.activeTool == this;

        public bool IsDragging => m_Dragging;

        public bool IsMouseButtonBusy => m_Session.IsMouseButtonActive;

        public bool IsPointerBusy => m_Session.IsBusy;

        public bool Underground => m_Underground;

        public bool IsBulldozeActive => m_ToolSystem != null && m_BulldozeToolSystem != null && m_ToolSystem.activeTool == m_BulldozeToolSystem;

        public bool HasPending => !IsLiveSelectionPreview && m_PendingResult != null && m_PendingResult.Count > 0;

        public bool HasQueuedDeletion => m_QueuedDeletion != null || m_Demolition?.IsPreparing == true ||
            m_Demolition?.IsRunning == true || RoadFacilitiesBusy;

        public bool IsReviewingInterruptedDeletion => m_InterruptedReview != null && m_InterruptedReview == m_PendingResult;

        public SelectionResult CurrentResult => IsLiveSelectionPreview ? m_PreviewResult : m_PendingResult;

        public float2 WidthLabelViewportPos => m_WidthLabelViewportPos;

        public float2 DepthLabelViewportPos => m_DepthLabelViewportPos;

        public bool ImportantModalOpen => !m_Dragging && m_ImportantModalOpen;

        public bool ColorModalOpen { get; private set; }

        public bool PickSimilarArmed => m_Session.PickSimilarArmed && HasPending && !m_Session.HasPolygonDraft;

        public EscapeFrameGate EscapeGate => m_EscapeGate;

        public string SelectionNotice { get; private set; } = string.Empty;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_OverlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            m_TerrainSystem = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_CameraUpdateSystem = World.GetOrCreateSystemManaged<CameraUpdateSystem>();
            m_AudioManager = World.GetOrCreateSystemManaged<AudioManager>();
            m_BulldozeToolSystem = World.GetOrCreateSystemManaged<BulldozeToolSystem>();
            m_DeletionBarrier = World.GetOrCreateSystemManaged<ToolOutputBarrier>();
            m_Demolition = new DemolitionScheduler(World, m_DeletionBarrier, s_UndoBridge,
                () => Compatibility.GetTier(CompatibilityGroup.DeletionSubmit));
            s_Tools[World] = this;
            m_SoundQuery = GetEntityQuery(ComponentType.ReadOnly<ToolUXSoundSettingsData>());

            m_NameSystem = World.GetOrCreateSystemManaged<NameSystem>();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();

            if (Mod.Settings != null)
            {
                m_ConfirmAction = Mod.Settings.GetAction(Settings.ConfirmActionName);
                m_ForceConfirmImportantAction = Mod.Settings.GetAction(Settings.ForceConfirmImportantActionName);
                m_ExcludeImportantAction = Mod.Settings.GetAction(Settings.ExcludeImportantActionName);
                m_ClearSelectionAction = Mod.Settings.GetAction(Settings.ClearSelectionActionName);
                m_Session.SetMode(Mod.Settings.GetSelectionMode());
            }
        }

        public override PrefabBase GetPrefab() => null;

        public override bool TrySetPrefab(PrefabBase prefab) => false;

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            m_Session.CancelActiveInteraction();
            m_Session.PickSimilarArmed = false;
            m_PresetViewTracker.Reset();
            if (Mod.Settings != null)
            {
                m_Session.SetMode(Mod.Settings.GetSelectionMode());
            }
            m_PressHitEntity = Entity.Null;
            m_CursorHitEntity = Entity.Null;
            m_PolygonSnapActive = false;
            m_LastClosedShapeInvalid = false;
            ClearPending();
            ClearBuildingOverlay();
            ClearAssetOverlay();
            applyMode = ApplyMode.None;
            SyncElevationRequirements();
            SyncToolActionStates(toolRunning: true, hasPending: false);
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            FacilityMode = RoadFacilityMode.None;
            ColorModalOpen = false;
            m_EscapeGate.Reset();
            m_Session.CancelActiveInteraction();
            m_Session.PickSimilarArmed = false;
            m_PresetViewTracker.Reset();
            m_PressHitEntity = Entity.Null;
            m_CursorHitEntity = Entity.Null;
            m_PolygonSnapActive = false;
            m_LastClosedShapeInvalid = false;
            m_Demolition.ResetForWorldChange("world_change");
            ClearPending();
            ClearBuildingOverlay();
            ClearAssetOverlay();
            m_SelectionHistory.Clear();
            SelectionCollector.ClearPrefabCache();
            base.OnGamePreload(purpose, mode);
        }

        protected override void OnDestroy()
        {
            ColorModalOpen = false;
            m_EscapeGate.Reset();
            m_Session.CancelActiveInteraction();
            ClearAssetOverlay();
            m_Demolition?.ResetForWorldChange("destroyed");
            s_Tools.Remove(World);
            base.OnDestroy();
        }

        protected override void OnStopRunning()
        {
            FacilityMode = RoadFacilityMode.None;
            m_Session.CancelActiveInteraction();
            m_Session.PickSimilarArmed = false;
            m_PresetViewTracker.Reset();
            m_PressHitEntity = Entity.Null;
            m_CursorHitEntity = Entity.Null;
            m_PolygonSnapActive = false;
            m_LastClosedShapeInvalid = false;
            ClearPending();
            m_Demolition.FlushPendingAuditLog();
            ClearBuildingOverlay();
            ClearAssetOverlay();
            requireUnderground = false;
            requirePipelines = false;
            requireNet = Game.Net.Layer.None;
            SyncToolActionStates(toolRunning: false, hasPending: false);
            applyMode = ApplyMode.None;
            base.OnStopRunning();
        }

        public void SetToolActive(bool active)
        {
            if (m_ToolSystem == null)
            {
                return;
            }

            if (active && (!Mod.RuntimeActive || (Mod.Settings != null && !Mod.Settings.Enabled)))
            {
                return;
            }

            if (active && m_BulldozeToolSystem != null && m_ToolSystem.activeTool == m_BulldozeToolSystem)
            {
                m_Underground = m_BulldozeToolSystem.underground;
            }

            ToolBaseSystem target = active ? (ToolBaseSystem)this : m_DefaultToolSystem;
            if (m_ToolSystem.activeTool != target)
            {
                m_ToolSystem.activeTool = target;
            }
        }

        public void SwitchToBulldoze()
        {
            if (m_ToolSystem == null || m_BulldozeToolSystem == null)
            {
                SetToolActive(false);
                return;
            }

            m_BulldozeToolSystem.underground = m_Underground;
            if (m_ToolSystem.activeTool != m_BulldozeToolSystem)
            {
                m_ToolSystem.activeTool = m_BulldozeToolSystem;
            }
        }

        public void ToggleTool()
        {
            SetToolActive(!IsToolActive);
        }

        protected override JobHandle OnUpdate(JobHandle inputDeps)
        {
            m_InToolUpdate = true;
            try
            {
                return OnUpdateCore(inputDeps);
            }
            finally
            {
                m_InToolUpdate = false;
            }
        }

        private JobHandle OnUpdateCore(JobHandle inputDeps)
        {
            applyMode = ApplyMode.None;
            SyncElevationRequirements();

            if (!Mod.RuntimeActive || Mod.Settings == null || !Mod.Settings.Enabled)
            {
                m_Demolition.ResetForWorldChange("disabled");
                ClearPending();
                SetToolActive(false);
                return inputDeps;
            }

            m_Demolition.AdvanceAudit(inputDeps);

            if (RoadFacilitiesBusy)
            {
                inputDeps.Complete();
                AdvanceRoadFacilities();
                return inputDeps;
            }

            if (m_Demolition.IsRunning)
            {
                bool stopped = TryStopWithEscape();
                string notice = m_Demolition.Advance(inputDeps, stopped);
                if (notice != null) SelectionNotice = notice;
                return inputDeps;
            }

            if (m_QueuedDeletion != null || m_Demolition.IsPreparing)
            {
                AdvanceQueuedDeletion(inputDeps);
                if (IsToolActive && !m_Demolition.IsRunning && m_PendingResult != null)
                {
                    inputDeps.Complete();
                    RenderOverlays();
                }
                return inputDeps;
            }

            if (HasPending && !PartialUndoRequired && !IsPointerBusy && !SelectionProtected &&
                m_PendingResult.FacilityTargets == null && m_PendingResult.Plan != null &&
                m_PendingResult.Plan.Submitted.Count > 0)
            {
                var status = s_UndoBridge.QueryStatus(World);
                var key = (m_Revisions.Pending, status.Available, status.CanRecordBulkDelete, m_Underground);
                if (m_CoverageOperation == null || key != m_CoverageKey)
                {
                    inputDeps.Complete();
                    m_CoverageKey = key;
                    m_CoverageOperation ??= Guid.NewGuid().ToString("N");
                    var preview = m_Demolition.PreviewCoverage(m_CoverageOperation, m_Revisions.Pending, m_PendingResult, m_Underground);
                    m_PreviewHadHost |= preview.HadHost;
                    CoverageEstimate = preview.Text;
                }
            }

            if (Mod.Settings != null && !m_Session.IsBusy && Mod.Settings.GetSelectionMode() != m_Session.Mode)
            {
                m_Session.SetMode(Mod.Settings.GetSelectionMode());
            }

            m_HasCursorWorld = TryResolveCursor(out m_CursorHitEntity, out m_CursorWorld);
            float2 curScreenPos = ReadMouseScreenPosition();
            bool mouseOverUi = InputManager.instance != null && InputManager.instance.mouseOverUI;
            bool allowInput = MarqueePointerLogic.IsInputAllowed(
                UnityEngine.Application.isFocused,
                InputManager.instance != null && InputManager.instance.hasInputFieldFocus);
            bool brushMode = m_Session.Mode == MarqueeSelectionMode.Brush;
            if (brushMode && m_HasCursorWorld && allowInput && !mouseOverUi && !ColorModalOpen && !m_ImportantModalOpen)
            {
                m_CursorWorld = ResolveGroundPointForPress(curScreenPos, m_CursorHitEntity, m_CursorWorld);
            }
            UpdatePolygonSnapState(curScreenPos, out bool hasStartScreen, out float2 startScreenPos);
            UpdateLabelViewportPositions();

            bool hasRetainedEdits = !m_Dragging && m_PendingResult != null && m_PendingResult.HasRetainedEdits;
            bool leftPressedThisFrame = applyAction.WasPressedThisFrame();
            bool shouldSamplePressGround = !brushMode && !HasActiveUndo && allowInput && !ColorModalOpen && !mouseOverUi &&
                                           !m_ImportantModalOpen && m_QueuedDeletion == null &&
                                           !m_Session.IsMouseButtonActive && leftPressedThisFrame && m_HasCursorWorld;
            float3 pressGroundPoint = shouldSamplePressGround
                ? ResolveGroundPointForPress(curScreenPos, m_CursorHitEntity, m_CursorWorld)
                : m_CursorWorld;

            var stepInput = new ToolStepInput
            {
                EscapeGate = m_EscapeGate,
                FrameCount = UnityEngine.Time.frameCount,
                TimeSeconds = UnityEngine.Time.realtimeSinceStartup,
                AllowInput = allowInput,
                MouseOverUi = mouseOverUi,
                ImportantModalOpen = m_ImportantModalOpen,
                ColorModalOpen = ColorModalOpen,
                HasActiveUndo = HasActiveUndo,
                HasQueuedDeletion = m_QueuedDeletion != null,
                HasPending = HasPending,
                PendingAffectsProtected = HasPending && m_PendingResult.AffectsProtectedObject,
                HasRetainedEdits = hasRetainedEdits,
                ExcludeImportantPressed = m_ExcludeImportantAction != null && m_ExcludeImportantAction.WasPressedThisFrame(),
                ForceConfirmImportantPressed = m_ForceConfirmImportantAction != null && m_ForceConfirmImportantAction.WasPressedThisFrame(),
                ClearSelectionPressed = m_ClearSelectionAction != null && m_ClearSelectionAction.WasPressedThisFrame(),
                ConfirmActionPressed = m_ConfirmAction != null && m_ConfirmAction.WasPressedThisFrame(),
                EnterKeyPressed = Keyboard.current != null &&
                                  (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame),
                EscapePressedThisFrame = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame,
                RightPressedThisFrame = cancelAction.WasPressedThisFrame(),
                LeftPressedThisFrame = leftPressedThisFrame,
                LeftStillPressed = applyAction.IsPressed() && !applyAction.WasReleasedThisFrame(),
                BrushShape = Mod.Settings?.BrushShape ?? (int)BrushKind.Circle,
                BrushSize = Mod.Settings?.BrushSize ?? BrushSettings.DefaultSize,
                HasCursorWorld = m_HasCursorWorld,
                CursorWorldXZ = new CoordXZ(m_CursorWorld.x, m_CursorWorld.z),
                CursorWorldY = m_CursorWorld.y,
                PressGroundWorldXZ = new CoordXZ(pressGroundPoint.x, pressGroundPoint.z),
                PressGroundWorldY = pressGroundPoint.y,
                CursorScreenX = curScreenPos.x,
                CursorScreenY = curScreenPos.y,
                HasStartScreen = hasStartScreen,
                StartScreenX = startScreenPos.x,
                StartScreenY = startScreenPos.y,
            };

            if (Mod.Settings != null)
            {
                m_Session.PolygonDraft.MaxVertices = System.Math.Min(128, System.Math.Max(16, Mod.Settings.MaxPolygonVertices));
            }

            ToolStepResult step = m_Session.StepFrame(in stepInput);

            SyncToolActionStates(
                toolRunning: step.ToolHotkeysAllowed,
                hasPending: step.CanConfirmPending && !PartialUndoRequired,
                canForceConfirm: step.CanForceConfirm,
                canExcludeImportant: step.CanExcludeImportant,
                canClear: step.CanClear,
                canClosePolygon: step.CanClosePolygonByEnter);

            if (step.ShouldResetHighlights)
            {
                ResetInteractionVisuals();
            }

            if (step.ShouldClearEmptyNotice)
            {
                SelectionNotice = string.Empty;
            }

            switch (step.Outcome)
            {
                case ToolStepOutcome.ExcludeImportant:
                    ExcludeImportantBuildings();
                    break;
                case ToolStepOutcome.ForceConfirmImportant:
                    ForceConfirmPendingDeletion();
                    break;
                case ToolStepOutcome.CloseImportantModalWithSound:
                    CancelImportantModal();
                    PlayUiSound(selectEntity: false);
                    break;
                case ToolStepOutcome.ClearSelectionWithSound:
                    ClearPending();
                    PlayUiSound(selectEntity: false);
                    break;
                case ToolStepOutcome.ConfirmPending:
                    ConfirmPendingDeletion();
                    break;
                case ToolStepOutcome.DeferredToUiColorModalEscape:
                    break;
                case ToolStepOutcome.CancelledActiveInteraction:
                    PlayUiSound(selectEntity: false);
                    break;
                case ToolStepOutcome.RemovedPolygonVertex:
                    m_PolygonVertexCapWarned = false;
                    UpdatePolygonSnapState(curScreenPos);
                    PlayUiSound(selectEntity: false);
                    break;
                case ToolStepOutcome.RemoveEntityAtCursor:
                    HandleSingleClickRemove(m_CursorHitEntity);
                    break;
                case ToolStepOutcome.ExitTool:
                    SetToolActive(false);
                    break;
                case ToolStepOutcome.PolygonAddedVertex:
                    m_LastClosedShapeInvalid = false;
                    m_PolygonVertexCapWarned = false;
                    UpdatePolygonSnapState(curScreenPos);
                    PlayUiSound(selectEntity: true);
                    break;
                case ToolStepOutcome.PolygonVertexLimitReached:
                    m_PolygonVertexCapWarned = true;
                    PlayUiSound(selectEntity: false);
                    break;
                case ToolStepOutcome.CompletePolygonShape:
                    m_PolygonSnapActive = false;
                    m_PolygonVertexCapWarned = false;
                    FinalizeCompletedShape(step.ClosedShape,
                        allowAutoDelete: !stepInput.ConfirmActionPressed && !stepInput.EnterKeyPressed);
                    break;
                case ToolStepOutcome.FreehandStrokeStarted:
                    m_LastClosedShapeInvalid = false;
                    PlayUiSound(selectEntity: true);
                    break;
                case ToolStepOutcome.FreehandStrokeContinue:
                    break;
                case ToolStepOutcome.CompleteFreehandShape:
                    FinalizeCompletedShape(step.ClosedShape);
                    break;
                case ToolStepOutcome.BrushStrokeStarted:
                    m_LastClosedShapeInvalid = false;
                    break;
                case ToolStepOutcome.CompleteBrushStroke:
                    CompleteBrushStroke(in step.ClosedShape);
                    break;
                case ToolStepOutcome.RectanglePressStarted:
                    m_PressHitEntity = m_CursorHitEntity;
                    CaptureRectangleAxes();
                    break;
                case ToolStepOutcome.RectanglePressCleared:
                    m_PressHitEntity = Entity.Null;
                    break;
                case ToolStepOutcome.RectanglePromotedToDrag:
                    m_LastClosedShapeInvalid = false;
                    m_PressHitEntity = Entity.Null;
                    break;
                case ToolStepOutcome.RectangleCompleteDrag:
                    m_PressHitEntity = Entity.Null;
                    CompleteDrag();
                    break;
                case ToolStepOutcome.RectangleSingleClickAdd:
                    {
                        Entity pickTarget = m_PressHitEntity;
                        m_PressHitEntity = Entity.Null;
                        HandleSingleClickAdd(pickTarget);
                        break;
                    }
                case ToolStepOutcome.PickSimilarAtCursor:
                    HandlePickSimilarAtCursor(m_CursorHitEntity);
                    break;
                case ToolStepOutcome.CancelPickSimilarWithSound:
                    PlayUiSound(selectEntity: false);
                    break;
            }

            UpdateLiveSelectionPreview(UnityEngine.Time.realtimeSinceStartup,
                allowInput && !ColorModalOpen && !m_ImportantModalOpen);
            RenderOverlays();
            return inputDeps;
        }

        private void SyncToolActionStates(
            bool toolRunning,
            bool hasPending,
            bool canForceConfirm = false,
            bool canExcludeImportant = false,
            bool canClear = false,
            bool canClosePolygon = false)
        {
            applyAction.shouldBeEnabled = toolRunning;
            cancelAction.shouldBeEnabled = toolRunning;
            secondaryApplyAction.shouldBeEnabled = false;

            SetActionEnabled(m_ConfirmAction, toolRunning && (hasPending || canClosePolygon));
            SetActionEnabled(m_ForceConfirmImportantAction, toolRunning && canForceConfirm);
            SetActionEnabled(m_ExcludeImportantAction, toolRunning && canExcludeImportant);
            SetActionEnabled(m_ClearSelectionAction, toolRunning && canClear);
        }

        private static void SetActionEnabled(ProxyAction action, bool enabled)
        {
            if (action != null)
            {
                action.shouldBeEnabled = enabled;
            }
        }

        private void PlayUiSound(bool selectEntity)
        {
            if (!CanPlaySounds) return;

            var sounds = m_SoundQuery.GetSingleton<ToolUXSoundSettingsData>();
            Entity clip = selectEntity ? sounds.m_SelectEntitySound : sounds.m_NetCancelSound;
            if (clip != Entity.Null) m_AudioManager.PlayUISound(clip);
        }

        private void PlayBulldozeSound(bool heavyBulldoze)
        {
            if (!CanPlaySounds) return;

            var sounds = m_SoundQuery.GetSingleton<ToolUXSoundSettingsData>();
            Entity clip = heavyBulldoze ? sounds.m_BulldozeSound : sounds.m_PropPlantBulldozeSound;
            if (clip == Entity.Null) clip = sounds.m_DeletetEntitySound;
            if (clip != Entity.Null) m_AudioManager.PlayUISound(clip);
        }

        private bool CanPlaySounds =>
            Mod.Settings?.PlaySounds == true && m_AudioManager != null && !m_SoundQuery.IsEmptyIgnoreFilter;

        private static readonly Dictionary<World, BulkDeleteToolSystem> s_Tools =
            new Dictionary<World, BulkDeleteToolSystem>();
        private static readonly UndoBridgeClient s_UndoBridge = new UndoBridgeClient(IsBulkDeleteBusy, AppendStatusLine);
        private DemolitionScheduler m_Demolition;

        private static bool IsBulkDeleteBusy(World world) =>
            world != null && s_Tools.TryGetValue(world, out BulkDeleteToolSystem tool) &&
            (tool.HasQueuedDeletion || tool.m_SubmittingDeletion);

        internal static void ReleaseUndoBridge()
        {
            foreach (BulkDeleteToolSystem tool in s_Tools.Values)
                tool.m_Demolition?.ResetForWorldChange("disabled");
            s_Tools.Clear();
            s_UndoBridge.Detach();
        }

        public bool HasActiveUndo => s_UndoBridge.QueryStatus(World).BlocksDemolition;

        internal static bool CanSubmitDeletionNow =>
            DeletionGate.TryClaimSubmit((int)Compatibility.GetTier(CompatibilityGroup.DeletionSubmit), out _);

        internal static void AppendStatusLine(string entry) => StatusLogger.AppendStatusLine(entry);

        private bool TryStopWithEscape()
        {
            int frame = UnityEngine.Time.frameCount;
            return Keyboard.current?.escapeKey.wasPressedThisFrame == true &&
                   !ColorModalOpen && !ImportantModalOpen && m_EscapeGate.TryConsume(frame);
        }
    }
}
