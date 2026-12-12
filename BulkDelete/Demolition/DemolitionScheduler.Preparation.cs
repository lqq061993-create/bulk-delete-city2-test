using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Unity.Entities;

namespace BulkDelete
{
    internal sealed partial class DemolitionScheduler
    {
        private const int PreparationEntitiesPerUpdate = 4096;
        private BatchPreparation m_Preparation;

        internal bool IsPreparing => m_Preparation != null;

        internal sealed class BatchPreparation
        {
            internal readonly SelectionResult Reviewed;
            internal readonly int Revision;
            internal readonly bool AutoApproved;
            internal readonly string OperationId;
            internal readonly CascadePlanner.UnitPreparation Units;

            internal int Slices;
            internal double UnitIndexMs;
            internal double UnitGroupingMs;
            internal double PeakSliceMs;
            internal double LiveReviewMs;
            internal double BatchSetupMs;
            internal double UndoMs;
            internal double FirstBatchMs;

            internal BatchPreparation(SelectionResult reviewed, SelectionResult candidate, int revision, bool autoApproved, string operation = null)
            {
                OperationId = operation ?? Guid.NewGuid().ToString("N");
                Reviewed = reviewed;
                Revision = revision;
                AutoApproved = autoApproved;
                Units = new CascadePlanner.UnitPreparation(candidate.Plan);
            }

            internal void LogOutcome(string outcome)
            {
                StatusLogger.AppendStatusLine(
                    $"[State: deletion-preparation, Operation: {OperationId}, Outcome: {outcome}," +
                    $" Selected: {Reviewed.Count}, EstimatedAffected: {Reviewed.CascadeTotalCount}, Slices: {Slices}," +
                    $" UnitIndexMs: {UnitIndexMs:F2}, UnitGroupingMs: {UnitGroupingMs:F2}, PeakSliceMs: {PeakSliceMs:F2}," +
                    $" LiveReviewMs: {LiveReviewMs:F2}, BatchSetupMs: {BatchSetupMs:F2}, UndoMs: {UndoMs:F2}," +
                    $" FirstBatchMs: {FirstBatchMs:F2}]");
            }
        }

        internal sealed class BatchTargets
        {
            internal List<SelectedEntityItem> Items;
            internal List<Entity> Nodes;
            internal int[] RootImpact;
            internal int LargestUnit;
            internal int OversizedUnits;
        }

        internal static bool RequiresBatches(SelectionResult result) =>
            result.Plan != null && (result.EffectiveCount > MaxBatchImpact || result.Plan.Submitted.Count > MaxBatchRoots ||
                result.Count > ResolveBatchSize());

        internal static double ElapsedMilliseconds(long started) =>
            (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;

        internal void BeginPreparation(SelectionResult reviewed, SelectionResult candidate, int revision, bool autoApproved = false, string operation = null)
        {
            m_Preparation = new BatchPreparation(reviewed, candidate, revision, autoApproved, operation);
        }

        internal BatchPreparation AdvancePreparation(SelectionResult current, int revision, string cancellationReason = null)
        {
            BatchPreparation preparation = m_Preparation;
            if (preparation == null) return null;
            if (cancellationReason == null && (current != preparation.Reviewed || revision != preparation.Revision))
                cancellationReason = "selection-changed";
            if (cancellationReason != null)
            {
                CancelPreparation(cancellationReason);
                return null;
            }

            if (preparation.Units.Complete)
            {
                m_Preparation = null;
                return preparation;
            }

            bool indexing = preparation.Units.Indexing;
            long started = Stopwatch.GetTimestamp();
            long deadline = started + Stopwatch.Frequency * ResolveBatchBudgetMs() / 1000;
            preparation.Units.Advance(EntityManager, PreparationEntitiesPerUpdate, deadline);
            double elapsed = ElapsedMilliseconds(started);
            if (indexing) preparation.UnitIndexMs += elapsed;
            else preparation.UnitGroupingMs += elapsed;
            preparation.PeakSliceMs = Math.Max(preparation.PeakSliceMs, elapsed);
            preparation.Slices++;
            return null;
        }

        internal void CancelPreparation(string reason)
        {
            BatchPreparation preparation = m_Preparation;
            m_Preparation = null;
            preparation?.LogOutcome(reason);
        }

        internal (SelectionResult Current, bool NeedsReview, bool NewImportant) ReviewConfirmation(
            SelectionResult reviewed, SelectionFilterMask filter, SafetyOptions safety, bool underground,
            bool skipReview, int threshold, BatchPreparation preparation = null)
        {
            long started = preparation != null ? Stopwatch.GetTimestamp() : 0;
            SelectionResult current = SelectionCollector.Revalidate(World, EntityManager, reviewed, reviewed.Items,
                filter, safety, underground, reviewed.DeferredNodes);
            bool newImportant = HasNewImportantBuilding(current, reviewed);
            bool crossesWarning = preparation?.AutoApproved != true &&
                !ConfirmationPolicy.NeedsLargeSelectionWarning(reviewed.EffectiveCount, threshold) &&
                ConfirmationPolicy.NeedsLargeSelectionWarning(current.EffectiveCount, threshold);
            bool needsReview = current.RequiresIdentityReview || newImportant || current.Plan.ExpandsConfirmation(reviewed.Plan) ||
                (!skipReview && ((MissesLiveStaticTarget(current, reviewed.Items, 0, reviewed.Items.Count) &&
                      current.Plan.LosesStructuralApproval(reviewed.Plan)) || crossesWarning));
            if (preparation != null) preparation.LiveReviewMs = ElapsedMilliseconds(started);
            return (current, needsReview, newImportant);
        }

        internal BatchTargets PrepareBatchTargets(SelectionResult result, bool resume, BatchPreparation preparation = null)
        {
            long started = preparation != null ? Stopwatch.GetTimestamp() : 0;
            EntityManager em = EntityManager;
            var targets = new BatchTargets
            {
                Items = result.Items
                    .Where(item => !em.HasComponent<Game.Net.Node>(item.Entity) &&
                        (!resume || !m_SubmittedEntities.Contains(item.Entity)))
                    .OrderBy(DeletionPhase)
                    .ThenBy(item => item.Category == SelectionCategory.Building ? 0 : 1)
                    .ThenBy(item => item.Entity, EntityOrder.ByIndex)
                    .ToList(),
                Nodes = CascadePlanner.GetApprovedNodes(em, result.Plan),
            };
            if (resume) targets.Nodes.RemoveAll(m_SubmittedEntities.Contains);

            List<DeletionUnit> units = preparation != null
                ? preparation.Units.ApplyTo(em, result.Plan)
                : CascadePlanner.BuildUnits(em, result.Plan);
            targets.RootImpact = new int[targets.Items.Count];
            var rootIndices = new Dictionary<Entity, int>(targets.Items.Count);
            for (int i = 0; i < targets.Items.Count; i++)
            {
                rootIndices[targets.Items[i].Entity] = i;
                targets.RootImpact[i] = 1;
            }
            foreach (DeletionUnit unit in units)
            {
                if (rootIndices.TryGetValue(unit.Root, out int index)) targets.RootImpact[index] = unit.Count;
                targets.LargestUnit = Math.Max(targets.LargestUnit, unit.Count);
                if (unit.Count > MaxBatchImpact) targets.OversizedUnits++;
            }
            if (preparation != null) preparation.BatchSetupMs = ElapsedMilliseconds(started);
            return targets;
        }
    }
}
