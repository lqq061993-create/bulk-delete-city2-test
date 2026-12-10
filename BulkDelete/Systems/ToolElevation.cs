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
    public sealed partial class BulkDeleteToolSystem
    {
        public bool EffectiveUnderground
        {
            get
            {
                if (IsToolActive)
                {
                    return m_Underground;
                }
                if (IsBulldozeActive && m_BulldozeToolSystem != null)
                {
                    return m_BulldozeToolSystem.underground;
                }
                return m_Underground;
            }
        }

        public override void SetUnderground(bool underground)
        {
            SetUndergroundState(underground, fromPreset: false);
        }

        public override void ElevationUp()
        {
            SetUndergroundState(false, fromPreset: false);
        }

        public override void ElevationDown()
        {
            SetUndergroundState(true, fromPreset: false);
        }

        public override void ElevationScroll()
        {
            SetUndergroundState(!m_Underground, fromPreset: false);
        }

        private void SetUndergroundState(bool underground, bool fromPreset = false, bool reevaluate = true)
        {
            if (!fromPreset)
            {
                m_PresetViewTracker.OnUserManualViewToggle();
            }

            bool changed = m_Underground != underground;
            m_Underground = underground;
            if (underground && IsEditingRoadFacilities)
            {
                FacilityMode = RoadFacilityMode.None;
                ClearPending();
            }
            if (m_BulldozeToolSystem != null)
            {
                m_BulldozeToolSystem.underground = underground;
            }

            if (IsToolActive)
            {
                SyncElevationRequirements();
            }

            if (changed && reevaluate)
            {
                ReevaluatePending();
            }
        }

        private void SyncElevationRequirements()
        {
            requireUnderground = m_Underground;
            requirePipelines = m_Underground;
            requireNet = m_Underground ? Game.Net.Layer.None : Game.Net.Layer.Waterway;
        }

        public override void InitializeRaycast()
        {
            base.InitializeRaycast();

            if (m_Session.IsMouseButtonActive || m_Session.HasPolygonDraft)
            {
                m_ToolRaycastSystem.typeMask = TypeMask.Terrain | TypeMask.Water;
                m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
                m_ToolRaycastSystem.netLayerMask = Layer.None;
                m_ToolRaycastSystem.areaTypeMask = Game.Areas.AreaTypeMask.None;
                m_ToolRaycastSystem.utilityTypeMask = UtilityTypes.None;
                return;
            }

            SelectionFilterMask mask = Mod.Settings != null
                ? Mod.Settings.BuildFilterMask()
                : SelectionFilterMask.All;
            SelectionBreakdown pendingBd = m_PendingResult != null
                ? m_PendingResult.Breakdown
                : default(SelectionBreakdown);

            bool needStatic = m_Session.PickSimilarArmed || (mask & (SelectionFilterMask.Buildings |
                                       SelectionFilterMask.AllZones |
                                       SelectionFilterMask.Trees |
                                       SelectionFilterMask.Props |
                                       SelectionFilterMask.Decals)) != 0 ||
                              (pendingBd.Buildings + pendingBd.Trees + pendingBd.Props + pendingBd.Decals) > 0;
            bool needMoving = m_Session.PickSimilarArmed || (mask & SelectionFilterMask.Moving) != 0 || pendingBd.Moving > 0;
            bool needNet = m_Session.PickSimilarArmed || (mask & SelectionFilterMask.Networks) != 0 || pendingBd.Networks > 0;
            bool needArea = !m_Underground && (m_Session.PickSimilarArmed || (mask & SelectionFilterMask.Areas) != 0 || pendingBd.Areas > 0);

            TypeMask typeMask = TypeMask.Terrain | TypeMask.Water;
            if (needStatic) typeMask |= TypeMask.StaticObjects;
            if (needMoving) typeMask |= TypeMask.MovingObjects;
            if (needNet) typeMask |= TypeMask.Net;
            if (needArea)
            {
                typeMask |= TypeMask.Areas;
                m_ToolRaycastSystem.areaTypeMask =
                    Game.Areas.AreaTypeMask.Lots |
                    Game.Areas.AreaTypeMask.Spaces |
                    Game.Areas.AreaTypeMask.Surfaces;
            }

            m_ToolRaycastSystem.typeMask = typeMask;
            m_ToolRaycastSystem.netLayerMask = needNet ? Layer.All : Layer.None;
            m_ToolRaycastSystem.raycastFlags |= RaycastFlags.BuildingLots | RaycastFlags.Decals | RaycastFlags.PartialSurface;
            m_ToolRaycastSystem.collisionMask = m_Underground
                ? CollisionMask.Underground
                : (CollisionMask.OnGround | CollisionMask.Overground);
        }
    }
}
