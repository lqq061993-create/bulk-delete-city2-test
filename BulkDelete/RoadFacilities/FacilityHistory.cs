using System;
using System.Collections.Generic;
using Game.Net;
using Unity.Entities;

namespace BulkDelete
{
    // Optional extension. A locked selection keeps the same recording policy until reconfirmed.
    internal sealed class FacilityHistory
    {
        private const string Key = "City2.UndoBridge.Facilities.v1";
        private static Func<World, string, IReadOnlyDictionary<Entity, Upgraded>, bool> Current =>
            AppDomain.CurrentDomain.GetData(Key) as Func<World, string, IReadOnlyDictionary<Entity, Upgraded>, bool>;

        private readonly Func<World, string, IReadOnlyDictionary<Entity, Upgraded>, bool> m_Record = Current;
        private readonly string m_Operation = Guid.NewGuid().ToString("N");
        internal bool Enabled => m_Record != null;
        internal bool Unchanged => ReferenceEquals(m_Record, Current);

        internal bool TryRecord(World world, IReadOnlyDictionary<Entity, Upgraded> changes)
        {
            if (!Unchanged) return false;
            return !Enabled || changes.Count == 0 || m_Record(world, m_Operation, changes);
        }
    }
}
