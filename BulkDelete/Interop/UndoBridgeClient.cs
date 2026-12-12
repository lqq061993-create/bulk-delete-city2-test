using System;
using System.Collections.Generic;
using Unity.Entities;

namespace BulkDelete
{
    // The delegate signatures match the UndoLastAction v1 host and reference only BCL and ECS types.
    internal sealed class UndoBridgeClient : IUndoInteropClient
    {
        internal const string ContractKey = "City2.UndoBridge.v1";
        private const int ContractVersion = 1;
        private readonly Func<World, bool> m_IsBulkDeleteBusy;
        private readonly Action<string> m_Log;
        private readonly Dictionary<World, Ticket> m_Tickets = new Dictionary<World, Ticket>();
        private IReadOnlyDictionary<string, Delegate> m_Table;
        private Func<int> m_ReadVersion;
        private int m_Version;
        private bool m_Supported;
        private Func<World, (bool canRecord, bool isBusy, bool isPaused, string reason)> m_QueryStatus;
        private Func<World, EntityManager, string, int, IReadOnlyCollection<Entity>, IReadOnlyCollection<Entity>, IReadOnlyCollection<Entity>, bool,
            (bool isPartial, int captured, int uncovered, int[] byCategory, string reason)> m_Preflight;
        private Func<World, EntityManager, string, int, IReadOnlyCollection<Entity>, IReadOnlyCollection<Entity>, bool,
            (bool ok, string ticket, bool isPartial, int captured, int uncovered, string error)> m_Begin;
        private Action<World, string, int, IReadOnlyCollection<Entity>> m_Record;
        private Func<World, string, int, string, (bool pushed, int captured, int uncovered)> m_Finalize;
        private Action<World, string, string> m_Reset;
        private Action<Func<World, bool>> m_SetExternalBusyQuery;

        private sealed class Ticket
        {
            internal string Id;
            internal ulong WorldSequence;
            internal readonly HashSet<int> RecordedBatches = new HashSet<int>();
        }

        public UndoBridgeClient(Func<World, bool> isBulkDeleteBusy, Action<string> log = null)
        {
            m_IsBulkDeleteBusy = isBulkDeleteBusy;
            m_Log = log;
        }

        public BridgeStatus QueryStatus(World world)
        {
            if (!IsLive(world) || !Refresh()) return default;
            try
            {
                var status = m_QueryStatus(world);
                // The host reserves its undo engine for this capture until the segment finishes.
                // It reports that reservation as busy and independently refuses to start a replay.
                bool ownsCapture = m_Tickets.TryGetValue(world, out Ticket ticket) &&
                    ticket.WorldSequence == world.SequenceNumber && status.isBusy;
                if (ticket != null && !ownsCapture) m_Tickets.Remove(world);
                return new BridgeStatus
                {
                    Available = true,
                    ActiveTicketId = ownsCapture ? ticket.Id : null,
                    CanRecordBulkDelete = status.canRecord || (ownsCapture && !status.isPaused),
                    IsUndoBusy = status.isBusy && !ownsCapture,
                    IsUndoPaused = status.isPaused,
                    UnavailableReason = ownsCapture && !status.isPaused ? string.Empty : status.reason,
                };
            }
            catch (Exception ex)
            {
                Report("queryStatus", ex);
                return new BridgeStatus { Available = true, IsUndoBusy = true, UnavailableReason = "status_failed" };
            }
        }

        public CoveragePreflightResult PreflightCoverage(
            World world, EntityManager em, string operationId, int selectionRevision,
            IReadOnlyCollection<Entity> selectedRoots, IReadOnlyCollection<Entity> plannedSubmitted,
            IReadOnlyCollection<Entity> plannedAffected, bool underground)
        {
            if (!IsLive(world) || !Refresh()) return default;
            try
            {
                var result = m_Preflight(world, em, operationId, selectionRevision, selectedRoots, plannedSubmitted, plannedAffected, underground);
                // v0.1 hosts omitted explicitly selected traffic from their six static categories.
                int legacyMoving = 0;
                if (result.reason != "dynamic_targets" && selectedRoots != null)
                {
                    var submitted = plannedSubmitted as HashSet<Entity> ?? new HashSet<Entity>(plannedSubmitted);
                    foreach (Entity root in selectedRoots)
                    {
                        if (submitted.Contains(root) && em.Exists(root) &&
                            (em.HasComponent<Game.Vehicles.Vehicle>(root) || em.HasComponent<Game.Creatures.Creature>(root) ||
                             em.HasComponent<Game.Objects.Moving>(root)))
                        {
                            legacyMoving++;
                            result.uncovered++;
                            result.reason = "dynamic_targets";
                        }
                    }
                }
                return new CoveragePreflightResult
                {
                    Success = result.reason != "no_coverage",
                    SelectionRevision = selectionRevision,
                    CapturedEstimate = result.captured,
                    UncapturedEstimate = result.uncovered,
                    LegacyMovingCount = legacyMoving,
                    UncapturedByCategory = result.byCategory,
                    NeedsPartialConfirm = result.isPartial || result.uncovered > 0,
                    Reason = result.reason,
                };
            }
            catch (Exception ex)
            {
                Report("preflight", ex);
                return default;
            }
        }

        public CaptureSessionResult BeginCaptureBeforeFirstWrite(
            World world, EntityManager em, string operationId, int selectionRevision,
            IReadOnlyCollection<Entity> plannedSubmitted, IReadOnlyCollection<Entity> plannedAffected, bool underground)
        {
            if (!IsLive(world) || !Refresh()) return default;
            if (m_Tickets.TryGetValue(world, out Ticket previous))
            {
                if (previous.WorldSequence == world.SequenceNumber) return default;
                m_Tickets.Remove(world);
            }

            try
            {
                var capture = m_Begin(world, em, operationId, selectionRevision, plannedSubmitted, plannedAffected, underground);
                bool success = capture.ok && !string.IsNullOrEmpty(capture.ticket);
                if (success)
                    m_Tickets.Add(world, new Ticket { Id = capture.ticket, WorldSequence = world.SequenceNumber });
                else if (!string.IsNullOrEmpty(capture.ticket))
                    m_Reset(world, capture.ticket, "capture_failed");
                return new CaptureSessionResult
                {
                    Success = success,
                    TicketId = success ? capture.ticket : null,
                    IsPartial = capture.isPartial || capture.uncovered > 0,
                    CapturedCount = capture.captured,
                    UncapturedCount = capture.uncovered,
                    ErrorReason = capture.error,
                };
            }
            catch (Exception ex)
            {
                Report("beginCapture", ex);
                return default;
            }
        }

        public bool RecordSubmittedBatch(World world, string ticketId, int batchSequenceId, IReadOnlyCollection<Entity> submittedEntities)
        {
            if (!TryGetTicket(world, ticketId, out Ticket ticket)) return false;
            if (submittedEntities.Count == 0 || ticket.RecordedBatches.Contains(batchSequenceId)) return true;
            try
            {
                m_Record(world, ticketId, batchSequenceId, submittedEntities);
                ticket.RecordedBatches.Add(batchSequenceId);
                return true;
            }
            catch (Exception ex)
            {
                Report("recordBatch", ex);
                // Keep the ticket for one finalization attempt, including earlier successful batches.
                return false;
            }
        }

        public FinalizeResult FinalizeCapture(World world, string ticketId, int batchCount, string endReason)
        {
            if (!TryGetTicket(world, ticketId, out _)) return default;
            m_Tickets.Remove(world);
            try
            {
                var result = m_Finalize(world, ticketId, batchCount, endReason);
                return new FinalizeResult { Completed = true, PushedHistory = result.pushed, CapturedTotal = result.captured, UncapturedTotal = result.uncovered };
            }
            catch (Exception ex)
            {
                Report("finalizeCapture", ex);
                NotifyHostReset(world, ticketId, "finalize_failed");
                return default;
            }
        }

        public void NotifyWorldOrLifecycleReset(World world, string ticketId, string reason)
        {
            if (!TryGetTicket(world, ticketId, out _)) return;
            m_Tickets.Remove(world);
            NotifyHostReset(world, ticketId, reason);
        }

        private void NotifyHostReset(World world, string ticketId, string reason)
        {
            try { m_Reset(world, ticketId, reason); }
            catch (Exception ex) { Report("notifyReset", ex); }
        }

        private bool TryGetTicket(World world, string ticketId, out Ticket ticket)
        {
            ticket = null;
            if (world == null || !Refresh() || !m_Tickets.TryGetValue(world, out ticket)) return false;
            if (!world.IsCreated || ticket.WorldSequence != world.SequenceNumber)
            {
                m_Tickets.Remove(world);
                return false;
            }
            return ticket.Id == ticketId;
        }

        public void Detach()
        {
            if (Refresh())
            {
                foreach (var pair in m_Tickets)
                    if (IsLive(pair.Key) && pair.Key.SequenceNumber == pair.Value.WorldSequence)
                        NotifyHostReset(pair.Key, pair.Value.Id, "disabled");
                try { m_SetExternalBusyQuery(null); }
                catch (Exception ex) { Report("setExternalBusyQuery", ex); }
            }
            m_Table = null;
            m_ReadVersion = null;
            m_Supported = false;
            m_Version = 0;
            ClearCallbacks();
        }

        private bool Refresh()
        {
            var table = AppDomain.CurrentDomain.GetData(ContractKey) as IReadOnlyDictionary<string, Delegate>;
            bool sameTable = ReferenceEquals(table, m_Table);
            if (!sameTable)
            {
                m_Table = table;
                TryGet(table, "version", out m_ReadVersion);
            }
            int version;
            try { version = m_ReadVersion?.Invoke() ?? 0; }
            catch (Exception ex)
            {
                Report("version", ex);
                version = 0;
            }
            if (sameTable && version == m_Version) return m_Supported;

            m_Version = version;
            ClearCallbacks();
            m_Supported = version == ContractVersion
                && TryGet(table, "queryStatus", out m_QueryStatus)
                && TryGet(table, "preflight", out m_Preflight)
                && TryGet(table, "beginCapture", out m_Begin)
                && TryGet(table, "recordBatch", out m_Record)
                && TryGet(table, "finalizeCapture", out m_Finalize)
                && TryGet(table, "notifyReset", out m_Reset)
                && TryGet(table, "setExternalBusyQuery", out m_SetExternalBusyQuery);
            if (m_Supported)
            {
                try { m_SetExternalBusyQuery(m_IsBulkDeleteBusy); }
                catch (Exception ex)
                {
                    Report("setExternalBusyQuery", ex);
                    m_Supported = false;
                    ClearCallbacks();
                }
            }
            return m_Supported;
        }

        private void ClearCallbacks()
        {
            m_Tickets.Clear();
            m_QueryStatus = null;
            m_Preflight = null;
            m_Begin = null;
            m_Record = null;
            m_Finalize = null;
            m_Reset = null;
            m_SetExternalBusyQuery = null;
        }

        private static bool TryGet<T>(IReadOnlyDictionary<string, Delegate> table, string key, out T callback) where T : Delegate
        {
            callback = table != null && table.TryGetValue(key, out Delegate item) ? item as T : null;
            return callback != null;
        }

        private static bool IsLive(World world) => world != null && world.IsCreated;

        private void Report(string operation, Exception error) =>
            m_Log?.Invoke($"[State: undo-bridge-error, Call: {operation}, Message: {error.Message}]");
    }
}
