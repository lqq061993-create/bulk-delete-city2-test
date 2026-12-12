namespace Unity.Entities
{
    public struct Entity
    {
        public int Index;
    }

    public struct EntityManager
    {
        public bool Exists(Entity entity) => true;
        public bool HasComponent<T>(Entity entity) => false;
    }

    public sealed class World
    {
        public bool IsCreated { get; set; } = true;
        public ulong SequenceNumber { get; set; }
    }
}

namespace Game.Vehicles { public struct Vehicle { } }
namespace Game.Creatures { public struct Creature { } }
namespace Game.Objects { public struct Moving { } }
