using System.Collections.Generic;
using System.Text;
using Unity.Entities;

namespace BulkDelete
{
    /// <summary>
    /// Deterministic entity order. An index alone is not a stable identity: the game reuses the index
    /// of a destroyed entity, so index plus version is the pair that identifies one entity, and ordering
    /// by both turns every hash-set walk into a repeatable sequence: the same selection produces the
    /// same plan, the same command buffer and the same interrupted remainder every time.
    /// </summary>
    internal static class EntityOrder
    {
        internal sealed class IndexComparer : IComparer<Entity>
        {
            public int Compare(Entity a, Entity b)
            {
                int byIndex = a.Index.CompareTo(b.Index);
                return byIndex != 0 ? byIndex : a.Version.CompareTo(b.Version);
            }
        }

        internal static readonly IComparer<Entity> ByIndex = new IndexComparer();

        internal static List<Entity> Sorted(IEnumerable<Entity> source)
        {
            var list = new List<Entity>();
            if (source == null)
            {
                return list;
            }

            foreach (Entity entity in source)
            {
                list.Add(entity);
            }

            list.Sort(ByIndex);
            return list;
        }
    }

    /// <summary>
    /// One facility: a targeted root together with the objects that must be removed with it.
    /// </summary>
    internal sealed class DeletionUnit
    {
        internal readonly Entity Root;
        internal readonly List<Entity> Members = new List<Entity>();

        internal DeletionUnit(Entity root)
        {
            Root = root;
        }

        internal int Count => Members.Count;
    }

    internal sealed class DeferredNodeProvenance
    {
        internal readonly Entity Node;
        internal readonly bool IndependentlySelected;
        internal readonly IReadOnlyCollection<Entity> ApprovingHosts;

        internal DeferredNodeProvenance(Entity node, bool independentlySelected, HashSet<Entity> approvingHosts)
        {
            Node = node;
            IndependentlySelected = independentlySelected;
            ApprovingHosts = approvingHosts;
        }
    }

    internal sealed class DeletionPlan
    {
        internal readonly HashSet<Entity> Roots;
        internal readonly HashSet<Entity> Submitted;
        internal readonly HashSet<Entity> Neighbors;
        internal readonly HashSet<Entity> Affected;
        internal readonly HashSet<Entity> StructuralAffected;
        internal readonly IReadOnlyDictionary<Entity, DeferredNodeProvenance> DeferredNodes;
        internal readonly List<Entity> SubmittedNodes;
        private readonly Dictionary<Entity, Entity> m_GeneratedChildOwners;

        internal DeletionPlan(
            HashSet<Entity> roots,
            HashSet<Entity> submitted,
            HashSet<Entity> neighbors,
            HashSet<Entity> affected,
            HashSet<Entity> structuralAffected,
            Dictionary<Entity, Entity> generatedChildOwners = null,
            Dictionary<Entity, DeferredNodeProvenance> deferredNodes = null,
            List<Entity> submittedNodes = null)
        {
            Roots = roots ?? submitted;
            Submitted = submitted;
            Neighbors = neighbors;
            Affected = affected;
            StructuralAffected = structuralAffected;
            m_GeneratedChildOwners = generatedChildOwners;
            DeferredNodes = deferredNodes;
            SubmittedNodes = submittedNodes;
        }

        internal bool Expands(DeletionPlan reviewed) =>
            !Submitted.IsSubsetOf(reviewed.Submitted) || !Affected.IsSubsetOf(reviewed.Affected);

        /// <summary>
        /// Checks expansion of the approved demolition. Lanes, native secondary road objects, and
        /// building-owned generated sub-objects (e.g. company signs, renter props, utility fixtures)
        /// stay under their approved owner when the game rebuilds them between batches.
        /// </summary>
        internal bool ExpandsConfirmation(DeletionPlan reviewed) =>
            TryFindConfirmationExpansion(reviewed, out _);

        internal bool TryFindConfirmationExpansion(DeletionPlan reviewed, out Entity target) =>
            TryFindUnapprovedTarget(Submitted, reviewed.Submitted, reviewed, out target) ||
            TryFindUnapprovedTarget(StructuralAffected, reviewed.StructuralAffected, reviewed, out target);

        internal bool ChangesConfirmation(DeletionPlan reviewed) =>
            ExpandsConfirmation(reviewed) || LosesStructuralApproval(reviewed);

        internal bool LosesStructuralApproval(DeletionPlan reviewed) =>
            reviewed.TryFindUnapprovedTarget(reviewed.StructuralAffected, StructuralAffected, this, out _);

        private bool TryFindUnapprovedTarget(
            HashSet<Entity> current, HashSet<Entity> approved, DeletionPlan reviewed, out Entity target)
        {
            foreach (Entity entity in current)
            {
                if (approved.Contains(entity)) continue;

                if (HasApprovedGeneratedOwner(entity, reviewed))
                {
                    continue;
                }

                target = entity;
                return true;
            }

            target = Entity.Null;
            return false;
        }

        private bool HasApprovedGeneratedOwner(Entity entity, DeletionPlan reviewed)
        {
            if (m_GeneratedChildOwners == null || Roots.Contains(entity)) return false;

            Entity current = entity;
            for (int depth = 0; depth < 8; depth++)
            {
                if (!m_GeneratedChildOwners.TryGetValue(current, out Entity owner) ||
                    owner == Entity.Null || owner == current)
                {
                    return false;
                }

                if (Submitted.Contains(owner) && reviewed.Submitted.Contains(owner))
                {
                    return true;
                }

                if (Roots.Contains(owner))
                {
                    return false;
                }

                current = owner;
            }

            return false;
        }

        /// <summary>
        /// Facilities this plan removes. Computed on demand by <see cref="CascadePlanner.BuildUnits"/> so
        /// planning itself stays free of relation walks; null until then.
        /// </summary>
        internal List<DeletionUnit> Units { get; private set; }

        internal void AdoptUnits(List<DeletionUnit> units)
        {
            Units = units;
        }

        /// <summary>
        /// Stable text form of the plan. Two runs over the same selection must produce the same
        /// fingerprint regardless of the order the roots were handed in or hashed.
        /// Scope: this promises determinism for one entity set with one relation snapshot — the same
        /// game state reached twice from the same inputs. It does not promise that a save, a reload or
        /// a re-created entity keeps a fingerprint, because the game may hand out different indices
        /// and versions the second time.
        /// </summary>
        internal string Fingerprint()
        {
            var text = new StringBuilder(64);
            text.Append("R:");
            AppendSet(text, Roots);
            text.Append("|S:");
            AppendSet(text, Submitted);
            text.Append("|N:");
            AppendSet(text, Neighbors);
            text.Append("|A:");
            AppendSet(text, Affected);
            text.Append("|T:");
            AppendSet(text, StructuralAffected);
            return text.ToString();
        }

        private static void AppendSet(StringBuilder text, HashSet<Entity> entities)
        {
            if (entities == null)
            {
                text.Append("-");
                return;
            }

            List<Entity> ordered = EntityOrder.Sorted(entities);
            for (int i = 0; i < ordered.Count; i++)
            {
                if (i > 0) text.Append(',');
                // Index alone can be reused by a different entity, so the fingerprint carries the pair.
                text.Append(ordered[i].Index);
                text.Append(':');
                text.Append(ordered[i].Version);
            }
        }
    }
}
