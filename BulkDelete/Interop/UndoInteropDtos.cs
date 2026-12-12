namespace BulkDelete
{
    internal struct BridgeStatus
    {
        public bool Available;
        public string ActiveTicketId;
        public bool CanRecordBulkDelete;
        public bool IsUndoBusy;
        public bool IsUndoPaused;
        public string UnavailableReason;

        public bool BlocksDemolition => IsUndoBusy || IsUndoPaused;
    }

    internal struct CoveragePreflightResult
    {
        public bool Success;
        public int SelectionRevision;
        public int CapturedEstimate;
        public int UncapturedEstimate;
        public int LegacyMovingCount;
        public int[] UncapturedByCategory;
        public bool NeedsPartialConfirm;
        public string Reason;
    }

    internal struct CaptureSessionResult
    {
        public bool Success;
        public string TicketId;
        public bool IsPartial;
        public int CapturedCount;
        public int UncapturedCount;
        public string ErrorReason;
    }

    internal struct FinalizeResult
    {
        public bool Completed;
        public bool PushedHistory;
        public int CapturedTotal;
        public int UncapturedTotal;
    }
}
