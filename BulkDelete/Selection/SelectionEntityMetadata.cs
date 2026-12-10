using System.Collections.Generic;
using Game.Buildings;
using Game.City;
using Game.Economy;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Zones;
using Unity.Entities;
using Unity.Mathematics;

namespace BulkDelete
{
    internal struct PrefabBuildingMeta
    {
        public BuildingZoneType ZoneType;
        public ImportantBuildingKind ImportantKind;
        public float2 FootprintXZ;
    }

    public static partial class SelectionCollector
    {
        private static readonly Dictionary<Entity, PrefabBuildingMeta> s_PrefabCache = new Dictionary<Entity, PrefabBuildingMeta>(512);
        private static readonly Dictionary<Entity, NetworkSubKind> s_NetworkPrefabCache = new Dictionary<Entity, NetworkSubKind>(256);

        public static void ClearPrefabCache()
        {
            s_PrefabCache.Clear();
            s_NetworkPrefabCache.Clear();
        }

        public static NetworkSubKind ResolveNetworkSubKind(EntityManager em, Entity entity)
        {
            if (entity == Entity.Null || !em.Exists(entity) || !em.HasComponent<PrefabRef>(entity))
            {
                return NetworkSubKind.Other;
            }

            Entity prefab = em.GetComponentData<PrefabRef>(entity).m_Prefab;
            if (prefab == Entity.Null)
            {
                return NetworkSubKind.Other;
            }

            if (!em.Exists(prefab))
            {
                s_NetworkPrefabCache.Remove(prefab);
                return NetworkSubKind.Other;
            }

            if (s_NetworkPrefabCache.Count > 16384)
            {
                s_NetworkPrefabCache.Clear();
            }

            if (s_NetworkPrefabCache.TryGetValue(prefab, out NetworkSubKind cached))
            {
                return cached;
            }

            // Classify strictly via prefab data components (never runtime WaterPipeConnection / ElectricityConnection,
            // because regular roads also carry utility connections).
            bool hasRoadOrPathway = em.HasComponent<RoadData>(prefab) || em.HasComponent<PathwayData>(prefab);
            bool hasTrack = em.HasComponent<TrackData>(prefab);
            bool hasPipeline = em.HasComponent<PipelineData>(prefab);
            bool hasPowerLine = em.HasComponent<PowerLineData>(prefab);

            NetworkSubKind kind = SelectionClassifier.ClassifyNetworkByPrefabFlags(
                hasRoadOrPathway,
                hasTrack,
                hasPipeline,
                hasPowerLine);
            s_NetworkPrefabCache[prefab] = kind;
            return kind;
        }

        public static void ResolveBuildingMeta(
            EntityManager em,
            Entity entity,
            out BuildingZoneType zoneType,
            out ImportantBuildingKind importantKind,
            out float2 footprintXZ)
        {
            zoneType = BuildingZoneType.None;
            importantKind = ImportantBuildingKind.None;
            footprintXZ = new float2(8f, 8f);

            if (entity == Entity.Null || !em.Exists(entity))
            {
                return;
            }

            Entity prefab = Entity.Null;
            if (em.HasComponent<PrefabRef>(entity))
            {
                prefab = em.GetComponentData<PrefabRef>(entity).m_Prefab;
            }

            if (prefab != Entity.Null)
            {
                if (!em.Exists(prefab))
                {
                    s_PrefabCache.Remove(prefab);
                }
                else
                {
                    if (s_PrefabCache.Count > 16384)
                    {
                        s_PrefabCache.Clear();
                    }

                    if (!s_PrefabCache.TryGetValue(prefab, out PrefabBuildingMeta meta))
                    {
                        float2 footprint;
                        if (em.HasComponent<BuildingData>(prefab))
                        {
                            int2 lot = em.GetComponentData<BuildingData>(prefab).m_LotSize;
                            footprint = new float2(math.max(1, lot.x) * 8f, math.max(1, lot.y) * 8f);
                        }
                        else if (em.HasComponent<ObjectGeometryData>(prefab))
                        {
                            float3 sz = em.GetComponentData<ObjectGeometryData>(prefab).m_Size;
                            footprint = new float2(math.max(2f, sz.x), math.max(2f, sz.z));
                        }
                        else
                        {
                            footprint = new float2(8f, 8f);
                        }

                        ImportantBuildingKind important = ImportantBuildingKind.None;
                        if (em.HasComponent<SignatureBuildingData>(prefab))
                        {
                            important |= ImportantBuildingKind.Signature;
                        }
                        if (em.HasComponent<UniqueObjectData>(prefab))
                        {
                            important |= ImportantBuildingKind.Unique;
                        }
                        if (em.HasComponent<ServiceObjectData>(prefab))
                        {
                            important |= ImportantBuildingKind.Service;
                        }

                        BuildingZoneType zone = BuildingZoneType.None;
                        if (em.HasComponent<SpawnableBuildingData>(prefab))
                        {
                            Entity zonePrefab = em.GetComponentData<SpawnableBuildingData>(prefab).m_ZonePrefab;
                            if (zonePrefab != Entity.Null && em.Exists(zonePrefab) && em.HasComponent<ZoneData>(zonePrefab))
                            {
                                ZoneData zd = em.GetComponentData<ZoneData>(zonePrefab);
                                if ((zd.m_ZoneFlags & ZoneFlags.Office) != 0)
                                {
                                    zone = BuildingZoneType.Office;
                                }
                                else
                                {
                                    switch (zd.m_AreaType)
                                    {
                                        case Game.Zones.AreaType.Residential:
                                            zone = BuildingZoneType.Residential;
                                            break;
                                        case Game.Zones.AreaType.Commercial:
                                            zone = BuildingZoneType.Commercial;
                                            break;
                                        case Game.Zones.AreaType.Industrial:
                                            zone = BuildingZoneType.Industrial;
                                            break;
                                    }
                                }
                            }
                        }

                        if (zone == BuildingZoneType.None && em.HasComponent<BuildingPropertyData>(prefab))
                        {
                            BuildingPropertyData bpd = em.GetComponentData<BuildingPropertyData>(prefab);
                            if (bpd.m_ResidentialProperties > 0)
                            {
                                zone = BuildingZoneType.Residential;
                            }
                            else if (bpd.m_AllowedSold != Resource.NoResource)
                            {
                                zone = BuildingZoneType.Commercial;
                            }
                            else if (bpd.m_AllowedManufactured != Resource.NoResource || bpd.m_AllowedStored != Resource.NoResource)
                            {
                                zone = BuildingZoneType.Industrial;
                            }
                        }

                        if (zone == BuildingZoneType.None && important != ImportantBuildingKind.None)
                        {
                            zone = BuildingZoneType.Other;
                        }

                        meta = new PrefabBuildingMeta
                        {
                            ZoneType = zone,
                            ImportantKind = important,
                            FootprintXZ = footprint,
                        };
                        s_PrefabCache[prefab] = meta;
                    }

                    zoneType = meta.ZoneType;
                    importantKind = meta.ImportantKind;
                    footprintXZ = meta.FootprintXZ;
                }
            }

            if (zoneType == BuildingZoneType.None)
            {
                if (em.HasComponent<OfficeProperty>(entity))
                {
                    zoneType = BuildingZoneType.Office;
                }
                else if (em.HasComponent<IndustrialProperty>(entity) ||
                         em.HasComponent<ExtractorProperty>(entity) ||
                         em.HasComponent<StorageProperty>(entity))
                {
                    zoneType = BuildingZoneType.Industrial;
                }
                else if (em.HasComponent<ResidentialProperty>(entity))
                {
                    zoneType = BuildingZoneType.Residential;
                }
                else if (em.HasComponent<CommercialProperty>(entity))
                {
                    zoneType = BuildingZoneType.Commercial;
                }
                else
                {
                    zoneType = BuildingZoneType.Other;
                }
            }

            if (em.HasComponent<Signature>(entity))
            {
                importantKind |= ImportantBuildingKind.Signature;
            }
            if (em.HasComponent<Game.Objects.UniqueObject>(entity))
            {
                importantKind |= ImportantBuildingKind.Unique;
            }
            if (em.HasComponent<CityServiceUpkeep>(entity) || em.HasComponent<Game.Buildings.ServiceUpgrade>(entity))
            {
                importantKind |= ImportantBuildingKind.Service;
            }
        }
    }
}
