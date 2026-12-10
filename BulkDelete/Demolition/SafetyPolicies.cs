using System;
using System.Collections.Generic;
using Unity.Entities;

namespace BulkDelete
{
    /// <summary>
    /// Which of the batches the game is still processing has been observed as finished.
    /// </summary>
    internal enum BatchAdvance
    {
        Wait,
        Advance,
        TimedOut,
    }

    /// <summary>
    /// Sizes the next demolition batch from the measured main-thread time of the previous one
    /// instead of a fixed item count, so a slow frame shortens the batch before it stalls.
    /// </summary>
    internal static class BatchWindowPolicy
    {
        internal const int MinBatchLength = 1;
        internal const int DefaultBudgetMs = 8;

        internal static int FitImpact(IReadOnlyList<int> impact, int first, int count, int limit)
        {
            int remaining = limit;
            for (int i = 0; i < count; i++)
            {
                int cost = Math.Max(1, impact[first + i]);
                if (cost > remaining) return Math.Max(1, i);
                remaining -= cost;
            }
            return count;
        }

        internal static int NarrowCandidate(int length, bool exceedsImpact, bool needsReview) =>
            length > 1 && (exceedsImpact || needsReview) ? length / 2 : length;

        /// <summary>
        /// Returns the length to try next. A measurement within 25% of the budget keeps the
        /// current length so the batch size does not oscillate around the budget.
        /// </summary>
        internal static int NextLength(int maxLength, int lastLength, int measuredMs, int budgetMs)
        {
            if (maxLength < MinBatchLength)
            {
                return MinBatchLength;
            }

            int last = lastLength;
            if (last < MinBatchLength) last = MinBatchLength;
            if (last > maxLength) last = maxLength;

            if (measuredMs <= 0)
            {
                return last;
            }

            int budget = budgetMs < 1 ? 1 : budgetMs;
            long scaled = (long)last * budget / measuredMs;
            if (scaled < MinBatchLength) scaled = MinBatchLength;
            if (scaled > maxLength) scaled = maxLength;
            int next = (int)scaled;

            if (Math.Abs(next - last) * 4 <= last)
            {
                return last;
            }

            return next;
        }

        /// <summary>
        /// Decides whether the batch loop may submit again. <paramref name="outstanding"/> is the
        /// number of entities the previous batch asked the game to delete; the loop only advances
        /// once the game has actually removed them, or once the observation deadline passes.
        /// </summary>
        internal static BatchAdvance Evaluate(int outstanding, bool allGone, float now, float deadline)
        {
            if (outstanding <= 0 || allGone)
            {
                return BatchAdvance.Advance;
            }

            return now >= deadline ? BatchAdvance.TimedOut : BatchAdvance.Wait;
        }
    }

    /// <summary>
    /// Collects the remainder of a running batch so every pause entry keeps the same work.
    /// </summary>
    internal static class InterruptedCapture
    {
        /// <summary>
        /// Fills <paramref name="units"/> and <paramref name="nodes"/> with the indices of the
        /// still-live targets that have not been submitted yet, and returns how many were kept.
        /// The node floor mirrors the batch loop: once every unit has been submitted the node
        /// pass starts at the first deferred node.
        /// </summary>
        internal static void Capture(
            int nextUnit,
            int unitCount,
            bool[] unitAlive,
            bool[] nodeAlive,
            List<int> units,
            List<int> nodes,
            out int unitRemainder,
            out int nodeRemainder)
        {
            unitRemainder = 0;
            nodeRemainder = 0;
            units?.Clear();
            nodes?.Clear();

            int start = nextUnit < 0 ? 0 : nextUnit;
            if (unitAlive != null)
            {
                for (int i = start; i < unitCount && i < unitAlive.Length; i++)
                {
                    if (!unitAlive[i]) continue;
                    units?.Add(i);
                    unitRemainder++;
                }
            }

            if (nodeAlive != null)
            {
                int floor = FirstNodeIndex(start, unitCount);
                for (int i = floor; i < nodeAlive.Length; i++)
                {
                    if (!nodeAlive[i]) continue;
                    nodes?.Add(i);
                    nodeRemainder++;
                }
            }
        }

        /// <summary>Index inside the deferred node list where the node pass starts.</summary>
        internal static int FirstNodeIndex(int nextUnit, int unitCount)
        {
            return nextUnit > unitCount ? nextUnit - unitCount : 0;
        }
    }

    /// <summary>
    /// Counts the facility units a leftover list still covers, so a pause can report "N facilities,
    /// largest M entities" without shipping the whole grouping through the UI binding.
    /// </summary>
    internal static class UnitRemainder
    {
        /// <summary>
        /// <paramref name="itemUnit"/> maps each leftover item to the index of its unit
        /// (-1 when it has none) and <paramref name="unitSize"/> holds each unit's entity count.
        /// </summary>
        internal static void Count(
            int[] itemUnit,
            int itemCount,
            int[] unitSize,
            int unitTotal,
            out int unitCount,
            out int largestUnit)
        {
            unitCount = 0;
            largestUnit = 0;
            if (itemUnit == null || unitSize == null || itemCount <= 0 || unitTotal <= 0)
            {
                return;
            }

            int max = itemCount < itemUnit.Length ? itemCount : itemUnit.Length;
            for (int i = 0; i < max; i++)
            {
                int unit = itemUnit[i];
                if (unit < 0 || unit >= unitTotal || unit >= unitSize.Length) continue;

                // Each unit is counted once even when several of its members are still pending.
                if (IsFirstMention(itemUnit, i, unit, max)) unitCount++;

                int size = unitSize[unit];
                if (size > largestUnit) largestUnit = size;
            }
        }

        private static bool IsFirstMention(int[] itemUnit, int index, int unit, int count)
        {
            for (int i = 0; i < index && i < count; i++)
            {
                if (itemUnit[i] == unit) return false;
            }

            return true;
        }
    }

    /// <summary>
    /// The decision table every write path is gated on, expressed as a pure function of the detected
    /// tier so the same predicate the game runs can be exercised offline for all three tiers.
    /// The tier values mirror <c>CompatibilityTier</c> (Unavailable 0, PreviewOnly 1, Verified 2); the
    /// int form keeps this file free of the reflection-based compatibility layer so it can be compiled
    /// into the offline regression harness.
    /// </summary>
    internal static class CompatibilityGate
    {
        internal const int TierUnavailable = 0;
        internal const int TierPreviewOnly = 1;
        internal const int TierVerified = 2;

        /// <summary>Destructive writes need a verified build; preview-only is read-only.</summary>
        internal static bool AllowsDeletionSubmit(int tier) => tier == TierVerified;

        /// <summary>Search and picking stay available in preview mode.</summary>
        internal static bool AllowsRun(int tier) => tier > TierUnavailable;
    }

    /// <summary>Checks the deletion tier before adding any commands to the buffer.</summary>
    internal static class DeletionGate
    {
        internal const string ReasonVerifiedOnly = "tier-not-verified";
        internal const string ReasonUnavailable = "tier-unavailable";

        internal static bool TryClaimSubmit(int tier, out string reason)
        {
            if (CompatibilityGate.AllowsDeletionSubmit(tier))
            {
                reason = string.Empty;
                return true;
            }

            reason = tier == CompatibilityGate.TierUnavailable ? ReasonUnavailable : ReasonVerifiedOnly;
            return false;
        }

        /// <summary>
        /// Writes the plan only after the tier allows it. Returns false with an empty command buffer
        /// when the tier refuses, and the caller pauses without advancing its cursor.
        /// </summary>
        internal static bool Submit(int tier, EntityManager entities, EntityCommandBuffer commands,
            DeletionPlan plan, out int updatedCount, out string reason)
        {
            updatedCount = 0;
            if (!TryClaimSubmit(tier, out reason))
            {
                return false;
            }

            CascadePlanner.Submit(entities, commands, plan, out updatedCount);
            return true;
        }
    }
}
