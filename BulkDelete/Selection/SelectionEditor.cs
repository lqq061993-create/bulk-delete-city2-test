using System.Collections.Generic;
using Game.Areas;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Simulation;
using Unity.Entities;

namespace BulkDelete
{
    public static partial class SelectionCollector
    {
        internal static SelectionResult Revalidate(World world, EntityManager em, SelectionResult locked,
            IReadOnlyList<SelectedEntityItem> items, SelectionFilterMask mask, SafetyOptions safety, bool underground,
            IReadOnlyCollection<Entity> deferredNodes = null, bool forBatch = false)
        {
            var result = new SelectionResult { Shape = locked.Shape, Safety = safety };
            foreach (Entity ex in locked.ManuallyExcluded)
            {
                result.ManuallyExcluded.Add(ex);
            }
            foreach (Entity add in locked.ManuallyAdded)
            {
                if (!result.ManuallyExcluded.Contains(add))
                {
                    result.ManuallyAdded.Add(add);
                }
            }

            var terrain = default(TerrainHeightData);
            bool hasTerrain = items.Count > 0 && (mask & SelectionFilterMask.Moving) != 0 && TryGetTerrain(world, out terrain);
            try
            {
                foreach (var item in items)
                {
                    if (result.ManuallyExcluded.Contains(item.Entity) || locked.DeferredNodes?.Contains(item.Entity) == true)
                        continue;

                    var snapshot = BuildSnapshot(em, item.Entity, hasTerrain, ref terrain);
                    if (SelectionClassifier.Evaluate(in snapshot, mask, in safety, underground, out var category) != FilterSkipReason.Accepted)
                        continue;

                    // Removing an adjacent road can regenerate the edge strip near the boundary.
                    // During a confirmed run the same edge and prefab retain their approval.
                    bool approvedEdge = forBatch && item.Category == SelectionCategory.Network &&
                        category == SelectionCategory.Network && locked.Plan?.Submitted.Contains(item.Entity) == true &&
                        em.HasComponent<Edge>(item.Entity) && em.HasComponent<PrefabRef>(item.Entity) &&
                        em.GetComponentData<PrefabRef>(item.Entity).m_Prefab == item.Prefab;
                    if (!approvedEdge && !result.ManuallyAdded.Contains(item.Entity) &&
                        !MatchesCurrentGeometry(em, item.Entity, in locked.Shape, in snapshot))
                        continue;
                    // Approval covers this asset, not every replacement still inside the marquee.
                    if (item.Category != SelectionCategory.None && locked.Plan?.Submitted.Contains(item.Entity) == true &&
                        (category != item.Category || item.Prefab != (em.HasComponent<PrefabRef>(item.Entity)
                            ? em.GetComponentData<PrefabRef>(item.Entity).m_Prefab : Entity.Null)))
                        result.RequiresIdentityReview = true;
                    AddItem(em, result, item.Entity, category, in snapshot);
                }
            }
            finally
            {
                ReleaseTerrainReader(world, hasTerrain);
            }
            PlanWithDeferredNodes(em, result, locked.Plan, deferredNodes, recordApprovals: !forBatch);
            return result;
        }

        private static bool MatchesCurrentGeometry(EntityManager em, Entity entity, in MarqueeShapeXZ shape,
            in EntityFlagsSnapshot snapshot)
        {
            if ((em.HasComponent<Transform>(entity) || em.HasComponent<Curve>(entity) ||
                 em.HasComponent<Game.Net.Node>(entity)) &&
                !MatchesEntityGeometry(em, entity, in shape, default(QuadTreeBoundsXZ), in snapshot))
                return false;

            return !em.HasComponent<Area>(entity) || MatchesAreaGeometry(em, entity, in shape);
        }

        internal static SelectionResult ExcludeImportantBuildings(
            EntityManager em,
            SelectionResult current,
            out int excludedCount)
        {
            excludedCount = 0;
            if (current == null)
            {
                return null;
            }

            var importantSet = new HashSet<Entity>(current.ImportantEntities.Keys);
            for (int i = 0; i < current.Items.Count; i++)
            {
                SelectedEntityItem item = current.Items[i];
                if (item.ImportantKind != ImportantBuildingKind.None)
                {
                    importantSet.Add(item.Entity);
                }
            }

            if (importantSet.Count == 0)
            {
                return current;
            }

            var excludedSet = new HashSet<Entity>(current.ManuallyExcluded);
            foreach (Entity important in importantSet)
            {
                if (important != Entity.Null)
                {
                    excludedSet.Add(important);
                }
            }

            SelectionResult next = BuildFilteredCopy(em, current, excludedSet);
            excludedCount = importantSet.Count;
            return next;
        }

        private static SelectionResult BuildFilteredCopy(
            EntityManager em,
            SelectionResult source,
            HashSet<Entity> excludedSet)
        {
            var next = new SelectionResult
            {
                Shape = source.Shape,
                Safety = source.Safety,
                BrushCollection = source.BrushCollection,
            };
            foreach (Entity ex in excludedSet)
            {
                next.ManuallyExcluded.Add(ex);
            }
            foreach (Entity add in source.ManuallyAdded)
            {
                if (!excludedSet.Contains(add))
                {
                    next.ManuallyAdded.Add(add);
                }
            }

            for (int i = 0; i < source.Items.Count; i++)
            {
                SelectedEntityItem item = source.Items[i];
                if (excludedSet.Contains(item.Entity) ||
                    source.DeferredNodes?.Contains(item.Entity) == true ||
                    !em.Exists(item.Entity) ||
                    em.HasComponent<Deleted>(item.Entity))
                {
                    continue;
                }

                next.Entities.Add(item.Entity);
                next.Items.Add(item);
                next.Breakdown.Add(item.Category, item.ZoneType, item.ImportantKind);
            }

            PlanWithDeferredNodes(em, next, source.Plan, source.DeferredNodes);
            return next;
        }

        private static void PlanWithDeferredNodes(EntityManager em, SelectionResult result, DeletionPlan reviewed,
            IReadOnlyCollection<Entity> deferredNodes, bool recordApprovals = true)
        {
            if (deferredNodes == null || deferredNodes.Count == 0)
            {
                BuildDeletionPlan(em, result, recordApprovals: recordApprovals);
                return;
            }

            result.BrushCollection = null;
            result.DeferredNodes = new HashSet<Entity>(deferredNodes);
            BuildDeletionPlan(em, result, reviewed, result.DeferredNodes, recordApprovals);

            var roots = new HashSet<Entity>(result.Entities);
            foreach (Entity node in EntityOrder.Sorted(result.DeferredNodes))
            {
                if (!result.Plan.Submitted.Contains(node) || roots.Contains(node)) continue;
                var snapshot = BuildSnapshot(em, node);
                AddItem(em, result, node, SelectionCategory.Network, in snapshot, result.Plan.Roots.Contains(node));
            }
        }

        internal static void AddEarlierBrushPreviewItems(
            EntityManager em, SelectionResult preview, SelectionResult earlier, int itemLimit)
        {
            if (earlier == null) return;

            preview.PreviewLimited |= earlier.PreviewLimited || earlier.Items.Count > itemLimit;
            var seen = new HashSet<Entity>(preview.Entities);
            int candidates = System.Math.Min(earlier.Items.Count, itemLimit);
            for (int i = 0; i < candidates; i++)
            {
                SelectedEntityItem item = earlier.Items[i];
                Entity entity = item.Entity;
                if (preview.ManuallyExcluded.Contains(entity) || earlier.DeferredNodes?.Contains(entity) == true ||
                    !em.Exists(entity) || em.HasComponent<Deleted>(entity) || !seen.Add(entity))
                    continue;
                if (preview.Items.Count >= itemLimit)
                {
                    preview.PreviewLimited = true;
                    break;
                }

                preview.Entities.Add(entity);
                preview.Items.Add(item);
                preview.Breakdown.Add(item.Category, item.ZoneType, item.ImportantKind);
            }
        }

        internal static SelectionResult AppendBrushStroke(
            World world,
            EntityManager em,
            SelectionResult previous,
            in MarqueeShapeXZ stroke,
            SelectionFilterMask mask,
            SafetyOptions safety,
            bool underground)
        {
            MarqueeShapeXZ combined = previous.Shape.AppendBrushSelection(in stroke);
            if ((mask & SelectionFilterMask.Moving) != 0 ||
                !stroke.IsUsable() ||
                previous.BrushCollection is not { } collected ||
                collected.World != world ||
                collected.Mask != mask ||
                collected.Underground != underground ||
                collected.Safety.ProtectOutsideConnections != safety.ProtectOutsideConnections ||
                collected.Safety.ProtectUniqueBuildings != safety.ProtectUniqueBuildings)
            {
                return ReevaluateWithCurrentFilters(world, em, previous, mask, safety, underground, combined);
            }

            SelectionResult next = Collect(world, em, stroke, mask, safety, underground,
                includeCascade: false, previous.ManuallyExcluded);
            next.Shape = combined;
            var seen = new HashSet<Entity>(next.Entities);
            foreach (SelectedEntityItem item in previous.Items)
            {
                Entity entity = item.Entity;
                if (next.ManuallyExcluded.Contains(entity) || previous.ManuallyAdded.Contains(entity) || !seen.Add(entity))
                    continue;

                EntityFlagsSnapshot snapshot = BuildSnapshot(em, entity);
                if (SelectionClassifier.Evaluate(in snapshot, mask, in safety, underground, out SelectionCategory category) != FilterSkipReason.Accepted ||
                    !MatchesCurrentGeometry(em, entity, in combined, in snapshot))
                    continue;

                AddItem(em, next, entity, category, in snapshot);
            }

            return FinishReevaluation(world, em, previous, next, mask, safety, underground, seen);
        }

        internal static SelectionResult ReevaluateWithCurrentFilters(
            World world,
            EntityManager em,
            SelectionResult previous,
            SelectionFilterMask mask,
            SafetyOptions safety,
            bool underground,
            MarqueeShapeXZ? shapeOverride = null)
        {
            if (previous == null)
            {
                return new SelectionResult { Safety = safety };
            }

            MarqueeShapeXZ shape = shapeOverride ?? previous.Shape;
            bool usable = shape.IsUsable();
            SelectionResult next = usable
                ? Collect(world, em, shape, mask, safety, underground, includeCascade: false, previous.ManuallyExcluded)
                : new SelectionResult { Shape = shape, Safety = safety };

            if (!usable)
            {
                foreach (Entity ex in previous.ManuallyExcluded)
                {
                    next.ManuallyExcluded.Add(ex);
                }
            }

            return FinishReevaluation(world, em, previous, next, mask, safety, underground);
        }

        private static SelectionResult FinishReevaluation(World world, EntityManager em, SelectionResult previous,
            SelectionResult next, SelectionFilterMask mask, SafetyOptions safety, bool underground,
            HashSet<Entity> existing = null)
        {
            if (previous.ManuallyAdded.Count > 0)
            {
                existing ??= new HashSet<Entity>(next.Entities);
                var terrain = default(TerrainHeightData);
                bool hasTerrain = (mask & SelectionFilterMask.Moving) != 0 && TryGetTerrain(world, out terrain);
                try
                {
                    foreach (Entity entity in previous.ManuallyAdded)
                    {
                        if (entity == Entity.Null ||
                            next.ManuallyExcluded.Contains(entity) ||
                            !em.Exists(entity) ||
                            em.HasComponent<Deleted>(entity))
                        {
                            continue;
                        }

                        // Always preserve manual click additions across filter/view toggles even when
                        // currently filtered out so turning the filter back on restores them cleanly.
                        next.ManuallyAdded.Add(entity);

                        EntityFlagsSnapshot snapshot = BuildSnapshot(em, entity, hasTerrain, ref terrain);
                        if (SelectionClassifier.Evaluate(in snapshot, mask, in safety, underground, out SelectionCategory category) != FilterSkipReason.Accepted)
                        {
                            continue;
                        }

                        if (existing.Add(entity))
                        {
                            AddItem(em, next, entity, category, in snapshot);
                        }
                    }
                }
                finally
                {
                    ReleaseTerrainReader(world, hasTerrain);
                }
            }

            PlanWithDeferredNodes(em, next, previous.Plan, previous.DeferredNodes);
            return next;
        }

        internal static SelectionResult AddSingleEntity(
            World world,
            EntityManager em,
            SelectionResult current,
            Entity pickedEntity,
            SelectionFilterMask mask,
            SafetyOptions safety,
            bool underground,
            out bool added,
            out FilterSkipReason skipReason)
        {
            added = false;
            skipReason = FilterSkipReason.InvalidOrInactive;

            Entity root = ResolvePickRoot(em, pickedEntity, mask);
            if (root == Entity.Null || !em.Exists(root))
            {
                return current;
            }

            if (current != null && current.Entities.Contains(root))
            {
                skipReason = FilterSkipReason.Accepted;
                return current;
            }

            var terrain = default(TerrainHeightData);
            bool hasTerrain = (mask & SelectionFilterMask.Moving) != 0 && TryGetTerrain(world, out terrain);
            EntityFlagsSnapshot snapshot;
            try
            {
                snapshot = BuildSnapshot(em, root, hasTerrain, ref terrain);
            }
            finally
            {
                ReleaseTerrainReader(world, hasTerrain);
            }
            skipReason = SelectionClassifier.Evaluate(in snapshot, mask, in safety, underground, out SelectionCategory category);
            if (skipReason != FilterSkipReason.Accepted)
            {
                return current;
            }

            var next = new SelectionResult
            {
                Shape = current != null ? current.Shape : default(MarqueeShapeXZ),
                Safety = safety,
                BrushCollection = current?.BrushCollection,
            };

            if (current != null)
            {
                foreach (Entity ex in current.ManuallyExcluded)
                {
                    if (ex != root)
                    {
                        next.ManuallyExcluded.Add(ex);
                    }
                }
                foreach (Entity add in current.ManuallyAdded)
                {
                    if (!next.ManuallyExcluded.Contains(add))
                    {
                        next.ManuallyAdded.Add(add);
                    }
                }
                for (int i = 0; i < current.Items.Count; i++)
                {
                    SelectedEntityItem item = current.Items[i];
                    if (next.ManuallyExcluded.Contains(item.Entity) ||
                        current.DeferredNodes?.Contains(item.Entity) == true ||
                        !em.Exists(item.Entity) ||
                        em.HasComponent<Deleted>(item.Entity))
                    {
                        continue;
                    }

                    next.Entities.Add(item.Entity);
                    next.Items.Add(item);
                    next.Breakdown.Add(item.Category, item.ZoneType, item.ImportantKind);
                }
            }

            next.ManuallyAdded.Add(root);
            AddItem(em, next, root, category, in snapshot);
            PlanWithDeferredNodes(em, next, current?.Plan, current?.DeferredNodes);

            if (!next.Entities.Contains(root))
            {
                return current;
            }

            added = true;
            return next;
        }

        internal static SelectionResult RemoveSingleEntity(
            EntityManager em,
            SelectionResult current,
            Entity pickedEntity,
            out bool removed)
        {
            removed = false;
            if (current == null || current.Count == 0 || pickedEntity == Entity.Null)
            {
                return current;
            }

            Entity root = ResolvePickRoot(em, pickedEntity);
            Entity target = Entity.Null;
            if (current.ContainsItem(pickedEntity))
            {
                target = pickedEntity;
            }
            else if (root != Entity.Null && current.Entities.Contains(root))
            {
                target = root;
            }

            if (target == Entity.Null)
            {
                return current;
            }

            var excludedSet = new HashSet<Entity>(current.ManuallyExcluded) { target };
            SelectionResult next = BuildFilteredCopy(em, current, excludedSet);
            removed = true;
            return next;
        }

        internal static SelectionResult FilterPendingBySimilarEntity(
            EntityManager em,
            SelectionResult current,
            Entity pickedEntity,
            out MatchSimilarOutcome outcome,
            out int matchedCount,
            SelectionFilterMask mask = SelectionFilterMask.None)
        {
            matchedCount = 0;
            if (current == null || current.Count == 0)
            {
                outcome = MatchSimilarOutcome.InvalidSelection;
                return current;
            }

            if (pickedEntity == Entity.Null || !em.Exists(pickedEntity) || em.HasComponent<Deleted>(pickedEntity))
            {
                outcome = MatchSimilarOutcome.NoTarget;
                return current;
            }

            Entity target = current.ContainsItem(pickedEntity)
                ? pickedEntity
                : ResolvePickRoot(em, pickedEntity, mask);
            if (target == Entity.Null || !em.Exists(target) || em.HasComponent<Deleted>(target))
            {
                target = pickedEntity;
            }

            Entity targetPrefab = em.HasComponent<PrefabRef>(target)
                ? em.GetComponentData<PrefabRef>(target).m_Prefab
                : Entity.Null;
            if (targetPrefab == Entity.Null || !em.Exists(targetPrefab))
            {
                outcome = MatchSimilarOutcome.NoPrefab;
                return current;
            }

            EntityFlagsSnapshot targetSnap = BuildSnapshot(em, target);
            SelectionClassifier.Evaluate(
                in targetSnap,
                SelectionFilterMask.All,
                new SafetyOptions { ProtectOutsideConnections = false, ProtectUniqueBuildings = false },
                targetSnap.IsUnderground,
                out SelectionCategory targetCategory);

            if (targetCategory == SelectionCategory.None)
            {
                outcome = MatchSimilarOutcome.NoPrefab;
                return current;
            }

            var candidates = new List<SimilarKeyCandidate>(current.Items.Count);
            for (int i = 0; i < current.Items.Count; i++)
            {
                SelectedEntityItem item = current.Items[i];
                Entity itemPrefab = item.Prefab;
                if (itemPrefab == Entity.Null && item.Entity != Entity.Null && em.Exists(item.Entity) && em.HasComponent<PrefabRef>(item.Entity))
                {
                    itemPrefab = em.GetComponentData<PrefabRef>(item.Entity).m_Prefab;
                }
                candidates.Add(new SimilarKeyCandidate
                {
                    PrefabId = itemPrefab == targetPrefab ? targetPrefab.Index : -1,
                    Category = item.Category,
                });
            }

            List<int> matchedIndices = SelectionMatchLogic.FilterIndicesBySimilarKey(
                candidates,
                targetPrefab.Index,
                targetCategory,
                out outcome);

            if (outcome != MatchSimilarOutcome.Matched || matchedIndices.Count == 0)
            {
                return current;
            }

            var keepEntities = new HashSet<Entity>();
            for (int i = 0; i < matchedIndices.Count; i++)
            {
                SelectedEntityItem item = current.Items[matchedIndices[i]];
                if (item.Entity != Entity.Null && em.Exists(item.Entity) && !em.HasComponent<Deleted>(item.Entity))
                {
                    keepEntities.Add(item.Entity);
                }
            }

            if (keepEntities.Count == 0)
            {
                outcome = MatchSimilarOutcome.NoMatchesInSelection;
                return current;
            }

            var excludedSet = new HashSet<Entity>(current.ManuallyExcluded);
            for (int i = 0; i < current.Items.Count; i++)
            {
                Entity e = current.Items[i].Entity;
                if (e != Entity.Null && !keepEntities.Contains(e))
                {
                    excludedSet.Add(e);
                }
            }

            SelectionResult next = BuildFilteredCopy(em, current, excludedSet);
            matchedCount = next.Count;
            outcome = matchedCount > 0 ? MatchSimilarOutcome.Matched : MatchSimilarOutcome.NoMatchesInSelection;
            return matchedCount > 0 ? next : current;
        }

        private static void BuildDeletionPlan(EntityManager em, SelectionResult result, DeletionPlan reviewed = null,
            IReadOnlyCollection<Entity> deferredNodes = null, bool recordApprovals = true)
        {
            HashSet<Entity> culledRoots = result.ManuallyExcluded.Count > 0 ? new HashSet<Entity>() : null;
            result.Plan = CascadePlanner.PlanExcluding(em, result.Entities, result.ManuallyExcluded, culledRoots,
                reviewed, deferredNodes, recordApprovals);
            if (culledRoots != null && culledRoots.Count > 0)
            {
                // A previously blocked root can become eligible again when its cascade changes.
                result.BrushCollection = null;
                for (int i = result.Entities.Count - 1; i >= 0; i--)
                {
                    if (culledRoots.Contains(result.Entities[i]))
                    {
                        result.Entities.RemoveAt(i);
                    }
                }

                for (int i = result.Items.Count - 1; i >= 0; i--)
                {
                    if (culledRoots.Contains(result.Items[i].Entity))
                    {
                        result.Items.RemoveAt(i);
                    }
                }

                var rebuilt = default(SelectionBreakdown);
                for (int i = 0; i < result.Items.Count; i++)
                {
                    SelectedEntityItem item = result.Items[i];
                    rebuilt.Add(item.Category, item.ZoneType, item.ImportantKind);
                }
                result.Breakdown = rebuilt;
            }

            result.AffectsProtectedObject = false;
            var breakdown = result.Breakdown;
            breakdown.ImportantBuildings = breakdown.ServiceBuildings =
                breakdown.UniqueBuildings = breakdown.SignatureBuildings = 0;
            result.ImportantEntities.Clear();

            Dictionary<Entity, ImportantBuildingKind> knownBuildings = null;
            if (breakdown.Buildings > 0 && result.Items.Count > 0)
            {
                knownBuildings = new Dictionary<Entity, ImportantBuildingKind>(breakdown.Buildings);
                for (int i = 0; i < result.Items.Count; i++)
                {
                    SelectedEntityItem item = result.Items[i];
                    if (item.Category == SelectionCategory.Building)
                    {
                        knownBuildings[item.Entity] = item.ImportantKind;
                    }
                }
            }

            foreach (var entity in result.Plan.Affected)
            {
                if (IsProtectedArea(em, entity)
                    || (result.Safety.ProtectOutsideConnections && IsOutsideConnection(em, entity))
                    || (result.Safety.ProtectUniqueBuildings && em.HasComponent<Game.Objects.UniqueObject>(entity)))
                    result.AffectsProtectedObject = true;

                ImportantBuildingKind kind;
                if (knownBuildings != null && knownBuildings.TryGetValue(entity, out kind))
                {
                    // Reuse already-resolved building metadata from primary selection.
                }
                else
                {
                    if (!IsBuilding(em, entity)) continue;
                    ResolveBuildingMeta(em, entity, out _, out kind, out _);
                }

                if (kind == ImportantBuildingKind.None) continue;
                if (result.Safety.ProtectUniqueBuildings && (kind & (ImportantBuildingKind.Unique | ImportantBuildingKind.Signature)) != 0)
                    result.AffectsProtectedObject = true;

                result.ImportantEntities[entity] = kind;
                breakdown.AddImportant(kind);
            }
            result.Breakdown = breakdown;
        }
    }
}
