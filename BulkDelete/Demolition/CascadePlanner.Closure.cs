using System.Collections.Generic;
using Game.Areas;
using Game.Buildings;
using Game.Common;
using Game.Creatures;
using Game.Net;
using Game.Objects;
using Game.Routes;
using Game.Vehicles;
using Unity.Entities;

namespace BulkDelete
{
    internal static partial class CascadePlanner
    {
        private sealed class CascadeClosure
        {
            private readonly EntityManager m_Entities;
            private readonly Dictionary<Entity, bool> m_NodeCandidates = new Dictionary<Entity, bool>();
            private readonly Queue<(Entity Entity, bool Structural)> m_Pending;
            private readonly Dictionary<Entity, (Entity First, List<Entity> Others)> m_ParentsOf;

            internal readonly HashSet<Entity> Affected;
            internal readonly HashSet<Entity> StructuralAffected = new HashSet<Entity>();
            internal Dictionary<Entity, Entity> GeneratedChildOwners { get; private set; }
            internal IEnumerable<Entity> Nodes => m_NodeCandidates.Keys;

            internal CascadeClosure(EntityManager entities, HashSet<Entity> seeds, HashSet<Entity> nodeCandidates,
                bool recordApprovals)
            {
                m_Entities = entities;
                Affected = new HashSet<Entity>(seeds);
                m_Pending = new Queue<(Entity, bool)>(seeds.Count);
                if (recordApprovals)
                {
                    m_ParentsOf = new Dictionary<Entity, (Entity, List<Entity>)>();
                }
                foreach (Entity node in nodeCandidates)
                {
                    m_NodeCandidates.Add(node, true);
                }

                foreach (Entity root in EntityOrder.Sorted(seeds))
                {
                    bool structural = !entities.HasComponent<Moving>(root) &&
                                      !entities.HasComponent<Vehicle>(root) &&
                                      !entities.HasComponent<Creature>(root);
                    if (structural) StructuralAffected.Add(root);
                    m_Pending.Enqueue((root, structural));
                }
            }

            internal void PushParents(Entity entity, Stack<Entity> parents)
            {
                if (!m_ParentsOf.TryGetValue(entity, out var recorded)) return;
                parents.Push(recorded.First);
                if (recorded.Others == null) return;
                foreach (Entity parent in recorded.Others) parents.Push(parent);
            }

            internal void Discover()
            {
                while (m_Pending.Count > 0 || AdmitDisconnectedNodes())
                {
                    (Entity current, bool structural) = m_Pending.Dequeue();
                    if (m_Entities.HasBuffer<LayoutElement>(current))
                    {
                        var layout = m_Entities.GetBuffer<LayoutElement>(current, true);
                        for (int i = 0; i < layout.Length; i++)
                        {
                            EnqueueDependency(current, layout[i].m_Vehicle, structural);
                        }
                    }

                    // The game's owner cleanup removes these as well. They count toward impact,
                    // while new traffic alone does not invalidate a structural confirmation.
                    if (m_Entities.HasBuffer<SubRoute>(current))
                    {
                        var routes = m_Entities.GetBuffer<SubRoute>(current, true);
                        for (int i = 0; i < routes.Length; i++)
                        {
                            EnqueueDependency(current, routes[i].m_Route, false);
                        }
                    }
                    if (m_Entities.HasBuffer<OwnedVehicle>(current))
                    {
                        var vehicles = m_Entities.GetBuffer<OwnedVehicle>(current, true);
                        for (int i = 0; i < vehicles.Length; i++)
                        {
                            EnqueueDependency(current, vehicles[i].m_Vehicle, false);
                        }
                    }

                    if (m_Entities.HasBuffer<InstalledUpgrade>(current))
                    {
                        var upgrades = m_Entities.GetBuffer<InstalledUpgrade>(current, true);
                        for (int i = 0; i < upgrades.Length; i++)
                        {
                            EnqueueDependency(current, upgrades[i].m_Upgrade, structural);
                        }
                    }

                    if (m_Entities.HasBuffer<SubObject>(current))
                    {
                        DiscoverSubObjects(current, structural);
                    }

                    if (m_Entities.HasBuffer<SubArea>(current))
                    {
                        var subAreas = m_Entities.GetBuffer<SubArea>(current, true);
                        for (int i = 0; i < subAreas.Length; i++)
                        {
                            EnqueueDependency(current, subAreas[i].m_Area, structural);
                        }
                    }

                    if (m_Entities.HasBuffer<SubLane>(current))
                    {
                        var subLanes = m_Entities.GetBuffer<SubLane>(current, true);
                        for (int i = 0; i < subLanes.Length; i++)
                        {
                            Entity lane = subLanes[i].m_SubLane;
                            EnqueueDependency(current, lane, structural);
                            if (structural && Affected.Contains(lane) && m_Entities.HasComponent<Lane>(lane))
                            {
                                RecordGeneratedOwner(lane, current);
                            }
                        }
                    }

                    if (m_Entities.HasBuffer<SubNet>(current))
                    {
                        var subNets = m_Entities.GetBuffer<SubNet>(current, true);
                        for (int i = 0; i < subNets.Length; i++)
                        {
                            EnqueueDependency(current, subNets[i].m_SubNet, structural);
                        }
                    }
                }
            }

            private void DiscoverSubObjects(Entity current, bool structural)
            {
                var subObjects = m_Entities.GetBuffer<SubObject>(current, true);
                bool isNetworkOwner = structural &&
                    (m_Entities.HasComponent<Edge>(current) || m_Entities.HasComponent<Game.Net.Node>(current));
                bool isBuildingOrGeneratedOwner = structural &&
                    (m_Entities.HasComponent<Building>(current) || m_Entities.HasComponent<ServiceUpgrade>(current) ||
                     m_Entities.HasComponent<Extension>(current) || GeneratedChildOwners?.ContainsKey(current) == true);
                for (int i = 0; i < subObjects.Length; i++)
                {
                    Entity child = subObjects[i].m_SubObject;
                    EnqueueDependency(current, child, structural);
                    if (!Affected.Contains(child)) continue;

                    if ((isNetworkOwner && m_Entities.HasComponent<Secondary>(child)) ||
                        (isBuildingOrGeneratedOwner && IsGeneratedBuildingSubObject(m_Entities, child)))
                    {
                        RecordGeneratedOwner(child, current);
                    }
                }
            }

            private void EnqueueDependency(Entity parent, Entity child, bool structural)
            {
                if (!IsLive(m_Entities, child)) return;

                if (m_ParentsOf != null && structural && child != parent)
                {
                    RecordParent(child, parent);
                }

                if (m_Entities.HasComponent<Game.Net.Node>(child))
                {
                    m_NodeCandidates.TryGetValue(child, out bool alreadyStructural);
                    m_NodeCandidates[child] = alreadyStructural || structural;
                }
                else
                {
                    EnqueueAffected(child, structural);
                }
            }

            private void RecordParent(Entity child, Entity parent)
            {
                // Most children have a single parent. Keep the list for a genuinely shared child.
                if (!m_ParentsOf.TryGetValue(child, out var recorded))
                {
                    m_ParentsOf.Add(child, (parent, null));
                }
                else if (parent != recorded.First)
                {
                    if (recorded.Others == null) m_ParentsOf[child] = (recorded.First, new List<Entity>(1) { parent });
                    else if (!recorded.Others.Contains(parent)) recorded.Others.Add(parent);
                }
            }

            // Admission waits for the affected edge set, since any live edge using the node
            // as an endpoint keeps it alive. Admitted nodes can discover more dependencies.
            private bool AdmitDisconnectedNodes()
            {
                foreach (Entity node in EntityOrder.Sorted(m_NodeCandidates.Keys))
                {
                    bool structural = m_NodeCandidates[node];
                    if ((!Affected.Contains(node) || (structural && !StructuralAffected.Contains(node))) &&
                        CanSafelyDeleteNode(m_Entities, node, Affected))
                    {
                        EnqueueAffected(node, structural);
                    }
                }
                return m_Pending.Count > 0;
            }

            private void EnqueueAffected(Entity entity, bool structural)
            {
                bool added = Affected.Add(entity);
                bool promoted = structural && StructuralAffected.Add(entity);
                if (added || promoted)
                {
                    m_Pending.Enqueue((entity, structural));
                }
            }

            private void RecordGeneratedOwner(Entity child, Entity owner)
            {
                if (child != owner && m_Entities.HasComponent<Owner>(child) &&
                    m_Entities.GetComponentData<Owner>(child).m_Owner == owner)
                {
                    (GeneratedChildOwners ??= new Dictionary<Entity, Entity>())[child] = owner;
                }
            }

            private static bool IsGeneratedBuildingSubObject(EntityManager em, Entity child) =>
                !em.HasComponent<Edge>(child) &&
                !em.HasComponent<Game.Net.Node>(child) &&
                !em.HasComponent<Area>(child) &&
                !em.HasComponent<Building>(child) &&
                !em.HasComponent<ServiceUpgrade>(child) &&
                !em.HasComponent<Extension>(child) &&
                !em.HasComponent<Game.Objects.UniqueObject>(child) &&
                !em.HasComponent<Game.Objects.OutsideConnection>(child) &&
                !em.HasComponent<Game.Net.OutsideConnection>(child) &&
                !em.HasComponent<Game.Objects.ElectricityOutsideConnection>(child) &&
                !em.HasComponent<Game.Objects.WaterPipeOutsideConnection>(child);
        }
    }
}
