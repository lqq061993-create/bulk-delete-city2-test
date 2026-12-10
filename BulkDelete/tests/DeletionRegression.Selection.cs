using System;
using System.Collections.Generic;
using BulkDelete;
using Game.Common;
using Game.Net;
using Unity.Entities;

internal static partial class DeletionRegression
{
    private static readonly MarqueeShapeXZ ReviewShape =
        MarqueeShapeXZ.FromPoints(new CoordXZ(-10, -10), new CoordXZ(10, 10), new CoordXZ(0, 1), false);

    private sealed class PausedPortal
    {
        internal readonly EntityManager Manager = new EntityManager();
        internal readonly World World = new World();
        internal readonly Entity Building;
        internal readonly Entity Portal;
        internal readonly Entity Prop;
        internal readonly Entity Road;
        internal readonly Entity PortalHost;
        internal readonly SelectionResult Approval;
        internal readonly List<Entity> Deferred;

        internal PausedPortal(bool selectPortal = false, bool selectRoad = false, bool nestedHost = false)
        {
            Building = Manager.Make(1);
            Portal = Manager.Make(2);
            Prop = Manager.Make(3);
            Manager.Set(Building, new Game.Buildings.Building());
            Manager.Set(Portal, new Node());
            Manager.Set(Prop, new Game.Objects.Static());
            PortalHost = Building;
            if (nestedHost)
            {
                PortalHost = Manager.Make(5);
                Manager.Set(PortalHost, new Game.Buildings.ServiceUpgrade());
                Manager.Buffer(Building, new Game.Buildings.InstalledUpgrade { m_Upgrade = PortalHost });
            }
            Manager.Buffer(PortalHost, new SubNet { m_SubNet = Portal });
            var roots = new List<SelectedEntityItem> { Item(Building), Item(Prop) };
            if (selectPortal)
            {
                roots.Add(Item(Portal));
            }
            if (selectRoad)
            {
                Road = Manager.Make(4);
                Manager.Set(Road, new Edge());
                Manager.Buffer(Road, new SubNet { m_SubNet = Portal });
                roots.Add(Item(Road));
            }
            Approval = SelectionCollector.Revalidate(World, Manager, new SelectionResult { Shape = ReviewShape },
                roots, SelectionFilterMask.All, SafetyOptions.Default, false);
            Manager.Set(Portal, new Owner { m_Owner = PortalHost });
            Deferred = CascadePlanner.GetApprovedNodes(Manager, Approval.Plan);
            Check(Deferred.Count == 1 && Deferred.Contains(Portal), "The original plan approves deferred portal cleanup");
        }

        internal SelectionResult Review(SelectionResult prior = null) =>
            SelectionCollector.Revalidate(World, Manager, prior ?? Approval,
                Road == Entity.Null ? new[] { Item(Building), Item(Prop) } : new[] { Item(Building), Item(Prop), Item(Road) },
                SelectionFilterMask.All, SafetyOptions.Default, false, Deferred);

        internal EntityCommandBuffer Submit(SelectionResult review)
        {
            var commands = new EntityCommandBuffer();
            Check(DeletionGate.Submit(CompatibilityGate.TierVerified, Manager, commands, review.Plan, out _, out _),
                "The approved tier submits the reviewed remainder");
            return commands;
        }
    }

    private static SelectedEntityItem Item(Entity entity) => new SelectedEntityItem { Entity = entity };

    private static void TestPauseExcludeLiveBuildingRetainsOwnedPortalNode()
    {
        var task = new PausedPortal();
        SelectionResult reviewed = SelectionCollector.RemoveSingleEntity(task.Manager, task.Review(), task.Building, out bool removed);
        Check(removed, "Removing a live building from the interrupted selection succeeds");
        Check(task.Submit(reviewed).Deleted.SetEquals(new[] { task.Prop }),
            "Excluding the live building keeps its owned portal and still submits the independent prop");
    }

    private static void TestPauseDeadBuildingAllowsOrphanPortalNodeCleanup()
    {
        foreach (bool destroyed in new[] { false, true })
        {
            var task = new PausedPortal();
            if (destroyed) task.Manager.Destroy(task.Building);
            else task.Manager.Set(task.Building, new Deleted());

            SelectionResult reviewed = task.Review();
            Check(task.Submit(reviewed).Deleted.SetEquals(new[] { task.Portal, task.Prop }),
                "A disconnected node can be removed once its only approving host is gone");
            Check(!reviewed.Plan.Roots.Contains(task.Portal),
                "Orphan cleanup must not relabel the node as an independently selected root");
        }
    }

    private static void TestPauseExcludeBuildingKeepsIndependentlySelectedNode()
    {
        var task = new PausedPortal(selectPortal: true);
        SelectionResult reviewed = SelectionCollector.RemoveSingleEntity(task.Manager, task.Review(), task.Building, out _);
        Check(task.Submit(reviewed).Deleted.SetEquals(new[] { task.Portal, task.Prop }),
            "A node independently selected by the player remains eligible after excluding its host");
        Check(reviewed.Plan.Roots.Contains(task.Portal), "The independent approval is retained through review");
    }

    private static void TestPauseExcludeBuildingKeepsPortalApprovedByRemainingRoad()
    {
        var task = new PausedPortal(selectRoad: true);
        task.Manager.Buffer<SubNet>(task.Road);
        SelectionResult reviewed = SelectionCollector.RemoveSingleEntity(task.Manager, task.Review(), task.Building, out _);
        Check(task.Submit(reviewed).Deleted.SetEquals(new[] { task.Portal, task.Prop, task.Road }),
            "The remaining road's approval survives regeneration of its subnet buffer");
        Check(!reviewed.Plan.Roots.Contains(task.Portal), "The road-approved portal remains a dependent node");
    }

    private static void TestPendingHostProvenanceSurvivesReview()
    {
        var task = new PausedPortal(selectRoad: true);
        task.Manager.Buffer<SubNet>(task.Road);
        SelectionResult first = SelectionCollector.RemoveSingleEntity(task.Manager, task.Review(), task.Building, out _);
        SelectionResult second = SelectionCollector.RemoveSingleEntity(task.Manager, task.Review(first), task.Road, out _);
        Check(task.Submit(task.Review(second)).Deleted.SetEquals(new[] { task.Prop }),
            "Reviewing an already revised plan never promotes the remaining portal into a direct selection");

        task.Manager.Set(task.Road, new Deleted());
        Check(task.Submit(task.Review(second)).Deleted.SetEquals(new[] { task.Prop }),
            "One dead host does not empty the approval history while the other excluded host survives");

        task.Manager.Set(task.Building, new Deleted());
        Check(task.Submit(task.Review(second)).Deleted.SetEquals(new[] { task.Prop, task.Portal }),
            "The portal becomes orphan cleanup when the original hosts are both gone");
    }

    private static void TestPendingNestedHostApprovalUsesSelectedRoot()
    {
        var task = new PausedPortal(nestedHost: true);
        task.Manager.Buffer<SubNet>(task.PortalHost);
        SelectionResult reviewed = task.Review();
        Check(reviewed.Plan.Submitted.Contains(task.Portal) && !reviewed.Entities.Contains(task.Portal),
            "An approved nested portal follows the selected building without becoming a direct target");
        SelectionResult excluded = SelectionCollector.RemoveSingleEntity(task.Manager, reviewed, task.Building, out _);
        Check(task.Submit(excluded).Deleted.SetEquals(new[] { task.Prop }),
            "Excluding the selected root protects the portal under its nested upgrade");
        task.Manager.Set(task.Building, new Deleted());
        Check(task.Submit(task.Review(excluded)).Deleted.SetEquals(new[] { task.Prop }),
            "A nested live owner continues to protect the portal after the original root is gone");
    }

    private static void TestDeferredCleanupWaitsForObservedHostDeletion()
    {
        var task = new PausedPortal();
        SelectionResult Waiting() => SelectionCollector.Revalidate(task.World, task.Manager, task.Approval,
            Array.Empty<SelectedEntityItem>(), SelectionFilterMask.All, SafetyOptions.Default, false, task.Deferred);
        Check(Waiting().Plan.Submitted.Count == 0,
            "The node-only pass waits while a previously submitted host remains alive");
        task.Manager.Set(task.Building, new Deleted());
        Check(Waiting().Plan.Submitted.SetEquals(new[] { task.Portal }),
            "The node-only pass can clean up the portal after observing host deletion");
    }

    private static void TestUnapprovedDeferredNodeIsIgnored()
    {
        var task = new PausedPortal();
        Entity unrelatedNode = task.Manager.Make(10);
        task.Manager.Set(unrelatedNode, new Node());
        var reviewed = SelectionCollector.Revalidate(task.World, task.Manager, task.Approval, new[] { Item(task.Prop) },
            SelectionFilterMask.All, SafetyOptions.Default, false, new[] { unrelatedNode });
        Check(reviewed.Plan.Submitted.SetEquals(new[] { task.Prop }),
            "A deferred ID outside the approved plan does not authorize deletion");
    }

    private static void TestLiveOwnerProtectsOrphanPortal()
    {
        var task = new PausedPortal();
        var newOwner = task.Manager.Make(90);
        task.Manager.Set(newOwner, new Game.Buildings.Building());
        task.Manager.Set(task.Building, new Deleted());
        task.Manager.Set(task.Portal, new Owner { m_Owner = newOwner });
        Check(task.Submit(task.Review()).Deleted.SetEquals(new[] { task.Prop }),
            "A portal now owned by a live unrelated building is not an orphan");
    }

    private static void TestDeferredCascadeCannotRestoreManualExclusion()
    {
        foreach (bool withIndependentProp in new[] { false, true })
        {
            var task = new PausedPortal();
            task.Manager.Set(task.Building, new Deleted());
            SelectionResult reviewed = task.Review();
            Entity independent = task.Manager.Make(9);
            if (withIndependentProp)
            {
                task.Manager.Set(independent, new Game.Objects.Static());
                reviewed = SelectionCollector.AddSingleEntity(task.World, task.Manager, reviewed, independent,
                    SelectionFilterMask.All, SafetyOptions.Default, false, out bool added, out _);
                Check(added, "An independent object can be added during review");
            }

            task.Manager.Buffer(task.Portal, new Game.Objects.SubObject { m_SubObject = task.Prop });
            SelectionResult excluded = SelectionCollector.RemoveSingleEntity(task.Manager, reviewed, task.Prop, out bool removed);
            Check(removed, "The selected prop can be manually excluded");
            Check(task.Submit(excluded).Deleted.SetEquals(withIndependentProp ? new[] { independent } : Array.Empty<Entity>()),
                "An inherited deferred node cannot bring an excluded descendant back or block unrelated roots");
        }
    }

    private static void TestSharedEdgeProtectsDeferredPortal()
    {
        var task = new PausedPortal();
        var survivingRoad = task.Manager.Make(91);
        task.Manager.Set(survivingRoad, new Edge { m_Start = task.Portal });
        task.Manager.Buffer(task.Portal, new ConnectedEdge { m_Edge = survivingRoad });
        task.Manager.Set(task.Building, new Deleted());
        var commands = task.Submit(task.Review());
        Check(commands.Deleted.SetEquals(new[] { task.Prop }) && commands.Updated.Contains(survivingRoad),
            "A surviving endpoint connection protects the deferred node and updates the adjacent road");
    }

    private static void TestReevaluateZeroThenRestorePreservesManualExclusions()
    {
        var em = new EntityManager();
        var world = new World();
        Entity excluded = em.Make(1);
        Entity retained = em.Make(2);
        em.Set(excluded, new Game.Buildings.Building());
        em.Set(retained, new Game.Buildings.Building());
        world.AddSystem(new Game.Objects.SearchSystem(excluded, retained));
        const SelectionFilterMask mask = SelectionFilterMask.Buildings;
        SelectionResult original = SelectionCollector.Collect(world, em, ReviewShape, mask, SafetyOptions.Default);
        Check(original.Count == 2, "The original marquee picks both buildings");
        SelectionResult edited = SelectionCollector.RemoveSingleEntity(em, original, excluded, out bool removed);
        Check(removed, "Manual removal updates the selection");
        SelectionResult empty = SelectionCollector.ReevaluateWithCurrentFilters(world, em, edited,
            SelectionFilterMask.None, SafetyOptions.Default, false);
        Check(empty.Count == 0 && empty.Shape.IsUsable() && empty.HasRetainedEdits,
            "An empty filter result keeps its editable shape");
        SelectionResult restored = SelectionCollector.ReevaluateWithCurrentFilters(world, em, empty,
            mask, SafetyOptions.Default, false);
        Check(restored.Plan.Submitted.SetEquals(new[] { retained }) && restored.ManuallyExcluded.Contains(excluded),
            "Restoring filters keeps the manually excluded building out of the result");
    }

    private static void TestBrushStrokesPreserveManualEdits()
    {
        var em = new EntityManager();
        var world = new World();
        var indexed = new List<(Entity Item, QuadTreeBoundsXZ Bounds)>();
        var visited = new List<Entity>();

        Entity Building(int id, float x)
        {
            Entity entity = em.Make(id);
            em.Set(entity, new Game.Buildings.Building());
            var position = new Unity.Mathematics.float3 { x = x };
            em.Set(entity, new Game.Objects.Transform { m_Position = position });
            indexed.Add((entity, new QuadTreeBoundsXZ { m_Bounds = new Bounds { min = position, max = position } }));
            return entity;
        }

        Entity excluded = Building(1, 0f);
        Entity first = Building(2, 6f);
        Building(3, 40f);
        Entity second = Building(4, 80f);
        Entity manual = Building(5, 160f);
        world.AddSystem(new Game.Objects.SearchSystem(indexed, visited.Add));

        const SelectionFilterMask filter = SelectionFilterMask.Buildings;
        var draft = new BrushDraft();
        draft.Start(default, BrushKind.Circle, 32);
        SelectionResult initial = SelectionCollector.Collect(world, em, draft.Finish(), filter, SafetyOptions.Default);
        Check(initial.Plan.Roots.SetEquals(new[] { excluded, first }), "The first brush stamp collects its two targets");
        SelectionResult edited = SelectionCollector.RemoveSingleEntity(em, initial, excluded, out bool removed);
        edited = SelectionCollector.AddSingleEntity(world, em, edited, manual, filter, SafetyOptions.Default, false, out bool added, out _);
        Check(removed && added, "Manual edits can be applied to a brush selection");

        Entity newInOldStroke = Building(6, 2f);
        draft.Start(new CoordXZ(80f, 0f), BrushKind.Star, 64);
        MarqueeShapeXZ stroke = draft.Finish();

        SelectionResult Extend(SelectionResult previous, SelectionFilterMask mask = filter, bool underground = false) =>
            SelectionCollector.AppendBrushStroke(world, em, previous, in stroke, mask, SafetyOptions.Default, underground);

        visited.Clear();
        SelectionResult extended = Extend(edited);
        Check(visited.Count == 1 && visited[0] == second, "Appending a disjoint static brush stroke only visits search entries in the new stroke");
        Check(extended.Plan.Roots.SetEquals(new[] { first, second, manual }), "Another stroke adds its target without collecting the gap or undoing manual edits");
        Check(extended.ManuallyExcluded.Contains(excluded) && extended.ManuallyAdded.Contains(manual), "Both manual edits stay recorded for future filter changes");

        Entity protectedArea = em.Make(7);
        em.Set(protectedArea, new Game.Areas.MapTile());
        em.Buffer(first, new Game.Areas.SubArea { m_Area = protectedArea });
        visited.Clear();
        SelectionResult overlap = Extend(extended);
        Check(visited.Count == 1 && visited[0] == second && overlap.Count == 3 &&
              overlap.Plan.Roots.SetEquals(new[] { first, second, manual }), "An overlapping stroke reuses previously collected targets without duplicates");
        Check(overlap.AffectsProtectedObject, "Appending rebuilds protection for the accumulated deletion plan");
        em.Remove<Game.Areas.MapTile>(protectedArea);

        visited.Clear();
        SelectionResult underground = Extend(extended, underground: true);
        Check(underground.Count == 0 && underground.HasRetainedEdits && visited.Contains(first),
            "Changing layers refreshes the full brush shape and filters out surface targets");
        SelectionResult hidden = SelectionCollector.ReevaluateWithCurrentFilters(world, em, edited,
            SelectionFilterMask.None, SafetyOptions.Default, false);
        SelectionResult empty = Extend(hidden, SelectionFilterMask.None);
        Check(empty.Count == 0 && empty.HasRetainedEdits && empty.Shape.ContainsPoint(new CoordXZ(80f, 0f)),
            "An empty brush selection retains its shape when a stroke is appended");
        Check(Extend(hidden).Plan.Roots.SetEquals(new[] { first, second, manual, newInOldStroke }),
            "Changing the active filter reapplies it to both strokes and preserves manual edits");

        Entity vehicle = em.Make(8);
        em.Set(vehicle, new Game.Vehicles.Vehicle());
        em.Set(vehicle, new Game.Objects.Transform { m_Position = new Unity.Mathematics.float3 { x = 40f } });
        SelectionResult moving = SelectionCollector.Collect(world, em, edited.Shape, SelectionFilterMask.Moving, SafetyOptions.Default);
        em.Set(vehicle, new Game.Objects.Transform());
        Check(moving.Count == 0 && Extend(moving, SelectionFilterMask.Moving).Plan.Submitted.Contains(vehicle),
            "Appending with the moving filter enabled finds vehicles that recently entered the first stroke");

        em.Set(first, new Game.Objects.Transform { m_Position = new Unity.Mathematics.float3 { x = 120f } });
        SelectionResult confirmed = SelectionCollector.Revalidate(world, em, overlap, overlap.Items,
            filter, SafetyOptions.Default, false);
        Check(confirmed.Plan.Submitted.SetEquals(new[] { second, manual }),
            "Confirmation drops a target moved beyond the brush and retains the explicit addition");
    }

    private static void TestAffectedProtections()
    {
        var task = new PausedPortal();
        var area = task.Manager.Make(95);
        task.Manager.Set(area, new Game.Areas.MapTile());
        task.Manager.Buffer(task.Building, new Game.Areas.SubArea { m_Area = area });
        Check(task.Review().AffectsProtectedObject, "A map tile in the cascade blocks submission");
        task.Manager.Remove<Game.Areas.MapTile>(area);
        task.Manager.Set(area, new Game.Areas.District());
        Check(task.Review().AffectsProtectedObject, "An administrative district in the cascade blocks submission");
        task.Manager.Remove<Game.Areas.District>(area);
        task.Manager.Set(area, new Game.Areas.OverlayDistrict());
        Check(task.Review().AffectsProtectedObject, "A park or other overlay district in the cascade blocks submission");
        task.Manager.Remove<Game.Areas.OverlayDistrict>(area);
        task.Manager.Set(area, new Game.Net.OutsideConnection());
        Check(task.Review().AffectsProtectedObject, "The outside connection setting protects an attached connection");
        SelectionResult allowed = SelectionCollector.Revalidate(task.World, task.Manager, task.Approval,
            new[] { Item(task.Building), Item(task.Prop) }, SelectionFilterMask.All, default, false, task.Deferred);
        Check(!allowed.AffectsProtectedObject, "Outside connection protection follows the configured setting");
    }
}
