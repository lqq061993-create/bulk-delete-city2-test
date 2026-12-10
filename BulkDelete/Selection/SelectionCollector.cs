using System.Collections.Generic;
using Colossal.Collections;
using Game.Areas;
using Game.Common;
using Game.Creatures;
using Game.Net;
using Game.Objects;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace BulkDelete
{
    public static partial class SelectionCollector
    {
        private static readonly HashSet<Entity> s_ScratchSeen = new HashSet<Entity>();

        public static SelectionResult Collect(
            World world,
            EntityManager em,
            MarqueeShapeXZ shape,
            SelectionFilterMask mask,
            SafetyOptions safety,
            bool undergroundView = false,
            bool includeCascade = true,
            IReadOnlyCollection<Entity> excluded = null,
            int previewCandidateLimit = 0)
        {
            var result = new SelectionResult { Shape = shape, Safety = safety };
            if (excluded != null)
            {
                foreach (Entity e in excluded)
                {
                    if (e != Entity.Null)
                    {
                        result.ManuallyExcluded.Add(e);
                    }
                }
            }

            if (world == null || !shape.IsUsable())
            {
                return result;
            }

            bool livePreview = previewCandidateLimit > 0;
            if (shape.IsBrush && !livePreview)
            {
                result.BrushCollection = (world, mask, safety, undergroundView);
            }
            if (mask == SelectionFilterMask.None)
            {
                return result;
            }

            HashSet<Entity> seen = s_ScratchSeen;
            seen.Clear();
            foreach (Entity ex in result.ManuallyExcluded)
            {
                seen.Add(ex);
            }

            bool needStaticTree = (mask & (SelectionFilterMask.Buildings |
                                           SelectionFilterMask.AllZones |
                                           SelectionFilterMask.Trees |
                                           SelectionFilterMask.Props |
                                           SelectionFilterMask.Decals)) != 0;

            bool needMovingTree = (mask & SelectionFilterMask.Moving) != 0;
            bool needNetTree = (mask & SelectionFilterMask.Networks) != 0;
            bool needAreaTree = !undergroundView && (mask & SelectionFilterMask.Areas) != 0;
            int candidateLimit = livePreview ? previewCandidateLimit : int.MaxValue;
            var objectSearch = needStaticTree || needMovingTree
                ? world.GetExistingSystemManaged<Game.Objects.SearchSystem>()
                : null;
            var netSearch = needNetTree ? world.GetExistingSystemManaged<Game.Net.SearchSystem>() : null;
            var areaSearch = needAreaTree ? world.GetExistingSystemManaged<Game.Areas.SearchSystem>() : null;
            int remainingTrees = (objectSearch != null && needStaticTree ? 1 : 0)
                + (objectSearch != null && needMovingTree ? 1 : 0)
                + (netSearch != null ? 1 : 0)
                + (areaSearch != null ? 1 : 0);

            int NextTreeLimit()
            {
                if (!livePreview) return candidateLimit;
                // Let all available trees contribute, passing any unused allowance to the next tree.
                int share = (candidateLimit - result.RawHits) / remainingTrees--;
                return result.RawHits + System.Math.Max(1, share);
            }

            TerrainSystem terrainSystem = needMovingTree ? world.GetExistingSystemManaged<TerrainSystem>() : null;
            TerrainHeightData terrainData = default(TerrainHeightData);
            bool hasTerrainData = false;
            if (terrainSystem != null && needMovingTree)
            {
                terrainData = terrainSystem.GetHeightData(false);
                hasTerrainData = terrainData.isCreated;
            }

            try
            {
                if (objectSearch != null && needStaticTree)
                {
                    NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = objectSearch.GetStaticSearchTree(true, out JobHandle deps);
                    deps.Complete();
                    EntityTreeIterator iterator = new EntityTreeIterator(
                        em, shape, mask, safety, seen, result, isNetTree: false,
                        undergroundView: undergroundView, hasTerrainData: hasTerrainData, terrainData: terrainData,
                        candidateLimit: NextTreeLimit());
                    tree.Iterate(ref iterator);
                    objectSearch.AddStaticSearchTreeReader(default(JobHandle));
                }

                if (objectSearch != null && needMovingTree && result.RawHits < candidateLimit)
                {
                    NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = objectSearch.GetMovingSearchTree(true, out JobHandle deps);
                    deps.Complete();
                    EntityTreeIterator iterator = new EntityTreeIterator(
                        em, shape, mask, safety, seen, result, isNetTree: false,
                        undergroundView: undergroundView, hasTerrainData: hasTerrainData, terrainData: terrainData,
                        candidateLimit: NextTreeLimit());
                    tree.Iterate(ref iterator);
                    objectSearch.AddMovingSearchTreeReader(default(JobHandle));
                }

                // Fallback query captures parked/stopped vehicles (ParkedCar, ParkedTrain, Stopped)
                // and idle/queued pedestrians not indexed in MovingSearchTree. The locked
                // selection still scans these; a drag never scans moving objects citywide.
                if (needMovingTree && !livePreview)
                {
                    EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
                    {
                        Any = new[]
                        {
                            ComponentType.ReadOnly<Vehicle>(),
                            ComponentType.ReadOnly<Creature>(),
                            ComponentType.ReadOnly<Moving>(),
                        },
                        None = new[]
                        {
                            ComponentType.ReadOnly<Deleted>(),
                            ComponentType.ReadOnly<Temp>(),
                            ComponentType.ReadOnly<Hidden>(),
                            ComponentType.ReadOnly<Overridden>(),
                            ComponentType.ReadOnly<Unspawned>(),
                        },
                    });
                    try
                    {
                        using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
                        {
                            for (int i = 0; i < entities.Length; i++)
                            {
                                Entity e = entities[i];
                                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<Transform>(e))
                                {
                                    continue;
                                }

                                float3 pos = em.GetComponentData<Transform>(e).m_Position;
                                if (!shape.ContainsPoint(new CoordXZ(pos.x, pos.z)))
                                {
                                    continue;
                                }

                                Entity root = ResolvePickRoot(em, e);
                                if (root == Entity.Null || !em.Exists(root))
                                {
                                    continue;
                                }

                                if (!seen.Add(root))
                                {
                                    continue;
                                }

                                result.RawHits++;

                                if (TryPreRejectEntity(
                                    em,
                                    root,
                                    in shape,
                                    mask,
                                    in safety,
                                    isNetTree: false))
                                {
                                    continue;
                                }

                                EntityFlagsSnapshot snap = BuildSnapshot(em, root, hasTerrainData, ref terrainData);
                                FilterSkipReason reason = SelectionClassifier.Evaluate(in snap, mask, in safety, undergroundView, out SelectionCategory category);
                                if (reason != FilterSkipReason.Accepted)
                                {
                                    continue;
                                }

                                if (!MatchesEntityGeometry(em, root, in shape, default(QuadTreeBoundsXZ), in snap))
                                {
                                    continue;
                                }

                                AddItem(em, result, root, category, in snap);
                            }
                        }
                    }
                    finally
                    {
                        query.Dispose();
                    }
                }
            }
            finally
            {
                if (terrainSystem != null && needMovingTree)
                {
                    terrainSystem.AddCPUHeightReader(default(JobHandle));
                }
            }

            if (netSearch != null && result.RawHits < candidateLimit)
            {
                NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = netSearch.GetNetSearchTree(true, out JobHandle deps);
                deps.Complete();
                EntityTreeIterator iterator = new EntityTreeIterator(
                    em, shape, mask, safety, seen, result, isNetTree: true,
                    undergroundView: undergroundView, hasTerrainData: false, terrainData: default(TerrainHeightData),
                    candidateLimit: NextTreeLimit());
                tree.Iterate(ref iterator);
                netSearch.AddNetSearchTreeReader(default(JobHandle));
            }

            if (areaSearch != null && result.RawHits < candidateLimit)
            {
                NativeQuadTree<AreaSearchItem, QuadTreeBoundsXZ> tree = areaSearch.GetSearchTree(true, out JobHandle deps);
                deps.Complete();
                AreaTreeIterator iterator = new AreaTreeIterator(
                    em, shape, mask, safety, seen, result, undergroundView, NextTreeLimit());
                tree.Iterate(ref iterator);
                areaSearch.AddSearchTreeReader(default(JobHandle));
            }

            if (includeCascade) BuildDeletionPlan(em, result);
            return result;
        }

        private struct EntityTreeIterator : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            private readonly EntityManager m_EntityManager;
            private readonly MarqueeShapeXZ m_Shape;
            private readonly SelectionFilterMask m_Mask;
            private readonly SafetyOptions m_Safety;
            private readonly HashSet<Entity> m_Seen;
            private readonly SelectionResult m_Result;
            private readonly bool m_IsNetTree;
            private readonly bool m_UndergroundView;
            private readonly bool m_HasTerrainData;
            private readonly int m_CandidateLimit;
            private TerrainHeightData m_TerrainData;

            public EntityTreeIterator(
                EntityManager em,
                MarqueeShapeXZ shape,
                SelectionFilterMask mask,
                SafetyOptions safety,
                HashSet<Entity> seen,
                SelectionResult result,
                bool isNetTree,
                bool undergroundView,
                bool hasTerrainData,
                TerrainHeightData terrainData,
                int candidateLimit)
            {
                m_EntityManager = em;
                m_Shape = shape;
                m_Mask = mask;
                m_Safety = safety;
                m_Seen = seen;
                m_Result = result;
                m_IsNetTree = isNetTree;
                m_UndergroundView = undergroundView;
                m_HasTerrainData = hasTerrainData;
                m_TerrainData = terrainData;
                m_CandidateLimit = candidateLimit;
            }

            public bool Intersect(QuadTreeBoundsXZ bounds)
            {
                return m_Result.RawHits < m_CandidateLimit && m_Shape.IntersectsAabb(
                    bounds.m_Bounds.min.x, bounds.m_Bounds.max.x,
                    bounds.m_Bounds.min.z, bounds.m_Bounds.max.z);
            }

            public void Iterate(QuadTreeBoundsXZ bounds, Entity item)
            {
                if (m_Result.RawHits >= m_CandidateLimit) return;
                m_Result.RawHits++;
                if (m_Result.RawHits == m_CandidateLimit && m_CandidateLimit != int.MaxValue)
                    m_Result.PreviewLimited = true;

                if (!m_Shape.IntersectsAabb(
                    bounds.m_Bounds.min.x, bounds.m_Bounds.max.x,
                    bounds.m_Bounds.min.z, bounds.m_Bounds.max.z))
                {
                    return;
                }

                if (!m_IsNetTree && IsMovingEntity(m_EntityManager, item))
                {
                    item = ResolvePickRoot(m_EntityManager, item);
                    if (item == Entity.Null)
                    {
                        return;
                    }
                }

                if (!m_Seen.Add(item))
                {
                    return;
                }

                if (TryPreRejectEntity(
                    m_EntityManager,
                    item,
                    in m_Shape,
                    m_Mask,
                    in m_Safety,
                    m_IsNetTree))
                {
                    return;
                }

                EntityFlagsSnapshot snap = BuildSnapshot(m_EntityManager, item, m_HasTerrainData, ref m_TerrainData);
                FilterSkipReason reason = SelectionClassifier.Evaluate(in snap, m_Mask, in m_Safety, m_UndergroundView, out SelectionCategory category);
                if (reason != FilterSkipReason.Accepted)
                {
                    return;
                }

                if (!MatchesEntityGeometry(m_EntityManager, item, in m_Shape, bounds, in snap))
                {
                    return;
                }

                AddItem(m_EntityManager, m_Result, item, category, in snap);
            }
        }

        private struct AreaTreeIterator : INativeQuadTreeIterator<AreaSearchItem, QuadTreeBoundsXZ>
        {
            private readonly EntityManager m_EntityManager;
            private readonly MarqueeShapeXZ m_Shape;
            private readonly SelectionFilterMask m_Mask;
            private readonly SafetyOptions m_Safety;
            private readonly HashSet<Entity> m_Seen;
            private readonly SelectionResult m_Result;
            private readonly bool m_UndergroundView;
            private readonly int m_CandidateLimit;

            public AreaTreeIterator(
                EntityManager em,
                MarqueeShapeXZ shape,
                SelectionFilterMask mask,
                SafetyOptions safety,
                HashSet<Entity> seen,
                SelectionResult result,
                bool undergroundView, int candidateLimit)
            {
                m_EntityManager = em;
                m_Shape = shape;
                m_Mask = mask;
                m_Safety = safety;
                m_Seen = seen;
                m_Result = result;
                m_UndergroundView = undergroundView;
                m_CandidateLimit = candidateLimit;
            }

            public bool Intersect(QuadTreeBoundsXZ bounds)
            {
                return m_Result.RawHits < m_CandidateLimit && m_Shape.IntersectsAabb(
                    bounds.m_Bounds.min.x, bounds.m_Bounds.max.x,
                    bounds.m_Bounds.min.z, bounds.m_Bounds.max.z);
            }

            public void Iterate(QuadTreeBoundsXZ bounds, AreaSearchItem item)
            {
                if (m_Result.RawHits >= m_CandidateLimit) return;
                m_Result.RawHits++;
                if (m_Result.RawHits == m_CandidateLimit && m_CandidateLimit != int.MaxValue)
                    m_Result.PreviewLimited = true;
                Entity area = item.m_Area;
                if (area == Entity.Null || m_Seen.Contains(area))
                {
                    return;
                }

                if (!m_EntityManager.Exists(area) ||
                    m_EntityManager.HasComponent<Deleted>(area) ||
                    m_EntityManager.HasComponent<Hidden>(area) ||
                    m_EntityManager.HasComponent<Temp>(area) ||
                    m_EntityManager.HasComponent<Overridden>(area))
                {
                    m_Seen.Add(area);
                    return;
                }

                if (m_EntityManager.HasComponent<MapTile>(area) ||
                    m_EntityManager.HasComponent<District>(area) ||
                    m_EntityManager.HasComponent<OverlayDistrict>(area))
                {
                    m_Seen.Add(area);
                    return;
                }

                if (!m_EntityManager.HasBuffer<Game.Areas.Node>(area) ||
                    !m_EntityManager.HasBuffer<Triangle>(area))
                {
                    return;
                }

                DynamicBuffer<Game.Areas.Node> nodes = m_EntityManager.GetBuffer<Game.Areas.Node>(area, true);
                DynamicBuffer<Triangle> triangles = m_EntityManager.GetBuffer<Triangle>(area, true);
                if (item.m_Triangle < 0 || item.m_Triangle >= triangles.Length)
                {
                    return;
                }

                int3 idx = triangles[item.m_Triangle].m_Indices;
                if (idx.x < 0 || idx.y < 0 || idx.z < 0 ||
                    idx.x >= nodes.Length || idx.y >= nodes.Length || idx.z >= nodes.Length)
                {
                    return;
                }

                float3 a = nodes[idx.x].m_Position;
                float3 b = nodes[idx.y].m_Position;
                float3 c = nodes[idx.z].m_Position;
                if (!m_Shape.IntersectsTriangle(
                    new CoordXZ(a.x, a.z),
                    new CoordXZ(b.x, b.z),
                    new CoordXZ(c.x, c.z)))
                {
                    return;
                }

                if (!m_Seen.Add(area))
                {
                    return;
                }

                EntityFlagsSnapshot snap = BuildSnapshot(m_EntityManager, area);
                FilterSkipReason reason = SelectionClassifier.Evaluate(in snap, m_Mask, in m_Safety, m_UndergroundView, out SelectionCategory category);
                if (reason != FilterSkipReason.Accepted)
                {
                    return;
                }

                AddItem(m_EntityManager, m_Result, area, category, in snap);
            }
        }
    }
}
