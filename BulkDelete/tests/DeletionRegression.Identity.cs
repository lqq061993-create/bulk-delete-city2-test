using System;
using System.Collections.Generic;
using System.Linq;
using BulkDelete;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;

internal static partial class DeletionRegression
{
    private static void AssertAudit(string id, bool pass, string evidence) => Check(pass, id + " | " + evidence);
    private static void TestBatchSizeAndTargetIdentity()
    {
        foreach (var n in new[] { 8, 9, 128, 129 }) Cap(n);
        foreach (var fault in new[] { "disconnect", "record", "finish", "single" })
            CaptureFault(fault);
        CoverageBeforeConfirmation();
        VerifySmallAudit();
        PrefabReview();
        PrefabReview(true);
        PrefabBatch(false);
        PrefabBatch(true);
    }
    private static (EntityManager em, ToolOutputBarrier barrier, DemolitionScheduler sched, SelectionResult plan)
        MakeCase(int n)
    {
        var em = new EntityManager();
        var world = new World(em);
        var barrier = new ToolOutputBarrier();
        var sched = new DemolitionScheduler(world, barrier, new InactiveUndoClient(), () => CompatibilityTier.Verified);
        var prefab = em.Make(9999);
        var roots = new List<SelectedEntityItem>();
        for (int i = 0; i < n; i++)
        {
            var road = em.Make(10000 + i);
            em.Set(road, new Edge());
            em.Set(road, new Curve());
            em.Set(road, new PrefabRef { m_Prefab = prefab });
            em.Set(road, new Game.Objects.Transform());
            roots.Add(Item(road));
        }
        var plan = SelectionCollector.Revalidate(world, em, new SelectionResult { Shape = ReviewShape }, roots,
            SelectionFilterMask.All, SafetyOptions.Default, false);
        if (plan.Count != n || plan.Plan.Submitted.Count != n || plan.Items[n - 1].Prefab != prefab)
            throw new Exception("Unexpected independent road fixture");
        return (em, barrier, sched, plan);
    }
    private static void CoverageBeforeConfirmation()
    {
        var (em, barrier, _, plan) = MakeCase(17);
        var client = new PreparationUndoClient(barrier);
        var sched = new DemolitionScheduler(new World(em), barrier, client, () => CompatibilityTier.Verified);
        var preview = sched.PreviewCoverage("offline", 2, plan, false);
        Check(preview.HadHost && preview.Text == "17|0|full" && client.CaptureCount == 0 && barrier.Writes.Count == 0,
            "Preview must not reserve a ticket or submit commands");
        client.Offline = true;
        var capture = sched.PrepareCapture("offline", 2, plan, false, new PartialUndoGateState(), false, false, preview.HadHost);
        Check(!capture.CanDelete && capture.Reason == "capture_failed" && barrier.Writes.Count == 0,
            "Service lost after preview requires consent even on a fresh selection");
        Check(StatusLogger.Lines.Last().Contains("offline_before_confirm") && StatusLogger.Lines.Last().Contains("Operation: offline"),
            "A pre-confirm disconnect is distinguishable in the local summary");
    }

    private static void VerifySmallAudit()
    {
        var (em, barrier, sched, plan) = MakeCase(1);
        Check(sched.PreviewCoverage("small", 1, plan, false).Text == "0|1|offline", "Standalone preview shows no history");
        sched.Start(plan, false, false, false, "small");
        Check(sched.LastResult == "1|0|0|0|none|0|none|small", "A submitted command is not proof of deletion");
        barrier.Playback(em);
        sched.AdvanceAudit(default);
        sched.AdvanceAudit(default);
        Check(sched.LastResult == "1|1|0|0|none|0|none|small", "A single write is checked after playback");
        sched.ResetForWorldChange("test");
        Check(sched.LastResult == "", "No stale counts survive a world change");
    }

    private static void CaptureFault(string fault)
    {
        var (em, barrier, _, plan) = MakeCase(fault == "single" ? 1 : 17);
        var client = new PreparationUndoClient(barrier) { Fault = fault };
        var sched = new DemolitionScheduler(new World(em), barrier, client, () => CompatibilityTier.Verified);
        var gate = new PartialUndoGateState();
        Check(sched.PrepareCapture("demo", 1, plan, false, gate, false, false).CanDelete, "Initial capture");
        string notice = sched.Start(plan, false, false, false, "demo").Notice;
        int total = 0;
        for (int tick = 0; ; tick++)
        {
            if (tick >= 100) throw new Exception("Fault recovery did not terminate");
            total += barrier.Writes.Sum(x => x.Deleted.Count);
            if (!sched.IsRunning) break;
            barrier.Playback(em);
            if (fault == "disconnect") client.Offline = true;
            notice = sched.Advance(default, false);
        }
        int expected = fault == "disconnect" ? 8 : fault == "record" ? 16 : plan.Count;
        Check(total == expected && (sched.Interrupted?.Items.Count ?? 0) == plan.Count - expected,
            $"{fault} should stop before the next batch and retain only unwritten items. Submitted {total}");
        Check(notice == "undo_record_failed", $"{fault} must report missing undo coverage, got {notice}");
        if (fault == "record")
        {
            Check(sched.LastResult == "16|8|1|1|partial|8|record_failed|demo",
                "Only the first eight are observed and recorded at interruption");
            barrier.Playback(em);
            sched.FlushPendingAuditLog();
            Check(sched.LastResult == "16|16|1|1|partial|8|record_failed|demo",
                "The second batch can disappear without being saved in history");
            string summary = StatusLogger.Lines.Last();
            Check(summary.Contains("Operation: demo") && summary.Contains("RecordedBatches: 1/2") &&
                summary.Contains("Recorded: 8,") && summary.Contains("Stage: record_failed"),
                "Log identifies failed record and actual saved prefix");
        }
        if (fault == "finish" || fault == "single")
        {
            sched.FlushPendingAuditLog();
            Check(sched.LastResult.Contains("|unknown|0|finalize_failed|") &&
                StatusLogger.Lines.Last().Contains("Stage: finalize_failed"), "Failed save never claims a recorded count");
        }
        if (fault == "disconnect")
        {
            var rest = sched.RevalidateInterrupted(null);
            Check(!sched.PrepareCapture("retry", 2, rest, false, gate, false, true).CanDelete,
                "Resuming after service loss must require consent");
        }
    }
    private static void Cap(int n)
    {
        var (em, barrier, sched, plan) = MakeCase(n);
        var start = sched.Start(plan, false, false, false, "cap");
        int actual = barrier.Writes.Sum(x => x.Deleted.Count);
        int cap = Mod.Settings.DeletionBatchSize;
        AssertAudit("first-write-" + n, start.Started && actual > 0 && actual <= cap,
            $"configured={cap} selected={n} firstWrite={actual} batched={sched.IsRunning}");
    }
    private static void PrefabReview(bool skip = false)
    {
        var (em, barrier, sched, plan) = MakeCase(1);
        var e = plan.Items[0].Entity;
        var before = plan.Items[0].Prefab;
        var after = em.Make(8888);
        em.Set(e, new PrefabRef { m_Prefab = after });
        var r = sched.ReviewConfirmation(plan, SelectionFilterMask.All, SafetyOptions.Default, false, skip, 50);
        AssertAudit("prefab-before-confirm", r.NeedsReview || !r.Current.Plan.Submitted.Contains(e),
            $"prefab={before.Index} to {after.Index} skipReview={skip} review={r.NeedsReview} eligible={r.Current.Plan.Submitted.Contains(e)}");
    }
    private static void PrefabBatch(bool skip)
    {
        var (em, barrier, sched, plan) = MakeCase(129);
        var e = plan.Items[128].Entity;
        var before = plan.Items[128].Prefab;
        var after = em.Make(8888);
        bool previous = Mod.Settings.SkipBatchRevalidation;
        Mod.Settings.SkipBatchRevalidation = skip;
        try { sched.Start(plan, false, false, false, "drift"); }
        finally { Mod.Settings.SkipBatchRevalidation = previous; }
        if (barrier.Writes.Any(x => x.Deleted.Contains(e))) throw new Exception("Road already submitted");
        em.Set(e, new PrefabRef { m_Prefab = after });
        int frame = 0;
        string notice = null;
        while (sched.IsRunning && ++frame < 100)
        {
            barrier.Playback(em);
            UnityEngine.Time.realtimeSinceStartup += 0.016f;
            notice = sched.Advance(default, false);
        }
        barrier.Playback(em);
        bool deleted = em.HasComponent<Deleted>(e);
        Check(notice == "deletion_changed", "A deferred replacement must display a review notice");
        AssertAudit("prefab-between-batches-" + (skip ? "skip" : "review"), !sched.IsRunning && !deleted && sched.Interrupted?.RequiresReview == true,
            $"prefab={before.Index} to {after.Index} skipReview={skip} deleted={deleted} review={sched.Interrupted?.RequiresReview == true}");
    }
}
