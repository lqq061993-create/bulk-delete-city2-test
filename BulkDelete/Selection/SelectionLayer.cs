using Game.Common;
using Game.Creatures;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Simulation;
using Game.Vehicles;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace BulkDelete
{
    public static partial class SelectionCollector
    {
        private static bool TryGetTerrain(World world, out TerrainHeightData data)
        {
            var terrain = world?.GetExistingSystemManaged<TerrainSystem>();
            data = terrain != null ? terrain.GetHeightData(false) : default(TerrainHeightData);
            return data.isCreated;
        }

        private static void ReleaseTerrainReader(World world, bool hasTerrain)
        {
            if (!hasTerrain || world == null) return;
            world.GetExistingSystemManaged<TerrainSystem>()?.AddCPUHeightReader(default(JobHandle));
        }

        private static bool IsEntityUnderground(
            EntityManager em,
            Entity entity,
            bool isNetwork,
            bool isMoving,
            bool hasTerrainData,
            ref TerrainHeightData terrainData)
        {
            if (isNetwork)
            {
                if (HasTunnelComposition(em, entity) || HasConnectedTunnelEdge(em, entity))
                {
                    return true;
                }

                bool isRoad = em.HasComponent<Road>(entity);
                if (!isRoad && em.HasComponent<Game.Net.WaterPipeConnection>(entity))
                {
                    return true;
                }

                if (em.HasComponent<Game.Net.Elevation>(entity))
                {
                    float2 e = em.GetComponentData<Game.Net.Elevation>(entity).m_Elevation;
                    if (!isRoad)
                    {
                        if ((e.x < -0.5f && e.y < -0.5f) ||
                            (math.min(e.x, e.y) < -1.5f && (e.x + e.y) < -1.5f))
                        {
                            return true;
                        }
                    }
                    else if (!em.HasComponent<Composition>(entity) && e.x <= -9.5f && e.y <= -9.5f)
                    {
                        return true;
                    }
                }

                return false;
            }

            if (em.HasComponent<Game.Objects.Elevation>(entity))
            {
                Game.Objects.Elevation objElev = em.GetComponentData<Game.Objects.Elevation>(entity);
                if (objElev.m_Elevation < -1.25f && (objElev.m_Flags & ElevationFlags.Lowered) == 0)
                {
                    return true;
                }
            }

            if (isMoving)
            {
                if (TryGetMovingLaneEntity(em, entity, out Entity laneEntity))
                {
                    if (HasTunnelComposition(em, laneEntity))
                    {
                        return true;
                    }

                    bool hasNetAuthoritativeOwner = false;
                    if (em.HasComponent<Owner>(laneEntity))
                    {
                        Entity laneOwner = em.GetComponentData<Owner>(laneEntity).m_Owner;
                        if (laneOwner != Entity.Null && em.Exists(laneOwner))
                        {
                            if (HasTunnelComposition(em, laneOwner) || HasConnectedTunnelEdge(em, laneOwner))
                            {
                                return true;
                            }

                            hasNetAuthoritativeOwner =
                                em.HasComponent<Edge>(laneOwner) ||
                                em.HasComponent<Game.Net.Node>(laneOwner) ||
                                em.HasComponent<Composition>(laneOwner) ||
                                em.HasComponent<Orphan>(laneOwner);
                        }
                    }

                    if (hasNetAuthoritativeOwner)
                    {
                        return false;
                    }
                }

                if (hasTerrainData && em.HasComponent<Transform>(entity))
                {
                    float3 pos = em.GetComponentData<Transform>(entity).m_Position;
                    float terrainY = TerrainUtils.SampleHeight(ref terrainData, pos);
                    if (pos.y < terrainY - 6.0f)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryGetMovingLaneEntity(EntityManager em, Entity entity, out Entity laneEntity)
        {
            laneEntity = Entity.Null;
            if (em.HasComponent<CarCurrentLane>(entity))
            {
                Entity lane = em.GetComponentData<CarCurrentLane>(entity).m_Lane;
                if (lane != Entity.Null && em.Exists(lane))
                {
                    laneEntity = lane;
                    return true;
                }
            }
            if (em.HasComponent<ParkedCar>(entity))
            {
                Entity lane = em.GetComponentData<ParkedCar>(entity).m_Lane;
                if (lane != Entity.Null && em.Exists(lane))
                {
                    laneEntity = lane;
                    return true;
                }
            }
            if (em.HasComponent<HumanCurrentLane>(entity))
            {
                Entity lane = em.GetComponentData<HumanCurrentLane>(entity).m_Lane;
                if (lane != Entity.Null && em.Exists(lane))
                {
                    laneEntity = lane;
                    return true;
                }
            }
            if (em.HasComponent<AnimalCurrentLane>(entity))
            {
                Entity lane = em.GetComponentData<AnimalCurrentLane>(entity).m_Lane;
                if (lane != Entity.Null && em.Exists(lane))
                {
                    laneEntity = lane;
                    return true;
                }
            }
            if (em.HasComponent<WatercraftCurrentLane>(entity))
            {
                Entity lane = em.GetComponentData<WatercraftCurrentLane>(entity).m_Lane;
                if (lane != Entity.Null && em.Exists(lane))
                {
                    laneEntity = lane;
                    return true;
                }
            }
            if (em.HasComponent<TrainCurrentLane>(entity))
            {
                TrainCurrentLane tcl = em.GetComponentData<TrainCurrentLane>(entity);
                if (tcl.m_Front.m_Lane != Entity.Null && em.Exists(tcl.m_Front.m_Lane))
                {
                    laneEntity = tcl.m_Front.m_Lane;
                    return true;
                }
                if (tcl.m_Rear.m_Lane != Entity.Null && em.Exists(tcl.m_Rear.m_Lane))
                {
                    laneEntity = tcl.m_Rear.m_Lane;
                    return true;
                }
            }
            if (em.HasComponent<ParkedTrain>(entity))
            {
                ParkedTrain pt = em.GetComponentData<ParkedTrain>(entity);
                if (pt.m_FrontLane != Entity.Null && em.Exists(pt.m_FrontLane))
                {
                    laneEntity = pt.m_FrontLane;
                    return true;
                }
                if (pt.m_RearLane != Entity.Null && em.Exists(pt.m_RearLane))
                {
                    laneEntity = pt.m_RearLane;
                    return true;
                }
            }
            return false;
        }

        private static bool HasTunnelComposition(EntityManager em, Entity entity)
        {
            if (em.HasComponent<Composition>(entity))
            {
                Entity comp = em.GetComponentData<Composition>(entity).m_Edge;
                if (comp != Entity.Null && em.Exists(comp) && em.HasComponent<NetCompositionData>(comp))
                {
                    if ((em.GetComponentData<NetCompositionData>(comp).m_Flags.m_General & CompositionFlags.General.Tunnel) != 0)
                    {
                        return true;
                    }
                }
            }

            if (em.HasComponent<Orphan>(entity))
            {
                Entity comp = em.GetComponentData<Orphan>(entity).m_Composition;
                if (comp != Entity.Null && em.Exists(comp) && em.HasComponent<NetCompositionData>(comp))
                {
                    if ((em.GetComponentData<NetCompositionData>(comp).m_Flags.m_General & CompositionFlags.General.Tunnel) != 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool HasConnectedTunnelEdge(EntityManager em, Entity entity)
        {
            if (!em.HasComponent<Game.Net.Node>(entity) || em.HasComponent<Composition>(entity) || !em.HasBuffer<ConnectedEdge>(entity))
            {
                return false;
            }

            DynamicBuffer<ConnectedEdge> edges = em.GetBuffer<ConnectedEdge>(entity, true);
            int edgeCount = 0;
            int tunnelEdgeCount = 0;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (edge == Entity.Null || !em.Exists(edge))
                {
                    continue;
                }

                edgeCount++;
                if (HasTunnelComposition(em, edge))
                {
                    tunnelEdgeCount++;
                }
            }

            if (edgeCount == 0 || tunnelEdgeCount == 0)
            {
                return false;
            }

            if (tunnelEdgeCount == edgeCount)
            {
                return true;
            }

            if (em.HasComponent<Game.Net.Elevation>(entity))
            {
                float2 e = em.GetComponentData<Game.Net.Elevation>(entity).m_Elevation;
                if (e.x < -0.5f && e.y < -0.5f)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
