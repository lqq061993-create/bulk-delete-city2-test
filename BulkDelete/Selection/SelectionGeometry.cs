using Colossal.Mathematics;
using Game.Areas;
using Game.Common;
using Game.Creatures;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Game.Vehicles;
using Unity.Entities;
using Unity.Mathematics;

namespace BulkDelete
{
    public static partial class SelectionCollector
    {
        public static bool TryGetEntityCenter(EntityManager em, Entity entity, out float3 center, out float approxRadius)
        {
            center = default(float3);
            approxRadius = 1.5f;

            if (entity == Entity.Null || !em.Exists(entity))
            {
                return false;
            }

            if (em.HasComponent<Transform>(entity))
            {
                center = em.GetComponentData<Transform>(entity).m_Position;
                if (em.HasComponent<PrefabRef>(entity))
                {
                    Entity prefab = em.GetComponentData<PrefabRef>(entity).m_Prefab;
                    if (prefab != Entity.Null && em.Exists(prefab) && em.HasComponent<ObjectGeometryData>(prefab))
                    {
                        float3 size = em.GetComponentData<ObjectGeometryData>(prefab).m_Size;
                        approxRadius = math.clamp(math.max(size.x, size.z) * 0.5f, 0.75f, 60f);
                    }
                }
                return true;
            }

            if (em.HasComponent<Curve>(entity))
            {
                Curve curve = em.GetComponentData<Curve>(entity);
                center = MathUtils.Position(curve.m_Bezier, 0.5f);
                approxRadius = 3f;
                return true;
            }

            if (em.HasComponent<Game.Net.Node>(entity))
            {
                center = em.GetComponentData<Game.Net.Node>(entity).m_Position;
                approxRadius = 2.5f;
                return true;
            }

            if (em.HasBuffer<Game.Areas.Node>(entity))
            {
                DynamicBuffer<Game.Areas.Node> nodes = em.GetBuffer<Game.Areas.Node>(entity, true);
                if (nodes.Length > 0)
                {
                    float3 sum = default(float3);
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        sum += nodes[i].m_Position;
                    }
                    center = sum / nodes.Length;
                    approxRadius = 4f;
                    return true;
                }
            }

            return false;
        }

        private static bool IntersectsBezierXZ(in MarqueeShapeXZ shape, Bezier4x3 bezier, int steps)
        {
            float3 prev = bezier.a;
            for (int i = 1; i <= steps; i++)
            {
                float3 curr = MathUtils.Position(bezier, i / (float)steps);
                if (shape.IntersectsSegment(new CoordXZ(prev.x, prev.z), new CoordXZ(curr.x, curr.z)))
                {
                    return true;
                }
                prev = curr;
            }
            return false;
        }

        private static bool IntersectsSegmentXZ(in MarqueeShapeXZ shape, Game.Net.Segment seg) =>
            IntersectsRoadStripXZ(in shape, seg.m_Left, seg.m_Right, maxSplits: 6);

        private static bool IntersectsRoadStripXZ(
            in MarqueeShapeXZ shape, Bezier4x3 left, Bezier4x3 right, int maxSplits)
        {
            Bounds3 leftBounds = MathUtils.Bounds(left);
            Bounds3 rightBounds = MathUtils.Bounds(right);
            float2 min = math.min(leftBounds.min.xz, rightBounds.min.xz);
            float2 max = math.max(leftBounds.max.xz, rightBounds.max.xz);
            if (max.x < shape.MinX || min.x > shape.MaxX || max.y < shape.MinZ || min.y > shape.MaxZ)
            {
                return false;
            }

            if (maxSplits > 0 && (!IsFlatInXZ(left) || !IsFlatInXZ(right)))
            {
                MathUtils.Divide(left, out Bezier4x3 leftStart, out Bezier4x3 leftEnd, 0.5f);
                MathUtils.Divide(right, out Bezier4x3 rightStart, out Bezier4x3 rightEnd, 0.5f);
                return IntersectsRoadStripXZ(in shape, leftStart, rightStart, maxSplits - 1) ||
                       IntersectsRoadStripXZ(in shape, leftEnd, rightEnd, maxSplits - 1);
            }

            // Test the pavement between the two borders so a box inside a wide road still hits it.
            var startLeft = new CoordXZ(left.a.x, left.a.z);
            var startRight = new CoordXZ(right.a.x, right.a.z);
            var endLeft = new CoordXZ(left.d.x, left.d.z);
            var endRight = new CoordXZ(right.d.x, right.d.z);
            return shape.IntersectsTriangle(startLeft, startRight, endRight) ||
                   shape.IntersectsTriangle(startLeft, endRight, endLeft);
        }

        private static bool IsFlatInXZ(Bezier4x3 curve)
        {
            const float maxErrorSquared = 0.25f * 0.25f;
            float2 start = curve.a.xz;
            float2 end = curve.d.xz;
            return math.distancesq(curve.b.xz, math.lerp(start, end, 1f / 3f)) <= maxErrorSquared &&
                   math.distancesq(curve.c.xz, math.lerp(start, end, 2f / 3f)) <= maxErrorSquared;
        }

        private static bool TryPreRejectEntity(
            EntityManager em,
            Entity item,
            in MarqueeShapeXZ shape,
            SelectionFilterMask mask,
            in SafetyOptions safety,
            bool isNetTree)
        {
            if (item == Entity.Null || !em.Exists(item) ||
                em.HasComponent<Deleted>(item) ||
                em.HasComponent<Hidden>(item) ||
                em.HasComponent<Temp>(item) ||
                em.HasComponent<Overridden>(item) ||
                em.HasComponent<Game.Common.Terrain>(item) ||
                (em.HasComponent<Game.Areas.Terrain>(item) && !IsSafeAreaEntity(em, item)) ||
                em.HasComponent<Placeholder>(item) ||
                em.HasComponent<Game.Objects.Marker>(item) ||
                em.HasComponent<Game.Net.Marker>(item))
            {
                return true;
            }

            if (IsProtectedArea(em, item))
            {
                return true;
            }

            if (safety.ProtectOutsideConnections && IsOutsideConnection(em, item))
            {
                return true;
            }

            if (!isNetTree && (em.HasComponent<Moving>(item) || em.HasComponent<Vehicle>(item) || em.HasComponent<Creature>(item)))
            {
                if ((mask & SelectionFilterMask.Moving) == 0 || em.HasComponent<Unspawned>(item))
                {
                    return true;
                }

                if (em.HasComponent<Transform>(item))
                {
                    float3 pos = em.GetComponentData<Transform>(item).m_Position;
                    if (!shape.ContainsPoint(new CoordXZ(pos.x, pos.z)))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (HasSelectionOwner(em, item))
            {
                return true;
            }

            bool isBuilding = !isNetTree && IsBuilding(em, item);
            if (!isBuilding && !(isNetTree && IsFenceEntity(em, item)) &&
                HasSelectionAttachment(em, item))
            {
                return true;
            }

            if (!isNetTree && !isBuilding)
            {
                if ((mask & SelectionFilterMask.Trees) == 0 &&
                    (em.HasComponent<Plant>(item) || em.HasComponent<Game.Objects.Tree>(item)) &&
                    !em.HasComponent<Pillar>(item))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesAreaGeometry(EntityManager em, Entity entity, in MarqueeShapeXZ shape)
        {
            if (!em.HasBuffer<Game.Areas.Node>(entity) || !em.HasBuffer<Triangle>(entity)) return false;
            var nodes = em.GetBuffer<Game.Areas.Node>(entity, true);
            var triangles = em.GetBuffer<Triangle>(entity, true);
            for (int i = 0; i < triangles.Length; i++)
            {
                int3 indices = triangles[i].m_Indices;
                if (indices.x < 0 || indices.y < 0 || indices.z < 0 ||
                    indices.x >= nodes.Length || indices.y >= nodes.Length || indices.z >= nodes.Length) continue;
                float3 a = nodes[indices.x].m_Position;
                float3 b = nodes[indices.y].m_Position;
                float3 c = nodes[indices.z].m_Position;
                if (shape.IntersectsTriangle(new CoordXZ(a.x, a.z), new CoordXZ(b.x, b.z), new CoordXZ(c.x, c.z))) return true;
            }
            return false;
        }

        private static bool MatchesEntityGeometry(
            EntityManager em,
            Entity entity,
            in MarqueeShapeXZ shape,
            QuadTreeBoundsXZ bounds,
            in EntityFlagsSnapshot snap)
        {
            if (em.HasComponent<Transform>(entity))
            {
                Transform t = em.GetComponentData<Transform>(entity);
                float3 pos = t.m_Position;
                if (snap.IsBuilding)
                {
                    float halfW = math.max(1f, snap.FootprintWidth) * 0.5f;
                    float halfD = math.max(1f, snap.FootprintDepth) * 0.5f;
                    float3 rx = math.mul(t.m_Rotation, new float3(halfW, 0f, 0f));
                    float3 rz = math.mul(t.m_Rotation, new float3(0f, 0f, halfD));
                    return shape.IntersectsOrientedRect(
                        new CoordXZ(pos.x, pos.z),
                        new CoordXZ(rx.x, rx.z),
                        new CoordXZ(rz.x, rz.z));
                }

                if (!snap.IsBuilding && !snap.IsNetwork && !snap.IsMoving && !snap.IsSafeArea && !snap.IsPlant &&
                    em.HasComponent<PrefabRef>(entity))
                {
                    Entity prefab = em.GetComponentData<PrefabRef>(entity).m_Prefab;
                    if (prefab != Entity.Null && em.Exists(prefab) && em.HasComponent<ObjectGeometryData>(prefab))
                    {
                        ObjectGeometryData ogd = em.GetComponentData<ObjectGeometryData>(prefab);
                        float3 sz = ogd.m_Size;
                        if (math.all(math.isfinite(sz)) && sz.x >= 0f && sz.z >= 0f && math.max(sz.x, sz.z) > 1.0f)
                        {
                            Bounds3 localBounds = ObjectUtils.GetBounds(ogd);
                            float3 centerPos = pos;
                            float halfW = sz.x * 0.5f;
                            float halfD = sz.z * 0.5f;
                            if (math.all(math.isfinite(localBounds.min)) &&
                                math.all(math.isfinite(localBounds.max)) &&
                                localBounds.max.x >= localBounds.min.x &&
                                localBounds.max.z >= localBounds.min.z)
                            {
                                float3 localCenter = (localBounds.min + localBounds.max) * 0.5f;
                                centerPos += math.mul(t.m_Rotation, new float3(localCenter.x, 0f, localCenter.z));
                                halfW = (localBounds.max.x - localBounds.min.x) * 0.5f;
                                halfD = (localBounds.max.z - localBounds.min.z) * 0.5f;
                            }
                            if (em.HasComponent<CollisionVolumeData>(prefab))
                            {
                                float3 cvSize = em.GetComponentData<CollisionVolumeData>(prefab).m_Size;
                                if (math.all(math.isfinite(cvSize)) && cvSize.x >= 0f && cvSize.z >= 0f)
                                {
                                    halfW = math.max(halfW, cvSize.x * 0.5f);
                                    halfD = math.max(halfD, cvSize.z * 0.5f);
                                }
                            }
                            float3 rx = math.mul(t.m_Rotation, new float3(halfW, 0f, 0f));
                            float3 rz = math.mul(t.m_Rotation, new float3(0f, 0f, halfD));
                            return shape.IntersectsOrientedRect(
                                new CoordXZ(centerPos.x, centerPos.z),
                                new CoordXZ(rx.x, rx.z),
                                new CoordXZ(rz.x, rz.z));
                        }
                    }
                }

                return shape.ContainsPoint(new CoordXZ(pos.x, pos.z));
            }

            if (em.HasComponent<Curve>(entity))
            {
                Bezier4x3 bezier = em.GetComponentData<Curve>(entity).m_Bezier;
                if (IntersectsBezierXZ(in shape, bezier, 8))
                {
                    return true;
                }

                if (em.HasComponent<EdgeGeometry>(entity))
                {
                    EdgeGeometry eg = em.GetComponentData<EdgeGeometry>(entity);
                    if (IntersectsSegmentXZ(in shape, eg.m_Start) ||
                        IntersectsSegmentXZ(in shape, eg.m_End))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (em.HasComponent<Game.Net.Node>(entity))
            {
                float3 pos = em.GetComponentData<Game.Net.Node>(entity).m_Position;
                if (shape.ContainsPoint(new CoordXZ(pos.x, pos.z)))
                {
                    return true;
                }

                if (em.HasComponent<NodeGeometry>(entity))
                {
                    NodeGeometry ng = em.GetComponentData<NodeGeometry>(entity);
                    return shape.IntersectsAabb(
                        ng.m_Bounds.min.x, ng.m_Bounds.max.x,
                        ng.m_Bounds.min.z, ng.m_Bounds.max.z);
                }

                // Fallback small XZ radius when a network node lacks NodeGeometry bounds.
                return shape.IntersectsAabb(
                    pos.x - 1.5f, pos.x + 1.5f,
                    pos.z - 1.5f, pos.z + 1.5f);
            }

            return shape.IntersectsAabb(bounds.m_Bounds.min.x, bounds.m_Bounds.max.x, bounds.m_Bounds.min.z, bounds.m_Bounds.max.z);
        }
    }
}
