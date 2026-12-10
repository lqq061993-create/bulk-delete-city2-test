using System.Collections.Generic;
using Unity.Entities;

namespace BulkDelete
{
    internal interface IUndoInteropClient
    {
        BridgeStatus QueryStatus(World world);

        CoveragePreflightResult PreflightCoverage(
            World world, EntityManager em, string operationId, int selectionRevision,
            IReadOnlyCollection<Entity> selectedRoots, IReadOnlyCollection<Entity> plannedSubmitted,
            IReadOnlyCollection<Entity> plannedAffected, bool underground);

        CaptureSessionResult BeginCaptureBeforeFirstWrite(
            World world, EntityManager em, string operationId, int selectionRevision,
            IReadOnlyCollection<Entity> plannedSubmitted, IReadOnlyCollection<Entity> plannedAffected, bool underground);

        void RecordSubmittedBatch(World world, string ticketId, int batchSequenceId, IReadOnlyCollection<Entity> submittedEntities);

        FinalizeResult FinalizeCapture(World world, string ticketId, int unsubmittedCount, string endReason);

        void NotifyWorldOrLifecycleReset(World world, string ticketId, string reason);
    }
}
