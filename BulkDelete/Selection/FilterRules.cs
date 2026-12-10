using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public enum SelectionCategory
    {
        None = 0,
        Building = 1,
        Tree = 2,
        Prop = 3,
        Decal = 4,
        Moving = 5,
        Network = 6,
        Area = 7,
    }

    public enum BuildingZoneType : byte
    {
        None = 0,
        Residential = 1,
        Commercial = 2,
        Industrial = 3,
        Office = 4,
        Other = 5,
    }

    [Flags]
    public enum ImportantBuildingKind : byte
    {
        None = 0,
        Service = 1 << 0,
        Unique = 1 << 1,
        Signature = 1 << 2,
    }

    public enum NetworkSubKind : byte
    {
        None = 0,
        Road = 1,
        Track = 2,
        Pipeline = 3,
        PowerLine = 4,
        Other = 5,
    }

    [Flags]
    public enum SelectionFilterMask
    {
        None = 0,
        Buildings = 1 << 0,
        Trees = 1 << 1,
        Props = 1 << 2,
        Decals = 1 << 3,
        Moving = 1 << 4,
        Networks = 1 << 5,
        Areas = 1 << 6,
        Residential = 1 << 7,
        Commercial = 1 << 8,
        Industrial = 1 << 9,
        Office = 1 << 10,
        NetworkRoads = 1 << 11,
        NetworkTracks = 1 << 12,
        NetworkPipelines = 1 << 13,
        NetworkPowerLines = 1 << 14,
        NetworkSubfiltersSpecified = 1 << 15,
        NetworkOther = 1 << 16,
        AllNetworkSubtypes = NetworkRoads | NetworkTracks | NetworkPipelines | NetworkPowerLines | NetworkOther,
        AllZones = Residential | Commercial | Industrial | Office,
        DefaultStatic = Buildings | AllZones | Trees | Props | Decals,
        All = Buildings | AllZones | Trees | Props | Decals | Moving | Networks | Areas,
    }

    public enum FilterSkipReason
    {
        Accepted = 0,
        InvalidOrInactive = 1,
        HasOwnerChild = 2,
        AttachedChild = 3,
        ProtectedOutsideConnection = 4,
        ProtectedUnique = 5,
        UnsafeAreaType = 6,
        FilteredOutByCategory = 7,
        UnknownCategory = 8,
        WrongElevationLayer = 9,
    }

    public struct SafetyOptions
    {
        public bool ProtectOutsideConnections;
        public bool ProtectUniqueBuildings;

        public static SafetyOptions Default => new SafetyOptions
        {
            ProtectOutsideConnections = true,
            ProtectUniqueBuildings = false,
        };
    }

    public struct EntityFlagsSnapshot
    {
        public bool IsNull;
        public bool IsDeleted;
        public bool IsHidden;
        public bool IsTemp;
        public bool IsOverridden;
        public bool IsTerrain;
        public bool IsPlaceholder;
        public bool IsMarker;

        public bool HasOwner;
        public bool HasAttachedParent;

        public bool IsMapTile;
        public bool IsDistrict;
        public bool IsOverlayDistrict;
        public bool IsFence;

        public bool IsOutsideConnection;
        public bool IsUniqueObject;

        public bool IsBuilding;
        public bool IsMoving;
        public bool IsPlant;
        public bool IsPillar;
        public bool IsObjectGeometry;
        public bool HasObjectSurface;
        public bool HasNetObject;
        public bool IsNetwork;
        public bool IsSafeArea;
        public bool IsUnderground;

        public BuildingZoneType ZoneType;
        public ImportantBuildingKind ImportantKind;
        public NetworkSubKind NetworkKind;
        public float FootprintWidth;
        public float FootprintDepth;
    }

    public struct SelectionBreakdown
    {
        public int Buildings;
        public int Trees;
        public int Props;
        public int Decals;
        public int Moving;
        public int Networks;
        public int Areas;

        public int Residential;
        public int Commercial;
        public int Industrial;
        public int Office;
        public int OtherBuildings;
        public int ImportantBuildings;
        public int ServiceBuildings;
        public int UniqueBuildings;
        public int SignatureBuildings;

        public int Total => Buildings + Trees + Props + Decals + Moving + Networks + Areas;

        public void Add(SelectionCategory category) => Add(category, BuildingZoneType.None, ImportantBuildingKind.None);

        public void Add(SelectionCategory category, BuildingZoneType zoneType, ImportantBuildingKind importantKind)
        {
            switch (category)
            {
                case SelectionCategory.Building:
                    Buildings++;
                    switch (zoneType)
                    {
                        case BuildingZoneType.Residential: Residential++; break;
                        case BuildingZoneType.Commercial: Commercial++; break;
                        case BuildingZoneType.Industrial: Industrial++; break;
                        case BuildingZoneType.Office: Office++; break;
                        default: OtherBuildings++; break;
                    }
                    AddImportant(importantKind);
                    break;
                case SelectionCategory.Tree: Trees++; break;
                case SelectionCategory.Prop: Props++; break;
                case SelectionCategory.Decal: Decals++; break;
                case SelectionCategory.Moving: Moving++; break;
                case SelectionCategory.Network: Networks++; break;
                case SelectionCategory.Area: Areas++; break;
            }
        }

        public void AddImportant(ImportantBuildingKind kind)
        {
            if (kind == ImportantBuildingKind.None) return;
            ImportantBuildings++;
            if ((kind & ImportantBuildingKind.Service) != 0) ServiceBuildings++;
            if ((kind & ImportantBuildingKind.Unique) != 0) UniqueBuildings++;
            if ((kind & ImportantBuildingKind.Signature) != 0) SignatureBuildings++;
        }
    }

    public static class SelectionClassifier
    {
        public static bool IsMaskEnabledForCategory(SelectionFilterMask mask, SelectionCategory category)
        {
            return category switch
            {
                SelectionCategory.Building => (mask & SelectionFilterMask.Buildings) != 0,
                SelectionCategory.Tree => (mask & SelectionFilterMask.Trees) != 0,
                SelectionCategory.Prop => (mask & SelectionFilterMask.Props) != 0,
                SelectionCategory.Decal => (mask & SelectionFilterMask.Decals) != 0,
                SelectionCategory.Moving => (mask & SelectionFilterMask.Moving) != 0,
                SelectionCategory.Network => (mask & SelectionFilterMask.Networks) != 0,
                SelectionCategory.Area => (mask & SelectionFilterMask.Areas) != 0,
                _ => false,
            };
        }

        public static bool ShouldAllowOwnedSafeArea(SelectionFilterMask mask)
        {
            return (mask & SelectionFilterMask.Areas) != 0 &&
                   (mask & (SelectionFilterMask.Buildings | SelectionFilterMask.AllZones)) == 0;
        }

        public static NetworkSubKind ClassifyNetworkByPrefabFlags(
            bool hasRoadOrPathwayData,
            bool hasTrackData,
            bool hasPipelineData,
            bool hasPowerLineData)
        {
            if (hasRoadOrPathwayData)
            {
                return NetworkSubKind.Road;
            }
            if (hasTrackData)
            {
                return NetworkSubKind.Track;
            }
            if (hasPipelineData)
            {
                return NetworkSubKind.Pipeline;
            }
            if (hasPowerLineData)
            {
                return NetworkSubKind.PowerLine;
            }
            return NetworkSubKind.Other;
        }

        public static bool IsNetworkMaskEnabled(SelectionFilterMask mask, NetworkSubKind networkKind)
        {
            if ((mask & SelectionFilterMask.Networks) == 0)
            {
                return false;
            }

            if ((mask & SelectionFilterMask.NetworkSubfiltersSpecified) == 0)
            {
                return true;
            }

            switch (networkKind)
            {
                case NetworkSubKind.Road:
                    return (mask & SelectionFilterMask.NetworkRoads) != 0;
                case NetworkSubKind.Track:
                    return (mask & SelectionFilterMask.NetworkTracks) != 0;
                case NetworkSubKind.Pipeline:
                    return (mask & SelectionFilterMask.NetworkPipelines) != 0;
                case NetworkSubKind.PowerLine:
                    return (mask & SelectionFilterMask.NetworkPowerLines) != 0;
                default:
                    return (mask & SelectionFilterMask.NetworkOther) != 0;
            }
        }

        public static bool IsBuildingZoneEnabled(SelectionFilterMask mask, BuildingZoneType zoneType)
        {
            return zoneType switch
            {
                BuildingZoneType.Residential => (mask & SelectionFilterMask.Residential) != 0,
                BuildingZoneType.Commercial => (mask & SelectionFilterMask.Commercial) != 0,
                BuildingZoneType.Industrial => (mask & SelectionFilterMask.Industrial) != 0,
                BuildingZoneType.Office => (mask & SelectionFilterMask.Office) != 0,
                _ => (mask & SelectionFilterMask.Buildings) != 0,
            };
        }

        public static FilterSkipReason Evaluate(
            in EntityFlagsSnapshot s,
            SelectionFilterMask mask,
            in SafetyOptions safety,
            out SelectionCategory category)
        {
            return Evaluate(in s, mask, in safety, false, out category);
        }

        public static FilterSkipReason Evaluate(
            in EntityFlagsSnapshot s,
            SelectionFilterMask mask,
            in SafetyOptions safety,
            bool undergroundView,
            out SelectionCategory category)
        {
            category = SelectionCategory.None;

            if (s.IsNull || s.IsDeleted || s.IsHidden || s.IsTemp || s.IsOverridden ||
                s.IsTerrain || s.IsPlaceholder || s.IsMarker)
            {
                return FilterSkipReason.InvalidOrInactive;
            }

            if (s.IsMapTile || s.IsDistrict || s.IsOverlayDistrict)
            {
                return FilterSkipReason.UnsafeAreaType;
            }

            if (safety.ProtectOutsideConnections && s.IsOutsideConnection)
            {
                return FilterSkipReason.ProtectedOutsideConnection;
            }

            if (undergroundView != s.IsUnderground)
            {
                return FilterSkipReason.WrongElevationLayer;
            }

            // Vehicles & creatures almost always have Owner (depot, citizen household, public line).
            // Allow moving entities to be selected even when owned, while skipping static/net/area sub-elements.
            if (s.IsMoving)
            {
                category = SelectionCategory.Moving;
                return IsMaskEnabledForCategory(mask, category)
                    ? FilterSkipReason.Accepted
                    : FilterSkipReason.FilteredOutByCategory;
            }

            if (s.IsSafeArea && s.HasOwner && ShouldAllowOwnedSafeArea(mask))
            {
                category = SelectionCategory.Area;
                return FilterSkipReason.Accepted;
            }

            if (s.HasOwner)
            {
                return FilterSkipReason.HasOwnerChild;
            }

            if (s.HasAttachedParent && !s.IsBuilding && !s.IsFence)
            {
                return FilterSkipReason.AttachedChild;
            }

            if (s.IsBuilding)
            {
                if (safety.ProtectUniqueBuildings &&
                    (s.IsUniqueObject || (s.ImportantKind & (ImportantBuildingKind.Unique | ImportantBuildingKind.Signature)) != 0))
                {
                    return FilterSkipReason.ProtectedUnique;
                }

                category = SelectionCategory.Building;
                return IsBuildingZoneEnabled(mask, s.ZoneType)
                    ? FilterSkipReason.Accepted
                    : FilterSkipReason.FilteredOutByCategory;
            }

            if (s.IsNetwork)
            {
                category = SelectionCategory.Network;
                return IsNetworkMaskEnabled(mask, s.NetworkKind)
                    ? FilterSkipReason.Accepted
                    : FilterSkipReason.FilteredOutByCategory;
            }

            if (s.IsSafeArea)
            {
                category = SelectionCategory.Area;
                return IsMaskEnabledForCategory(mask, category)
                    ? FilterSkipReason.Accepted
                    : FilterSkipReason.FilteredOutByCategory;
            }

            if (s.IsPlant && !s.IsPillar)
            {
                category = ClassifyNonBuildingObject(isPlant: true, isPillar: false, s.HasObjectSurface, s.HasNetObject);
                return IsMaskEnabledForCategory(mask, category)
                    ? FilterSkipReason.Accepted
                    : FilterSkipReason.FilteredOutByCategory;
            }

            if (s.IsObjectGeometry)
            {
                if (safety.ProtectUniqueBuildings && s.IsUniqueObject)
                {
                    return FilterSkipReason.ProtectedUnique;
                }

                category = ClassifyNonBuildingObject(isPlant: false, s.IsPillar, s.HasObjectSurface, s.HasNetObject);

                return IsMaskEnabledForCategory(mask, category)
                    ? FilterSkipReason.Accepted
                    : FilterSkipReason.FilteredOutByCategory;
            }

            return FilterSkipReason.UnknownCategory;
        }

        public static SelectionCategory ClassifyNonBuildingObject(
            bool isPlant,
            bool isPillar,
            bool hasObjectSurface,
            bool hasNetObject)
        {
            if (isPlant && !isPillar)
            {
                return SelectionCategory.Tree;
            }

            return (hasObjectSurface || isPillar || hasNetObject)
                ? SelectionCategory.Prop
                : SelectionCategory.Decal;
        }
    }

    public struct FilterPresetValues : IEquatable<FilterPresetValues>
    {
        public bool Buildings;
        public bool Residential;
        public bool Commercial;
        public bool Industrial;
        public bool Office;
        public bool Trees;
        public bool Props;
        public bool Decals;
        public bool Moving;
        public bool Networks;
        public bool Areas;
        public bool NetRoads;
        public bool NetTracks;
        public bool NetPipelines;
        public bool NetPowerLines;
        public bool NetOther;

        public const string PresetGreenery = "greenery";
        public const string PresetBuildings = "buildings";
        public const string PresetSurfaces = "surfaces";
        public const string PresetUndergroundUtilities = "underground_utilities";

        public static FilterPresetValues CreateGreenery() => new FilterPresetValues
        {
            Trees = true,
            NetRoads = true,
            NetTracks = true,
            NetPipelines = true,
            NetPowerLines = true,
            NetOther = true,
        };

        public static FilterPresetValues CreateBuildingsOnly() => new FilterPresetValues
        {
            Buildings = true,
            Residential = true,
            Commercial = true,
            Industrial = true,
            Office = true,
            NetRoads = true,
            NetTracks = true,
            NetPipelines = true,
            NetPowerLines = true,
            NetOther = true,
        };

        public static FilterPresetValues CreateSurfacesOnly() => new FilterPresetValues
        {
            Areas = true,
            NetRoads = true,
            NetTracks = true,
            NetPipelines = true,
            NetPowerLines = true,
            NetOther = true,
        };

        public static FilterPresetValues CreateUndergroundUtilities() => new FilterPresetValues
        {
            Networks = true,
            NetRoads = false,
            NetTracks = false,
            NetPipelines = true,
            NetPowerLines = true,
            NetOther = false,
        };

        public static bool TryGetBuiltIn(string presetId, out FilterPresetValues values, out bool prefersUnderground)
        {
            prefersUnderground = false;
            switch (presetId)
            {
                case PresetGreenery:
                    values = CreateGreenery();
                    return true;
                case PresetBuildings:
                    values = CreateBuildingsOnly();
                    return true;
                case PresetSurfaces:
                    values = CreateSurfacesOnly();
                    return true;
                case PresetUndergroundUtilities:
                    values = CreateUndergroundUtilities();
                    prefersUnderground = true;
                    return true;
                default:
                    values = default(FilterPresetValues);
                    return false;
            }
        }

        public SelectionFilterMask BuildFilterMask()
        {
            SelectionFilterMask mask = SelectionFilterMask.None;
            if (Buildings) mask |= SelectionFilterMask.Buildings;
            if (Residential) mask |= SelectionFilterMask.Residential;
            if (Commercial) mask |= SelectionFilterMask.Commercial;
            if (Industrial) mask |= SelectionFilterMask.Industrial;
            if (Office) mask |= SelectionFilterMask.Office;
            if (Trees) mask |= SelectionFilterMask.Trees;
            if (Props) mask |= SelectionFilterMask.Props;
            if (Decals) mask |= SelectionFilterMask.Decals;
            if (Moving) mask |= SelectionFilterMask.Moving;
            if (Networks)
            {
                mask |= SelectionFilterMask.Networks | SelectionFilterMask.NetworkSubfiltersSpecified;
                if (NetRoads) mask |= SelectionFilterMask.NetworkRoads;
                if (NetTracks) mask |= SelectionFilterMask.NetworkTracks;
                if (NetPipelines) mask |= SelectionFilterMask.NetworkPipelines;
                if (NetPowerLines) mask |= SelectionFilterMask.NetworkPowerLines;
                if (NetOther) mask |= SelectionFilterMask.NetworkOther;
            }
            if (Areas) mask |= SelectionFilterMask.Areas;
            return mask;
        }

        public bool MatchesActiveMask(in FilterPresetValues other)
        {
            return BuildFilterMask() == other.BuildFilterMask();
        }

        public string Serialize()
        {
            int bits = 0;
            if (Buildings) bits |= 1 << 0;
            if (Residential) bits |= 1 << 1;
            if (Commercial) bits |= 1 << 2;
            if (Industrial) bits |= 1 << 3;
            if (Office) bits |= 1 << 4;
            if (Trees) bits |= 1 << 5;
            if (Props) bits |= 1 << 6;
            if (Decals) bits |= 1 << 7;
            if (Moving) bits |= 1 << 8;
            if (Networks) bits |= 1 << 9;
            if (Areas) bits |= 1 << 10;
            if (NetRoads) bits |= 1 << 11;
            if (NetTracks) bits |= 1 << 12;
            if (NetPipelines) bits |= 1 << 13;
            if (NetPowerLines) bits |= 1 << 14;
            if (NetOther) bits |= 1 << 15;
            return "v2:" + bits.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public static bool TryDeserialize(string raw, out FilterPresetValues values)
        {
            values = default(FilterPresetValues);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string trimmed = raw.Trim();
            bool isV1 = trimmed.StartsWith("v1:", StringComparison.Ordinal);
            bool isV2 = trimmed.StartsWith("v2:", StringComparison.Ordinal);
            if (!isV1 && !isV2)
            {
                return false;
            }

            if (!int.TryParse(
                    trimmed.Substring(3),
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out int bits) || bits < 0)
            {
                return false;
            }

            values = new FilterPresetValues
            {
                Buildings = (bits & (1 << 0)) != 0,
                Residential = (bits & (1 << 1)) != 0,
                Commercial = (bits & (1 << 2)) != 0,
                Industrial = (bits & (1 << 3)) != 0,
                Office = (bits & (1 << 4)) != 0,
                Trees = (bits & (1 << 5)) != 0,
                Props = (bits & (1 << 6)) != 0,
                Decals = (bits & (1 << 7)) != 0,
                Moving = (bits & (1 << 8)) != 0,
                Networks = (bits & (1 << 9)) != 0,
                Areas = (bits & (1 << 10)) != 0,
                NetRoads = (bits & (1 << 11)) != 0,
                NetTracks = (bits & (1 << 12)) != 0,
                NetPipelines = (bits & (1 << 13)) != 0,
                NetPowerLines = (bits & (1 << 14)) != 0,
                // v1 archives predated NetworkOther; default to true so saved presets stay reachable for Other networks.
                NetOther = isV1 || (bits & (1 << 15)) != 0,
            };
            return true;
        }

        public bool Equals(FilterPresetValues other)
        {
            return Buildings == other.Buildings &&
                   Residential == other.Residential &&
                   Commercial == other.Commercial &&
                   Industrial == other.Industrial &&
                   Office == other.Office &&
                   Trees == other.Trees &&
                   Props == other.Props &&
                   Decals == other.Decals &&
                   Moving == other.Moving &&
                   Networks == other.Networks &&
                   Areas == other.Areas &&
                   NetRoads == other.NetRoads &&
                   NetTracks == other.NetTracks &&
                   NetPipelines == other.NetPipelines &&
                   NetPowerLines == other.NetPowerLines &&
                   NetOther == other.NetOther;
        }

        public override bool Equals(object obj) => obj is FilterPresetValues other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = Buildings ? 1 : 0;
                h = (h * 31) ^ (Residential ? 1 : 0);
                h = (h * 31) ^ (Commercial ? 1 : 0);
                h = (h * 31) ^ (Industrial ? 1 : 0);
                h = (h * 31) ^ (Office ? 1 : 0);
                h = (h * 31) ^ (Trees ? 1 : 0);
                h = (h * 31) ^ (Props ? 1 : 0);
                h = (h * 31) ^ (Decals ? 1 : 0);
                h = (h * 31) ^ (Moving ? 1 : 0);
                h = (h * 31) ^ (Networks ? 1 : 0);
                h = (h * 31) ^ (Areas ? 1 : 0);
                h = (h * 31) ^ (NetRoads ? 1 : 0);
                h = (h * 31) ^ (NetTracks ? 1 : 0);
                h = (h * 31) ^ (NetPipelines ? 1 : 0);
                h = (h * 31) ^ (NetPowerLines ? 1 : 0);
                h = (h * 31) ^ (NetOther ? 1 : 0);
                return h;
            }
        }
    }

    /// <summary>
    /// Tracks whether a filter preset switched the tool to underground view so switching away
    /// from that preset restores the previous view ONLY if the user has not manually changed it.
    /// </summary>
    public sealed class PresetViewLinkTracker
    {
        private bool m_ChangedByPreset;
        private bool m_PreviousUnderground;

        public bool HasPresetViewChange => m_ChangedByPreset;
        public bool PreviousUnderground => m_PreviousUnderground;

        public void Reset()
        {
            m_ChangedByPreset = false;
            m_PreviousUnderground = false;
        }

        public void OnUserManualViewToggle()
        {
            m_ChangedByPreset = false;
        }

        public bool ResolveViewForPreset(bool prefersUnderground, bool currentUnderground)
        {
            if (prefersUnderground)
            {
                if (!currentUnderground)
                {
                    if (!m_ChangedByPreset)
                    {
                        m_PreviousUnderground = currentUnderground;
                    }
                    m_ChangedByPreset = true;
                    return true;
                }
                return currentUnderground;
            }

            if (m_ChangedByPreset)
            {
                bool restore = m_PreviousUnderground;
                m_ChangedByPreset = false;
                return restore;
            }

            return currentUnderground;
        }
    }

    public enum MatchSimilarOutcome : byte
    {
        None = 0,
        Matched = 1,
        NoTarget = 2,
        NoPrefab = 3,
        NoMatchesInSelection = 4,
        InvalidSelection = 5,
    }

    public struct SimilarKeyCandidate
    {
        public int PrefabId;
        public SelectionCategory Category;
    }

    public static class SelectionMatchLogic
    {
        public static List<int> FilterIndicesBySimilarKey(
            IReadOnlyList<SimilarKeyCandidate> candidates,
            int targetPrefabId,
            SelectionCategory targetCategory,
            out MatchSimilarOutcome outcome)
        {
            var matched = new List<int>();
            if (candidates == null || candidates.Count == 0)
            {
                outcome = MatchSimilarOutcome.InvalidSelection;
                return matched;
            }

            if (targetPrefabId < 0 || targetCategory == SelectionCategory.None)
            {
                outcome = MatchSimilarOutcome.NoPrefab;
                return matched;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                SimilarKeyCandidate c = candidates[i];
                if (c.PrefabId == targetPrefabId && c.Category == targetCategory)
                {
                    matched.Add(i);
                }
            }

            outcome = matched.Count > 0 ? MatchSimilarOutcome.Matched : MatchSimilarOutcome.NoMatchesInSelection;
            return matched;
        }
    }
}
