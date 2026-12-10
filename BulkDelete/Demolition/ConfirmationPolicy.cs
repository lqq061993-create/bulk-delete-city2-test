using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public static class ConfirmationPolicy
    {
        public static bool ShouldAutoDelete(int selectedCount, bool confirmBeforeDelete, int largeSelectionThreshold)
            => ShouldAutoDelete(selectedCount, 0, confirmBeforeDelete, largeSelectionThreshold);

        public static bool ShouldAutoDelete(
            int selectedCount,
            int importantBuildingCount,
            bool confirmBeforeDelete,
            int largeSelectionThreshold)
        {
            if (selectedCount <= 0 || importantBuildingCount > 0 || confirmBeforeDelete)
            {
                return false;
            }

            return true;
        }

        public static bool NeedsImportantConfirmation(int importantBuildingCount)
        {
            return importantBuildingCount > 0;
        }

        public static bool NeedsLargeSelectionWarning(int selectedCount, int largeSelectionThreshold)
        {
            return selectedCount > Math.Max(1, largeSelectionThreshold);
        }
    }
}
