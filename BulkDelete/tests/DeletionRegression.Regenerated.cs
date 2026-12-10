using System;
using System.Collections.Generic;
using Unity.Entities;
using Game.Common;
using Game.Net;
using BulkDelete;

internal static partial class DeletionRegression
{
    private static void TestRegeneratedRoadLanes()
    {
        var em = new EntityManager();
        Entity road = em.Make(1);
        Entity oldLane = em.Make(2);
        Entity newLane = em.Make(3);
        Entity otherRoad = em.Make(4);
        em.Set(road, new Edge());
        em.Set(otherRoad, new Edge());
        em.Set(oldLane, new Lane());
        em.Set(oldLane, new Owner { m_Owner = road });
        em.Buffer(road, new SubLane { m_SubLane = oldLane });
        DeletionPlan approved = CascadePlanner.Plan(em, new[] { road });

        em.Set(oldLane, new Deleted());
        em.Set(newLane, new Lane());
        em.Set(newLane, new Owner { m_Owner = road });
        em.Buffer(road, new SubLane { m_SubLane = newLane });
        DeletionPlan rebuilt = CascadePlanner.Plan(em, new[] { road });
        Check(rebuilt.Submitted.Contains(newLane) && !rebuilt.Submitted.Contains(oldLane),
            "Demolition still submits the actual live lane after the rebuild");
        Check(!rebuilt.ExpandsConfirmation(approved),
            "Replacing a generated lane on an approved road must not pause a later deletion batch");
        Check(!rebuilt.ChangesConfirmation(approved),
            "Replacing a generated lane alone must not invalidate the preview");

        Check(CascadePlanner.Plan(em, new[] { road, newLane }).ExpandsConfirmation(approved),
            "A lane submitted as a new independent target still requires approval");
        em.Set(newLane, new Owner { m_Owner = otherRoad });
        Check(CascadePlanner.Plan(em, new[] { road }).ExpandsConfirmation(approved),
            "A buffer entry pointing to a lane owned by another road still requires review");
        em.Set(newLane, new Owner { m_Owner = road });
        Entity newSubNet = em.Make(5);
        em.Set(newSubNet, new Edge());
        em.Buffer(road, new SubNet { m_SubNet = newSubNet });
        Check(CascadePlanner.Plan(em, new[] { road }).ExpandsConfirmation(approved),
            "A new subnetwork under an approved road still requires review");
        Check(CascadePlanner.Plan(em, new[] { road, otherRoad }).ExpandsConfirmation(approved),
            "A new road remains outside the approved deletion");
    }

    private static void TestRegeneratedRoadObjects()
    {
        var em = new EntityManager();
        Entity road = em.Make(1);
        Entity oldSign = em.Make(2);
        Entity newSign = em.Make(3);
        Entity otherRoad = em.Make(4);
        em.Set(road, new Edge());
        em.Set(otherRoad, new Edge());
        em.Set(oldSign, new Game.Objects.Secondary());
        em.Set(oldSign, new Owner { m_Owner = road });
        em.Buffer(road, new Game.Objects.SubObject { m_SubObject = oldSign });
        DeletionPlan approved = CascadePlanner.Plan(em, new[] { road });

        em.Set(oldSign, new Deleted());
        em.Set(newSign, new Game.Objects.Secondary());
        em.Set(newSign, new Owner { m_Owner = road });
        em.Buffer(road, new Game.Objects.SubObject { m_SubObject = newSign });
        DeletionPlan regenerated = CascadePlanner.Plan(em, new[] { road });
        Check(regenerated.Submitted.Contains(newSign), "The regenerated road sign is still scheduled for cleanup");
        Check(!regenerated.ExpandsConfirmation(approved),
            "A road reconstructing its own generated sign must not stop the next batch");
        Check(!regenerated.ChangesConfirmation(approved),
            "Reusing the same approved road after generated lights or signs change does not require confirmation again");

        Check(CascadePlanner.Plan(em, new[] { road, newSign }).ExpandsConfirmation(approved),
            "A sign selected as an independent new target still requires confirmation");
        em.Set(newSign, new Owner { m_Owner = otherRoad });
        Check(CascadePlanner.Plan(em, new[] { road }).ExpandsConfirmation(approved),
            "A generated object with a different owner is not covered by the road's approval");

        Entity customProp = em.Make(5);
        em.Set(customProp, new Owner { m_Owner = road });
        em.Buffer(road, new Game.Objects.SubObject { m_SubObject = customProp });
        Check(CascadePlanner.Plan(em, new[] { road }).ExpandsConfirmation(approved),
            "An ordinary newly attached prop still requires review");
    }

    private static void TestRegeneratedBuildingSubObjects()
    {
        var em = new EntityManager();
        Entity building = em.Make(100);
        Entity otherBuilding = em.Make(101);
        Entity oldBrandSign = em.Make(102);
        Entity newBrandSign = em.Make(103);
        Entity nestedProp = em.Make(104);
        Entity nestedLane = em.Make(105);
        em.Set(building, new Game.Buildings.Building());
        em.Set(otherBuilding, new Game.Buildings.Building());
        em.Set(oldBrandSign, new Owner { m_Owner = building });
        em.Buffer(building, new Game.Objects.SubObject { m_SubObject = oldBrandSign });
        DeletionPlan approved = CascadePlanner.Plan(em, new[] { building });

        // Simulate SubObjectSystem replacing a non-Secondary building sub-object (e.g. company sign /
        // renter prop) with a new entity and nested generated child + lane between batches.
        em.Set(oldBrandSign, new Deleted());
        em.Set(newBrandSign, new Owner { m_Owner = building });
        em.Set(nestedProp, new Owner { m_Owner = newBrandSign });
        em.Set(nestedLane, new Lane());
        em.Set(nestedLane, new Owner { m_Owner = nestedProp });
        em.Buffer(newBrandSign, new Game.Objects.SubObject { m_SubObject = nestedProp });
        em.Buffer(nestedProp, new SubLane { m_SubLane = nestedLane });
        em.Buffer(building, new Game.Objects.SubObject { m_SubObject = newBrandSign });

        DeletionPlan regenerated = CascadePlanner.Plan(em, new[] { building });
        Check(regenerated.Submitted.Contains(newBrandSign) &&
              regenerated.Submitted.Contains(nestedProp) &&
              regenerated.Submitted.Contains(nestedLane),
            "Regenerated building sub-object and nested generated children are still scheduled for demolition");
        Check(!regenerated.ExpandsConfirmation(approved),
            "Building regenerating its own non-Secondary sub-object must not defer the batch for review");
        Check(!regenerated.ChangesConfirmation(approved),
            "Replacing a building's own generated sub-object must not invalidate the preview");

        Check(CascadePlanner.Plan(em, new[] { building, newBrandSign }).ExpandsConfirmation(approved),
            "Selecting the regenerated building sub-object as an independent root still requires approval");
        em.Set(newBrandSign, new Owner { m_Owner = otherBuilding });
        Check(CascadePlanner.Plan(em, new[] { building }).ExpandsConfirmation(approved),
            "A building sub-object owned by a different unapproved building still requires review");
        em.Set(newBrandSign, new Owner { m_Owner = building });

        Entity newUpgrade = em.Make(106);
        em.Set(newUpgrade, new Game.Buildings.ServiceUpgrade());
        em.Set(newUpgrade, new Owner { m_Owner = building });
        em.Buffer(building,
            new Game.Objects.SubObject { m_SubObject = newBrandSign },
            new Game.Objects.SubObject { m_SubObject = newUpgrade });
        Check(CascadePlanner.Plan(em, new[] { building }).ExpandsConfirmation(approved),
            "A new ServiceUpgrade sub-object under an approved building still requires review");

        Entity newSubBuilding = em.Make(107);
        em.Set(newSubBuilding, new Game.Buildings.Building());
        em.Set(newSubBuilding, new Owner { m_Owner = building });
        em.Buffer(building,
            new Game.Objects.SubObject { m_SubObject = newBrandSign },
            new Game.Objects.SubObject { m_SubObject = newSubBuilding });
        Check(CascadePlanner.Plan(em, new[] { building }).ExpandsConfirmation(approved),
            "A new nested Building sub-object under an approved building still requires review");

        Entity newUnique = em.Make(108);
        em.Set(newUnique, new Game.Objects.UniqueObject());
        em.Set(newUnique, new Owner { m_Owner = building });
        em.Buffer(building,
            new Game.Objects.SubObject { m_SubObject = newBrandSign },
            new Game.Objects.SubObject { m_SubObject = newUnique });
        Check(CascadePlanner.Plan(em, new[] { building }).ExpandsConfirmation(approved),
            "A new UniqueObject sub-object under an approved building still requires review");
    }
}
