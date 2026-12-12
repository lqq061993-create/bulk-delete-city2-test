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
