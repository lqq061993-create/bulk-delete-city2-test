using System;
using System.Collections.Generic;
using Unity.Entities;
using Game.Common;
using Game.Net;
using BulkDelete;
// Offline ECS stand-ins exercise planning and command submission, not Unity playback.
namespace Unity.Entities
{
    public struct Entity : IEquatable<Entity>
    {
        public int Index;
        public int Version;
        public static Entity Null => default;
        public bool Equals(Entity other) => Index == other.Index && Version == other.Version;
        public override bool Equals(object obj) => obj is Entity e && Equals(e);
        public override int GetHashCode() => (Index * 397) ^ Version;
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }
    public class DynamicBuffer<T> : List<T> { public int Length => Count; }
    public class EntityManager
    {
        private readonly Dictionary<Entity, Dictionary<Type, object>> data = new();
        public EntityQuery UniversalQuery => new EntityQuery(new List<Entity>(data.Keys));
        public Entity Make(int id) { var e = new Entity { Index = id }; data[e] = new(); return e; }
        public bool Exists(Entity e) => data.ContainsKey(e);
        public void Destroy(Entity e) => data.Remove(e);
        public void Remove<T>(Entity e) => data[e].Remove(typeof(T));
        public int QueriesCreated { get; private set; }
        public EntityQuery CreateEntityQuery(EntityQueryDesc desc)
        {
            QueriesCreated++;
            var entities = new List<Entity>();
            foreach (var item in data)
            {
                if (Array.Exists(desc.Any, required => item.Value.ContainsKey(required.Type)) &&
                    !Array.Exists(desc.None, forbidden => item.Value.ContainsKey(forbidden.Type)))
                {
                    entities.Add(item.Key);
                }
            }
            return new EntityQuery(entities);
        }
        public bool HasComponent<T>(Entity e) => Exists(e) && data[e].ContainsKey(typeof(T));
        public T GetComponentData<T>(Entity e) => (T)data[e][typeof(T)];
        public void Set<T>(Entity e, T value) => data[e][typeof(T)] = value;
        public bool HasBuffer<T>(Entity e) => HasComponent<DynamicBuffer<T>>(e);
        public DynamicBuffer<T> GetBuffer<T>(Entity e, bool isReadOnly = false) => GetComponentData<DynamicBuffer<T>>(e);
        public void Buffer<T>(Entity e, params T[] values) { var b = new DynamicBuffer<T>(); b.AddRange(values); Set(e, b); }
    }
    public class EntityCommandBuffer
    {
        public readonly HashSet<Entity> Deleted = new();
        public readonly HashSet<Entity> Updated = new();
        public readonly HashSet<Entity> Detached = new();
        // Ordered recordings, so tests can assert that a shuffled selection emits the same commands.
        public readonly List<Entity> DeleteOrder = new();
        public readonly List<Entity> UpdateOrder = new();
        public void AddComponent<T>(Entity e)
        {
            if (typeof(T) == typeof(Game.Common.Deleted)) { Deleted.Add(e); DeleteOrder.Add(e); }
            if (typeof(T) == typeof(Game.Common.Updated)) { Updated.Add(e); UpdateOrder.Add(e); }
        }
        public void RemoveComponent<T>(Entity e) { if (typeof(T) == typeof(Owner)) Detached.Add(e); }
    }
}
namespace Game.Common { public struct Deleted {} public struct Updated {} public struct Applied {} public struct Created {} public struct Owner { public Entity m_Owner; } }
namespace Game.Net { public struct Node {} public struct Lane {} public struct Edge { public Entity m_Start, m_End; } public struct ConnectedEdge { public Entity m_Edge; } public struct SubNet { public Entity m_SubNet; } public struct SubLane { public Entity m_SubLane; } public struct OutsideConnection {} }
namespace Game.Objects { public struct Moving {} public struct Secondary {} public struct Attached { public Entity m_Parent; } public struct SubObject { public Entity m_SubObject; } public struct OutsideConnection {} public struct ElectricityOutsideConnection {} public struct WaterPipeOutsideConnection {} }
namespace Game.Areas { public struct Area {} public struct SubArea { public Entity m_Area; } }
namespace Game.Buildings { public struct Building {} public struct ServiceUpgrade {} public struct Extension {} public struct InstalledUpgrade { public Entity m_Upgrade; } }
namespace Game.Routes { public struct SubRoute { public Entity m_Route; } public struct Route {} }
namespace Game.Creatures { public struct Creature {} }
namespace Game.Vehicles { public struct Vehicle {} public struct OwnedVehicle { public Entity m_Vehicle; } public struct Controller { public Entity m_Controller; } public struct LayoutElement { public Entity m_Vehicle; } }

// Symbols that Compatibility.cs looks up by name. They exist here so one offline run can reach the
// "names resolve, build fingerprint does not match" branch, which is the preview-only tier. The
// search and UI groups are deliberately left incomplete: that is the missing-symbol branch.
namespace Game.Buildings { public struct Signature {} }
namespace Game.Objects { public struct UniqueObject {} public struct UnderConstruction {} }
namespace Game.Prefabs { public struct PrefabRef { public Entity m_Prefab; } }
namespace Game.Net { public struct EdgeGeometry {} public struct SubReplacement {} public struct NetCustomColorVariation {} }
namespace Game.Areas { public struct SurfaceLayerData {} }
namespace Game.Rendering { public struct MeshColorVariation {} }
namespace Game.Common { public struct BatchesUpdated {} }
namespace Game.Tools { public class ApplyObjectsSystem {} public class ApplyNetSystem {} public class ApplyAreasSystem {} public class ApplyZonesSystem {} public class ApplyBrushesSystem {} public struct Brush {} public struct Temp {} }
namespace Game.Zones { public struct Block {} public struct Cell {} }
namespace Game.Simulation { public partial class TerrainSystem {} }


namespace Unity.Entities
{
    public sealed class World
    {
        private readonly Dictionary<Type, object> systems = new();
        public World(EntityManager manager = null) => EntityManager = manager ?? new EntityManager();
        public EntityManager EntityManager { get; }
        public bool IsCreated => true;
        public void AddSystem<T>(T system) where T : class => systems.Add(typeof(T), system);
        public T GetExistingSystemManaged<T>() where T : class =>
            systems.TryGetValue(typeof(T), out object system) ? (T)system : null;
    }

    public struct ComponentType
    {
        internal Type Type;
        public static ComponentType ReadOnly<T>() => new ComponentType { Type = typeof(T) };
    }

    public sealed class EntityQueryDesc
    {
        public ComponentType[] Any;
        public ComponentType[] None;
    }

    public sealed class EntityQuery : IDisposable
    {
        private readonly List<Entity> entities;
        internal EntityQuery(List<Entity> entities) => this.entities = entities;
        public int CalculateEntityCount() => entities.Count;
        public Unity.Collections.NativeArray<Entity> ToEntityArray(Unity.Collections.Allocator _) =>
            new Unity.Collections.NativeArray<Entity>(entities);
        public void Dispose() { }
    }
}

namespace Unity.Collections
{
    public enum Allocator { Temp }

    public struct NativeArray<T> : IDisposable
    {
        private readonly List<T> items;
        public NativeArray(List<T> items) => this.items = items;
        public int Length => items.Count;
        public T this[int index] => items[index];
        public void Dispose() { }
    }
}

namespace Unity.Jobs { public struct JobHandle { public void Complete() { } } }

namespace Unity.Mathematics
{
    public struct float2
    {
        public float x, y;
        public float2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct float3 { public float x, y, z; }
    public struct int3 { public int x, y, z; }
    public static class math { public static float max(float a, float b) => Math.Max(a, b); }
}

namespace Colossal.Collections
{
    public interface INativeQuadTreeIterator<TItem, TBounds>
    {
        bool Intersect(TBounds bounds);
        void Iterate(TBounds bounds, TItem item);
    }

    public struct NativeQuadTree<TItem, TBounds>
    {
        private readonly IEnumerable<TItem> items;
        private readonly IEnumerable<(TItem Item, TBounds Bounds)> boundedItems;
        private readonly Action<TItem> visit;
        public NativeQuadTree(IEnumerable<TItem> items) => this.items = items;
        public NativeQuadTree(IEnumerable<(TItem Item, TBounds Bounds)> items, Action<TItem> visit)
        {
            boundedItems = items;
            this.visit = visit;
        }

        public void Iterate<TIterator>(ref TIterator iterator)
            where TIterator : struct, INativeQuadTreeIterator<TItem, TBounds>
        {
            if (boundedItems != null)
            {
                foreach (var entry in boundedItems)
                {
                    if (!iterator.Intersect(entry.Bounds)) continue;
                    visit?.Invoke(entry.Item);
                    iterator.Iterate(entry.Bounds, entry.Item);
                }
                return;
            }
            if (items == null || !iterator.Intersect(default)) return;
            foreach (TItem item in items) iterator.Iterate(default, item);
        }
    }
}

namespace Game.Common
{
    public struct Terrain { }
    public struct Hidden { }
    public struct Overridden { }
    public struct QuadTreeBoundsXZ { public Bounds m_Bounds; }
    public struct Bounds { public Unity.Mathematics.float3 min, max; }
}

namespace Game.Areas
{
    public struct Terrain { }
    public struct Lot { }
    public struct Surface { }
    public struct Space { }
    public struct MapTile { }
    public struct District { }
    public struct OverlayDistrict { }
    public struct Node { public Unity.Mathematics.float3 m_Position; }
    public struct Triangle { public Unity.Mathematics.int3 m_Indices; }
    public struct AreaSearchItem { public Entity m_Area; public int m_Triangle; }

    public class SearchSystem
    {
        public Colossal.Collections.NativeQuadTree<AreaSearchItem, QuadTreeBoundsXZ> GetSearchTree(bool _, out Unity.Jobs.JobHandle handle)
        {
            handle = default;
            return default;
        }
        public void AddSearchTreeReader(Unity.Jobs.JobHandle handle) { }
    }
}

namespace Game.Net
{
    public struct Marker { }
    public struct Curve { }

    public class SearchSystem
    {
        private readonly Entity[] contents;
        public SearchSystem(params Entity[] contents) => this.contents = contents;

        public Colossal.Collections.NativeQuadTree<Entity, QuadTreeBoundsXZ> GetNetSearchTree(bool _, out Unity.Jobs.JobHandle handle)
        {
            handle = default;
            return new Colossal.Collections.NativeQuadTree<Entity, QuadTreeBoundsXZ>(contents);
        }
        public void AddNetSearchTreeReader(Unity.Jobs.JobHandle handle) { }
    }
}

namespace Game.Objects
{
    public struct Object { }
    public struct Transform { public Unity.Mathematics.float3 m_Position; }
    public struct Placeholder { }
    public struct Marker { }
    public struct Plant { }
    public struct Tree { }
    public struct Pillar { }
    public struct ObjectGeometry { }
    public struct Static { }
    public struct Surface { }
    public struct NetObject { }
    public struct UtilityObject { }
    public struct AssetStamp { }
    public struct Unspawned { }

    public class SearchSystem
    {
        private readonly Colossal.Collections.NativeQuadTree<Entity, QuadTreeBoundsXZ> staticTree;
        public SearchSystem(params Entity[] contents) => staticTree = new(contents);
        public SearchSystem(IEnumerable<(Entity Item, QuadTreeBoundsXZ Bounds)> items, Action<Entity> visit)
            => staticTree = new(items, visit);
        public Colossal.Collections.NativeQuadTree<Entity, QuadTreeBoundsXZ> GetStaticSearchTree(bool _, out Unity.Jobs.JobHandle handle)
        {
            handle = default;
            return staticTree;
        }
        public Colossal.Collections.NativeQuadTree<Entity, QuadTreeBoundsXZ> GetMovingSearchTree(bool _, out Unity.Jobs.JobHandle handle)
        {
            handle = default;
            return default;
        }
        public void AddStaticSearchTreeReader(Unity.Jobs.JobHandle handle) { }
        public void AddMovingSearchTreeReader(Unity.Jobs.JobHandle handle) { }
    }
}

namespace Game.Prefabs { public struct FenceData { } }

namespace Game.Simulation
{
    public struct TerrainHeightData { public bool isCreated => false; }
    public partial class TerrainSystem
    {
        public TerrainHeightData GetHeightData(bool _) => default;
        public void AddCPUHeightReader(Unity.Jobs.JobHandle handle) { }
    }
}

namespace BulkDelete
{
    internal struct RoadFacilityTarget { }

    // These tests exercise the real ECS selection editor, classifier, and search/selection flow.
    // Native geometry, elevation, and prefab metadata are replaced for the flat offline fixture.
    public static partial class SelectionCollector
    {
        private static bool MatchesEntityGeometry(EntityManager em, Entity entity, in MarqueeShapeXZ shape,
            QuadTreeBoundsXZ bounds, in EntityFlagsSnapshot snapshot)
        {
            var position = em.HasComponent<Game.Objects.Transform>(entity)
                ? em.GetComponentData<Game.Objects.Transform>(entity).m_Position : default;
            return shape.ContainsPoint(new CoordXZ(position.x, position.z));
        }

        private static bool MatchesAreaGeometry(EntityManager em, Entity entity, in MarqueeShapeXZ shape) => false;

        private static bool TryPreRejectEntity(EntityManager em, Entity item, in MarqueeShapeXZ shape,
            SelectionFilterMask mask, in SafetyOptions safety, bool isNetTree) => false;

        private static bool TryGetTerrain(World world, out Game.Simulation.TerrainHeightData data)
        {
            data = default;
            return false;
        }

        private static void ReleaseTerrainReader(World world, bool hasTerrain) { }

        private static bool IsEntityUnderground(EntityManager em, Entity entity, bool isNetwork, bool isMoving,
            bool hasTerrainData, ref Game.Simulation.TerrainHeightData terrainData) => false;

        public static NetworkSubKind ResolveNetworkSubKind(EntityManager em, Entity entity) => NetworkSubKind.Road;

        public static void ResolveBuildingMeta(EntityManager em, Entity entity, out BuildingZoneType zone,
            out ImportantBuildingKind important, out Unity.Mathematics.float2 footprint)
        {
            zone = BuildingZoneType.Other;
            important = ImportantBuildingKind.None;
            footprint = new Unity.Mathematics.float2(8f, 8f);
        }
    }
}
