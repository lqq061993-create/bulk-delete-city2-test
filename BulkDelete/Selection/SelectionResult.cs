using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace BulkDelete
{
    public struct SelectedEntityItem
    {
        public Entity Entity;
        public Entity Prefab;
        public SelectionCategory Category;
        public BuildingZoneType ZoneType;
        public ImportantBuildingKind ImportantKind;
        public NetworkSubKind NetworkKind;
        public float2 FootprintXZ;
    }

    public sealed class SelectionResult
    {
        public readonly List<Entity> Entities = new List<Entity>();
        public readonly List<SelectedEntityItem> Items = new List<SelectedEntityItem>();
        internal readonly Dictionary<Entity, ImportantBuildingKind> ImportantEntities = new Dictionary<Entity, ImportantBuildingKind>();
        internal readonly HashSet<Entity> ManuallyExcluded = new HashSet<Entity>();
        internal readonly HashSet<Entity> ManuallyAdded = new HashSet<Entity>();
        internal HashSet<Entity> DeferredNodes;
        internal int RawHits;
        internal bool PreviewLimited;
        public SelectionBreakdown Breakdown;
        internal DeletionPlan Plan;
        internal RoadFacilityMode FacilityMode;
        internal List<RoadFacilityTarget> FacilityTargets;
        internal bool AffectsProtectedObject;
        internal bool RequiresIdentityReview;
        internal SafetyOptions Safety;
        internal (World World, SelectionFilterMask Mask, SafetyOptions Safety, bool Underground)? BrushCollection;
        public int CascadeTotalCount => Plan?.Affected.Count ?? 0;
        public MarqueeShapeXZ Shape;

        public int Count => FacilityTargets == null ? Items.Count : Breakdown.Networks;
        public int EffectiveCount => Math.Max(Count, CascadeTotalCount);

        internal bool ContainsItem(Entity entity) =>
            Entities.Contains(entity) || (DeferredNodes?.Contains(entity) == true && Plan?.Submitted.Contains(entity) == true);

        internal bool HasRetainedEdits =>
            ManuallyExcluded.Count > 0 ||
            MarqueePointerLogic.ShouldRetainFilteredSelection(Count, Shape.IsUsable(), ManuallyAdded.Count);
    }
}
