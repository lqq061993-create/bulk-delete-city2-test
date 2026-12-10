using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Objects;
using Unity.Entities;

namespace BulkDelete
{
    internal static partial class CascadePlanner
    {
        private static Dictionary<Entity, DeferredNodeProvenance> PendingNodeApprovals(DeletionPlan reviewed,
            IReadOnlyCollection<Entity> nodes)
        {
            if (reviewed?.DeferredNodes == null || nodes == null || nodes.Count == 0) return null;

            Dictionary<Entity, DeferredNodeProvenance> approvals = null;
            foreach (Entity node in nodes)
            {
                if (reviewed.DeferredNodes.TryGetValue(node, out DeferredNodeProvenance approval))
                {
                    (approvals ??= new Dictionary<Entity, DeferredNodeProvenance>())[node] = approval;
                }
            }
            return approvals;
        }

        private static bool CanCarryDeferredNode(EntityManager em, DeferredNodeProvenance approval,
            HashSet<Entity> retainedRoots)
        {
            if (approval.IndependentlySelected) return true;

            bool hasLiveApprovingHost = false;
            foreach (Entity host in approval.ApprovingHosts)
            {
                if (retainedRoots.Contains(host)) return true;
                hasLiveApprovingHost |= IsLive(em, host);
            }

            return approval.ApprovingHosts.Count > 0 && !hasLiveApprovingHost && !HasLiveNodeOwner(em, approval.Node);
        }

        private static bool HasLiveNodeOwner(EntityManager em, Entity node)
        {
            if (em.HasComponent<Owner>(node))
            {
                Entity owner = em.GetComponentData<Owner>(node).m_Owner;
                if (owner != node && IsLive(em, owner)) return true;
            }
            if (em.HasComponent<Attached>(node))
            {
                Entity parent = em.GetComponentData<Attached>(node).m_Parent;
                if (parent != node && IsLive(em, parent)) return true;
            }
            return false;
        }

        private static bool IsLive(EntityManager em, Entity entity) =>
            entity != Entity.Null && em.Exists(entity) && !em.HasComponent<Deleted>(entity);

        private static Dictionary<Entity, DeferredNodeProvenance> BuildNodeApprovals(
            HashSet<Entity> submitted, HashSet<Entity> planRoots,
            Dictionary<Entity, DeferredNodeProvenance> prior, CascadeClosure closure)
        {
            Dictionary<Entity, DeferredNodeProvenance> approvals = null;
            if (prior != null)
            {
                // A blocked node may become eligible on a later review. Keep its original
                // hosts even when it is absent from the current submission.
                approvals = new Dictionary<Entity, DeferredNodeProvenance>(prior);
            }

            HashSet<Entity> visited = null;
            Stack<Entity> pending = null;
            foreach (Entity node in closure.Nodes)
            {
                if (!submitted.Contains(node)) continue;

                DeferredNodeProvenance earlier = null;
                prior?.TryGetValue(node, out earlier);
                var hosts = earlier == null ? new HashSet<Entity>() : new HashSet<Entity>(earlier.ApprovingHosts);

                (visited ??= new HashSet<Entity>()).Clear();
                (pending ??= new Stack<Entity>()).Push(node);
                while (pending.Count > 0)
                {
                    Entity child = pending.Pop();
                    if (!visited.Add(child)) continue;
                    if (child != node && planRoots.Contains(child)) hosts.Add(child);
                    closure.PushParents(child, pending);
                }

                bool independent = planRoots.Contains(node) || earlier?.IndependentlySelected == true;
                (approvals ??= new Dictionary<Entity, DeferredNodeProvenance>())[node] =
                    new DeferredNodeProvenance(node, independent, hosts);
            }

            return approvals;
        }
    }
}
