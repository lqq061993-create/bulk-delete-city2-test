namespace Unity.Entities
{
    public struct Entity
    {
        public int Index;
    }

    public struct EntityManager { }

    public sealed class World
    {
        public bool IsCreated { get; set; } = true;
        public ulong SequenceNumber { get; set; }
    }
}
