using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace BulkDelete
{
    public enum CompatibilityTier
    {
        Unavailable = 0,
        PreviewOnly = 1,
        Verified = 2
    }

    public enum CompatibilityGroup
    {
        SearchAndPick,
        DeletionSubmit,
        UIAccess
    }

    public struct GroupCompatibilityResult
    {
        public CompatibilityGroup Group;
        public CompatibilityTier Tier;
        public string GroupName;
        public string Description;
        public string StatusMessage;
        public List<string> MissingMembers;

        public bool IsAvailable => Tier != CompatibilityTier.Unavailable;
        public bool CanWrite => Tier == CompatibilityTier.Verified;
    }

    public static class Compatibility
    {
        public const string VerifiedGameVersion = "1.7.0f1";
        public const string VerifiedGameMvid = "A60B64069C4247A2B6FEFC4CB2D36E3D";

        private static readonly GroupCompatibilityResult[] s_Groups = new GroupCompatibilityResult[3];

        public static bool IsInitialized { get; private set; }
        public static string DetectedMvid { get; private set; } = string.Empty;
        public static string TargetMvid { get; private set; } = VerifiedGameMvid;
        public static bool CanRun => IsGroupAvailable(CompatibilityGroup.SearchAndPick);
        public static bool CanSubmitDeletion => GetTier(CompatibilityGroup.DeletionSubmit) == CompatibilityTier.Verified;
        public static bool IsPreviewOnly => GetTier(CompatibilityGroup.DeletionSubmit) == CompatibilityTier.PreviewOnly;

        public static CompatibilityTier GetTier(CompatibilityGroup group) => GetGroupResult(group).Tier;

        public static bool IsGroupAvailable(CompatibilityGroup group) => GetGroupResult(group).IsAvailable;

        public static GroupCompatibilityResult GetGroupResult(CompatibilityGroup group)
        {
            int index = (int)group;
            return index >= 0 && index < s_Groups.Length ? s_Groups[index] : default;
        }

        public static void Initialize(string verifiedMvid = VerifiedGameMvid, string verifiedVersion = VerifiedGameVersion)
        {
            if (IsInitialized)
                return;

            TargetMvid = string.IsNullOrEmpty(verifiedMvid) ? VerifiedGameMvid : verifiedMvid;
            Assembly[] loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies();
            DetectedMvid = DetectGameMvid(loadedAssemblies);
            bool matched = string.Equals(DetectedMvid, VerifiedGameMvid, StringComparison.OrdinalIgnoreCase) &&
                           string.Equals(DetectedMvid, TargetMvid, StringComparison.OrdinalIgnoreCase) &&
                           string.Equals(verifiedVersion, VerifiedGameVersion, StringComparison.Ordinal);

            s_Groups[(int)CompatibilityGroup.SearchAndPick] = CheckSearchAndPick(matched, loadedAssemblies);
            s_Groups[(int)CompatibilityGroup.DeletionSubmit] = CheckDeletionSubmit(matched, loadedAssemblies);
            s_Groups[(int)CompatibilityGroup.UIAccess] = CheckUIAccess(matched, loadedAssemblies);
            IsInitialized = true;
        }

        private static string DetectGameMvid(Assembly[] loadedAssemblies)
        {
            foreach (Assembly assembly in loadedAssemblies)
            {
                if (string.Equals(assembly.GetName().Name, "Game", StringComparison.OrdinalIgnoreCase))
                    return assembly.ManifestModule.ModuleVersionId.ToString("N").ToUpperInvariant();
            }
            return string.Empty;
        }

        private static GroupCompatibilityResult CheckSearchAndPick(bool matched, Assembly[] loadedAssemblies)
        {
            var missing = new List<string>();
            CheckType("Game.Simulation.TerrainSystem", missing, loadedAssemblies);
            CheckType("Game.Common.RaycastInput", missing, loadedAssemblies);
            CheckType("Game.Common.RaycastResult", missing, loadedAssemblies);
            CheckType("Game.Net.SearchSystem", missing, loadedAssemblies);
            CheckType("Game.Objects.Transform", missing, loadedAssemblies);
            CheckType("Game.Net.Edge", missing, loadedAssemblies);
            CheckType("Game.Net.Node", missing, loadedAssemblies);
            CheckType("Game.Buildings.Building", missing, loadedAssemblies);
            CheckType("Game.Common.Owner", missing, loadedAssemblies);
            CheckType("Game.Objects.Attached", missing, loadedAssemblies);
            CheckType("Game.Areas.OverlayDistrict", missing, loadedAssemblies);
            CheckType("Game.Prefabs.FenceData", missing, loadedAssemblies);

            return Result(CompatibilityGroup.SearchAndPick, "搜索和拾取",
                "射线拾取、地面高度、空间索引、实体身份", matched, missing);
        }

        private static GroupCompatibilityResult CheckDeletionSubmit(bool matched, Assembly[] loadedAssemblies)
        {
            var missing = new List<string>();
            CheckType("Game.Common.Deleted", missing, loadedAssemblies);
            CheckType("Game.Buildings.Signature", missing, loadedAssemblies);
            CheckType("Game.Objects.UniqueObject", missing, loadedAssemblies);
            CheckType("Game.Objects.UnderConstruction", missing, loadedAssemblies);

            return Result(CompatibilityGroup.DeletionSubmit, "拆除提交",
                "提交阶段、拆除标记、受保护对象", matched, missing);
        }

        private static GroupCompatibilityResult CheckUIAccess(bool matched, Assembly[] loadedAssemblies)
        {
            var missing = new List<string>();
            CheckType("Colossal.Localization.LocalizationManager", missing, loadedAssemblies);
            CheckType("Colossal.UI.Binding.ValueBinding`1", missing, loadedAssemblies);
            CheckType("Colossal.UI.Binding.TriggerBinding", missing, loadedAssemblies);
            CheckType("Game.Input.ProxyAction", missing, loadedAssemblies);

            return Result(CompatibilityGroup.UIAccess, "界面接入",
                "工具栏挂载、界面绑定、快捷键、本地化", matched, missing);
        }

        private static GroupCompatibilityResult Result(CompatibilityGroup group, string name, string description,
            bool matched, List<string> missing)
        {
            CompatibilityTier tier;
            string status;
            if (missing.Count > 0)
            {
                tier = CompatibilityTier.Unavailable;
                status = "缺少所需游戏类型";
            }
            else if (matched)
            {
                tier = CompatibilityTier.Verified;
                status = "已匹配验证过的游戏构建";
            }
            else
            {
                tier = CompatibilityTier.PreviewOnly;
                status = "游戏构建尚待验证，仅供预览";
            }

            return new GroupCompatibilityResult
            {
                Group = group,
                Tier = tier,
                GroupName = name,
                Description = description,
                StatusMessage = status,
                MissingMembers = missing
            };
        }

        private static void CheckType(string fullName, List<string> missing, Assembly[] loadedAssemblies)
        {
            try
            {
                if (Type.GetType(fullName, false) != null)
                    return;

                foreach (Assembly assembly in loadedAssemblies)
                {
                    if (assembly.GetType(fullName, false) != null)
                        return;
                }

                missing.Add(fullName);
            }
            catch (Exception ex)
            {
                missing.Add(fullName + " (" + ex.Message + ")");
            }
        }

        public static string BuildReport()
        {
            var report = new StringBuilder();
            report.AppendLine("BulkDelete compatibility");
            report.AppendLine("Target Game MVID: " + TargetMvid);
            report.AppendLine("Detected Game MVID: " + (DetectedMvid.Length == 0 ? "UNKNOWN" : DetectedMvid));
            report.AppendFormat("Can Run: {0}, Can Submit: {1}\n", CanRun, CanSubmitDeletion);
            foreach (GroupCompatibilityResult group in s_Groups)
            {
                report.AppendFormat("[{0}] {1}: {2}\n", group.Group, group.Tier, group.StatusMessage);
                if (group.MissingMembers != null)
                {
                    foreach (string member in group.MissingMembers)
                        report.AppendLine("  Missing: " + member);
                }
            }

            return report.ToString();
        }
    }
}
