using System;

namespace BulkDelete
{
    public sealed partial class BulkDeleteUISystem
    {
        private void OnSetAllFilters(bool enableAll)
        {
            Settings settings = Mod.Settings;
            if (settings == null) return;

            var preset = FilterPresetValues.CreateBuildingsOnly();
            preset.Trees = preset.Props = preset.Decals = true;
            preset.Moving = preset.Networks = preset.Areas = enableAll;
            ApplyGlobalFilters(settings, in preset);
        }

        private void OnClearAllFilters()
        {
            Settings settings = Mod.Settings;
            if (settings == null) return;

            var preset = settings.CaptureFilterPresetValues();
            preset.Buildings = preset.Residential = preset.Commercial = preset.Industrial = preset.Office = false;
            preset.Trees = preset.Props = preset.Decals = preset.Moving = preset.Networks = preset.Areas = false;
            ApplyGlobalFilters(settings, in preset);
        }

        private void ApplyGlobalFilters(Settings settings, in FilterPresetValues preset)
        {
            settings.ApplyFilterPresetValues(in preset);
            settings.ApplyAndSave();
            m_Tool?.OnFilterResetOrAllChanged();
            m_Dirty = true;
            SyncBindings();
        }

        private void OnApplyFilterPreset(string presetId)
        {
            if (m_Tool == null || !CanUseTool() || string.IsNullOrEmpty(presetId))
            {
                return;
            }

            if (m_Tool.ApplyFilterPreset(presetId))
            {
                m_Dirty = true;
                SyncBindings();
            }
        }

        private void OnSaveCustomPreset(int slot)
        {
            Settings s = Mod.Settings;
            if (s == null || !CanUseTool())
            {
                return;
            }

            if (s.SaveCustomFilterPreset(slot))
            {
                s.ApplyAndSave();
                m_Dirty = true;
                SyncBindings();
            }
        }

        private void OnClearCustomPreset(int slot)
        {
            Settings s = Mod.Settings;
            if (s == null || !CanUseTool())
            {
                return;
            }

            if (s.ClearCustomFilterPreset(slot))
            {
                s.ApplyAndSave();
                m_Dirty = true;
                SyncBindings();
            }
        }

        private void OnSoloFilter(string key)
        {
            Settings s = Mod.Settings;
            if (s == null || string.IsNullOrEmpty(key))
            {
                return;
            }

            s.DeleteResidential = false;
            s.DeleteCommercial = false;
            s.DeleteIndustrial = false;
            s.DeleteOffice = false;
            s.DeleteBuildings = false;
            s.DeleteTrees = false;
            s.DeleteProps = false;
            s.DeleteDecals = false;
            s.DeleteMoving = false;
            s.DeleteNetworks = false;
            s.DeleteAreas = false;

            switch (key)
            {
                case "residential": s.DeleteResidential = true; break;
                case "commercial": s.DeleteCommercial = true; break;
                case "industrial": s.DeleteIndustrial = true; break;
                case "office": s.DeleteOffice = true; break;
                case "buildings": s.DeleteBuildings = true; break;
                case "trees": s.DeleteTrees = true; break;
                case "props": s.DeleteProps = true; break;
                case "decals": s.DeleteDecals = true; break;
                case "moving": s.DeleteMoving = true; break;
                case "networks": s.DeleteNetworks = true; break;
                case "areas": s.DeleteAreas = true; break;
            }

            s.ApplyAndSave();
            if (m_Tool != null)
            {
                m_Tool.ReevaluatePending();
            }
            m_Dirty = true;
            SyncBindings();
        }

        private void SetInterfaceStyle(bool gameStyle, bool whiteGlass)
        {
            Settings settings = Mod.Settings;
            if (!CanUseTool() || settings == null ||
                (settings.UseGameStyleUi == gameStyle && settings.UseWhiteGlass == whiteGlass)) return;

            settings.UseGameStyleUi = gameStyle;
            settings.UseWhiteGlass = whiteGlass;
            settings.ApplyAndSave();
            m_GameStyleBinding.Update(gameStyle);
            m_WhiteGlassBinding.Update(whiteGlass);
        }

        private void OnSetOption(string key, bool value)
        {
            Settings s = Mod.Settings;
            if (s == null || string.IsNullOrEmpty(key))
            {
                return;
            }

            bool affectsSelection = true;
            switch (key)
            {
                case "buildings": s.DeleteBuildings = value; break;
                case "trees": s.DeleteTrees = value; break;
                case "props": s.DeleteProps = value; break;
                case "decals": s.DeleteDecals = value; break;
                case "moving": s.DeleteMoving = value; break;
                case "networks": s.DeleteNetworks = value; break;
                case "netRoads": s.DeleteNetRoads = value; break;
                case "netTracks": s.DeleteNetTracks = value; break;
                case "netPipelines": s.DeleteNetPipelines = value; break;
                case "netPowerLines": s.DeleteNetPowerLines = value; break;
                case "netOther": s.DeleteNetOther = value; break;
                case "areas": s.DeleteAreas = value; break;
                case "residential": s.DeleteResidential = value; break;
                case "commercial": s.DeleteCommercial = value; break;
                case "industrial": s.DeleteIndustrial = value; break;
                case "office": s.DeleteOffice = value; break;
                case "confirm":
                    s.ConfirmBeforeDelete = value;
                    affectsSelection = false;
                    break;
                case "skipReview":
                    s.SkipBatchRevalidation = value;
                    affectsSelection = false;
                    break;
                case "panelGlow":
                    s.EnablePanelGlow = value;
                    affectsSelection = false;
                    break;
                case "cameraAlign":
                    s.CameraAlignedMarquee = value;
                    affectsSelection = false;
                    break;
                case "protectOutside":
                    s.ProtectOutsideConnections = value;
                    break;
                default:
                    return;
            }

            s.ApplyAndSave();
            if (affectsSelection && m_Tool != null)
            {
                m_Tool.ReevaluatePending();
            }

            SyncBindings();
        }

        private string BuildCurrentColorPaletteJson()
        {
            ColorPaletteData palette = Mod.Settings != null
                ? Mod.Settings.BuildColorPalette()
                : ColorLibrary.CreateDefaultPalette();
            return ColorLibrary.ToJson(palette);
        }

        private void SyncColorPaletteBinding(bool force)
        {
            m_ColorPaletteDirty = false;
            if (m_ColorPaletteJsonBinding == null)
            {
                return;
            }

            int revision = Mod.Settings != null ? Mod.Settings.GetColorRevision() : int.MinValue;
            if (!force && revision == m_LastPushedColorRevision)
            {
                return;
            }

            m_LastPushedColorRevision = revision;
            m_ColorPaletteJsonBinding.Update(BuildCurrentColorPaletteJson());
        }

        private void FlushPendingColorSave()
        {
            Mod.ColorSaveCoordinator.Flush();
        }

        private void ScheduleColorSaveAndSync(Settings settings, bool saveImmediately = false)
        {
            if (settings == null)
            {
                return;
            }

            SyncColorPaletteBinding(force: true);
            settings.NotifyChanged();
            if (saveImmediately)
            {
                Mod.ColorSaveCoordinator.SaveNow(settings, s => s.ApplyAndSave());
            }
            else
            {
                Mod.ColorSaveCoordinator.Schedule(settings, s => s.ApplyAndSave(), 0.25f);
            }
        }

        private void OnSetColorModalOpen(bool open)
        {
            if (m_Tool == null)
            {
                return;
            }

            m_Tool.SetColorModalOpen(open && CanUseTool());
            SyncBindings();
        }

        private void OnSetColor(string key, string hex)
        {
            Settings s = Mod.Settings;
            if (s == null)
            {
                return;
            }

            if (s.SetColorByKey(key, hex))
            {
                ScheduleColorSaveAndSync(s);
            }
        }

        private void OnSetAlpha(string key, float value)
        {
            Settings s = Mod.Settings;
            if (s == null)
            {
                return;
            }

            if (s.SetAlphaByKey(key, value))
            {
                ScheduleColorSaveAndSync(s);
            }
        }

        private void OnResetColors()
        {
            Settings s = Mod.Settings;
            if (s == null)
            {
                return;
            }

            s.SetDefaultColors();
            ScheduleColorSaveAndSync(s, saveImmediately: true);
        }

        private void OnApplyColorPreset(string presetId)
        {
            Settings s = Mod.Settings;
            if (s == null)
            {
                return;
            }

            if (ColorLibrary.TryGetPreset(presetId, out ColorPaletteData preset))
            {
                s.ApplyColorPalette(preset);
                ScheduleColorSaveAndSync(s, saveImmediately: true);
            }
        }

        private static string ResolveActivePresetId(Settings settings, bool underground)
        {
            if (settings == null)
            {
                return string.Empty;
            }

            FilterPresetValues current = settings.CaptureFilterPresetValues();
            if (current.MatchesActiveMask(FilterPresetValues.CreateGreenery()))
            {
                return FilterPresetValues.PresetGreenery;
            }
            if (current.MatchesActiveMask(FilterPresetValues.CreateBuildingsOnly()))
            {
                return FilterPresetValues.PresetBuildings;
            }
            if (current.MatchesActiveMask(FilterPresetValues.CreateSurfacesOnly()))
            {
                return FilterPresetValues.PresetSurfaces;
            }
            if (underground && current.MatchesActiveMask(FilterPresetValues.CreateUndergroundUtilities()))
            {
                return FilterPresetValues.PresetUndergroundUtilities;
            }
            if (settings.TryGetCustomFilterPreset(1, out FilterPresetValues c1) && current.MatchesActiveMask(in c1))
            {
                return "custom1";
            }
            if (settings.TryGetCustomFilterPreset(2, out FilterPresetValues c2) && current.MatchesActiveMask(in c2))
            {
                return "custom2";
            }
            if (settings.TryGetCustomFilterPreset(3, out FilterPresetValues c3) && current.MatchesActiveMask(in c3))
            {
                return "custom3";
            }
            return string.Empty;
        }
    }
}
