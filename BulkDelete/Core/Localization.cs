using System;
using System.Collections.Generic;
using Colossal;
using Game.Modding;

namespace BulkDelete
{
    internal sealed class ModLocaleSource : IDictionarySource
    {
        private readonly Settings m_Settings;
        private readonly string m_Locale;
        private readonly LocaleEN m_English;
        private readonly LocaleZH m_Chinese;

        internal ModLocaleSource(Settings settings, string locale)
        {
            m_Settings = settings;
            m_Locale = locale;
            m_English = new LocaleEN(settings);
            m_Chinese = new LocaleZH(settings);
        }

        private bool IsChineseGameLocale => m_Locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        private bool UsesChinese =>
            m_Settings.Language == InterfaceLanguage.SimplifiedChinese ||
            (m_Settings.Language != InterfaceLanguage.English && IsChineseGameLocale);

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(
            IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            var entries = UsesChinese
                ? m_Chinese.ReadEntries(errors, indexCounts)
                : m_English.ReadEntries(errors, indexCounts);
            foreach (var entry in entries)
                yield return entry;

            // Keep language names in the game locale so they remain recognizable after a switch.
            yield return new KeyValuePair<string, string>(
                m_Settings.GetEnumValueLocaleID(InterfaceLanguage.FollowGame), IsChineseGameLocale ? "跟随游戏" : "Follow Game");
            yield return new KeyValuePair<string, string>(
                m_Settings.GetEnumValueLocaleID(InterfaceLanguage.SimplifiedChinese), IsChineseGameLocale ? "汉语" : "Chinese");
            yield return new KeyValuePair<string, string>(
                m_Settings.GetEnumValueLocaleID(InterfaceLanguage.English), IsChineseGameLocale ? "英语" : "English");
        }

        public void Unload() { }
    }
}
