using System.Collections.Generic;
using System.Diagnostics;
using Game.Areas;
using Game.Buildings;
using Game.Common;
using Game.Net;
using Game.Objects;
using Unity.Entities;

namespace BulkDelete
{
    internal static partial class CascadePlanner
    {
        /// <summary>
        /// Groups the plan into facilities. A member is owned by the root it hangs off through
        /// Attached/Owner; anything that cannot be traced back to a root becomes its own unit, so a
        /// loose object is still never reported as part of somebody else's building.
        /// </summary>
        internal static List<DeletionUnit> BuildUnits(EntityManager em, DeletionPlan plan)
        {
            if (plan == null) return new List<DeletionUnit>();
            var preparation = new UnitPreparation(plan);
            while (!preparation.Complete) preparation.Advance(em, int.MaxValue, long.MaxValue);
            return preparation.ApplyTo(em, plan);
        }

        internal sealed class UnitPreparation
        {
            private readonly DeletionPlan m_Source;
            private readonly Dictionary<Entity, Entity> m_ParentOf = new Dictionary<Entity, Entity>();
            private readonly Dictionary<Entity, Entity> m_MemberRoots = new Dictionary<Entity, Entity>();
            private readonly Dictionary<Entity, DeletionUnit> m_Units = new Dictionary<Entity, DeletionUnit>();
            // Only managed plan data survives a frame. Each ECS lookup and buffer read is local
            // to the update that processes that parent or member.
            private HashSet<Entity>.Enumerator m_SubmittedParents;
            private HashSet<Entity>.Enumerator m_RootParents;
            private HashSet<Entity>.Enumerator m_Members;

            internal bool Indexing { get; private set; } = true;
            internal bool Complete { get; private set; }

            internal UnitPreparation(DeletionPlan source)
            {
                m_Source = source;
                m_SubmittedParents = source.Submitted.GetEnumerator();
                m_RootParents = source.Roots.GetEnumerator();
                m_Members = source.Submitted.GetEnumerator();
            }

            internal void Advance(EntityManager em, int limit, long deadline)
            {
                if (Indexing)
                {
                    do
                    {
                        if (m_SubmittedParents.MoveNext())
                            IndexParent(em, m_SubmittedParents.Current, m_ParentOf);
                        else if (m_RootParents.MoveNext())
                        {
                            Entity parent = m_RootParents.Current;
                            if (!m_Source.Submitted.Contains(parent)) IndexParent(em, parent, m_ParentOf);
                        }
                        else
                        {
                            Indexing = false;
                            break;
                        }
                    } while (--limit > 0 && Stopwatch.GetTimestamp() < deadline);
                    return;
                }

                do
                {
                    if (!m_Members.MoveNext())
                    {
                        Complete = true;
                        break;
                    }
                    Entity entity = m_Members.Current;
                    Entity root = FindUnitRoot(em, entity, m_Source.Roots, m_ParentOf);
                    m_MemberRoots.Add(entity, root);
                    AddMember(m_Units, root, entity);
                } while (--limit > 0 && Stopwatch.GetTimestamp() < deadline);
            }

            internal List<DeletionUnit> ApplyTo(EntityManager em, DeletionPlan plan)
            {
                // These groupings size batch windows and describe remainders. The live plan and
                // per-batch review still decide what can be captured or written.
                Dictionary<Entity, DeletionUnit> units = m_Units;
                if (plan != m_Source &&
                    (!plan.Roots.SetEquals(m_Source.Roots) || !plan.Submitted.SetEquals(m_Source.Submitted)))
                {
                    units = new Dictionary<Entity, DeletionUnit>();
                    foreach (Entity entity in plan.Submitted)
                    {
                        Entity root = entity;
                        if (!plan.Roots.Contains(entity) &&
                            (!m_MemberRoots.TryGetValue(entity, out root) ||
                             (root != entity && !plan.Roots.Contains(root))))
                        {
                            root = FindUnitRoot(em, entity, plan.Roots, m_ParentOf);
                        }
                        AddMember(units, root, entity);
                    }
                }

                var result = new List<DeletionUnit>(units.Values);
                result.Sort((a, b) => EntityOrder.ByIndex.Compare(a.Root, b.Root));
                plan.AdoptUnits(result);
                return result;
            }

            private static void AddMember(Dictionary<Entity, DeletionUnit> units, Entity root, Entity entity)
            {
                if (!units.TryGetValue(root, out DeletionUnit unit))
                {
                    unit = new DeletionUnit(root);
                    units.Add(root, unit);
                }
                unit.Members.Add(entity);
            }
        }

        // Many relations are stored on the parent, so use their buffers for the reverse lookup
        // when a child lacks an Attached or Owner component.
        private static void IndexParent(EntityManager em, Entity parent, Dictionary<Entity, Entity> parentOf)
        {
            if (!em.Exists(parent)) return;

            if (em.HasBuffer<InstalledUpgrade>(parent))
            {
                var upgrades = em.GetBuffer<InstalledUpgrade>(parent, true);
                for (int j = 0; j < upgrades.Length; j++) Link(parentOf, upgrades[j].m_Upgrade, parent);
            }
            if (em.HasBuffer<SubObject>(parent))
            {
                var subObjects = em.GetBuffer<SubObject>(parent, true);
                for (int j = 0; j < subObjects.Length; j++) Link(parentOf, subObjects[j].m_SubObject, parent);
            }
            if (em.HasBuffer<SubArea>(parent))
            {
                var subAreas = em.GetBuffer<SubArea>(parent, true);
                for (int j = 0; j < subAreas.Length; j++) Link(parentOf, subAreas[j].m_Area, parent);
            }
            if (em.HasBuffer<SubLane>(parent))
            {
                var subLanes = em.GetBuffer<SubLane>(parent, true);
                for (int j = 0; j < subLanes.Length; j++) Link(parentOf, subLanes[j].m_SubLane, parent);
            }
            if (em.HasBuffer<SubNet>(parent))
            {
                var subNets = em.GetBuffer<SubNet>(parent, true);
                for (int j = 0; j < subNets.Length; j++) Link(parentOf, subNets[j].m_SubNet, parent);
            }
        }

        private static void Link(Dictionary<Entity, Entity> parentOf, Entity child, Entity parent)
        {
            if (child == Entity.Null || child == parent) return;
            if (!parentOf.TryGetValue(child, out Entity earlier) || EntityOrder.ByIndex.Compare(parent, earlier) < 0)
                parentOf[child] = parent;
        }

        private static Entity FindUnitRoot(
            EntityManager em,
            Entity entity,
            HashSet<Entity> roots,
            Dictionary<Entity, Entity> parentOf)
        {
            if (roots.Contains(entity)) return entity;

            Entity current = entity;
            for (int depth = 0; depth < 4; depth++)
            {
                Entity parent = Entity.Null;
                if (em.HasComponent<Attached>(current))
                {
                    parent = em.GetComponentData<Attached>(current).m_Parent;
                }
                if ((parent == Entity.Null || !em.Exists(parent)) && em.HasComponent<Owner>(current))
                {
                    parent = em.GetComponentData<Owner>(current).m_Owner;
                }
                if (parent == Entity.Null || !em.Exists(parent))
                {
                    parentOf.TryGetValue(current, out parent);
                }
                if (parent == Entity.Null || !em.Exists(parent) || parent == current)
                {
                    break;
                }
                if (roots.Contains(parent))
                {
                    return parent;
                }
                current = parent;
            }

            return entity;
        }
    }
}
