using System;
using System.Collections.Generic;
using BulkDelete;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Entities;

internal static partial class DeletionRegression
{
    private static void TestLargeDeletionPreparation()
    {
        var em = new EntityManager();
        var world = new World(em);
        var barrier = new ToolOutputBarrier();
        var undo = new PreparationUndoClient(barrier);
        var scheduler = new DemolitionScheduler(world, barrier, undo, () => CompatibilityTier.Verified);
        Entity road = em.Make(41000);
        em.Set(road, new Edge());
        var lanes = new SubLane[5000];
        for (int i = 0; i < lanes.Length; i++)
        {
            Entity lane = em.Make(road.Index + i + 1);
            em.Set(lane, new Lane());
            em.Set(lane, new Owner { m_Owner = road });
            lanes[i] = new SubLane { m_SubLane = lane };
        }
        em.Buffer(road, lanes);
        var approved = SelectionCollector.Revalidate(world, em, new SelectionResult { Shape = ReviewShape },
            new[] { Item(road) }, SelectionFilterMask.All, SafetyOptions.Default, false);
        const int revision = 17;
        bool HasNoWrites() => undo.CaptureCount == 0 && barrier.Writes.Count == 0 && !scheduler.IsRunning;

        scheduler.BeginPreparation(approved, approved, revision);
        Check(scheduler.AdvancePreparation(approved, revision) == null && scheduler.IsPreparing && HasNoWrites(),
            "Large preparation yields before creating a capture or submitting commands");
        Check(scheduler.AdvancePreparation(approved, revision + 1) == null && !scheduler.IsPreparing && HasNoWrites(),
            "A new selection revision cancels preparation even if the pending selection object is unchanged");

        scheduler.BeginPreparation(approved, approved, revision);
        scheduler.AdvancePreparation(approved, revision);
        Check(scheduler.AdvancePreparation(approved, revision, "stopped") == null &&
            !scheduler.IsPreparing && HasNoWrites(), "Escape discards preparation without starting deletion");

        scheduler.BeginPreparation(approved, approved, revision, autoApproved: true);
        scheduler.AdvancePreparation(approved, revision);
        Entity addedRoad = em.Make(47000);
        em.Set(addedRoad, new Edge());
        em.Buffer(road, new SubNet { m_SubNet = addedRoad });
        var prepared = FinishPreparation();
        var changed = scheduler.ReviewConfirmation(approved, SelectionFilterMask.All, SafetyOptions.Default,
            false, true, 500, prepared);
        Check(changed.NeedsReview && changed.Current.Plan.Submitted.Contains(addedRoad) && HasNoWrites(),
            "A structural addition during auto-approved preparation still requires review with skip enabled");

        em.Buffer<SubNet>(road);
        scheduler.BeginPreparation(approved, approved, revision, autoApproved: true);
        scheduler.AdvancePreparation(approved, revision);
        Entity oldLane = lanes[0].m_SubLane;
        Entity replacement = em.Make(47001);
        Entity addedLane = em.Make(47002);
        em.Set(oldLane, new Deleted());
        em.Set(replacement, new Lane());
        em.Set(replacement, new Owner { m_Owner = road });
        em.Set(addedLane, new Lane());
        em.Set(addedLane, new Owner { m_Owner = road });
        Array.Resize(ref lanes, lanes.Length + 1);
        lanes[0] = new SubLane { m_SubLane = replacement };
        lanes[lanes.Length - 1] = new SubLane { m_SubLane = addedLane };
        em.Buffer(road, lanes);
        prepared = FinishPreparation();
        const int threshold = 5001;
        var manual = scheduler.ReviewConfirmation(approved, SelectionFilterMask.All, SafetyOptions.Default,
            false, false, threshold);
        Check(manual.NeedsReview && manual.Current.EffectiveCount == 5002,
            "An increased generated-lane count still crosses the warning threshold for manual confirmation");
        var refreshed = scheduler.ReviewConfirmation(approved, SelectionFilterMask.All, SafetyOptions.Default,
            false, false, threshold, prepared);
        Check(!refreshed.NeedsReview && !refreshed.Current.AffectsProtectedObject && HasNoWrites(),
            "An already-auto-approved run remains eligible when only the generated lane count crosses the warning threshold");
        var targets = scheduler.PrepareBatchTargets(refreshed.Current, resume: false, prepared);
        var capture = scheduler.PrepareCapture(prepared.OperationId, revision, refreshed.Current, false,
            new PartialUndoGateState(), allowPartial: false, resume: false);
        Check(capture.CanDelete && undo.Captured.Count == 5002 && undo.Captured.Contains(replacement) &&
            undo.Captured.Contains(addedLane) &&
            !undo.Captured.Contains(oldLane), "Undo captures the whole live plan including a regenerated lane");
        var started = scheduler.Start(refreshed.Current, false, false, false, prepared.OperationId, targets);
        Check(started.Started && barrier.Writes.Count == 1 && barrier.Writes[0].Deleted.SetEquals(undo.Captured) &&
            undo.CaptureCount == 1 && undo.RecordCount == 1,
            "First write immediately follows capture and preserves the oversized facility as one unit");
        barrier.Playback(em);
        scheduler.Advance(default, stopped: false);
        Check(!scheduler.IsRunning, "The prepared batch finishes through normal observation");

        DemolitionScheduler.BatchPreparation FinishPreparation()
        {
            for (int i = 0; i < 100 && scheduler.IsPreparing; i++)
            {
                var result = scheduler.AdvancePreparation(approved, revision);
                if (result != null) return result;
                Check(HasNoWrites(), "Preparation slices leave the undo host and command barrier untouched");
            }
            throw new InvalidOperationException("Preparation did not finish");
        }
    }

    private sealed class PreparationUndoClient : IUndoInteropClient
    {
        private readonly ToolOutputBarrier m_Barrier;
        internal HashSet<Entity> Captured;
        internal int CaptureCount;
        internal int RecordCount;
        internal int Accepted;
        internal string Fault;
        internal bool Offline;

        internal PreparationUndoClient(ToolOutputBarrier barrier) => m_Barrier = barrier;

        public BridgeStatus QueryStatus(World world) =>
            Offline ? default : new BridgeStatus { Available = true, CanRecordBulkDelete = true, ActiveTicketId = CaptureCount > 0 ? "staged" : null };

        public CoveragePreflightResult PreflightCoverage(World world, EntityManager manager, string operation, int revision,
            IReadOnlyCollection<Entity> roots, IReadOnlyCollection<Entity> submitted, IReadOnlyCollection<Entity> affected, bool underground) =>
            new CoveragePreflightResult { Success = true, SelectionRevision = revision, CapturedEstimate = affected.Count };

        public CaptureSessionResult BeginCaptureBeforeFirstWrite(World world, EntityManager manager, string operation, int revision,
            IReadOnlyCollection<Entity> submitted, IReadOnlyCollection<Entity> affected, bool underground)
        {
            Check(m_Barrier.Writes.Count == 0 && CaptureCount++ == 0, "Only one capture begins and precedes the first command");
            Captured = new HashSet<Entity>(submitted);
            return new CaptureSessionResult { Success = true, TicketId = "staged", CapturedCount = affected.Count };
        }

        public bool RecordSubmittedBatch(World world, string ticket, int batchSequenceId, IReadOnlyCollection<Entity> submitted)
        {
            Check(ticket == "staged" && batchSequenceId == RecordCount + 1 && m_Barrier.Writes.Count == 1,
                "The first command is recorded against its capture ticket");
            RecordCount++;
            if (Fault == "record" && RecordCount == 2) return false;
            Accepted += submitted.Count;
            return true;
        }

        public FinalizeResult FinalizeCapture(World world, string ticket, int unsubmitted, string reason) =>
            new FinalizeResult { Completed = true, PushedHistory = Fault != "finish" && Fault != "single", CapturedTotal = Accepted };

        public void NotifyWorldOrLifecycleReset(World world, string ticket, string reason) =>
            throw new InvalidOperationException("The test capture should finalize normally");
    }
}
