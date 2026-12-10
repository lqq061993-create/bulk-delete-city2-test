using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Collections;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Audio;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Game.UI;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BulkDelete
{
    public sealed partial class BulkDeleteToolSystem
    {
        private string BuildImpactReportRaw(SelectionResult res)
        {
            if (res == null || res.Items.Count == 0)
            {
                return string.Empty;
            }

            var prefabCounts = new Dictionary<string, int>(64);
            foreach (var item in res.Items)
            {
                string name = null;
                if (item.Prefab != Entity.Null && EntityManager.Exists(item.Prefab) && m_PrefabSystem != null)
                {
                    name = m_PrefabSystem.GetPrefabName(item.Prefab);
                }
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = item.Category.ToString();
                }
                name = name.Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
                if (prefabCounts.TryGetValue(name, out int cur))
                {
                    prefabCounts[name] = cur + 1;
                }
                else
                {
                    prefabCounts[name] = 1;
                }
            }

            return ImpactReportLogic.BuildReport(prefabCounts, ImpactReportLogic.DefaultTopCount);
        }

        public string ImpactReportRaw
        {
            get
            {
                if (m_PendingResult == null || m_PendingResult.Items.Count == 0)
                {
                    return string.Empty;
                }

                if (m_CachedImpactRevision == m_Revisions.Pending && m_CachedImpactReport != null)
                {
                    return m_CachedImpactReport;
                }

                m_CachedImpactReport = BuildImpactReportRaw(m_PendingResult);
                m_CachedImpactRevision = m_Revisions.Pending;
                return m_CachedImpactReport;
            }
        }
    }
}
