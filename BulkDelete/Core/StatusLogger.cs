using System;
using System.Collections.Generic;
using UnityEngine;

namespace BulkDelete
{
    internal static class StatusLogger
    {
        private const long MaxStatusLogBytes = 512 * 1024;

        internal static void AppendStatusLine(string entry)
        {
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {entry}";

            // Primary path: %LOCALAPPDATA%Low/Colossal Order/Cities Skylines II/Logs/BulkDelete.status.log
            // Secondary fallback: Application.persistentDataPath/Logs/BulkDelete.status.log
            // Tertiary fallback: ./BulkDelete.status.log
            string[] candidatePaths = GetLogCandidatePaths();
            foreach (string path in candidatePaths)
            {
                if (string.IsNullOrEmpty(path)) continue;
                try
                {
                    string full = System.IO.Path.GetFullPath(path);
                    string dir = System.IO.Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
                    {
                        System.IO.Directory.CreateDirectory(dir);
                    }
                    if (System.IO.File.Exists(full))
                    {
                        var info = new System.IO.FileInfo(full);
                        if (info.Length >= MaxStatusLogBytes)
                        {
                            string backup = full + ".old";
                            if (System.IO.File.Exists(backup))
                            {
                                System.IO.File.Delete(backup);
                            }
                            System.IO.File.Move(full, backup);
                        }
                    }
                    System.IO.File.AppendAllText(full, line + Environment.NewLine);
                    // Fixed write to primary path, return immediately on success
                    return;
                }
                catch
                {
                    // Fall back to next candidate if writing to current path fails
                }
            }
        }

        private static string[] GetLogCandidatePaths()
        {
            var list = new List<string>(3);
            try
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(localAppData))
                {
                    list.Add(System.IO.Path.Combine(localAppData + "Low", "Colossal Order", "Cities Skylines II", "Logs", "BulkDelete.status.log"));
                }
            }
            catch {}
            try
            {
                if (!string.IsNullOrEmpty(Application.persistentDataPath))
                {
                    list.Add(System.IO.Path.Combine(Application.persistentDataPath, "Logs", "BulkDelete.status.log"));
                }
            }
            catch {}
            list.Add("BulkDelete.status.log");
            return list.ToArray();
        }
    }
}
