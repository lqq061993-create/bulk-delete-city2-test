using System;
using System.Collections.Generic;
using BulkDelete;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;

internal static partial class DeletionRegression
{
    private static void TestSchedulerPacksIndependentRoadUnits()
    {
        var em = new EntityManager();
        var world = new World(em);
        var barrier = new ToolOutputBarrier();
        var roots = new List<SelectedEntityItem>();
        int nextLane = 10001;
        foreach (int size in new[] { 300, 200, 300, 200 })
        {
            Entity road = em.Make(9900 + roots.Count);
            em.Set(road, new Edge());
            var lanes = new SubLane[size - 1];
            for (int i = 0; i < lanes.Length; i++)
            {
                Entity lane = em.Make(nextLane++);
                em.Set(lane, new Lane());
                em.Set(lane, new Owner { m_Owner = road });
                lanes[i] = new SubLane { m_SubLane = lane };
            }
            em.Buffer(road, lanes);
            roots.Add(Item(road));
        }
        var approved = SelectionCollector.Revalidate(world, em, new SelectionResult { Shape = ReviewShape },
            roots, SelectionFilterMask.All, SafetyOptions.Default, false);
        var scheduler = new DemolitionScheduler(world, barrier, new InactiveUndoClient(), () => CompatibilityTier.Verified);
        scheduler.Start(approved, skipRevalidation: false, underground: false, resume: false, operation: "packed-roads");
        Check(barrier.Writes.Count == 1 && barrier.Writes[0].Deleted.Count == 500, "The first two facilities fit in one 500-entity write");
        barrier.Playback(em);
        scheduler.Advance(default, stopped: false);
        Check(barrier.Writes.Count == 1 && barrier.Writes[0].Deleted.Count == 500, "The second two facilities fit without exceeding the 512-entity window");
        barrier.Playback(em);
        scheduler.Advance(default, stopped: false);
        Check(!scheduler.IsRunning && scheduler.Interrupted == null, "All 1,000 approved entities are processed in two writes");
    }

    private static void TestMissedApprovedRoadStaysInRemainderWhenReviewIsSkipped()
    {
        var em = new EntityManager();
        var world = new World(em);
        var barrier = new ToolOutputBarrier();
        Entity originalPrefab = em.Make(9500);
        var roads = new List<SelectedEntityItem>();
        for (int i = 0; i < 129; i++)
        {
            Entity edge = em.Make(9600 + i);
            em.Set(edge, new Edge());
            em.Set(edge, new Curve());
            em.Set(edge, new PrefabRef { m_Prefab = originalPrefab });
            em.Set(edge, new Game.Objects.Transform());
            roads.Add(Item(edge));
        }
        var approved = SelectionCollector.Revalidate(world, em, new SelectionResult { Shape = ReviewShape },
            roads, SelectionFilterMask.All, SafetyOptions.Default, false);
        var scheduler = new DemolitionScheduler(world, barrier, new InactiveUndoClient(), () => CompatibilityTier.Verified);
        var result = scheduler.Start(approved, skipRevalidation: true, underground: false, resume: false, operation: "road-remnant");
        Check(result.Started && scheduler.IsRunning && barrier.Writes.Count == 1, "The first approved road batch is submitted");

        Entity rebuildingRoad = roads[roads.Count - 2].Entity;
        Entity replacementRoad = roads[roads.Count - 1].Entity;
        var shifted = new Game.Objects.Transform { m_Position = new Unity.Mathematics.float3 { x = 25 } };
        em.Set(rebuildingRoad, shifted);
        em.Set(replacementRoad, shifted);
        em.Set(replacementRoad, new PrefabRef { m_Prefab = em.Make(9501) });

        int steps = 0;
        while (scheduler.IsRunning && steps++ < 100)
        {
            barrier.Playback(em);
            UnityEngine.Time.realtimeSinceStartup += 0.016f;
            scheduler.Advance(default, stopped: false);
        }

        Check(!scheduler.IsRunning, "The rest of the eligible road batches can finish");
        Check(em.HasComponent<Deleted>(rebuildingRoad), "The same approved road is removed after its geometry shifts");
        Check(!em.HasComponent<Deleted>(replacementRoad), "An unapproved replacement cannot be submitted");
        Check(scheduler.Interrupted?.RequiresReview == true && scheduler.Interrupted.Items.Count == 1 &&
              scheduler.Interrupted.Items[0].Entity == replacementRoad,
            "Skip revalidation must still report the live road that was never submitted");
    }
}

namespace Game.Tools
{
    internal sealed class ToolOutputBarrier
    {
        internal readonly List<EntityCommandBuffer> Writes = new List<EntityCommandBuffer>();

        internal EntityCommandBuffer CreateCommandBuffer()
        {
            var commands = new EntityCommandBuffer();
            Writes.Add(commands);
            return commands;
        }

        internal void Playback(EntityManager em)
        {
            foreach (var buffer in Writes)
            {
                foreach (var entity in buffer.Deleted)
                {
                    if (em.Exists(entity)) em.Set(entity, new Deleted());
                }
            }
            Writes.Clear();
        }
    }
}

namespace UnityEngine
{
    internal static class Time
    {
        public static float realtimeSinceStartup { get; set; }
    }
}

namespace BulkDelete
{
    internal sealed class Settings
    {
        public int DeletionBatchSize => 8;
        public int DeletionBatchBudgetMs => 8;
        public bool SkipBatchRevalidation { get; set; } = true;
        public SelectionFilterMask BuildFilterMask() => SelectionFilterMask.All;
        public SafetyOptions BuildSafetyOptions() => SafetyOptions.Default;
    }

    internal static class Mod
    {
        public static Settings Settings { get; } = new Settings();
        public static bool RuntimeActive => true;
    }

    internal static class StatusLogger
    {
        public static readonly List<string> Lines = new();
        public static void AppendStatusLine(string line) => Lines.Add(line);
    }

    internal sealed class InactiveUndoClient : IUndoInteropClient
    {
        public BridgeStatus QueryStatus(World world) => default;
        public CoveragePreflightResult PreflightCoverage(World world, EntityManager manager, string operation, int revision,
            IReadOnlyCollection<Entity> roots, IReadOnlyCollection<Entity> submitted, IReadOnlyCollection<Entity> affected, bool underground) =>
            throw new InvalidOperationException("No undo host");
        public CaptureSessionResult BeginCaptureBeforeFirstWrite(World world, EntityManager manager, string operation, int revision,
            IReadOnlyCollection<Entity> submitted, IReadOnlyCollection<Entity> affected, bool underground) =>
            throw new InvalidOperationException("No undo host");
        public bool RecordSubmittedBatch(World world, string ticket, int batchSequenceId, IReadOnlyCollection<Entity> submitted) =>
            throw new InvalidOperationException("No undo host");
        public FinalizeResult FinalizeCapture(World world, string ticket, int unsubmitted, string reason) =>
            throw new InvalidOperationException("No undo host");
        public void NotifyWorldOrLifecycleReset(World world, string ticket, string reason) =>
            throw new InvalidOperationException("No undo host");
    }
}
