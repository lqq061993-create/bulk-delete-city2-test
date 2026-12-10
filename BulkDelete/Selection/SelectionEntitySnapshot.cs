using Game.Areas;
using Game.Buildings;
using Game.Common;
using Game.Creatures;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using Unity.Entities;
using Unity.Mathematics;

namespace BulkDelete
{
    public static partial class SelectionCollector
    {
        private static bool IsProtectedArea(EntityManager em, Entity entity) =>
            em.HasComponent<MapTile>(entity) ||
            em.HasComponent<District>(entity) ||
            em.HasComponent<OverlayDistrict>(entity);

        private static bool IsFenceEntity(EntityManager em, Entity entity)
        {
            if (entity == Entity.Null || !em.Exists(entity) || !em.HasComponent<PrefabRef>(entity))
            {
                return false;
            }
            Entity prefab = em.GetComponentData<PrefabRef>(entity).m_Prefab;
            return prefab != Entity.Null && em.Exists(prefab) && em.HasComponent<FenceData>(prefab);
        }

        private static bool IsSafeAreaEntity(EntityManager em, Entity entity) =>
            (em.HasComponent<Game.Areas.Lot>(entity) ||
             em.HasComponent<Game.Areas.Surface>(entity) ||
             em.HasComponent<Space>(entity)) &&
            !IsProtectedArea(em, entity);

        internal static Entity ResolvePickRoot(EntityManager em, Entity picked) =>
            ResolvePickRoot(em, picked, SelectionFilterMask.None);

        internal static Entity ResolvePickRoot(EntityManager em, Entity picked, SelectionFilterMask mask)
        {
            if (picked == Entity.Null || !em.Exists(picked))
            {
                return Entity.Null;
            }

            if (SelectionClassifier.ShouldAllowOwnedSafeArea(mask) &&
                !em.HasComponent<Deleted>(picked) &&
                IsSafeAreaEntity(em, picked))
            {
                return picked;
            }

            Entity curr = picked;
            for (int depth = 0; depth < 16; depth++)
            {
                if (curr == Entity.Null || !em.Exists(curr))
                {
                    return Entity.Null;
                }

                // Vehicles & creatures often carry Owner pointing to depot/household; keep them
                // selectable on their own, walking only multi-carriage Controller links.
                if (IsMovingEntity(em, curr))
                {
                    if (em.HasComponent<Game.Vehicles.Controller>(curr))
                    {
                        Entity controller = em.GetComponentData<Game.Vehicles.Controller>(curr).m_Controller;
                        if (controller != Entity.Null && controller != curr && em.Exists(controller))
                        {
                            curr = controller;
                            continue;
                        }
                    }
                    break;
                }

                if (HasSelectionOwner(em, curr))
                {
                    Entity owner = em.GetComponentData<Owner>(curr).m_Owner;
                    if (owner != Entity.Null && owner != curr && em.Exists(owner) && !IsProtectedArea(em, owner))
                    {
                        curr = owner;
                        continue;
                    }
                }
                else if (!IsBuilding(em, curr) && !IsFenceEntity(em, curr) && HasSelectionAttachment(em, curr))
                {
                    Entity parent = em.GetComponentData<Attached>(curr).m_Parent;
                    if (parent != Entity.Null && parent != curr && em.Exists(parent))
                    {
                        curr = parent;
                        continue;
                    }
                }

                break;
            }

            return curr;
        }

        private static bool IsBuilding(EntityManager em, Entity entity) =>
            em.HasComponent<Building>(entity) || em.HasComponent<Game.Buildings.ServiceUpgrade>(entity) ||
            em.HasComponent<Extension>(entity);

        private static bool IsMovingEntity(EntityManager em, Entity entity) =>
            em.HasComponent<Moving>(entity) || em.HasComponent<Vehicle>(entity) ||
            em.HasComponent<Creature>(entity);

        private static bool IsNetworkEntity(EntityManager em, Entity entity) =>
            em.HasComponent<Edge>(entity) || em.HasComponent<Game.Net.Node>(entity);

        private static bool IsLiveParent(EntityManager em, Entity parent) =>
            parent != Entity.Null && em.Exists(parent) && !em.HasComponent<Deleted>(parent);

        private static bool HasSelectionOwner(EntityManager em, Entity entity) =>
            em.HasComponent<Owner>(entity) &&
            (!IsNetworkEntity(em, entity) || IsLiveParent(em, em.GetComponentData<Owner>(entity).m_Owner));

        private static bool HasSelectionAttachment(EntityManager em, Entity entity)
        {
            if (!em.HasComponent<Attached>(entity)) return false;
            Entity parent = em.GetComponentData<Attached>(entity).m_Parent;
            return parent != Entity.Null && (!IsNetworkEntity(em, entity) || IsLiveParent(em, parent));
        }

        private static bool IsOutsideConnection(EntityManager em, Entity entity) =>
            em.HasComponent<Game.Objects.OutsideConnection>(entity) || em.HasComponent<Game.Net.OutsideConnection>(entity) ||
            em.HasComponent<Game.Objects.ElectricityOutsideConnection>(entity) || em.HasComponent<Game.Objects.WaterPipeOutsideConnection>(entity);

        private static void AddItem(EntityManager em, SelectionResult result, Entity entity,
            SelectionCategory category, in EntityFlagsSnapshot snapshot, bool directlySelected = true)
        {
            float2 footprint = category == SelectionCategory.Building
                ? new float2(math.max(1f, snapshot.FootprintWidth), math.max(1f, snapshot.FootprintDepth))
                : new float2(8f, 8f);
            Entity prefab = em.HasComponent<PrefabRef>(entity)
                ? em.GetComponentData<PrefabRef>(entity).m_Prefab
                : Entity.Null;

            if (directlySelected) result.Entities.Add(entity);
            result.Items.Add(new SelectedEntityItem
            {
                Entity = entity,
                Prefab = prefab,
                Category = category,
                ZoneType = snapshot.ZoneType,
                ImportantKind = snapshot.ImportantKind,
                NetworkKind = snapshot.NetworkKind,
                FootprintXZ = footprint,
            });
            result.Breakdown.Add(category, snapshot.ZoneType, snapshot.ImportantKind);
        }

        public static EntityFlagsSnapshot BuildSnapshot(EntityManager em, Entity entity)
        {
            TerrainHeightData unused = default(TerrainHeightData);
            return BuildSnapshot(em, entity, false, ref unused);
        }

        private static EntityFlagsSnapshot BuildSnapshot(
            EntityManager em,
            Entity entity,
            bool hasTerrainData,
            ref TerrainHeightData terrainData)
        {
            if (entity == Entity.Null || !em.Exists(entity))
            {
                return new EntityFlagsSnapshot { IsNull = true };
            }

            bool isBuilding = IsBuilding(em, entity);

            BuildingZoneType zoneType = BuildingZoneType.None;
            ImportantBuildingKind importantKind = ImportantBuildingKind.None;
            float2 footprintXZ = new float2(8f, 8f);
            if (isBuilding)
            {
                ResolveBuildingMeta(em, entity, out zoneType, out importantKind, out footprintXZ);
            }

            bool isNetwork = IsNetworkEntity(em, entity);
            NetworkSubKind networkKind = isNetwork ? ResolveNetworkSubKind(em, entity) : NetworkSubKind.None;
            bool isMoving =
                em.HasComponent<Moving>(entity) ||
                em.HasComponent<Vehicle>(entity) ||
                em.HasComponent<Creature>(entity);

            bool isUnderground = IsEntityUnderground(em, entity, isNetwork, isMoving, hasTerrainData, ref terrainData);
            bool isSafeArea =
                em.HasComponent<Game.Areas.Lot>(entity) ||
                em.HasComponent<Game.Areas.Surface>(entity) ||
                em.HasComponent<Space>(entity);

            return new EntityFlagsSnapshot
            {
                IsNull = false,
                IsDeleted = em.HasComponent<Deleted>(entity),
                IsHidden = em.HasComponent<Hidden>(entity),
                IsTemp = em.HasComponent<Temp>(entity),
                IsOverridden = em.HasComponent<Overridden>(entity),
                IsTerrain = (em.HasComponent<Game.Common.Terrain>(entity) || em.HasComponent<Game.Areas.Terrain>(entity)) && !isSafeArea,
                IsPlaceholder = em.HasComponent<Placeholder>(entity),
                IsMarker = em.HasComponent<Game.Objects.Marker>(entity) || em.HasComponent<Game.Net.Marker>(entity),

                HasOwner = HasSelectionOwner(em, entity),
                HasAttachedParent = HasSelectionAttachment(em, entity),

                IsMapTile = em.HasComponent<MapTile>(entity),
                IsDistrict = em.HasComponent<District>(entity),
                IsOverlayDistrict = em.HasComponent<OverlayDistrict>(entity),
                IsFence = isNetwork && IsFenceEntity(em, entity),

                IsOutsideConnection = IsOutsideConnection(em, entity),

                IsUniqueObject = em.HasComponent<Game.Objects.UniqueObject>(entity),

                IsBuilding = isBuilding,
                ZoneType = zoneType,
                ImportantKind = importantKind,
                NetworkKind = networkKind,
                FootprintWidth = footprintXZ.x,
                FootprintDepth = footprintXZ.y,

                IsMoving = isMoving,

                IsPlant = em.HasComponent<Plant>(entity) || em.HasComponent<Game.Objects.Tree>(entity),
                IsPillar = em.HasComponent<Pillar>(entity),
                IsObjectGeometry = em.HasComponent<ObjectGeometry>(entity) || em.HasComponent<Static>(entity),
                HasObjectSurface = em.HasComponent<Game.Objects.Surface>(entity),
                HasNetObject =
                    em.HasComponent<Game.Objects.NetObject>(entity) ||
                    em.HasComponent<Game.Objects.UtilityObject>(entity) ||
                    em.HasComponent<AssetStamp>(entity),

                IsNetwork = isNetwork,
                IsSafeArea = isSafeArea,
                IsUnderground = isUnderground,
            };
        }
    }
}
