using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Game.Input;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BulkDelete
{
    internal static class LegacySettingsMigrator
    {
        // Read values by property name. The original settings type and input map are never loaded.
        private static readonly string[] s_AllowedProperties =
        {
            nameof(Settings.Enabled),
            nameof(Settings.Language),
            nameof(Settings.ConfirmBeforeDelete),
            nameof(Settings.SkipBatchRevalidation),
            nameof(Settings.LargeSelectionThreshold),
            nameof(Settings.CameraAlignedMarquee),
            nameof(Settings.PlaySounds),
            nameof(Settings.EnablePanelGlow),
            nameof(Settings.OverlayDetail),
            nameof(Settings.MaxPolygonVertices),
            nameof(Settings.MaxAssetOverlayBudget),
            nameof(Settings.DeletionBatchSize),
            nameof(Settings.DeletionBatchBudgetMs),
            nameof(Settings.DeleteBuildings),
            nameof(Settings.DeleteResidential),
            nameof(Settings.DeleteCommercial),
            nameof(Settings.DeleteIndustrial),
            nameof(Settings.DeleteOffice),
            nameof(Settings.DeleteTrees),
            nameof(Settings.DeleteProps),
            nameof(Settings.DeleteDecals),
            nameof(Settings.DeleteMoving),
            nameof(Settings.DeleteNetworks),
            nameof(Settings.DeleteNetRoads),
            nameof(Settings.DeleteNetTracks),
            nameof(Settings.DeleteNetPipelines),
            nameof(Settings.DeleteNetPowerLines),
            nameof(Settings.DeleteNetOther),
            nameof(Settings.DeleteAreas),
            nameof(Settings.ProtectOutsideConnections),
            nameof(Settings.ProtectUniqueBuildings),
            nameof(Settings.SelectionMode),
            nameof(Settings.CustomFilterPreset1),
            nameof(Settings.CustomFilterPreset2),
            nameof(Settings.CustomFilterPreset3),
            nameof(Settings.ColorMarqueeGroundBorder),
            nameof(Settings.ColorMarqueeGroundFill),
            nameof(Settings.ColorMarqueeUndergroundBorder),
            nameof(Settings.ColorMarqueeUndergroundFill),
            nameof(Settings.ColorBuildingResidential),
            nameof(Settings.ColorBuildingCommercial),
            nameof(Settings.ColorBuildingIndustrial),
            nameof(Settings.ColorBuildingOffice),
            nameof(Settings.ColorBuildingService),
            nameof(Settings.ColorWarningPulseStart),
            nameof(Settings.ColorWarningPulseEnd),
            nameof(Settings.ColorAssetNetwork),
            nameof(Settings.ColorAssetTree),
            nameof(Settings.ColorAssetProp),
            nameof(Settings.ColorAssetDecal),
            nameof(Settings.ColorAssetArea),
            nameof(Settings.ColorAssetMoving),
            nameof(Settings.ColorDarkOutline),
            nameof(Settings.AlphaMarqueeFill),
            nameof(Settings.AlphaBuildingFill),
            nameof(Settings.AlphaOutline),
            nameof(Settings.ToggleToolBinding),
            nameof(Settings.ConfirmDeleteBinding),
            nameof(Settings.SwitchModeBinding),
            nameof(Settings.CycleSelectionModeBinding),
            nameof(Settings.ToggleUndergroundBinding),
            nameof(Settings.ForceConfirmImportantBinding),
            nameof(Settings.ExcludeImportantBinding),
            nameof(Settings.ClearSelectionBinding),
            nameof(Settings.ToggleCameraAlignBinding),
            nameof(Settings.ToggleConfirmModeBinding),
            nameof(Settings.ToggleProtectOutsideBinding),
            nameof(Settings.PickSimilarBinding),
            nameof(Settings.RestoreSelectionHistoryBinding),
            nameof(Settings.SelectAllFiltersBinding),
            nameof(Settings.ResetDefaultFiltersBinding),
            nameof(Settings.ClearAllFiltersBinding),
            nameof(Settings.FilterBuildingsBinding),
            nameof(Settings.FilterResidentialBinding),
            nameof(Settings.FilterCommercialBinding),
            nameof(Settings.FilterIndustrialBinding),
            nameof(Settings.FilterOfficeBinding),
            nameof(Settings.FilterTreesBinding),
            nameof(Settings.FilterPropsBinding),
            nameof(Settings.FilterDecalsBinding),
            nameof(Settings.FilterMovingBinding),
            nameof(Settings.FilterNetworksBinding),
            nameof(Settings.FilterAreasBinding)
        };

        internal static bool TryMigrate(string legacyPath, Settings settings)
        {
            if (settings.MigratedFromMarqueeDelete || !File.Exists(legacyPath))
                return false;

            JObject legacy;
            try
            {
                using var file = File.OpenText(legacyPath);
                if (!string.Equals(file.ReadLine()?.Trim(), "MarqueeDelete", StringComparison.Ordinal))
                    return false;

                legacy = JObject.Parse(file.ReadToEnd());
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is JsonException)
            {
                return false;
            }

            bool hasKeyBindings = false;
            foreach (string name in s_AllowedProperties)
            {
                JToken field = legacy[name];
                if (field == null)
                    continue;

                PropertyInfo property = typeof(Settings).GetProperty(name);
                if (property.PropertyType == typeof(ProxyBinding))
                {
                    var current = (ProxyBinding)property.GetValue(settings);
                    if (TryReadKeyBinding(field, current, out var binding))
                    {
                        property.SetValue(settings, binding);
                        hasKeyBindings = true;
                    }
                }
                else if (TryReadScalar(field, property.PropertyType, out object value))
                {
                    property.SetValue(settings, value);
                }
            }

            if (hasKeyBindings)
                settings.ApplyMigratedKeyBindings();

            settings.MigratedFromMarqueeDelete = true;
            return true;
        }

        private static bool TryReadScalar(JToken field, Type targetType, out object value)
        {
            value = null;
            JTokenType kind = field.Type;
            if (kind == JTokenType.String && targetType == typeof(string))
                value = (string)field;
            else if (kind == JTokenType.Boolean && targetType == typeof(bool))
                value = (bool)field;
            else if (kind == JTokenType.Integer && targetType == typeof(int) &&
                int.TryParse(field.ToString(Formatting.None), NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer))
                value = integer;
            else if ((kind == JTokenType.Integer || kind == JTokenType.Float) && targetType == typeof(float) &&
                float.TryParse(field.ToString(Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture, out float number) &&
                !float.IsNaN(number) && !float.IsInfinity(number))
                value = number;
            else if (targetType.IsEnum)
            {
                if (kind == JTokenType.Integer &&
                    int.TryParse(field.ToString(Formatting.None), NumberStyles.Integer, CultureInfo.InvariantCulture, out int selected) &&
                    Enum.IsDefined(targetType, selected))
                    value = Enum.ToObject(targetType, selected);
                else if (kind == JTokenType.String && Enum.IsDefined(targetType, (string)field))
                    value = Enum.Parse(targetType, (string)field);
            }
            return value != null;
        }

        private static bool TryReadKeyBinding(JToken field, ProxyBinding current, out ProxyBinding result)
        {
            result = current;
            if (!(field is JObject bindingData))
                return false;

            JToken path = bindingData["m_Path"];
            JToken modifiers = bindingData["m_Modifiers"];
            if (path == null && modifiers == null)
                return false;

            // Transfer editable values onto the new map's action and component.
            var binding = current;
            if (path != null)
            {
                if (path.Type != JTokenType.String && path.Type != JTokenType.Null)
                    return false;
                binding.path = (string)path ?? string.Empty;
            }

            if (modifiers != null)
            {
                if (!(modifiers is JArray entries))
                    return false;

                var values = new List<ProxyModifier>();
                foreach (JToken entry in entries)
                {
                    if (!(entry is JObject modifier))
                        return false;
                    JToken modifierPath = modifier["m_Path"];
                    if (modifierPath != null && modifierPath.Type != JTokenType.String)
                        return false;

                    // Fields equal to defaults are omitted in a settings diff.
                    string control = (string)modifierPath;
                    if (control == null && current.modifiers != null && values.Count < current.modifiers.Count)
                        control = current.modifiers[values.Count].m_Path;
                    if (string.IsNullOrEmpty(control))
                        return false;

                    values.Add(new ProxyModifier
                    {
                        m_Component = current.component,
                        m_Name = InputManager.GetModifierName(current.component),
                        m_Path = control
                    });
                }
                binding.modifiers = values;
            }

            result = binding;
            return true;
        }
    }
}
