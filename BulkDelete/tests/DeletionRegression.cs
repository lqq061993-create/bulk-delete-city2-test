using System;
using System.Collections.Generic;
using Unity.Entities;
using Game.Common;
using Game.Net;
using BulkDelete;

internal static partial class DeletionRegression
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        checks++;
    }

    private static void Main()
    {
        TestDragPreviewSkipsGlobalMovingScan();
        TestDragPreviewLimitsCandidateWorkAndFinalSelectionStaysComplete();
        TestDensePreviewIncludesRequestedNetworks();
        TestConfirmedRoadSurvivesBatchGeometryChange();
        TestOrphanedRoadsCanBePickedAfterTheirOwnerIsGone();
        TestBatchWindowUsesApprovedImpact();
        TestSchedulerPacksIndependentRoadUnits();
        TestBatchSizeAndTargetIdentity();
        TestLargeDeletionPreparation();
        TestMissedApprovedRoadStaysInRemainderWhenReviewIsSkipped();
        TestPauseExcludeLiveBuildingRetainsOwnedPortalNode();
        TestPauseDeadBuildingAllowsOrphanPortalNodeCleanup();
        TestPauseExcludeBuildingKeepsIndependentlySelectedNode();
        TestPauseExcludeBuildingKeepsPortalApprovedByRemainingRoad();
        TestPendingNestedHostApprovalUsesSelectedRoot();
        TestDeferredCleanupWaitsForObservedHostDeletion();
        TestUnapprovedDeferredNodeIsIgnored();
        TestPendingHostProvenanceSurvivesReview();
        TestDeferredCascadeCannotRestoreManualExclusion();
        TestLiveOwnerProtectsOrphanPortal();
        TestSharedEdgeProtectsDeferredPortal();
        TestReevaluateZeroThenRestorePreservesManualExclusions();
        TestBrushStrokesPreserveManualEdits();
        TestAffectedProtections();
        TestCascadeAndExclusions();
        TestStablePlans();
        TestBatchPolicies();
        TestWriteGate();
        TestCompatibilityTiers();
        TestOwnedAreaRefresh();
        TestRegeneratedRoadLanes();
        TestRegeneratedRoadObjects();
        TestRegeneratedBuildingSubObjects();
        Console.WriteLine($"BulkDelete regression: {checks} checks passed.");
    }

    private static void TestCascadeAndExclusions()
    {
        var em = new EntityManager();
        var road = em.Make(1); var node = em.Make(2); var end = em.Make(3);
        var liveRoad = em.Make(4); var lane = em.Make(5); var subNet = em.Make(6);
        em.Set(node, new Node()); em.Set(end, new Node());
        em.Set(road, new Edge { m_Start = node, m_End = end });
        em.Set(liveRoad, new Edge { m_Start = node, m_End = end });
        em.Buffer(node, new ConnectedEdge { m_Edge = road }, new ConnectedEdge { m_Edge = liveRoad });
        em.Buffer(road, new SubLane { m_SubLane = lane });
        em.Buffer(road, new SubNet { m_SubNet = subNet });
        var commands = new EntityCommandBuffer();
        var roadPlan = CascadePlanner.Plan(em, new[] { road, node, road, Entity.Null });
        CascadePlanner.Submit(em, commands, roadPlan, out _);
        Check(roadPlan.Submitted.Count == 3 && commands.Deleted.SetEquals(new[] { road, lane, subNet }), "Eligible roots and affected sub-elements must be submitted");
        Check(!em.HasComponent<Deleted>(road), "Planning must not mutate EntityManager");
        Check(commands.Deleted.Contains(lane) && commands.Deleted.Contains(subNet), "Lane and subnetwork must be submitted to prevent orphaned descendants");
        Check(commands.Updated.Contains(node) && commands.Updated.Contains(end) && commands.Updated.Contains(liveRoad), "Surviving junctions and adjacent roads must rebuild");
        Check(commands.Detached.Count == 0, "Keep ownership for PostTool processing");
        Check(roadPlan.Affected.SetEquals(new[] { road, lane, subNet }), "Safety estimate still includes descendants");
        em.Set(liveRoad, new Deleted());
        var junctionNowEligible = CascadePlanner.Plan(em, new[] { road, node });
        Check(junctionNowEligible.Submitted.Contains(node) && junctionNowEligible.Expands(roadPlan),
            "A junction that no longer has a surviving connecting edge requires review");
        var owner = em.Make(7); var trailer = em.Make(8);
        em.Set(trailer, new Game.Vehicles.Controller { m_Controller = owner });
        commands = new EntityCommandBuffer();
        var initialVehiclePlan = CascadePlanner.Plan(em, new[] { trailer, owner });
        CascadePlanner.Submit(em, commands, initialVehiclePlan, out _);
        Check(commands.Deleted.SetEquals(new[] { owner }), "Vehicle controller deduplicates");
        em.Buffer(owner, new Game.Vehicles.LayoutElement { m_Vehicle = trailer });
        var mounted = CascadePlanner.Plan(em, new[] { owner });
        Check(mounted.Expands(initialVehiclePlan), "A new carriage requires review");
        Check(!initialVehiclePlan.Expands(mounted), "A detached carriage does not expand the selection");
        var nextTrailer = em.Make(9);
        em.Buffer(owner, new Game.Vehicles.LayoutElement { m_Vehicle = nextTrailer });
        var replaced = CascadePlanner.Plan(em, new[] { owner });
        Check(replaced.Affected.Count == mounted.Affected.Count && replaced.Expands(mounted),
            "A different carriage at the same count requires review");
        var depot = em.Make(10);
        var route = em.Make(11);
        em.Set(route, new Game.Routes.Route());
        em.Buffer(depot, new Game.Routes.SubRoute { m_Route = route }, new Game.Routes.SubRoute { m_Route = route });
        em.Buffer(depot, new Game.Vehicles.OwnedVehicle { m_Vehicle = owner });
        var depotPlan = CascadePlanner.Plan(em, new[] { depot });
        Check(depotPlan.Affected.SetEquals(new[] { depot, route, owner, nextTrailer }),
            "Native route and vehicle cleanup, including carriages, must be counted once");
        commands = new EntityCommandBuffer();
        CascadePlanner.Submit(em, commands, depotPlan, out _);
        Check(commands.Deleted.SetEquals(new[] { depot }), "Native routes and owned vehicles are left to the game");
        var newRoute = em.Make(12);
        em.Buffer(depot, new Game.Routes.SubRoute { m_Route = newRoute });
        var depotWithNewRoute = CascadePlanner.Plan(em, new[] { depot });
        Check(depotWithNewRoute.Expands(depotPlan), "Affected set expands on new route");
        Check(!depotWithNewRoute.ExpandsConfirmation(depotPlan), "Transient SubRoute spawn must not block pending confirmation");

        var newBus = em.Make(13);
        em.Buffer(depot, new Game.Vehicles.OwnedVehicle { m_Vehicle = newBus });
        var depotWithNewVehicle = CascadePlanner.Plan(em, new[] { depot });
        Check(!depotWithNewVehicle.ExpandsConfirmation(depotPlan), "Transient OwnedVehicle dispatch must not block pending confirmation");

        var upgrade = em.Make(14);
        em.Buffer(depot, new Game.Buildings.InstalledUpgrade { m_Upgrade = upgrade });
        var depotWithUpgrade = CascadePlanner.Plan(em, new[] { depot });
        Check(depotWithUpgrade.ExpandsConfirmation(depotPlan), "New structural InstalledUpgrade requires confirmation review");

        Check(!depotWithNewVehicle.ChangesConfirmation(depotWithNewRoute), "Volatile traffic changes must not require structural review");
        Check(depotPlan.ChangesConfirmation(depotWithUpgrade), "Removed structural upgrades require review");
        Check(replaced.ChangesConfirmation(mounted), "Equal-count structural replacement requires review");
        Check(!depotPlan.ChangesConfirmation(depotPlan), "Unchanged structural selection needs no review");
        var passingVehicle = em.Make(91);
        var passingCitizen = em.Make(92);
        em.Set(passingVehicle, new Game.Vehicles.Vehicle());
        em.Set(passingCitizen, new Game.Creatures.Creature());
        var mixedSelection = CascadePlanner.Plan(em, new[] { depot, passingVehicle, passingCitizen });
        var vehiclesMovedAway = CascadePlanner.Plan(em, new[] { depot });
        Check(!vehiclesMovedAway.ChangesConfirmation(mixedSelection),
            "Selected moving roots leaving the box do not invalidate important-building confirmation");
        Check(mixedSelection.ChangesConfirmation(vehiclesMovedAway),
            "New direct moving roots were never approved and require review");
        Check(CascadePlanner.Plan(em, new[] { passingVehicle, passingCitizen }).ChangesConfirmation(mixedSelection),
            "Removal of a structural root still requires review");

        commands = new EntityCommandBuffer();
        CascadePlanner.Submit(em, commands, CascadePlanner.Plan(em, Array.Empty<Entity>()), out int updated);
        Check(commands.Deleted.Count == 0 && updated == 0, "Empty selection no-op");

        // Baseline + PlanExcluding parity when no entities are excluded.
        var normalBld = em.Make(15);
        var importantBld = em.Make(16);
        var importantSubArea = em.Make(17);
        var importantUpgrade = em.Make(18);
        em.Buffer(importantBld, new Game.Buildings.InstalledUpgrade { m_Upgrade = importantUpgrade });
        em.Buffer(importantBld, new Game.Areas.SubArea { m_Area = importantSubArea });
        var withImportant = CascadePlanner.PlanExcluding(em, new List<Entity> { normalBld, importantBld }, new HashSet<Entity>());
        var directImportant = CascadePlanner.Plan(em, new[] { normalBld, importantBld });
        Check(withImportant.Submitted.SetEquals(directImportant.Submitted) &&
              withImportant.Affected.SetEquals(directImportant.Affected) &&
              withImportant.Neighbors.SetEquals(directImportant.Neighbors) &&
              withImportant.Affected.Contains(importantUpgrade) &&
              withImportant.Affected.Contains(importantSubArea),
            "PlanExcluding with empty exclusion set matches normal CascadePlanner.Plan exactly");

        // Flow 1: Exclude important building I -> filter change adds indirect roots R (InstalledUpgrade / SubObject / OwnedVehicle) -> recompute keeps I out of Affected.
        var manuallyExcluded = new HashSet<Entity> { importantBld };
        var culled = new HashSet<Entity>();
        var afterExclude = CascadePlanner.PlanExcluding(
            em, new List<Entity> { normalBld, importantBld }, manuallyExcluded, culled);
        Check(culled.SetEquals(new[] { importantBld }) &&
              afterExclude.Submitted.SetEquals(new[] { normalBld }) &&
              !afterExclude.Affected.Contains(importantBld) &&
              !afterExclude.Affected.Contains(importantUpgrade) &&
              !afterExclude.Affected.Contains(importantSubArea),
            "Direct exclusion removes important building I and its cascade children");

        var indirectUpgradeRoot = em.Make(19);
        em.Buffer(indirectUpgradeRoot, new Game.Buildings.InstalledUpgrade { m_Upgrade = importantBld });
        var indirectSubObjRoot = em.Make(20);
        em.Buffer(indirectSubObjRoot, new Game.Objects.SubObject { m_SubObject = importantBld });
        var indirectVehicleOwner = em.Make(21);
        em.Buffer(indirectVehicleOwner, new Game.Vehicles.OwnedVehicle { m_Vehicle = importantBld });

        culled.Clear();
        var afterFilterChange = CascadePlanner.PlanExcluding(
            em,
            new List<Entity> { normalBld, indirectUpgradeRoot, indirectSubObjRoot, indirectVehicleOwner },
            manuallyExcluded,
            culled);
        Check(culled.SetEquals(new[] { indirectUpgradeRoot, indirectSubObjRoot, indirectVehicleOwner }) &&
              afterFilterChange.Submitted.SetEquals(new[] { normalBld }) &&
              !afterFilterChange.Affected.Contains(importantBld) &&
              !afterFilterChange.Affected.Contains(importantUpgrade) &&
              !afterFilterChange.Affected.Contains(importantSubArea),
            "Filter-change recompute culls indirect roots referencing excluded I and keeps I out of Affected");

        // Flow 2: Standalone manual exclusion persists across re-collection/re-evaluation (direct + joint-root cascade).
        var manualEntity = em.Make(22);
        var manualSet = new HashSet<Entity> { manualEntity };
        culled.Clear();
        var afterManualRecompute = CascadePlanner.PlanExcluding(
            em, new List<Entity> { normalBld, manualEntity }, manualSet, culled);
        Check(culled.SetEquals(new[] { manualEntity }) &&
              afterManualRecompute.Submitted.SetEquals(new[] { normalBld }) &&
              !afterManualRecompute.Affected.Contains(manualEntity),
            "Standalone manual exclusion remains excluded across re-computation");

        // Joint-root fallback: neither ownerBld (with SubNet) nor externalEdge alone deletes sharedNode, only both together do; sharedNode in ManuallyExcluded must still hold.
        var sharedNode = em.Make(23);
        var ownerBld = em.Make(24);
        var externalEdge = em.Make(25);
        em.Set(sharedNode, new Game.Net.Node());
        em.Set(externalEdge, new Edge { m_Start = sharedNode, m_End = Entity.Null });
        em.Buffer(sharedNode, new ConnectedEdge { m_Edge = externalEdge });
        em.Buffer(ownerBld, new Game.Net.SubNet { m_SubNet = sharedNode });
        Check(!CascadePlanner.Plan(em, new[] { ownerBld }).Affected.Contains(sharedNode) &&
              !CascadePlanner.Plan(em, new[] { externalEdge }).Affected.Contains(sharedNode) &&
              CascadePlanner.Plan(em, new[] { ownerBld, externalEdge }).Affected.Contains(sharedNode),
            "Test setup verifies sharedNode is only deleted when ownerBld and externalEdge are deleted together");
        culled.Clear();
        var jointPlan = CascadePlanner.PlanExcluding(
            em, new List<Entity> { normalBld, ownerBld, externalEdge }, new HashSet<Entity> { sharedNode }, culled);
        Check(!jointPlan.Affected.Contains(sharedNode) &&
              jointPlan.Submitted.Contains(normalBld) &&
              culled.Count == 1,
            "Joint-root cascade pulling an excluded node is culled without looping infinitely");

        // Multi-round joint cases suggested by review:
        // 1) Three roots required together to pull excluded 3-way node
        var triNode = em.Make(26);
        var triOwner = em.Make(27);
        var triEdge1 = em.Make(28);
        var triEdge2 = em.Make(29);
        em.Set(triNode, new Game.Net.Node());
        em.Set(triEdge1, new Edge { m_Start = triNode, m_End = Entity.Null });
        em.Set(triEdge2, new Edge { m_Start = triNode, m_End = Entity.Null });
        em.Buffer(triNode, new ConnectedEdge { m_Edge = triEdge1 }, new ConnectedEdge { m_Edge = triEdge2 });
        em.Buffer(triOwner, new Game.Net.SubNet { m_SubNet = triNode });
        Check(!CascadePlanner.Plan(em, new[] { triOwner, triEdge1 }).Affected.Contains(triNode) &&
              !CascadePlanner.Plan(em, new[] { triOwner, triEdge2 }).Affected.Contains(triNode) &&
              CascadePlanner.Plan(em, new[] { triOwner, triEdge1, triEdge2 }).Affected.Contains(triNode),
            "Three-root setup requires all three roots together to pull triNode");
        culled.Clear();
        var triPlan = CascadePlanner.PlanExcluding(
            em, new List<Entity> { normalBld, triOwner, triEdge1, triEdge2 }, new HashSet<Entity> { triNode }, culled);
        Check(!triPlan.Affected.Contains(triNode) &&
              triPlan.Submitted.Contains(normalBld) &&
              culled.Count == 1,
            "Three-root joint cascade culls culprit cleanly and spares triNode");

        // 2) Two independent joint conflict groups resolved iteratively in multiple rounds
        var groupNode2 = em.Make(30);
        var groupOwner2 = em.Make(31);
        var groupEdge2 = em.Make(32);
        em.Set(groupNode2, new Game.Net.Node());
        em.Set(groupEdge2, new Edge { m_Start = groupNode2, m_End = Entity.Null });
        em.Buffer(groupNode2, new ConnectedEdge { m_Edge = groupEdge2 });
        em.Buffer(groupOwner2, new Game.Net.SubNet { m_SubNet = groupNode2 });
        culled.Clear();
        var twoGroupPlan = CascadePlanner.PlanExcluding(
            em,
            new List<Entity> { normalBld, triOwner, triEdge1, triEdge2, groupOwner2, groupEdge2 },
            new HashSet<Entity> { triNode, groupNode2 },
            culled);
        Check(!twoGroupPlan.Affected.Contains(triNode) &&
              !twoGroupPlan.Affected.Contains(groupNode2) &&
              twoGroupPlan.Submitted.Contains(normalBld) &&
              culled.Count == 2,
            "Two independent joint conflict groups converge across rounds");

        // 3) New sub-edges expanding toUpdate neighbor set and separating Roots from Submitted
        var bldWithSubNet = em.Make(33);
        var subEdge = em.Make(34);
        var internalNode = em.Make(35);
        var externalNode = em.Make(36);
        var externalRoad = em.Make(37);
        em.Set(internalNode, new Game.Net.Node());
        em.Set(externalNode, new Game.Net.Node());
        em.Set(subEdge, new Edge { m_Start = internalNode, m_End = externalNode });
        em.Set(externalRoad, new Edge { m_Start = externalNode, m_End = Entity.Null });
        em.Buffer(externalNode, new ConnectedEdge { m_Edge = subEdge }, new ConnectedEdge { m_Edge = externalRoad });
        em.Buffer(bldWithSubNet, new Game.Net.SubNet { m_SubNet = subEdge });

        var bldPlan = CascadePlanner.Plan(em, new[] { bldWithSubNet });
        Check(bldPlan.Roots.SetEquals(new[] { bldWithSubNet }), "bldPlan.Roots contains only the root building");
        Check(bldPlan.Submitted.Contains(bldWithSubNet) && bldPlan.Submitted.Contains(subEdge), "bldPlan.Submitted contains root building and subEdge");
        Check(bldPlan.Neighbors.Contains(externalNode), "externalNode must be in Neighbors for update");
        Check(bldPlan.Neighbors.Contains(externalRoad), "externalRoad connected to externalNode must be in Neighbors for update");

        var bldCommands = new EntityCommandBuffer();
        CascadePlanner.Submit(em, bldCommands, bldPlan, out int bldUpdatedCount);
        Check(bldCommands.Deleted.Contains(bldWithSubNet) && bldCommands.Deleted.Contains(subEdge), "Sub-edge and building must be marked Deleted");
        Check(bldCommands.Updated.Contains(externalNode) && bldCommands.Updated.Contains(externalRoad), "External node and road must receive Updated");
        Check(bldUpdatedCount >= 2, "Updated count includes surviving neighbors");

        // 4) Roots vs Submitted separation prevents double capture of sub-edges
        Check(bldPlan.Roots.Count == 1 && bldPlan.Roots.Contains(bldWithSubNet), "Only root building is in Roots");
        Check(bldPlan.Submitted.Count == 2 && bldPlan.Submitted.Contains(subEdge), "Submitted contains both building and sub-edge for clean engine demolition");

        var firstOwner = em.Make(38);
        var secondOwner = em.Make(39);
        var junction = em.Make(40);
        var ownedEdge = em.Make(41);
        em.Set(junction, new Node());
        em.Set(ownedEdge, new Edge { m_Start = junction });
        em.Set(ownedEdge, new Owner { m_Owner = secondOwner });
        em.Buffer(junction, new ConnectedEdge { m_Edge = ownedEdge });
        em.Buffer(firstOwner, new SubNet { m_SubNet = junction });
        em.Buffer(secondOwner, new SubNet { m_SubNet = ownedEdge });
        var wholePlan = CascadePlanner.Plan(em, new[] { firstOwner, secondOwner });
        var deferred = CascadePlanner.GetApprovedNodes(em, wholePlan);
        Check(deferred.Count == 1 && deferred.Contains(junction) && !wholePlan.Roots.Contains(junction),
            "Batch cleanup must include a junction reached only through the full cascade");
        var firstPlan = CascadePlanner.Plan(em, new[] { firstOwner });
        var secondPlan = CascadePlanner.Plan(em, new[] { secondOwner });
        Check(!firstPlan.Submitted.Contains(junction) && !secondPlan.Submitted.Contains(junction),
            "Splitting the owners alone leaves the junction out of both submissions");
        Check(!CascadePlanner.Plan(em, deferred).Submitted.Contains(junction),
            "The approved junction must not be removed before its last live edge");
        em.Set(ownedEdge, new Deleted());
        var cleanup = CascadePlanner.Plan(em, deferred);
        Check(cleanup.Submitted.Contains(junction) && !cleanup.ExpandsConfirmation(wholePlan),
            "The deferred approved junction becomes eligible once the connected edge is deleted");
        var unapprovedEdge = em.Make(42);
        em.Set(unapprovedEdge, new Edge { m_End = junction });
        em.Buffer(junction, new ConnectedEdge { m_Edge = ownedEdge }, new ConnectedEdge { m_Edge = unapprovedEdge });
        Check(!CascadePlanner.Plan(em, deferred).Submitted.Contains(junction),
            "A new live connection keeps the approved junction protected");
        Check(CascadePlanner.GetApprovedNodes(em, CascadePlanner.PlanExcluding(em,
                new List<Entity> { firstOwner, secondOwner }, new HashSet<Entity> { junction })).Count == 0,
            "A manually excluded junction cannot reappear in the deferred cleanup list");

        var nodeHolder = em.Make(101);
        var buildingHolder = em.Make(102);
        var lateUpgrade = em.Make(103);
        var dependencyNode = em.Make(104);
        var dependencyEdge = em.Make(105);
        em.Set(dependencyNode, new Node());
        em.Set(dependencyEdge, new Edge { m_Start = dependencyNode });
        em.Set(dependencyEdge, new Owner { m_Owner = lateUpgrade });
        em.Buffer(dependencyNode, new ConnectedEdge { m_Edge = dependencyEdge });
        em.Buffer(nodeHolder, new SubNet { m_SubNet = dependencyNode });
        em.Buffer(buildingHolder, new Game.Buildings.InstalledUpgrade { m_Upgrade = lateUpgrade });
        em.Buffer(lateUpgrade, new SubNet { m_SubNet = dependencyEdge });

        var orderA = CascadePlanner.Plan(em, new[] { nodeHolder, buildingHolder });
        var orderB = CascadePlanner.Plan(em, new[] { buildingHolder, nodeHolder });
        Check(orderA.Submitted.SetEquals(orderB.Submitted) && orderA.Affected.SetEquals(orderB.Affected),
            "Changing root order cannot change the demolition plan");
        Check(orderA.Submitted.Contains(dependencyNode) &&
              CascadePlanner.GetApprovedNodes(em, orderA).Contains(dependencyNode),
            "A shared junction admitted after finding all edges can be reconciled during batching");

        var selectedEndpoint = CascadePlanner.Plan(em, new[] { dependencyNode, buildingHolder });
        Check(selectedEndpoint.Submitted.Contains(dependencyNode) && selectedEndpoint.Roots.Contains(dependencyNode),
            "A directly selected junction is evaluated after resolving nested edges");
        var survivingEdge = em.Make(106);
        em.Set(survivingEdge, new Edge { m_End = dependencyNode });
        em.Buffer(dependencyNode, new ConnectedEdge { m_Edge = dependencyEdge }, new ConnectedEdge { m_Edge = survivingEdge });
        var guarded = CascadePlanner.Plan(em, new[] { nodeHolder, buildingHolder });
        Check(!guarded.Submitted.Contains(dependencyNode) && guarded.Neighbors.Contains(survivingEdge),
            "A live unselected connection keeps the junction and still receives a neighbor update");

    }

    private static void TestStablePlans()
    {
        // --- Stage B1: a shuffled selection must produce one and the same demolition plan ---
        var fp = new EntityManager();
        var fpNodes = new Entity[4];
        for (int i = 0; i < fpNodes.Length; i++) { fpNodes[i] = fp.Make(201 + i); fp.Set(fpNodes[i], new Node()); }
        var fpEdges = new Entity[3];
        for (int i = 0; i < fpEdges.Length; i++)
        {
            fpEdges[i] = fp.Make(211 + i);
            fp.Set(fpEdges[i], new Edge { m_Start = fpNodes[i], m_End = fpNodes[i + 1] });
            var fpLane = fp.Make(221 + i);
            fp.Buffer(fpEdges[i], new SubLane { m_SubLane = fpLane });
            fp.Buffer(fpNodes[i], new ConnectedEdge { m_Edge = fpEdges[i] });
            fp.Buffer(fpNodes[i + 1], new ConnectedEdge { m_Edge = fpEdges[i] });
        }
        var fpBuilding = fp.Make(231);
        var fpUpgrade = fp.Make(232);
        var fpAttached = fp.Make(233);
        fp.Buffer(fpBuilding, new Game.Buildings.InstalledUpgrade { m_Upgrade = fpUpgrade });
        fp.Set(fpAttached, new Game.Objects.Attached { m_Parent = fpBuilding });
        fp.Buffer(fpBuilding, new Game.Objects.SubObject { m_SubObject = fpAttached });
        var fpLoose = fp.Make(234);
        fp.Set(fpLoose, new Game.Objects.Moving());

        var permutations = new[]
        {
            new[] { fpEdges[1], fpBuilding, fpLoose },
            new[] { fpLoose, fpBuilding, fpEdges[1] },
            new[] { fpBuilding, fpEdges[1], fpLoose },
            new[] { fpLoose, fpEdges[1], fpBuilding },
        };
        string fpBaselineFingerprint = null;
        List<Entity> fpBaselineDelete = null;
        List<Entity> fpBaselineUpdate = null;
        DeletionPlan fpPlan = null;
        for (int i = 0; i < permutations.Length; i++)
        {
            var fpCommands = new EntityCommandBuffer();
            DeletionPlan plan = CascadePlanner.Plan(fp, permutations[i]);
            CascadePlanner.Submit(fp, fpCommands, plan, out _);
            if (i == 0)
            {
                fpPlan = plan;
                fpBaselineFingerprint = plan.Fingerprint();
                fpBaselineDelete = fpCommands.DeleteOrder;
                fpBaselineUpdate = fpCommands.UpdateOrder;
                continue;
            }

            Check(plan.Fingerprint() == fpBaselineFingerprint, "Shuffled roots must produce the same demolition plan");
            Check(SequenceEqual(fpCommands.DeleteOrder, fpBaselineDelete),
                "Shuffled roots must emit the same deletion commands in the same order");
            Check(SequenceEqual(fpCommands.UpdateOrder, fpBaselineUpdate),
                "Shuffled roots must emit the same rebuild commands in the same order");
        }
        Check(fpPlan.Submitted.Contains(fpEdges[1]) && fpPlan.Submitted.Contains(fpUpgrade) && fpPlan.Submitted.Contains(fpAttached),
            "A facility unit travels together: edge, upgrade and attached object");

        var fpUnits = CascadePlanner.BuildUnits(fp, fpPlan);
        var fpBuildingUnit = FindByRoot(fpUnits, fpBuilding);
        Check(fpBuildingUnit != null &&
              fpBuildingUnit.Members.Contains(fpUpgrade) && fpBuildingUnit.Members.Contains(fpAttached),
            "An upgrade and an attached object belong to the building unit");
        Check(fpUnits.Count >= 3, "Independent facilities stay separate units");
        var fpUnitsAgain = CascadePlanner.BuildUnits(fp, CascadePlanner.Plan(fp, permutations[3]));
        bool sameUnits = fpUnits.Count == fpUnitsAgain.Count;
        for (int i = 0; sameUnits && i < fpUnits.Count; i++) sameUnits = fpUnits[i].Root == fpUnitsAgain[i].Root;
        Check(sameUnits, "Unit grouping is as order independent as the plan itself");

        // A junction shared with a surviving road is never submitted; it and its roads are rebuilt.
        var pub = new EntityManager();
        var hub = pub.Make(301);
        pub.Set(hub, new Node());
        var branch = pub.Make(302);
        var keepA = pub.Make(303);
        var keepB = pub.Make(304);
        pub.Set(branch, new Edge { m_Start = hub });
        pub.Set(keepA, new Edge { m_End = hub });
        pub.Set(keepB, new Edge { m_End = hub });
        pub.Buffer(hub, new ConnectedEdge { m_Edge = branch }, new ConnectedEdge { m_Edge = keepA }, new ConnectedEdge { m_Edge = keepB });
        var pubPlan = CascadePlanner.Plan(pub, new[] { branch });
        var pubCommands = new EntityCommandBuffer();
        CascadePlanner.Submit(pub, pubCommands, pubPlan, out _);
        Check(!pubPlan.Submitted.Contains(hub), "A junction that keeps live roads must not be submitted");
        Check(pubCommands.Updated.Contains(hub) && pubCommands.Updated.Contains(keepA) && pubCommands.Updated.Contains(keepB),
            "A shared junction and every road still attached to it must be rebuilt");

        // Index alone is reused by the game, so the deterministic order has to break ties on version.
        List<Entity> reordered = EntityOrder.Sorted(new[]
        {
            new Entity { Index = 5, Version = 2 },
            new Entity { Index = 5, Version = 1 },
            new Entity { Index = 3, Version = 9 },
        });
        Check(reordered.Count == 3 && reordered[0].Index == 3 && reordered[1].Version == 1 && reordered[2].Version == 2,
            "Ordering breaks an index tie on the entity version");

        // Identity is index plus version. A bare index is reused after a destroy, so treating two
        // versions as one entity would silently merge distinct objects in every set and dictionary.
        Check(!new Entity { Index = 40, Version = 1 }.Equals(new Entity { Index = 40, Version = 3 }),
            "The same index at a different version is a different entity");
        Check(new Entity { Index = 40, Version = 2 }.Equals(new Entity { Index = 40, Version = 2 }),
            "Identity is the index together with the version");
        var versionedSet = new HashSet<Entity> { new Entity { Index = 40, Version = 1 }, new Entity { Index = 40, Version = 3 } };
        Check(versionedSet.Count == 2, "A set keeps two entities that share an index but not a version");

        // An index alone is reused after a destroy, so a plan over the same index with a different
        // version has to be a different plan. This is the case a bare index fingerprint misses.
        var versionRootsA = new HashSet<Entity> { new Entity { Index = 71, Version = 1 } };
        var versionRootsB = new HashSet<Entity> { new Entity { Index = 71, Version = 2 } };
        var versionEmpty = new HashSet<Entity>();
        var versionPlanA = new DeletionPlan(versionRootsA, versionRootsA, versionEmpty, versionEmpty, versionEmpty);
        var versionPlanB = new DeletionPlan(versionRootsB, versionRootsB, versionEmpty, versionEmpty, versionEmpty);
        Check(versionPlanA.Fingerprint() != versionPlanB.Fingerprint(),
            "An entity that only changes version changes the fingerprint");
    }

    private static void TestBatchPolicies()
    {
        // --- Stage B3: every pause entry keeps the same remainder ---
        bool[] unitAlive = { true, false, true, true };
        bool[] nodeAlive = { true, true, false };
        var stopUnits = new List<int>();
        var stopNodes = new List<int>();
        InterruptedCapture.Capture(1, 4, unitAlive, nodeAlive, stopUnits, stopNodes, out int stopUnitCount, out int stopNodeCount);
        var escUnits = new List<int>();
        var escNodes = new List<int>();
        InterruptedCapture.Capture(1, 4, unitAlive, nodeAlive, escUnits, escNodes, out _, out _);
        var reevaluateUnits = new List<int>();
        var reevaluateNodes = new List<int>();
        InterruptedCapture.Capture(1, 4, unitAlive, nodeAlive, reevaluateUnits, reevaluateNodes, out _, out _);
        Check(SequenceEqual(stopUnits, escUnits) && SequenceEqual(stopUnits, reevaluateUnits) &&
              SequenceEqual(stopNodes, escNodes) && SequenceEqual(stopNodes, reevaluateNodes),
            "Stop, Escape and re-evaluate must keep exactly the same remainder");
        Check(stopUnitCount == 2 && stopUnitCount == stopUnits.Count && stopUnits[0] == 2 && stopUnits[1] == 3,
            "A pause keeps every unfinished unit that is still a live target");
        Check(stopNodeCount == 2 && stopNodeCount == stopNodes.Count, "A pause keeps the deferred nodes not cleaned yet");

        var nodeOnlyUnits = new List<int>();
        var nodeOnlyNodes = new List<int>();
        InterruptedCapture.Capture(4, 4, unitAlive, nodeAlive, nodeOnlyUnits, nodeOnlyNodes, out int nodeOnlyUnitCount, out int nodeOnlyNodeCount);
        Check(nodeOnlyUnitCount == 0 && nodeOnlyUnitCount == nodeOnlyUnits.Count, "Nothing is left to submit once every unit went out");
        Check(nodeOnlyNodeCount == 2 && nodeOnlyNodeCount == nodeOnlyNodes.Count, "A pause in the node pass keeps the node remainder");
        Check(InterruptedCapture.FirstNodeIndex(4, 4) == 0 && InterruptedCapture.FirstNodeIndex(9, 4) == 5,
            "The node pass starts where the unit pass stopped");

        var freshUnits = new List<int>();
        var freshNodes = new List<int>();
        InterruptedCapture.Capture(0, 4, new[] { true, true, true, true }, new[] { true, true },
            freshUnits, freshNodes, out int freshUnitCount, out int freshNodeCount);
        Check(freshUnitCount == 4 && freshNodeCount == 2, "A pause before the first batch keeps every recorded target");

        // --- Stage B2: the batch window follows measured time, not a fixed interval ---
        Check(BatchWindowPolicy.NarrowCandidate(8, exceedsImpact: false, needsReview: true) == 4,
            "An unsafe candidate is narrowed so unrelated approved targets need not wait for review");
        Check(BatchWindowPolicy.NarrowCandidate(1, exceedsImpact: false, needsReview: true) == 1,
            "An isolated unsafe target is retained for review");
        Check(BatchWindowPolicy.NarrowCandidate(8, exceedsImpact: false, needsReview: false) == 8,
            "Approved targets run as the full planned batch");
        Check(BatchWindowPolicy.NextLength(128, 32, 16, 8) == 16, "A batch that took twice the budget is halved");
        Check(BatchWindowPolicy.NextLength(128, 32, 4, 8) == 64, "A batch that took half the budget doubles");
        Check(BatchWindowPolicy.NextLength(128, 32, 9, 8) == 32, "A measurement near the budget keeps the length steady");
        Check(BatchWindowPolicy.NextLength(128, 100, 400, 8) == 2, "A stalled batch shrinks to the smallest step");
        Check(BatchWindowPolicy.NextLength(8, 8, 1, 8) == 8, "The configured batch size still caps the length");
        Check(BatchWindowPolicy.NextLength(128, 8, 0, 8) == 8, "Without a measurement the length is unchanged");
        Check(BatchWindowPolicy.Evaluate(0, false, 0f, 0f) == BatchAdvance.Advance,
            "Nothing outstanding means the next batch may run");
        Check(BatchWindowPolicy.Evaluate(5, false, 0.01f, 1f) == BatchAdvance.Wait,
            "A submitted batch blocks the next one until the game has processed it");
        Check(BatchWindowPolicy.Evaluate(5, true, 0.01f, 1f) == BatchAdvance.Advance,
            "An observed result lets the loop continue without waiting out the deadline");
        Check(BatchWindowPolicy.Evaluate(5, false, 2f, 1f) == BatchAdvance.TimedOut,
            "A batch the game never finishes is reported instead of stalling the tool");
        // --- Units held by an interruption: a count and the largest size, never the whole grouping ---
        int[] unitOfItem = { 0, 0, 1, -1, 2 };
        int[] unitSize = { 7, 3, 5 };
        UnitRemainder.Count(unitOfItem, unitOfItem.Length, unitSize, unitSize.Length, out int heldUnits, out int largestHeld);
        Check(heldUnits == 3, "Each unit with a pending member is counted once");
        Check(largestHeld == 7, "The largest pending unit reports its own entity count, not the item count");
        int[] onlyFirst = { 0, 0, 0 };
        UnitRemainder.Count(onlyFirst, onlyFirst.Length, unitSize, unitSize.Length, out int singleUnit, out int singleLargest);
        Check(singleUnit == 1 && singleLargest == 7, "Several leftovers of one facility collapse into one unit");
        int[] noneMapped = { -1, -1 };
        UnitRemainder.Count(noneMapped, noneMapped.Length, unitSize, unitSize.Length, out int noUnits, out int noLargest);
        Check(noUnits == 0 && noLargest == 0, "Leftovers outside every unit report nothing");
        UnitRemainder.Count(null, 0, null, 0, out int emptyUnits, out int emptyLargest);
        Check(emptyUnits == 0 && emptyLargest == 0, "An empty remainder is not an error");
    }

    private static void TestWriteGate()
    {
        // --- Stage A: the compatibility tier, not the feature, decides whether a write may happen ---
        Check(CompatibilityGate.AllowsDeletionSubmit(CompatibilityGate.TierVerified),
            "A verified deletion tier may submit");
        Check(!CompatibilityGate.AllowsDeletionSubmit(CompatibilityGate.TierPreviewOnly),
            "A preview-only deletion tier submits nothing");
        Check(!CompatibilityGate.AllowsDeletionSubmit(CompatibilityGate.TierUnavailable),
            "An unavailable deletion tier submits nothing");
        Check(CompatibilityGate.AllowsRun(CompatibilityGate.TierVerified),
            "A verified search tier may run");
        Check(CompatibilityGate.AllowsRun(CompatibilityGate.TierPreviewOnly),
            "A preview-only search tier still lets the player select");
        Check(!CompatibilityGate.AllowsRun(CompatibilityGate.TierUnavailable),
            "An unavailable search tier returns the player to the vanilla tool");

        // --- Stage A: a refused tier leaves the command buffer empty, proven on the write path itself ---
        var gateEm = new EntityManager();
        Entity gateRoot = gateEm.Make(901);
        Entity gateNode = gateEm.Make(902);
        var gateSubmitted = new HashSet<Entity> { gateRoot };
        var gateNeighbors = new HashSet<Entity> { gateNode };
        var gateEmpty = new HashSet<Entity>();
        var gatePlan = new DeletionPlan(gateSubmitted, gateSubmitted, gateNeighbors, gateEmpty, gateEmpty);

        var previewEcb = new EntityCommandBuffer();
        Check(!DeletionGate.Submit(CompatibilityGate.TierPreviewOnly, gateEm, previewEcb, gatePlan, out int previewUpdated, out string previewReason),
            "A preview-only tier refuses the deletion write");
        Check(previewEcb.Deleted.Count == 0 && previewEcb.Updated.Count == 0 && previewUpdated == 0,
            "A refused deletion writes no command at all");
        Check(previewReason == DeletionGate.ReasonVerifiedOnly,
            "The refusal is reported instead of failing silently");

        var unavailableEcb = new EntityCommandBuffer();
        Check(!DeletionGate.Submit(CompatibilityGate.TierUnavailable, gateEm, unavailableEcb, gatePlan, out _, out string unavailableReason)
              && unavailableEcb.Deleted.Count == 0 && unavailableEcb.Updated.Count == 0,
            "An unavailable tier writes no command either");
        Check(unavailableReason == DeletionGate.ReasonUnavailable,
            "An unavailable tier is reported as unavailable");

        var verifiedEcb = new EntityCommandBuffer();
        Check(DeletionGate.Submit(CompatibilityGate.TierVerified, gateEm, verifiedEcb, gatePlan, out _, out _),
            "A verified tier writes the plan");
        Check(verifiedEcb.Deleted.Contains(gateRoot) && verifiedEcb.Updated.Contains(gateNode),
            "The verified write reaches the command buffer");
    }

    private static void TestOwnedAreaRefresh()
    {
        // --- Owned Area deletion refreshes parent without deleting parent ---
        var areaEm = new EntityManager();
        var parkBld = areaEm.Make(501);
        var ownedSurface = areaEm.Make(502);
        var otherSurface = areaEm.Make(503);
        areaEm.Set(ownedSurface, new Game.Areas.Area());
        areaEm.Set(ownedSurface, new Owner { m_Owner = parkBld });
        areaEm.Set(otherSurface, new Game.Areas.Area());
        areaEm.Set(otherSurface, new Owner { m_Owner = parkBld });
        areaEm.Buffer(parkBld, new Game.Areas.SubArea { m_Area = ownedSurface }, new Game.Areas.SubArea { m_Area = otherSurface });

        var areaPlan = CascadePlanner.Plan(areaEm, new[] { ownedSurface });
        Check(areaPlan.Submitted.SetEquals(new[] { ownedSurface }),
            "Deleting an owned Surface submits only the Surface and not its parent building");
        Check(!areaPlan.Affected.Contains(parkBld) && !areaPlan.Affected.Contains(otherSurface),
            "Deleting an owned Surface does not cascade-delete its parent building or sibling SubAreas");
        Check(areaPlan.Neighbors.Contains(parkBld),
            "Deleting an owned Surface adds its live parent building to Neighbors so it updates");

        var areaCmds = new EntityCommandBuffer();
        CascadePlanner.Submit(areaEm, areaCmds, areaPlan, out int areaUpdated);
        Check(areaCmds.Deleted.SetEquals(new[] { ownedSurface }) && areaCmds.Updated.Contains(parkBld) && areaUpdated == 1,
            "CascadePlanner.Submit deletes owned Surface and marks parent building Updated");

        var areaCulled = new HashSet<Entity>();
        var areaExcludedPlan = CascadePlanner.PlanExcluding(areaEm, new List<Entity> { ownedSurface }, new HashSet<Entity> { parkBld }, areaCulled);
        Check(areaCulled.Count == 0 && areaExcludedPlan.Submitted.Contains(ownedSurface) && areaExcludedPlan.Neighbors.Contains(parkBld),
            "PlanExcluding keeps owned Surface when parent building is excluded because parent is only Updated");

        var deadOwnerSurface = areaEm.Make(504);
        var deadParent = areaEm.Make(505);
        areaEm.Set(deadParent, new Deleted());
        areaEm.Set(deadOwnerSurface, new Game.Areas.Area());
        areaEm.Set(deadOwnerSurface, new Owner { m_Owner = deadParent });
        var deadOwnerPlan = CascadePlanner.Plan(areaEm, new[] { deadOwnerSurface });
        Check(!deadOwnerPlan.Neighbors.Contains(deadParent),
            "Deleted parent building is not added to Neighbors");
    }

    static DeletionUnit FindByRoot(List<DeletionUnit> units, Entity root)    {
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i].Root == root) return units[i];
        }
        return null;
    }

    static bool SequenceEqual(List<Entity> a, List<Entity> b)
    {
        if (a == null || b == null) return a == b;
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    static bool SequenceEqual(List<int> a, List<int> b)
    {
        if (a == null || b == null) return a == b;
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }
    private static void TestCompatibilityTiers()
    {
        Check(!Compatibility.IsInitialized && !Compatibility.CanRun && !Compatibility.CanSubmitDeletion,
            "Before initialization no group claims a capability");
        Check(Compatibility.GetTier(CompatibilityGroup.SearchAndPick) == CompatibilityTier.Unavailable &&
              Compatibility.GetTier(CompatibilityGroup.DeletionSubmit) == CompatibilityTier.Unavailable &&
              Compatibility.GetTier(CompatibilityGroup.UIAccess) == CompatibilityTier.Unavailable &&
              Compatibility.GetTier((CompatibilityGroup)99) == CompatibilityTier.Unavailable,
            "Unavailable groups do not expose capabilities");

        Compatibility.Initialize();
        Check(Compatibility.IsInitialized && Compatibility.DetectedMvid.Length == 0,
            "Offline initialization finds no game assembly fingerprint");
        GroupCompatibilityResult search = Compatibility.GetGroupResult(CompatibilityGroup.SearchAndPick);
        GroupCompatibilityResult ui = Compatibility.GetGroupResult(CompatibilityGroup.UIAccess);
        Check(search.Tier == CompatibilityTier.Unavailable && search.MissingMembers.Count > 0 && !Compatibility.CanRun,
            "Missing search symbols close the tool");
        Check(ui.Tier == CompatibilityTier.Unavailable && ui.MissingMembers.Count > 0,
            "Missing binding symbols close UI access");

        GroupCompatibilityResult submit = Compatibility.GetGroupResult(CompatibilityGroup.DeletionSubmit);
        Check(submit.Tier == CompatibilityTier.PreviewOnly && submit.MissingMembers.Count == 0 &&
              Compatibility.IsPreviewOnly && !Compatibility.CanSubmitDeletion,
            "Resolvable deletion symbols and an unknown fingerprint allow only preview");
        Check(!CompatibilityGate.AllowsDeletionSubmit((int)Compatibility.GetTier(CompatibilityGroup.DeletionSubmit)),
            "The write gate refuses the tier derived by compatibility checks");

        Compatibility.Initialize("00000000A0000000B0000000C00000000", "9.9.9");
        Check(Compatibility.TargetMvid == Compatibility.VerifiedGameMvid &&
              Compatibility.GetTier(CompatibilityGroup.DeletionSubmit) == CompatibilityTier.PreviewOnly,
            "Reinitialization cannot change the tier mid-session");
    }
}
