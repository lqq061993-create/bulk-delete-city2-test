using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Routes;
using Game.Vehicles;
using Unity.Entities;

namespace BulkDelete
{
    internal static partial class CascadePlanner
    {
        /// <summary>
        /// Plans cascade deletion while ensuring no entity in <paramref name="excluded"/>
        /// appears in <see cref="DeletionPlan.Affected"/>, culling any root that would pull
        /// an excluded entity in directly or indirectly.
        /// </summary>
        internal static DeletionPlan PlanExcluding(
            EntityManager em,
            List<Entity> roots,
            HashSet<Entity> excluded,
            HashSet<Entity> culledRoots = null,
            DeletionPlan reviewed = null,
            IReadOnlyCollection<Entity> deferredNodes = null, bool recordApprovals = true)
        {
            Dictionary<Entity, DeferredNodeProvenance> deferred = PendingNodeApprovals(reviewed, deferredNodes);
            if (excluded == null || excluded.Count == 0)
            {
                return Plan(em, roots, excluded, deferred, recordApprovals: recordApprovals);
            }

            var surviving = new List<Entity>(roots?.Count ?? 0);
            if (roots != null)
            {
                foreach (Entity root in roots)
                {
                    if (root == Entity.Null) continue;
                    if (excluded.Contains(root)) culledRoots?.Add(root);
                    else surviving.Add(root);
                }
            }

            surviving.Sort(EntityOrder.ByIndex);
            DeletionPlan plan = Plan(em, surviving, excluded, deferred, recordApprovals: recordApprovals);
            if (!Overlaps(plan.Affected, excluded))
            {
                return plan;
            }

            // A deferred node can bring a descendant back just as a direct root can. Recheck
            // both kinds of target and keep independent work that doesn't affect the exclusion.
            var candidates = new List<(Entity Entity, bool Deferred)>(surviving.Count + (deferred?.Count ?? 0));
            foreach (Entity root in surviving) candidates.Add((root, false));
            if (deferred != null)
            {
                foreach (Entity node in EntityOrder.Sorted(deferred.Keys)) candidates.Add((node, true));
            }

            var singleTarget = new (Entity Entity, bool Deferred)[1];
            var roundCulled = new HashSet<(Entity Entity, bool Deferred)>();
            while (candidates.Count > 0 && Overlaps(plan.Affected, excluded))
            {
                roundCulled.Clear();
                foreach (var candidate in candidates)
                {
                    singleTarget[0] = candidate;
                    DeletionPlan singlePlan = PlanCandidateSubset(em, singleTarget, excluded, deferred, recordApprovals: false);
                    if (Overlaps(singlePlan.Affected, excluded))
                    {
                        roundCulled.Add(candidate);
                    }
                }

                if (roundCulled.Count == 0)
                {
                    int culpritIndex = FindJointCulpritIndex(em, candidates, excluded, deferred);
                    roundCulled.Add(candidates[culpritIndex]);
                }

                for (int i = candidates.Count - 1; i >= 0; i--)
                {
                    var item = candidates[i];
                    if (!roundCulled.Contains(item)) continue;
                    if (!item.Deferred) culledRoots?.Add(item.Entity);
                    candidates.RemoveAt(i);
                }

                plan = PlanCandidateSubset(em, candidates, excluded, deferred, recordApprovals);
            }

            return plan;
        }

        private static DeletionPlan PlanCandidateSubset(EntityManager em,
            IReadOnlyList<(Entity Entity, bool Deferred)> candidates, HashSet<Entity> excluded,
            Dictionary<Entity, DeferredNodeProvenance> deferred, bool recordApprovals)
        {
            var roots = new List<Entity>();
            var carried = deferred == null ? null : new HashSet<Entity>();
            foreach (var candidate in candidates)
            {
                if (candidate.Deferred) carried.Add(candidate.Entity);
                else roots.Add(candidate.Entity);
            }
            return Plan(em, roots, excluded, deferred, carried, recordApprovals);
        }

        private static bool Overlaps(HashSet<Entity> affected, HashSet<Entity> excluded)
        {
            if (affected == null || affected.Count == 0 || excluded == null || excluded.Count == 0)
            {
                return false;
            }

            foreach (Entity e in excluded)
            {
                if (affected.Contains(e))
                {
                    return true;
                }
            }

            return false;
        }

        private static int FindJointCulpritIndex(
            EntityManager em,
            List<(Entity Entity, bool Deferred)> candidates,
            HashSet<Entity> excluded,
            Dictionary<Entity, DeferredNodeProvenance> deferred)
        {
            int low = 0;
            int high = candidates.Count - 1;
            while (low < high)
            {
                int mid = low + ((high - low) / 2);
                DeletionPlan prefixPlan = PlanCandidateSubset(em, candidates.GetRange(0, mid + 1), excluded, deferred,
                    recordApprovals: false);
                if (Overlaps(prefixPlan.Affected, excluded))
                {
                    high = mid;
                }
                else
                {
                    low = mid + 1;
                }
            }

            return low;
        }

        internal static DeletionPlan Plan(EntityManager em, IReadOnlyList<Entity> roots) =>
            Plan(em, roots, null, null);

        private static DeletionPlan Plan(EntityManager em, IReadOnlyList<Entity> roots,
            HashSet<Entity> excluded, Dictionary<Entity, DeferredNodeProvenance> deferred,
            IReadOnlyCollection<Entity> carried = null, bool recordApprovals = true)
        {
            // The game expands owned networks and lanes in PostTool and Modification.
            // The closure below is monotone, so the submitted set does not depend on the order the
            // roots arrive in; sorting keeps the command buffer order stable as well, which is what
            // makes two identically shaped selections yield the same demolition plan.
            List<Entity> orderedRoots = EntityOrder.Sorted(roots);
            var toDelete = new HashSet<Entity>();
            var queue = new Queue<Entity>();
            for (int i = 0; i < orderedRoots.Count; i++)
            {
                TryEnqueueInitialRoot(em, orderedRoots[i], toDelete, queue);
            }
            while (queue.Count > 0)
            {
                Entity vehicle = queue.Dequeue();
                if (!em.HasBuffer<LayoutElement>(vehicle)) continue;
                DynamicBuffer<LayoutElement> layout = em.GetBuffer<LayoutElement>(vehicle, true);
                for (int i = 0; i < layout.Length; i++)
                    EnqueueIfEligible(em, layout[i].m_Vehicle, toDelete, queue);
            }
            var independentNodes = new HashSet<Entity>();
            foreach (Entity entity in toDelete)
            {
                if (em.HasComponent<Game.Net.Node>(entity)) independentNodes.Add(entity);
            }
            toDelete.ExceptWith(independentNodes);

            var nodeCandidates = new HashSet<Entity>(independentNodes);
            if (deferred != null)
            {
                foreach (Entity node in carried ?? (IReadOnlyCollection<Entity>)deferred.Keys)
                {
                    DeferredNodeProvenance approval = deferred[node];
                    if (excluded?.Contains(node) == true ||
                        !IsLive(em, node) || !em.HasComponent<Game.Net.Node>(node) ||
                        !CanCarryDeferredNode(em, approval, toDelete))
                    {
                        continue;
                    }

                    nodeCandidates.Add(node);
                    if (approval.IndependentlySelected) independentNodes.Add(node);
                }
            }

            var closure = new CascadeClosure(em, toDelete, nodeCandidates, recordApprovals);
            closure.Discover();
            HashSet<Entity> affected = closure.Affected;
            HashSet<Entity> structuralAffected = closure.StructuralAffected;
            var protectedNodes = new List<Entity>();
            foreach (Entity node in nodeCandidates)
            {
                if (!affected.Contains(node)) protectedNodes.Add(node);
                else if (independentNodes.Contains(node)) toDelete.Add(node);
            }
            var submitted = new HashSet<Entity>(toDelete);
            List<Entity> structuralOrder = EntityOrder.Sorted(structuralAffected);
            for (int i = 0; i < structuralOrder.Count; i++)
            {
                Entity entity = structuralOrder[i];
                if (entity == Entity.Null || !em.Exists(entity) || em.HasComponent<Deleted>(entity))
                {
                    continue;
                }

                if (em.HasComponent<Route>(entity))
                {
                    continue;
                }

                submitted.Add(entity);
            }

            var toUpdate = new HashSet<Entity>(protectedNodes);
            var nodesToScan = new HashSet<Entity>(protectedNodes);
            var submittedNodes = new List<Entity>();
            List<Entity> submittedOrder = EntityOrder.Sorted(submitted);
            for (int i = 0; i < submittedOrder.Count; i++)
            {
                Entity entity = submittedOrder[i];
                if (em.HasComponent<Edge>(entity))
                {
                    Edge edge = em.GetComponentData<Edge>(entity);
                    toUpdate.Add(edge.m_Start);
                    toUpdate.Add(edge.m_End);
                    nodesToScan.Add(edge.m_Start);
                    nodesToScan.Add(edge.m_End);
                }
                if (em.HasComponent<Game.Net.Node>(entity))
                {
                    // Node-only SubNets or LocalConnect nodes may be referenced by a surviving
                    // passing road's ConnectedNode buffer even when none of that road's edges
                    // are in submitted. Walk ConnectedEdge so the surviving road gets Updated.
                    nodesToScan.Add(entity);
                    submittedNodes.Add(entity);
                }
                if (em.HasComponent<Attached>(entity))
                    toUpdate.Add(em.GetComponentData<Attached>(entity).m_Parent);
                if (em.HasComponent<Game.Areas.Area>(entity) && em.HasComponent<Owner>(entity))
                {
                    Entity areaOwner = em.GetComponentData<Owner>(entity).m_Owner;
                    if (areaOwner != Entity.Null && em.Exists(areaOwner) &&
                        !em.HasComponent<Deleted>(areaOwner) && !submitted.Contains(areaOwner))
                    {
                        toUpdate.Add(areaOwner);
                    }
                }
            }
            var neighbors = EntityOrder.Sorted(nodesToScan);
            foreach (Entity node in neighbors)
            {
                if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<ConnectedEdge>(node)) continue;
                DynamicBuffer<ConnectedEdge> edges = em.GetBuffer<ConnectedEdge>(node, true);
                for (int i = 0; i < edges.Length; i++)
                {
                    Entity adjacent = edges[i].m_Edge;
                    if (adjacent != Entity.Null && em.Exists(adjacent) && !em.HasComponent<Deleted>(adjacent) && !submitted.Contains(adjacent))
                        toUpdate.Add(adjacent);
                }
            }

            return new DeletionPlan(toDelete, submitted, toUpdate, affected, structuralAffected,
                closure.GeneratedChildOwners,
                recordApprovals ? BuildNodeApprovals(submitted, toDelete, deferred, closure) : null,
                submittedNodes);
        }

        internal static List<Entity> GetApprovedNodes(EntityManager em, DeletionPlan approved)
        {
            var nodes = new List<Entity>();
            List<Entity> ordered = approved.SubmittedNodes ?? EntityOrder.Sorted(approved.Submitted);
            for (int i = 0; i < ordered.Count; i++)
            {
                Entity entity = ordered[i];
                if (approved.Submitted.Contains(entity) && em.HasComponent<Game.Net.Node>(entity))
                    nodes.Add(entity);
            }
            return nodes;
        }

        internal static void Submit(EntityManager em, EntityCommandBuffer commands, DeletionPlan plan, out int updatedCount)
        {
            List<Entity> submittedOrder = EntityOrder.Sorted(plan.Submitted);
            for (int i = 0; i < submittedOrder.Count; i++)
            {
                Entity entity = submittedOrder[i];
                if (entity == Entity.Null || !em.Exists(entity) || em.HasComponent<Deleted>(entity))
                {
                    continue;
                }
                commands.RemoveComponent<Applied>(entity);
                commands.RemoveComponent<Created>(entity);
                commands.RemoveComponent<Updated>(entity);
                commands.AddComponent<Deleted>(entity);
            }

            updatedCount = 0;
            List<Entity> neighborOrder = EntityOrder.Sorted(plan.Neighbors);
            for (int i = 0; i < neighborOrder.Count; i++)
            {
                Entity entity = neighborOrder[i];
                if (entity == Entity.Null || !em.Exists(entity) || plan.Submitted.Contains(entity)
                    || em.HasComponent<Deleted>(entity) || em.HasComponent<Updated>(entity))
                    continue;

                commands.AddComponent<Updated>(entity);
                updatedCount++;
            }
        }

        private static Entity ResolveController(EntityManager em, Entity root)
        {
            if (root != Entity.Null && em.Exists(root) && em.HasComponent<Controller>(root))
            {
                Entity controller = em.GetComponentData<Controller>(root).m_Controller;
                if (controller != Entity.Null && em.Exists(controller) && !em.HasComponent<Deleted>(controller)) return controller;
            }
            return root;
        }

        private static void TryEnqueueInitialRoot(
            EntityManager em,
            Entity root,
            HashSet<Entity> toDelete,
            Queue<Entity> queue)
        {
            if (root == Entity.Null || !em.Exists(root) || em.HasComponent<Deleted>(root))
            {
                return;
            }

            root = ResolveController(em, root);

            if (toDelete.Add(root))
            {
                queue.Enqueue(root);
            }
        }

        private static void EnqueueIfEligible(
            EntityManager em,
            Entity entity,
            HashSet<Entity> toDelete,
            Queue<Entity> queue)
        {
            if (entity == Entity.Null || !em.Exists(entity) || em.HasComponent<Deleted>(entity))
            {
                return;
            }

            if (toDelete.Add(entity))
            {
                queue.Enqueue(entity);
            }
        }

        private static bool CanSafelyDeleteNode(
            EntityManager em,
            Entity node,
            HashSet<Entity> toDelete)
        {
            if (!em.HasBuffer<ConnectedEdge>(node))
            {
                return true;
            }

            DynamicBuffer<ConnectedEdge> edges = em.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (edge == Entity.Null || !em.Exists(edge))
                {
                    continue;
                }

                if (em.HasComponent<Deleted>(edge) || toDelete.Contains(edge))
                {
                    continue;
                }

                if (em.HasComponent<Edge>(edge))
                {
                    Edge edgeComp = em.GetComponentData<Edge>(edge);
                    if (edgeComp.m_Start == node || edgeComp.m_End == node)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

    }
}
