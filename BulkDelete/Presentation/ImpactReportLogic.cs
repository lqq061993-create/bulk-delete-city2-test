using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public static class ImpactReportLogic
    {
        public const int DefaultTopCount = 12;

        public static string BuildReport(IEnumerable<KeyValuePair<string, int>> prefabCounts, int topCount = DefaultTopCount)
        {
            if (prefabCounts == null)
            {
                return string.Empty;
            }

            var list = new List<KeyValuePair<string, int>>(prefabCounts);
            if (list.Count == 0)
            {
                return string.Empty;
            }

            list.Sort((a, b) =>
            {
                int cmp = b.Value.CompareTo(a.Value);
                if (cmp != 0) return cmp;
                return string.Compare(a.Key, b.Key, StringComparison.Ordinal);
            });

            var sb = new System.Text.StringBuilder();
            int top = System.Math.Min(topCount, list.Count);
            for (int i = 0; i < top; i++)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(list[i].Key).Append('|').Append(list[i].Value);
            }

            int remaining = list.Count - top;
            if (remaining > 0)
            {
                int remainingSum = 0;
                for (int i = top; i < list.Count; i++)
                {
                    remainingSum += list[i].Value;
                }
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("MORE|").Append(remainingSum);
            }

            return sb.ToString();
        }
    }
}
