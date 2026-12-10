using System;

namespace BulkDelete
{
    internal sealed class PartialUndoGateState
    {
        public bool IsRequired { get; private set; }
        public int SelectionRevision { get; private set; }
        public bool SkipRevalidation { get; private set; }
        public int CapturedCount { get; private set; }
        public int UncapturedCount { get; private set; }
        public string ReasonCode { get; private set; } = string.Empty;

        public void Arm(int revision, bool skipRevalidation, int captured, int uncaptured, string reason)
        {
            IsRequired = true;
            SelectionRevision = revision;
            SkipRevalidation = skipRevalidation;
            CapturedCount = Math.Max(0, captured);
            UncapturedCount = Math.Max(0, uncaptured);
            ReasonCode = reason ?? string.Empty;
        }

        public bool Matches(int revision) => IsRequired && SelectionRevision == revision;

        public bool Accepts(int revision, int uncaptured, string reason) =>
            Matches(revision) && uncaptured <= UncapturedCount &&
            (ReasonCode == reason || ReasonCode == "capture_failed");

        public void Clear()
        {
            IsRequired = false;
            SelectionRevision = 0;
            SkipRevalidation = false;
            CapturedCount = 0;
            UncapturedCount = 0;
            ReasonCode = string.Empty;
        }
    }
}
