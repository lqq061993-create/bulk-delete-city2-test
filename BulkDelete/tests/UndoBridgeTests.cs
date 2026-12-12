using System;
using System.Collections.Generic;
using Unity.Entities;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static string ReadLocales(string directory) =>
            System.IO.File.ReadAllText(System.IO.Path.Combine(directory, "LocalizationEnglish.cs")) + "\n" +
            System.IO.File.ReadAllText(System.IO.Path.Combine(directory, "LocalizationChinese.cs"));

        private static void TestPartialUndoGate()
        {
            var gate = new PartialUndoGateState();
            var selection = new SelectionRevisions();
            selection.ChangeSelection();
            gate.Arm(selection.Pending, false, 8000, 1, "capacity_limit");
            int displayedRevision = selection.Displayed;
            selection.ChangePreview();
            AssertTrue(selection.Displayed != displayedRevision, "The drag preview updates the display");
            AssertTrue(gate.Matches(selection.Pending), "An abandoned drag preserves the pending selection's approval");
            selection.ChangeSelection();
            AssertTrue(!gate.Matches(selection.Pending), "Replacing the pending selection invalidates the previous approval");

            gate.Arm(41, true, 8000, 50, "capacity_limit");
            string selectionNotice = "match_similar_none";
            AssertEqual("match_similar_none", selectionNotice, "A miss can change the selection notice");
            AssertTrue(gate.Matches(41), "A notice change keeps partial confirmation armed");
            AssertTrue(gate.Accepts(41, 50, "capacity_limit"), "Explicit approval covers its displayed loss");
            AssertTrue(!gate.Accepts(41, 51, "capacity_limit"), "A larger uncovered scope needs new approval");
            AssertTrue(!gate.Accepts(41, 50, "capture_failed"), "Loss of all capture needs new approval");
            AssertTrue(!gate.Matches(42), "Approval from an older selection is rejected");
            gate.Clear();
            AssertTrue(!gate.IsRequired, "Selection change clears the approval");
        }

        private static void TestCaptureAndBridge()
        {
            var host = new UndoHostFixture();
            var bridge = new UndoBridgeClient(_ => true);
            var session = new UndoCaptureSession(bridge);
            var world = new World { SequenceNumber = 7 };
            var gate = new PartialUndoGateState();
            var targets = new[] { new Entity { Index = 1 }, new Entity { Index = 2 } };
            AppDomain domain = AppDomain.CurrentDomain;
            try
            {
                domain.SetData(UndoBridgeClient.ContractKey, null);
                AssertTrue(session.Prepare(world, default, "single", 10, targets, targets, targets, false, gate, false).CanDelete,
                    "Standalone demolition is available with no host");
                domain.SetData(UndoBridgeClient.ContractKey, host.Table);
                AssertTrue(bridge.QueryStatus(world).CanRecordBulkDelete && host.ExternalBusy(world),
                    "The host receives a scoped demolition busy query");
                host.Paused = true;
                AssertTrue(!session.Prepare(world, default, "blocked", 10, targets, targets, targets, false, gate, false).CanDelete
                    && host.Starts == 0, "Paused undo prevents starting demolition");
                host.Paused = false;
                host.EstimatedUncovered = 1;
                var partial = session.Prepare(world, default, "partial", 10, targets, targets, targets, false, gate, false);
                AssertEqual("capacity_limit", partial.Reason, "Preflight asks for explicit partial coverage");
                AssertEqual(0, host.Starts, "Preflight refusal does not freeze a snapshot");
                gate.Arm(10, false, 1, 1, partial.Reason);
                AssertTrue(!session.Prepare(world, default, "changed", 11, targets, targets, targets, false, gate, true).CanDelete,
                    "An earlier revision cannot authorize the new selection");
                AssertTrue(session.Prepare(world, default, "confirmed", 10, targets, targets, targets, false, gate, true).CanDelete,
                    "The confirmed revision enters capture");
                AssertTrue(host.ActiveTicket != null && !bridge.QueryStatus(world).BlocksDemolition,
                    "The host's busy status for BulkDelete's own capture allows the first world write");
                host.Paused = true;
                AssertTrue(bridge.QueryStatus(world).BlocksDemolition, "A paused replay still blocks writing");
                host.Paused = false;
                session.Record(world, targets);
                bridge.RecordSubmittedBatch(world, host.LastTicket, 1, targets);
                bridge.RecordSubmittedBatch(new World { SequenceNumber = 8 }, host.LastTicket, 2, targets);
                AssertEqual(1, host.Batches, "Duplicate batches and tickets from other worlds are ignored");
                session.Finish(world, "stopped");
                AssertEqual(1, host.Finalizations, "Pause settles its submitted segment");
                AssertEqual(1, host.BatchCountAtFinish, "v1 passes submitted batches, independent of remainder");

                host.EstimatedUncovered = 0; // start a separate operation
                AssertTrue(session.Prepare(world, default, "resume", 11, targets, targets, targets, true, gate, false).CanDelete,
                    "Resume starts a new capture");
                AssertEqual(2, host.Starts, "Resume uses a distinct ticket");
                session.Finish(world, "complete");
                AssertEqual(1, host.Finalizations, "An empty segment is not sent as an undo entry");
                AssertEqual(1, host.Resets, "The empty segment releases its capture");

                host.FailCapture = true;
                var rejected = session.Prepare(world, default, "error", 12, targets, targets, targets, false, gate, false);
                AssertEqual("capture_failed", rejected.Reason, "Capture failure needs explicit consent");
                AssertTrue(!rejected.CanDelete, "A present host may not fail silently");
                gate.Arm(12, false, 0, rejected.UncapturedCount, rejected.Reason);
                AssertTrue(session.Prepare(world, default, "acknowledged", 12, targets, targets, targets, false, gate, true).CanDelete,
                    "Explicit approval permits demolition after recorder failure");

                host.FailCapture = false;
                session.Prepare(world, default, "unload", 13, targets, targets, targets, false, gate, false);
                domain.SetData(UndoBridgeClient.ContractKey, null);
                session.Record(world, targets);
                session.Finish(world, "complete");
                AssertEqual(1, host.Batches, "A retiring host does not receive further reports");
                AssertTrue(!bridge.QueryStatus(world).Available, "Removed host degrades to standalone");
            }
            finally
            {
                bridge.Detach();
                domain.SetData(UndoBridgeClient.ContractKey, null);
            }
        }

        private sealed class UndoHostFixture
        {
            internal readonly Dictionary<string, Delegate> Table = new Dictionary<string, Delegate>();
            internal Func<World, bool> ExternalBusy;
            internal bool Paused;
            internal bool FailCapture;
            internal int EstimatedUncovered;
            internal int Starts;
            internal int Batches;
            internal int Finalizations;
            internal int Resets;
            internal int BatchCountAtFinish;
            internal string LastTicket;
            internal string ActiveTicket;

            internal UndoHostFixture()
            {
                Table.Add("version", (Func<int>)(() => 1));
                Table.Add("queryStatus", (Func<World, (bool, bool, bool, string)>)(_ =>
                {
                    bool busy = ActiveTicket != null || Paused;
                    return (!busy, busy, Paused, busy ? "UndoBusy" : string.Empty);
                }));
                Table.Add("preflight", (Func<World, EntityManager, string, int, IReadOnlyCollection<Entity>, IReadOnlyCollection<Entity>, IReadOnlyCollection<Entity>, bool, (bool, int, int, int[], string)>)
                    ((_, _, _, _, _, _, affected, _) => (EstimatedUncovered != 0, affected.Count - EstimatedUncovered, EstimatedUncovered, Array.Empty<int>(), "capacity_limit")));
                Table.Add("beginCapture", (Func<World, EntityManager, string, int, IReadOnlyCollection<Entity>, IReadOnlyCollection<Entity>, bool, (bool, string, bool, int, int, string)>)
                    ((_, _, operation, _, _, affected, _) =>
                    {
                        Starts++;
                        if (FailCapture) return (false, null, false, 0, 0, "test failure");
                        ActiveTicket = LastTicket = operation;
                        return (true, operation, EstimatedUncovered > 0, affected.Count - EstimatedUncovered, EstimatedUncovered, "");
                    }));
                Table.Add("recordBatch", (Action<World, string, int, IReadOnlyCollection<Entity>>)((_, _, _, _) => Batches++));
                Table.Add("finalizeCapture", (Func<World, string, int, string, (bool, int, int)>)((_, _, batches, _) =>
                {
                    BatchCountAtFinish = batches;
                    ActiveTicket = null;
                    Finalizations++;
                    return (true, 2, 0);
                }));
                Table.Add("notifyReset", (Action<World, string, string>)((_, _, _) =>
                {
                    ActiveTicket = null;
                    Resets++;
                }));
                Table.Add("setExternalBusyQuery", (Action<Func<World, bool>>)(query => ExternalBusy = query));
            }
        }
    }
}
