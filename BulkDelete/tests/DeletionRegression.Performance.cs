using System;
using System.Collections.Generic;
using BulkDelete;
using Game.Net;
using Unity.Entities;

internal static partial class DeletionRegression
{
    private static void TestDragPreviewSkipsGlobalMovingScan()
    {
        var em = new EntityManager();
        var world = new World();
        Entity parked = em.Make(310);
        em.Set(parked, new Game.Vehicles.Vehicle());
        em.Set(parked, new Game.Objects.Transform());

        var preview = SelectionCollector.Collect(world, em, ReviewShape, SelectionFilterMask.Moving,
            SafetyOptions.Default, includeCascade: false, previewCandidateLimit: 32);
        Check(em.QueriesCreated == 0 && preview.Count == 0,
            "Dragging never starts the citywide fallback query for unindexed moving objects");

        var final = SelectionCollector.Collect(world, em, ReviewShape, SelectionFilterMask.Moving, SafetyOptions.Default);
        Check(em.QueriesCreated == 1 && final.Plan.Submitted.Contains(parked),
            "Locking the selection still collects unindexed vehicles");
    }

    private static void TestDragPreviewLimitsCandidateWorkAndFinalSelectionStaysComplete()
    {
        var em = new EntityManager();
        var world = new World();
        var buildings = new Entity[12];
        for (int i = 0; i < buildings.Length; i++)
        {
            buildings[i] = em.Make(320 + i);
            em.Set(buildings[i], new Game.Buildings.Building());
        }
        world.AddSystem(new Game.Objects.SearchSystem(buildings));
        var preview = SelectionCollector.Collect(world, em, ReviewShape, SelectionFilterMask.Buildings,
            SafetyOptions.Default, includeCascade: false, previewCandidateLimit: 5);
        Check(preview.RawHits == 5 && preview.Count == 5, "Drawing inspects at most the preview candidate limit");

        var final = SelectionCollector.Collect(world, em, ReviewShape, SelectionFilterMask.Buildings, SafetyOptions.Default);
        Check(final.Count == buildings.Length && final.Plan.Submitted.Count == buildings.Length,
            "The live-preview cap never removes targets from the confirmed selection");
    }

    private static void TestDensePreviewIncludesRequestedNetworks()
    {
        var em = new EntityManager();
        var world = new World();
        var buildings = new Entity[12];
        for (int i = 0; i < buildings.Length; i++)
        {
            buildings[i] = em.Make(1800 + i);
            em.Set(buildings[i], new Game.Buildings.Building());
        }
        Entity road = em.Make(1812);
        em.Set(road, new Edge());
        world.AddSystem(new Game.Objects.SearchSystem(buildings));
        world.AddSystem(new Game.Net.SearchSystem(road));

        var preview = SelectionCollector.Collect(world, em, ReviewShape,
            SelectionFilterMask.Buildings | SelectionFilterMask.Networks, SafetyOptions.Default,
            includeCascade: false, previewCandidateLimit: 6);
        Check(preview.Entities.Contains(road) && preview.Breakdown.Buildings > 0,
            "A dense static tree cannot exhaust the preview budget for requested roads");
        Check(preview.RawHits <= 6 && preview.Plan == null,
            "A mixed live preview stays within its search budget without preparing a demolition plan");
    }

    private static void TestConfirmedRoadSurvivesBatchGeometryChange()
    {
        var em = new EntityManager();
        var world = new World();
        Entity road = em.Make(350);
        Entity prefab = em.Make(351);
        em.Set(road, new Edge());
        em.Set(road, new Curve());
        em.Set(road, new Game.Prefabs.PrefabRef { m_Prefab = prefab });
        em.Set(road, new Game.Objects.Transform());
        var selected = SelectionCollector.Revalidate(world, em, new SelectionResult { Shape = ReviewShape },
            new[] { Item(road) }, SelectionFilterMask.All, SafetyOptions.Default, false);
        Check(selected.Plan.Submitted.Contains(road), "The edge is explicitly approved before the first batch");

        em.Set(road, new Game.Objects.Transform
        {
            m_Position = new Unity.Mathematics.float3 { x = 25 },
        });
        SelectionResult Recheck(SelectionFilterMask mask, bool forBatch) =>
            SelectionCollector.Revalidate(world, em, selected, selected.Items, mask,
                SafetyOptions.Default, false, forBatch: forBatch);

        Check(Recheck(SelectionFilterMask.All, false).Count == 0,
            "Unconfirmed selection still requires the current road geometry to intersect the marquee");
        Check(Recheck(SelectionFilterMask.All, true).Plan.Submitted.Contains(road),
            "Changing an already approved edge's geometry between batches cannot silently skip its deletion");
        Check(!Recheck(SelectionFilterMask.Buildings, true).Plan.Submitted.Contains(road),
            "The running batch still respects the active network filter");
        em.Set(road, new Game.Net.OutsideConnection());
        Check(!Recheck(SelectionFilterMask.All, true).Plan.Submitted.Contains(road),
            "The running batch still protects outside connections");
        em.Remove<Game.Net.OutsideConnection>(road);
        Entity otherPrefab = em.Make(352);
        em.Set(road, new Game.Prefabs.PrefabRef { m_Prefab = otherPrefab });
        Check(!Recheck(SelectionFilterMask.All, true).Plan.Submitted.Contains(road),
            "A replacement prefab cannot borrow the approval for a different edge geometry");
    }

    private static void TestBatchWindowUsesApprovedImpact()
    {
        int[] impact = { 258, 80, 70, 60, 90, 640, 5 };
        Check(BatchWindowPolicy.FitImpact(impact, 0, 7, 512) == 4,
            "The first batch packs nearby roots up to the confirmed impact limit");
        Check(BatchWindowPolicy.FitImpact(impact, 0, 2, 512) == 2,
            "Packing never crosses a phase boundary or the dynamic root-length cap");
        Check(BatchWindowPolicy.FitImpact(impact, 4, 3, 512) == 1,
            "An oversized root is kept out of the previous batch");
        Check(BatchWindowPolicy.FitImpact(impact, 5, 2, 512) == 1,
            "A single already-confirmed oversized facility can still go through on its own");
    }

    private static void TestOrphanedRoadsCanBePickedAfterTheirOwnerIsGone()
    {
        var em = new EntityManager();
        var world = new World();
        Entity owner = em.Make(353);
        Entity otherOwner = em.Make(354);
        Entity orphan = em.Make(355);
        Entity attached = em.Make(356);
        Entity liveSubnet = em.Make(357);
        Entity protectedEdge = em.Make(358);
        foreach (var edge in new[] { orphan, attached, liveSubnet, protectedEdge }) em.Set(edge, new Edge());
        em.Set(orphan, new Game.Common.Owner { m_Owner = owner });
        em.Set(attached, new Game.Objects.Attached { m_Parent = owner });
        em.Set(liveSubnet, new Game.Common.Owner { m_Owner = otherOwner });
        em.Set(protectedEdge, new OutsideConnection());
        em.Set(protectedEdge, new Game.Common.Owner { m_Owner = owner });
        world.AddSystem(new Game.Net.SearchSystem(orphan, attached, liveSubnet, protectedEdge));

        SelectionResult Pick() => SelectionCollector.Collect(world, em, ReviewShape,
            SelectionFilterMask.All, SafetyOptions.Default);
        Check(Pick().Count == 0, "An active owner or attachment protects its road assets from direct picking");
        em.Set(owner, new Game.Common.Deleted());
        Check(Pick().Plan.Submitted.SetEquals(new[] { orphan, attached }),
            "Orphaned roads become selectable while live subnets and outside connections stay protected");
        Check(SelectionCollector.ResolvePickRoot(em, orphan) == orphan,
            "The click tool will not redirect an orphaned road to an already demolished owner");
    }
}
