using System;
using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Unity.Entities;

namespace BulkDelete
{
    internal sealed partial class DemolitionScheduler
    {
        private void SubmitReadyBatches(BatchAdvance advance)
        {
            float deadline = UnityEngine.Time.realtimeSinceStartup + ResolveBatchBudgetMs() * 0.001f;
            do
            {
                SubmitDeletionBatch(advance);
                advance = BatchAdvance.Advance;
            } while (IsRunning && m_LastBatchOutstanding == 0 && UnityEngine.Time.realtimeSinceStartup < deadline);
        }

        private void SubmitDeletionBatch(BatchAdvance advance)
        {
            if (m_LastBatchOutstanding > 0)
            {
                int gone = 0;
                for (int i = 0; i < m_LastBatchSubmitted.Count; i++)
                {
                    if (!IsLiveDeletionTarget(m_LastBatchSubmitted[i])) gone++;
                }

                m_TaskRecord.Observed += gone;
                m_PendingAuditLog.Observed += gone;
                if (gone < m_LastBatchSubmitted.Count)
                    foreach (Entity e in m_LastBatchSubmitted)
                        if (IsLiveDeletionTarget(e)) m_PendingAuditLog.Outstanding.Add(e);
                int unconfirmed = m_LastBatchSubmitted.Count - gone;
                m_TaskRecord.Kept += unconfirmed;
                m_TaskRecord.Unconfirmed += unconfirmed;
                if (advance == BatchAdvance.TimedOut && gone == 0)
                {
                    if (!m_TaskSkipBatchRevalidation)
                    {
                        // The observation window closed with nothing removed yet. That is a conservative
                        // stop, not proof the game rejected the batch: deletions are deferred and can be
                        // slower than the window. The remainder goes back to the player instead of the tool
                        // deleting on top of a state it has not confirmed.
                        m_TaskRecord.Review += m_LastBatchSubmitted.Count;
                        LogBatchRecord("observe-timeout", m_TaskRecord);
                        FinishBatchObservation();
                        m_Notice = "deletion_observe_timeout";
                        PauseDeletion("changed");
                        return;
                    }

                    LogBatchRecord("observe-timeout-skip", m_TaskRecord);
                }

                // A partial result is normal: occupants and deferred removals outlive the batch. Only
                // record it; the next batch revalidates the remainder against live state.
                if (unconfirmed > 0)
                {
                    LogBatchRecord("observe-partial", m_TaskRecord);
                }

                FinishBatchObservation();
            }

            SelectionResult approved = m_BatchedDeletion;
            int rootCount = m_DeletionItems.Count;
            int remaining = rootCount + m_DeferredDeletionNodes.Count - m_NextDeletionItem;
            if (remaining == 0)
            {
                if (m_BlockedDeletionItems != null || m_BlockedDeletionNodes != null)
                {
                    PauseDeletion("changed");
                    if (!RecordingFailed) m_Notice = m_InterruptedDeletion != null ? "deletion_changed" : string.Empty;
                }
                else
                {
                    m_Notice = string.Empty;
                    FinishDeletionBatches("complete");
                }
                return;
            }

            // A junction may only be eligible once all its approved edges and owners are gone.
            // Retry the original plan's junctions after submitting every ordinary batch.
            bool cleaningNodes = m_NextDeletionItem >= rootCount;
            int nodeOffset = m_NextDeletionItem - rootCount;
            int phase = cleaningNodes ? 4 : DeletionPhase(m_DeletionItems[m_NextDeletionItem]);

            // Size the next batch from the measured cost of the previous one, bounded by the player's
            // batch size and main-thread budget. The cap is the configured size, never the hard maximum,
            // so a small setting cannot be doubled away by the speed probe.
            int configuredCap = ResolveBatchSize();
            if (m_LastBatchCostMs > 0)
            {
                m_BatchLength = BatchWindowPolicy.NextLength(configuredCap, m_BatchLength, m_LastBatchCostMs, ResolveBatchBudgetMs());
            }

            int batchCap = m_BatchLength < 1 ? 1 : m_BatchLength;
            if (batchCap > configuredCap) batchCap = configuredCap;
            int length = cleaningNodes ? Math.Min(batchCap, remaining) : 1;
            while (phase < 3 && length < batchCap && m_NextDeletionItem + length < rootCount &&
                   DeletionPhase(m_DeletionItems[m_NextDeletionItem + length]) == phase)
                length++;

            if (!cleaningNodes)
                length = BatchWindowPolicy.FitImpact(m_RootImpact, m_NextDeletionItem, length, MaxBatchImpact);

            float batchStarted = UnityEngine.Time.realtimeSinceStartup;

            Settings settings = Mod.Settings;
            SelectionFilterMask filter = settings.BuildFilterMask();
            SafetyOptions safety = settings.BuildSafetyOptions();
            SelectionResult batch;
            string reviewReason;
            Entity expansionTarget;
            while (true)
            {
                m_TaskRecord.PlanningPasses++;
                batch = cleaningNodes
                    ? SelectionCollector.Revalidate(World, EntityManager, approved, Array.Empty<SelectedEntityItem>(),
                        filter, safety, m_BatchedDeletionUnderground, m_DeferredDeletionNodes.GetRange(nodeOffset, length),
                        forBatch: true)
                    : SelectionCollector.Revalidate(World, EntityManager, approved,
                        m_DeletionItems.GetRange(m_NextDeletionItem, length), filter, safety, m_BatchedDeletionUnderground,
                        forBatch: true);
                reviewReason = GetBatchReviewReason(batch, approved, cleaningNodes, length, out expansionTarget);
                int narrower = BatchWindowPolicy.NarrowCandidate(length, batch.EffectiveCount > MaxBatchImpact,
                    reviewReason != null);
                if (narrower == length) break;
                length = narrower;
            }

            if (reviewReason != null)
            {
                // The narrowed batch contains one target. Keep it for review and continue with
                // the other approved targets before asking the player to review the remainder.
                if (cleaningNodes)
                    (m_BlockedDeletionNodes ??= new List<Entity>()).Add(m_DeferredDeletionNodes[nodeOffset]);
                else
                    (m_BlockedDeletionItems ??= new List<SelectedEntityItem>()).Add(m_DeletionItems[m_NextDeletionItem]);

                if (++m_TaskRecord.Review <= 8)
                {
                    string detail = expansionTarget == Entity.Null ? string.Empty : DescribeExpansion(expansionTarget);
                    StatusLogger.AppendStatusLine($"[State: batch-review-deferred, Operation: {m_PendingAuditLog?.OperationId}, Reason: {reviewReason}, Phase: {phase}{detail}]");
                }
                m_NextDeletionItem++;
                m_Notice = "deleting|" + RemainingText();
                return;
            }

            string blockReason = SubmitDeletionPlan(batch.Plan);
            if (blockReason != null)
            {
                // The gate refused this batch, so nothing was written and the cursor must not move: the
                // batch task stops here and the remainder goes back to the player.
                m_Notice = blockReason;
                PauseDeletion("stopped");
                return;
            }
            KeepUnsubmittedTargets(approved.Plan, cleaningNodes, nodeOffset, length);
            m_NextDeletionItem += length;
            if (batch.Plan.Submitted.Count > 0) m_TaskRecord.Batches++;
            else m_TaskRecord.EmptyWindows++;
            m_TaskRecord.Submitted += batch.Plan.Submitted.Count;
            m_TaskRecord.Pending = remaining - length +
                (m_BlockedDeletionItems?.Count ?? 0) + (m_BlockedDeletionNodes?.Count ?? 0);
            RecordObservation(batch.Plan);
            if (m_Capture.RecordFailed)
            {
                // Commands have already been queued. Keep only the remainder and settle the prefix once.
                PauseDeletion("record_failed");
                return;
            }

            // Measured cost of the batch itself (revalidation plus command creation), not of the
            // game processing it; that is what the next batch length is derived from.
            int costMs = (int)Math.Round((UnityEngine.Time.realtimeSinceStartup - batchStarted) * 1000f);
            m_LastBatchCostMs = costMs < 1 ? 1 : costMs;
            m_BatchLength = length;
            m_BatchObserveDeadline = UnityEngine.Time.realtimeSinceStartup + (cleaningNodes ? NodeObserveTimeout : BatchObserveTimeout);
            m_Notice = "deleting|" + m_TaskRecord.Pending;
        }

        private void KeepUnsubmittedTargets(DeletionPlan approved, bool cleaningNodes, int nodeOffset, int length)
        {
            if (cleaningNodes)
            {
                for (int i = nodeOffset; i < nodeOffset + length; i++)
                {
                    Entity node = m_DeferredDeletionNodes[i];
                    if (!IsUnsubmittedLiveTarget(node)) continue;
                    (m_BlockedDeletionNodes ??= new List<Entity>()).Add(node);
                    m_TaskRecord.Review++;
                }
                return;
            }

            for (int i = m_NextDeletionItem; i < m_NextDeletionItem + length; i++)
            {
                SelectedEntityItem item = m_DeletionItems[i];
                // Traffic can leave the marquee during demolition. An approved static asset
                // that was omitted from this write remains part of the remainder.
                if (item.Category == SelectionCategory.Moving || !approved.Submitted.Contains(item.Entity) ||
                    !IsUnsubmittedLiveTarget(item.Entity))
                    continue;
                (m_BlockedDeletionItems ??= new List<SelectedEntityItem>()).Add(item);
                m_TaskRecord.Review++;
            }
        }

        private string GetBatchReviewReason(SelectionResult batch, SelectionResult approved,
            bool cleaningNodes, int length, out Entity expansionTarget)
        {
            expansionTarget = Entity.Null;
            if (batch.RequiresIdentityReview) return "asset-replaced";
            if (batch.AffectsProtectedObject) return "protected-object";
            if (HasNewImportantBuilding(batch, approved)) return "new-important-building";
            if (batch.Plan.TryFindConfirmationExpansion(approved.Plan, out expansionTarget)) return "cascade-expanded";
            if (!m_TaskSkipBatchRevalidation && !cleaningNodes &&
                MissesLiveStaticTarget(batch, m_DeletionItems, m_NextDeletionItem, length))
                return "static-target-unavailable";
            return null;
        }

        private string DescribeExpansion(Entity entity)
        {
            string kind = EntityManager.HasComponent<Edge>(entity) ? "edge" :
                EntityManager.HasComponent<Game.Net.Node>(entity) ? "node" :
                EntityManager.HasComponent<Lane>(entity) ? "lane" :
                EntityManager.HasComponent<Game.Objects.Secondary>(entity) ? "secondary-object" :
                EntityManager.HasComponent<Game.Buildings.Building>(entity) ? "building" :
                EntityManager.HasComponent<Game.Buildings.ServiceUpgrade>(entity) ? "upgrade" :
                EntityManager.HasComponent<Game.Areas.Area>(entity) ? "area" :
                EntityManager.HasComponent<Game.Objects.Object>(entity) ? "sub-object" : "other";
            Entity owner = EntityManager.HasComponent<Owner>(entity)
                ? EntityManager.GetComponentData<Owner>(entity).m_Owner
                : Entity.Null;
            return $", Expansion: {kind} {entity}, Owner: {owner}";
        }

        private string SubmitDeletionPlan(DeletionPlan plan)
        {
            // Final write boundary: every path that can delete an entity goes through here, so the
            // compatibility gate is checked again immediately before the command buffer is filled.
            string recordingBlock = m_Capture.CheckBeforeWrite(World);
            if (recordingBlock != null) return recordingBlock;
            int tier = (int)m_GetDeletionTier();
            if (!DeletionGate.TryClaimSubmit(tier, out string gateReason))
            {
                StatusLogger.AppendStatusLine("[State: deletion-blocked, Reason: " + gateReason + ", Stage: submit]");
                return "deletion_blocked_compat";
            }

            plan.Submitted.ExceptWith(m_SubmittedEntities);
            plan.Submitted.RemoveWhere(entity => !EntityManager.Exists(entity) || EntityManager.HasComponent<Deleted>(entity));
            if (plan.Submitted.Count == 0) return null;

            // The gateway re-checks the tier right before commands are written. A refusal leaves the
            // barrier's buffer empty, so the cursor must not advance.
            if (!DeletionGate.Submit(tier, EntityManager,
                    m_DeletionBarrier.CreateCommandBuffer(), plan, out _, out gateReason))
            {
                StatusLogger.AppendStatusLine("[State: deletion-blocked, Reason: " + gateReason + ", Stage: gate]");
                return "deletion_blocked_compat";
            }

            m_SubmittedEntities.UnionWith(plan.Submitted);
            m_Capture.Record(World, plan.Submitted);

            m_PendingAuditLog.Batches++;
            m_PendingAuditLog.Submitted += plan.Submitted.Count;
            return null;
        }

        internal bool MissesLiveStaticTarget(SelectionResult batch,
            IReadOnlyList<SelectedEntityItem> expected, int offset, int length)
        {
            if (batch.Items.Count == length) return false;

            var kept = new HashSet<Entity>(batch.Entities);
            for (int i = offset; i < offset + length; i++)
            {
                SelectedEntityItem item = expected[i];
                if (item.Category != SelectionCategory.Moving && IsLiveDeletionTarget(item.Entity) &&
                    !kept.Contains(item.Entity))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// True only while the entity still exists, is not marked Deleted, and still carries at least one
        /// live game component. When Unity ECS destroys an entity carrying an ICleanupComponentData /
        /// ICleanupBufferElementData (such as third-party mods like Write Everywhere or StateOwnedEnterprise),
        /// DestroyEntity strips Deleted and all regular components while keeping an empty cleanup stub alive
        /// (Exists == true). Treating that cleanup stub as live stalls every batch for BatchObserveTimeout (3s).
        /// </summary>
        private bool IsLiveDeletionTarget(Entity entity)
        {
            if (!EntityManager.Exists(entity) || EntityManager.HasComponent<Deleted>(entity))
            {
                return false;
            }

            return EntityManager.HasComponent<PrefabRef>(entity)
                || EntityManager.HasComponent<Game.Objects.Object>(entity)
                || EntityManager.HasComponent<Edge>(entity)
                || EntityManager.HasComponent<Game.Net.Node>(entity)
                || EntityManager.HasComponent<Lane>(entity)
                || EntityManager.HasComponent<Game.Areas.Area>(entity)
                || EntityManager.HasComponent<Game.Vehicles.Vehicle>(entity)
                || EntityManager.HasComponent<Game.Creatures.Creature>(entity)
                || EntityManager.HasComponent<Game.Routes.Route>(entity);
        }

        /// <summary>
        /// Counts the facility units the remaining items belong to. Units come from the approved plan,
        /// so the number shown to the player is the same grouping the batch used, not a re-guess from
        /// the leftover list.
        /// </summary>
        private void CountRemainingUnits(List<SelectedEntityItem> roots, out int unitCount, out int largestUnit)
        {
            unitCount = 0;
            largestUnit = 0;
            if (roots == null || roots.Count == 0) return;

            List<DeletionUnit> units = m_BatchedDeletion != null ? m_BatchedDeletion.Plan.Units : null;
            if (units == null || units.Count == 0) return;

            var unitOf = new Dictionary<Entity, int>();
            var unitSize = new int[units.Count];
            for (int i = 0; i < units.Count; i++)
            {
                unitSize[i] = units[i].Count;
                List<Entity> members = units[i].Members;
                for (int j = 0; j < members.Count; j++)
                {
                    unitOf[members[j]] = i;
                }
            }

            var itemUnit = new int[roots.Count];
            for (int i = 0; i < roots.Count; i++)
            {
                itemUnit[i] = unitOf.TryGetValue(roots[i].Entity, out int unit) ? unit : -1;
            }

            UnitRemainder.Count(itemUnit, itemUnit.Length, unitSize, unitSize.Length, out unitCount, out largestUnit);
        }
    }
}
