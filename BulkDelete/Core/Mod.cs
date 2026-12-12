using System;
using System.Collections.Generic;
using System.IO;
using Colossal.IO.AssetDatabase;
using Colossal.Localization;
using Game;
using Game.Modding;
using Game.SceneFlow;

namespace BulkDelete
{
    public sealed class Mod : IMod
    {
        public const string ModName = "BulkDelete";
        public const string DisplayName = "一次删除多个资产（测试版）";
        public const string ModVersion = "0.1.1";
        public const string TargetGameMvid = Compatibility.VerifiedGameMvid;
        public const string TargetGameVersion = Compatibility.VerifiedGameVersion;

        public static string DetectedGameMvid => Compatibility.DetectedMvid;
        public static Settings Settings { get; private set; }
        public static bool RuntimeActive { get; private set; }
        public static bool IsPreviewOnly => Compatibility.IsPreviewOnly;
        public static bool CanSubmitDeletion => Compatibility.CanSubmitDeletion;

        internal static readonly DeferredSaveCoordinator ColorSaveCoordinator = new DeferredSaveCoordinator();

        private static readonly Dictionary<string, ModLocaleSource> s_LocaleSources =
            new Dictionary<string, ModLocaleSource>();
        private static LocalizationManager s_LocalizationManager;
        private static InterfaceLanguage s_AppliedLanguage;

        public void OnLoad(UpdateSystem updateSystem)
        {
            Compatibility.Initialize(TargetGameMvid, TargetGameVersion);
            bool uiAvailable = Compatibility.IsGroupAvailable(CompatibilityGroup.UIAccess);

            var defaults = new Settings(this);
            Settings = new Settings(this);
            if (uiAvailable)
                Settings.RegisterKeyBindings();

            string userDataPath = AssetDatabase.user.rootPath;
            bool alreadyConfigured = File.Exists(Path.Combine(userDataPath, ModName + ".coc"));
            AssetDatabase.global.LoadSettings(ModName, Settings, defaults);
            bool migrated = !alreadyConfigured &&
                LegacySettingsMigrator.TryMigrate(Path.Combine(userDataPath, "MarqueeDelete.coc"), Settings);
            Settings.SanitizeColors();
            if (migrated)
            {
                // Save this asset by its unique name. The game's base ApplyAndSave uses the CLR
                // type name, which other mods can also call Settings.
                foreach (SettingAsset asset in AssetDatabase.user.GetAssets<SettingAsset>())
                {
                    if (string.Equals(asset.name, ModName, StringComparison.Ordinal))
                    {
                        asset.Save();
                        break;
                    }
                }
            }

            if (uiAvailable)
            {
                RegisterLocalizations();
                Settings.RegisterInOptionsUI();
            }

            RuntimeActive = Compatibility.CanRun;
            if (RuntimeActive)
            {
                updateSystem.UpdateAt<BulkDeleteToolSystem>(SystemUpdatePhase.ToolUpdate);
                if (uiAvailable)
                    updateSystem.UpdateAt<BulkDeleteUISystem>(SystemUpdatePhase.UIUpdate);
            }
            else
            {
                BulkDeleteToolSystem.AppendStatusLine(Compatibility.BuildReport());
            }
        }

        public void OnDispose()
        {
            RuntimeActive = false;
            BulkDeleteToolSystem.ReleaseUndoBridge();
            ColorSaveCoordinator.Flush();

            if (Settings != null)
            {
                if (Compatibility.IsGroupAvailable(CompatibilityGroup.UIAccess))
                    Settings.UnregisterInOptionsUI();
                Settings = null;
            }

            if (s_LocalizationManager != null)
            {
                foreach (var source in s_LocaleSources)
                    s_LocalizationManager.RemoveSource(source.Key, source.Value);

                s_LocaleSources.Clear();
                s_LocalizationManager = null;
            }
        }

        private static void RegisterLocalizations()
        {
            LocalizationManager loc = GameManager.instance?.localizationManager;
            if (loc == null)
                return;

            s_LocalizationManager = loc;
            s_AppliedLanguage = Settings.Language;
            foreach (string locale in loc.GetSupportedLocales())
            {
                var source = new ModLocaleSource(Settings, locale);
                s_LocaleSources.Add(locale, source);
                loc.AddSource(locale, source);
            }
        }

        internal static void ApplyInterfaceLanguage(Settings settings)
        {
            if (settings != Settings || s_LocalizationManager == null || s_AppliedLanguage == settings.Language)
                return;

            s_AppliedLanguage = settings.Language;
            s_LocalizationManager.ReloadActiveLocale();
        }
    }
}
