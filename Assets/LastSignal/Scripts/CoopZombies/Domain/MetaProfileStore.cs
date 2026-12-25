using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LastSignal.CoopZombies.Domain
{
    [Serializable]
    public struct AccessibilityProfileSettings : IEquatable<AccessibilityProfileSettings>
    {
        public const float MinUiScale = 0.75f;
        public const float MaxUiScale = 1.50f;
        public const float DefaultUiScale = 1.00f;

        public bool ReducedGore;
        public ColorblindPaletteMode ColorblindMode;
        public bool ReducedCameraShake;
        public float UiScale;
        public bool SubtitlesEnabled;
        public bool StaticCenterCrosshair;

        public static AccessibilityProfileSettings CreateDefault()
        {
            return new AccessibilityProfileSettings
            {
                ReducedGore = false,
                ColorblindMode = ColorblindPaletteMode.Default,
                ReducedCameraShake = false,
                UiScale = DefaultUiScale,
                SubtitlesEnabled = true,
                StaticCenterCrosshair = false
            };
        }

        public AccessibilityProfileSettings Sanitize()
        {
            float scale = UiScale;
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
                scale = DefaultUiScale;
            if (scale < MinUiScale)
                scale = MinUiScale;
            else if (scale > MaxUiScale)
                scale = MaxUiScale;

            ColorblindPaletteMode cb =
                (int)ColorblindMode >= (int)ColorblindPaletteMode.Default &&
                (int)ColorblindMode <= (int)ColorblindPaletteMode.Tritanopia
                    ? ColorblindMode
                    : ColorblindPaletteMode.Default;

            return new AccessibilityProfileSettings
            {
                ReducedGore = ReducedGore,
                ColorblindMode = cb,
                ReducedCameraShake = ReducedCameraShake,
                UiScale = scale,
                SubtitlesEnabled = SubtitlesEnabled,
                StaticCenterCrosshair = StaticCenterCrosshair
            };
        }

        public bool Equals(AccessibilityProfileSettings other)
        {
            return ReducedGore == other.ReducedGore
                && ColorblindMode == other.ColorblindMode
                && ReducedCameraShake == other.ReducedCameraShake
                && Math.Abs(UiScale - other.UiScale) < 0.0005f
                && SubtitlesEnabled == other.SubtitlesEnabled
                && StaticCenterCrosshair == other.StaticCenterCrosshair;
        }

        public override bool Equals(object obj) => obj is AccessibilityProfileSettings other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = ReducedGore ? 1 : 0;
                hash = (hash * 397) ^ (int)ColorblindMode;
                hash = (hash * 397) ^ (ReducedCameraShake ? 1 : 0);
                hash = (hash * 397) ^ UiScale.GetHashCode();
                hash = (hash * 397) ^ (SubtitlesEnabled ? 1 : 0);
                hash = (hash * 397) ^ (StaticCenterCrosshair ? 1 : 0);
                return hash;
            }
        }
    }

    public enum MatchOutcomeType : byte
    {
        WaveClearCheckpoint = 0,
        VictoryExfil = 1,
        SquadWipe = 2,
        HostDrop = 3
    }

    public readonly struct MatchOutcomeSummary
    {
        public string SessionId { get; }
        public string MapId { get; }
        public MatchOutcomeType OutcomeType { get; }
        public bool IsVictoryExfil => OutcomeType == MatchOutcomeType.VictoryExfil;
        public int HighestWaveReached { get; }
        public long BaseEarnedXp { get; }
        public float ExfilDurationSeconds { get; }
        public IReadOnlyDictionary<string, int> WeaponKillsDelta { get; }
        public IReadOnlyDictionary<string, int> WeaponHeadshotsDelta { get; }

        public MatchOutcomeSummary(
            string sessionId,
            string mapId,
            MatchOutcomeType outcomeType,
            int highestWaveReached,
            long baseEarnedXp,
            float exfilDurationSeconds = 0f,
            IReadOnlyDictionary<string, int> weaponKillsDelta = null,
            IReadOnlyDictionary<string, int> weaponHeadshotsDelta = null)
        {
            SessionId = string.IsNullOrWhiteSpace(sessionId) ? string.Empty : sessionId.Trim();
            MapId = string.IsNullOrWhiteSpace(mapId) ? CoopSessionResilienceConstants.DefaultMapId : mapId.Trim();
            OutcomeType = outcomeType;
            HighestWaveReached = Math.Max(0, highestWaveReached);
            BaseEarnedXp = Math.Max(0L, baseEarnedXp);
            ExfilDurationSeconds = !float.IsNaN(exfilDurationSeconds) && !float.IsInfinity(exfilDurationSeconds) && exfilDurationSeconds > 0f
                ? exfilDurationSeconds
                : 0f;
            WeaponKillsDelta = weaponKillsDelta;
            WeaponHeadshotsDelta = weaponHeadshotsDelta;
        }
    }

    public enum WeaponMasteryTier : byte
    {
        None = 0,
        Bronze = 1,
        Silver = 2,
        Gold = 3,
        SignalMaster = 4
    }

    public readonly struct WeaponMasteryStatus
    {
        public string WeaponId { get; }
        public int Kills { get; }
        public int Headshots { get; }
        public WeaponMasteryTier Tier { get; }
        public int NextTierKillsRequired { get; }
        public int NextTierHeadshotsRequired { get; }

        public WeaponMasteryStatus(
            string weaponId,
            int kills,
            int headshots,
            WeaponMasteryTier tier,
            int nextTierKillsRequired,
            int nextTierHeadshotsRequired)
        {
            WeaponId = weaponId ?? string.Empty;
            Kills = Math.Max(0, kills);
            Headshots = Math.Max(0, headshots);
            Tier = tier;
            NextTierKillsRequired = Math.Max(0, nextTierKillsRequired);
            NextTierHeadshotsRequired = Math.Max(0, nextTierHeadshotsRequired);
        }
    }

    public static class WeaponMasteryRules
    {
        public const int BronzeKillsRequired = 25;
        public const int SilverKillsRequired = 100;
        public const int SilverHeadshotsRequired = 25;
        public const int GoldKillsRequired = 250;
        public const int GoldHeadshotsRequired = 75;
        public const int SignalMasterKillsRequired = 500;
        public const int SignalMasterHeadshotsRequired = 150;

        public static long ComputeWaveClearXp(int clearedWave)
        {
            if (clearedWave <= 0)
                return 0L;
            return CoopSessionResilienceConstants.WaveClearBaseXp
                + (long)clearedWave * CoopSessionResilienceConstants.WaveClearPerWaveXp;
        }

        public static WeaponMasteryStatus Evaluate(string weaponId, int kills, int headshots)
        {
            int safeKills = Math.Max(0, kills);
            int safeHeadshots = Math.Max(0, headshots);

            if (safeKills >= SignalMasterKillsRequired && safeHeadshots >= SignalMasterHeadshotsRequired)
            {
                return new WeaponMasteryStatus(weaponId, safeKills, safeHeadshots, WeaponMasteryTier.SignalMaster, 0, 0);
            }

            if (safeKills >= GoldKillsRequired && safeHeadshots >= GoldHeadshotsRequired)
            {
                return new WeaponMasteryStatus(
                    weaponId,
                    safeKills,
                    safeHeadshots,
                    WeaponMasteryTier.Gold,
                    SignalMasterKillsRequired,
                    SignalMasterHeadshotsRequired);
            }

            if (safeKills >= SilverKillsRequired && safeHeadshots >= SilverHeadshotsRequired)
            {
                return new WeaponMasteryStatus(
                    weaponId,
                    safeKills,
                    safeHeadshots,
                    WeaponMasteryTier.Silver,
                    GoldKillsRequired,
                    GoldHeadshotsRequired);
            }

            if (safeKills >= BronzeKillsRequired)
            {
                return new WeaponMasteryStatus(
                    weaponId,
                    safeKills,
                    safeHeadshots,
                    WeaponMasteryTier.Bronze,
                    SilverKillsRequired,
                    SilverHeadshotsRequired);
            }

            return new WeaponMasteryStatus(
                weaponId,
                safeKills,
                safeHeadshots,
                WeaponMasteryTier.None,
                BronzeKillsRequired,
                0);
        }
    }

    public enum ArmoryCosmeticCategory : byte
    {
        OpticReticle = 0,
        WeaponCamo = 1,
        PlayerTitle = 2
    }

    public enum OpticReticleShape : byte
    {
        Dot = 0,
        Cross = 1,
        Chevron = 2,
        TacticalRing = 3
    }

    public enum CosmeticUnlockKind : byte
    {
        DefaultUnlocked = 0,
        AccountLevel = 1,
        WeaponKills = 2,
        WeaponHeadshots = 3,
        MapExfilBadge = 4
    }

    public enum AccessibilityUiRole : byte
    {
        SquadHealthyRing = 0,
        SquadLowHealthRing = 1,
        SquadDownedRing = 2,
        SquadRevivingRing = 3,
        ThreatSubtitleAccent = 4,
        ThreatSubtitleBackground = 5,
        OpticReticle = 6
    }

    /// <summary>
    /// Strictly cosmetic-only Armory item descriptor (zero gameplay stat modifiers).
    /// </summary>
    public sealed class ArmoryCosmeticItem
    {
        public string Id { get; }
        public string DisplayName { get; }
        public ArmoryCosmeticCategory Category { get; }
        public CosmeticUnlockKind UnlockKind { get; }
        public string RequiredTargetId { get; }
        public int RequiredValue { get; }
        public string ThemeColorKey { get; }
        public OpticReticleShape ReticleShape { get; }
        public string TitleDisplayText { get; }

        public ArmoryCosmeticItem(
            string id,
            string displayName,
            ArmoryCosmeticCategory category,
            CosmeticUnlockKind unlockKind,
            string requiredTargetId,
            int requiredValue,
            string themeColorKey,
            OpticReticleShape reticleShape = OpticReticleShape.Dot,
            string titleDisplayText = null)
        {
            Id = id ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            Category = category;
            UnlockKind = unlockKind;
            RequiredTargetId = requiredTargetId ?? string.Empty;
            RequiredValue = Math.Max(0, requiredValue);
            ThemeColorKey = themeColorKey ?? string.Empty;
            ReticleShape = reticleShape;
            TitleDisplayText = titleDisplayText ?? string.Empty;
        }

        public string FormatUnlockRequirement(MetaProfileData profile)
        {
            switch (UnlockKind)
            {
                case CosmeticUnlockKind.DefaultUnlocked:
                    return "Unlocked by default";

                case CosmeticUnlockKind.AccountLevel:
                {
                    int current = profile != null ? profile.AccountLevel : 1;
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Requires Account Level {0} (Current: {1})",
                        RequiredValue,
                        current);
                }

                case CosmeticUnlockKind.WeaponKills:
                {
                    int current = ArmoryCosmeticCatalog.GetWeaponKillsProgress(profile, RequiredTargetId);
                    string targetLabel = string.IsNullOrEmpty(RequiredTargetId) || RequiredTargetId == "*"
                        ? "Any Weapon"
                        : RequiredTargetId;
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Requires {0} Kills w/ {1} ({2}/{0})",
                        RequiredValue,
                        targetLabel,
                        Math.Min(current, RequiredValue));
                }

                case CosmeticUnlockKind.WeaponHeadshots:
                {
                    int current = ArmoryCosmeticCatalog.GetWeaponHeadshotsProgress(profile, RequiredTargetId);
                    string targetLabel = string.IsNullOrEmpty(RequiredTargetId) || RequiredTargetId == "*"
                        ? "Any Weapon"
                        : RequiredTargetId;
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Requires {0} Headshots w/ {1} ({2}/{0})",
                        RequiredValue,
                        targetLabel,
                        Math.Min(current, RequiredValue));
                }

                case CosmeticUnlockKind.MapExfilBadge:
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Requires Exfil Victory ({0})",
                        string.IsNullOrEmpty(RequiredTargetId) ? "ash_creek_exfil" : RequiredTargetId);

                default:
                    return "Locked";
            }
        }
    }

    /// <summary>
    /// Authoritative cosmetic-only Armory catalog and accessibility colorblind palette lookup.
    /// Zero P2W / zero gameplay stat modifiers.
    /// </summary>
    public static class ArmoryCosmeticCatalog
    {
        public const string DefaultReticleId = "reticle_tactical_dot";
        public const string DefaultCamoId = "camo_factory_matte";
        public const string DefaultTitleId = "title_survivor";

        private static readonly ArmoryCosmeticItem[] Items =
        {
            // Optic Reticles
            new ArmoryCosmeticItem(
                DefaultReticleId,
                "Tactical Dot",
                ArmoryCosmeticCategory.OpticReticle,
                CosmeticUnlockKind.DefaultUnlocked,
                string.Empty,
                0,
                "cyan",
                OpticReticleShape.Dot),
            new ArmoryCosmeticItem(
                "reticle_precision_cross",
                "Precision Cross",
                ArmoryCosmeticCategory.OpticReticle,
                CosmeticUnlockKind.WeaponHeadshots,
                "*",
                15,
                "amber",
                OpticReticleShape.Cross),
            new ArmoryCosmeticItem(
                "reticle_vanguard_chevron",
                "Vanguard Chevron",
                ArmoryCosmeticCategory.OpticReticle,
                CosmeticUnlockKind.AccountLevel,
                string.Empty,
                3,
                "exfil_green",
                OpticReticleShape.Chevron),
            new ArmoryCosmeticItem(
                "reticle_signal_ring",
                "Signal Ring",
                ArmoryCosmeticCategory.OpticReticle,
                CosmeticUnlockKind.WeaponHeadshots,
                "*",
                75,
                "overclock_magenta",
                OpticReticleShape.TacticalRing),

            // Weapon Camos
            new ArmoryCosmeticItem(
                DefaultCamoId,
                "Factory Matte",
                ArmoryCosmeticCategory.WeaponCamo,
                CosmeticUnlockKind.DefaultUnlocked,
                string.Empty,
                0,
                "metal"),
            new ArmoryCosmeticItem(
                "camo_ash_slate",
                "Ash Creek Slate",
                ArmoryCosmeticCategory.WeaponCamo,
                CosmeticUnlockKind.WeaponKills,
                "*",
                25,
                "concrete"),
            new ArmoryCosmeticItem(
                "camo_emergency_amber",
                "Emergency Amber",
                ArmoryCosmeticCategory.WeaponCamo,
                CosmeticUnlockKind.WeaponKills,
                "*",
                100,
                "amber"),
            new ArmoryCosmeticItem(
                "camo_signal_cobalt",
                "Signal Cobalt",
                ArmoryCosmeticCategory.WeaponCamo,
                CosmeticUnlockKind.MapExfilBadge,
                "ash_creek_exfil",
                1,
                "cyan"),

            // Player Titles
            new ArmoryCosmeticItem(
                DefaultTitleId,
                "Survivor",
                ArmoryCosmeticCategory.PlayerTitle,
                CosmeticUnlockKind.DefaultUnlocked,
                string.Empty,
                0,
                "metal",
                titleDisplayText: "SURVIVOR"),
            new ArmoryCosmeticItem(
                "title_deadeye_operator",
                "Deadeye Operator",
                ArmoryCosmeticCategory.PlayerTitle,
                CosmeticUnlockKind.WeaponHeadshots,
                "*",
                25,
                "amber",
                titleDisplayText: "DEADEYE OPERATOR"),
            new ArmoryCosmeticItem(
                "title_ash_creek_extractor",
                "Ash Creek Extractor",
                ArmoryCosmeticCategory.PlayerTitle,
                CosmeticUnlockKind.MapExfilBadge,
                "ash_creek_exfil",
                1,
                "exfil_green",
                titleDisplayText: "ASH CREEK EXTRACTOR"),
            new ArmoryCosmeticItem(
                "title_signal_veteran",
                "Signal Veteran",
                ArmoryCosmeticCategory.PlayerTitle,
                CosmeticUnlockKind.AccountLevel,
                string.Empty,
                5,
                "cyan",
                titleDisplayText: "SIGNAL VETERAN")
        };

        private static readonly Dictionary<string, ArmoryCosmeticItem> ById = BuildLookup();

        private static Dictionary<string, ArmoryCosmeticItem> BuildLookup()
        {
            var dict = new Dictionary<string, ArmoryCosmeticItem>(Items.Length, StringComparer.Ordinal);
            for (int i = 0; i < Items.Length; i++)
                dict[Items[i].Id] = Items[i];
            return dict;
        }

        public static IReadOnlyList<ArmoryCosmeticItem> GetAllItems() => Items;

        public static int GetItemsByCategory(ArmoryCosmeticCategory category, List<ArmoryCosmeticItem> results)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));

            results.Clear();
            for (int i = 0; i < Items.Length; i++)
            {
                if (Items[i].Category == category)
                    results.Add(Items[i]);
            }
            return results.Count;
        }

        public static bool TryGetItem(string id, out ArmoryCosmeticItem item)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                item = null;
                return false;
            }
            return ById.TryGetValue(id.Trim(), out item);
        }

        public static int GetWeaponKillsProgress(MetaProfileData profile, string targetWeaponId)
        {
            if (profile == null)
                return 0;

            if (string.IsNullOrWhiteSpace(targetWeaponId) || targetWeaponId == "*")
            {
                int total = 0;
                foreach (var kv in profile.WeaponKills)
                    total += Math.Max(0, kv.Value);
                return total;
            }

            return profile.WeaponKills.TryGetValue(targetWeaponId, out int count) ? Math.Max(0, count) : 0;
        }

        public static int GetWeaponHeadshotsProgress(MetaProfileData profile, string targetWeaponId)
        {
            if (profile == null)
                return 0;

            if (string.IsNullOrWhiteSpace(targetWeaponId) || targetWeaponId == "*")
            {
                int total = 0;
                foreach (var kv in profile.WeaponHeadshots)
                    total += Math.Max(0, kv.Value);
                return total;
            }

            return profile.WeaponHeadshots.TryGetValue(targetWeaponId, out int count) ? Math.Max(0, count) : 0;
        }

        public static bool IsUnlocked(MetaProfileData profile, string itemId)
        {
            if (!TryGetItem(itemId, out ArmoryCosmeticItem item))
                return false;

            if (item.UnlockKind == CosmeticUnlockKind.DefaultUnlocked)
                return true;

            if (profile == null)
                return false;

            switch (item.UnlockKind)
            {
                case CosmeticUnlockKind.AccountLevel:
                    return profile.AccountLevel >= item.RequiredValue;
                case CosmeticUnlockKind.WeaponKills:
                    return GetWeaponKillsProgress(profile, item.RequiredTargetId) >= item.RequiredValue;
                case CosmeticUnlockKind.WeaponHeadshots:
                    return GetWeaponHeadshotsProgress(profile, item.RequiredTargetId) >= item.RequiredValue;
                case CosmeticUnlockKind.MapExfilBadge:
                    return profile.MapExfilBadges.Contains(item.RequiredTargetId);
                default:
                    return false;
            }
        }

        public static bool TryEquip(MetaProfileData profile, string itemId, string weaponId = null)
        {
            if (profile == null || !TryGetItem(itemId, out ArmoryCosmeticItem item))
                return false;

            if (!IsUnlocked(profile, item.Id))
                return false;

            switch (item.Category)
            {
                case ArmoryCosmeticCategory.OpticReticle:
                    profile.EquippedOpticReticleId = item.Id;
                    return true;

                case ArmoryCosmeticCategory.WeaponCamo:
                    if (string.IsNullOrWhiteSpace(weaponId))
                        profile.EquippedDefaultCamoId = item.Id;
                    else
                        profile.EquippedWeaponCamos[weaponId.Trim()] = item.Id;
                    return true;

                case ArmoryCosmeticCategory.PlayerTitle:
                    profile.EquippedPlayerTitleId = item.Id;
                    return true;

                default:
                    return false;
            }
        }

        public static RgbaColor GetAccessibilityColor(ColorblindPaletteMode mode, AccessibilityUiRole role)
        {
            switch (mode)
            {
                case ColorblindPaletteMode.Protanopia:
                    switch (role)
                    {
                        case AccessibilityUiRole.SquadHealthyRing: return new RgbaColor(0.20f, 0.72f, 0.96f, 1.00f);
                        case AccessibilityUiRole.SquadLowHealthRing: return new RgbaColor(0.96f, 0.84f, 0.16f, 1.00f);
                        case AccessibilityUiRole.SquadDownedRing: return new RgbaColor(0.88f, 0.22f, 0.74f, 1.00f);
                        case AccessibilityUiRole.SquadRevivingRing: return new RgbaColor(0.55f, 0.92f, 0.98f, 1.00f);
                        case AccessibilityUiRole.ThreatSubtitleAccent: return new RgbaColor(0.98f, 0.86f, 0.16f, 1.00f);
                        case AccessibilityUiRole.ThreatSubtitleBackground: return new RgbaColor(0.06f, 0.09f, 0.16f, 0.92f);
                        case AccessibilityUiRole.OpticReticle: return new RgbaColor(0.18f, 0.76f, 0.98f, 1.00f);
                        default: return new RgbaColor(1f, 1f, 1f, 1f);
                    }

                case ColorblindPaletteMode.Deuteranopia:
                    switch (role)
                    {
                        case AccessibilityUiRole.SquadHealthyRing: return new RgbaColor(0.32f, 0.70f, 0.94f, 1.00f);
                        case AccessibilityUiRole.SquadLowHealthRing: return new RgbaColor(0.95f, 0.86f, 0.22f, 1.00f);
                        case AccessibilityUiRole.SquadDownedRing: return new RgbaColor(0.78f, 0.24f, 0.62f, 1.00f);
                        case AccessibilityUiRole.SquadRevivingRing: return new RgbaColor(0.60f, 0.90f, 1.00f, 1.00f);
                        case AccessibilityUiRole.ThreatSubtitleAccent: return new RgbaColor(0.96f, 0.86f, 0.22f, 1.00f);
                        case AccessibilityUiRole.ThreatSubtitleBackground: return new RgbaColor(0.07f, 0.08f, 0.15f, 0.92f);
                        case AccessibilityUiRole.OpticReticle: return new RgbaColor(0.34f, 0.74f, 0.96f, 1.00f);
                        default: return new RgbaColor(1f, 1f, 1f, 1f);
                    }

                case ColorblindPaletteMode.Tritanopia:
                    switch (role)
                    {
                        case AccessibilityUiRole.SquadHealthyRing: return new RgbaColor(0.14f, 0.80f, 0.80f, 1.00f);
                        case AccessibilityUiRole.SquadLowHealthRing: return new RgbaColor(0.98f, 0.44f, 0.56f, 1.00f);
                        case AccessibilityUiRole.SquadDownedRing: return new RgbaColor(0.92f, 0.14f, 0.22f, 1.00f);
                        case AccessibilityUiRole.SquadRevivingRing: return new RgbaColor(0.62f, 0.95f, 0.96f, 1.00f);
                        case AccessibilityUiRole.ThreatSubtitleAccent: return new RgbaColor(1.00f, 0.46f, 0.58f, 1.00f);
                        case AccessibilityUiRole.ThreatSubtitleBackground: return new RgbaColor(0.05f, 0.11f, 0.13f, 0.92f);
                        case AccessibilityUiRole.OpticReticle: return new RgbaColor(0.14f, 0.84f, 0.84f, 1.00f);
                        default: return new RgbaColor(1f, 1f, 1f, 1f);
                    }

                default:
                    switch (role)
                    {
                        case AccessibilityUiRole.SquadHealthyRing: return new RgbaColor(0.24f, 0.78f, 0.44f, 1.00f);
                        case AccessibilityUiRole.SquadLowHealthRing: return new RgbaColor(0.92f, 0.24f, 0.24f, 1.00f);
                        case AccessibilityUiRole.SquadDownedRing: return new RgbaColor(0.94f, 0.52f, 0.16f, 1.00f);
                        case AccessibilityUiRole.SquadRevivingRing: return new RgbaColor(0.28f, 0.88f, 0.62f, 1.00f);
                        case AccessibilityUiRole.ThreatSubtitleAccent: return new RgbaColor(0.95f, 0.72f, 0.22f, 1.00f);
                        case AccessibilityUiRole.ThreatSubtitleBackground: return new RgbaColor(0.18f, 0.06f, 0.06f, 0.88f);
                        case AccessibilityUiRole.OpticReticle: return new RgbaColor(0.22f, 0.74f, 0.97f, 1.00f);
                        default: return new RgbaColor(1f, 1f, 1f, 1f);
                    }
            }
        }
    }

    public sealed class MetaProfileData
    {
        public const int CurrentSchemaVersion = 2;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public ulong SteamId { get; set; }
        public long Generation { get; set; }
        public long AccountXp { get; set; }
        public int AccountLevel => 1 + (int)Math.Min(int.MaxValue - 1, Math.Max(0L, AccountXp) / 1000L);
        public Dictionary<string, int> WeaponKills { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, int> WeaponHeadshots { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, int> MapHighestWave { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, float> MapFastestExfilSeconds { get; } = new Dictionary<string, float>(StringComparer.Ordinal);
        public HashSet<string> MapExfilBadges { get; } = new HashSet<string>(StringComparer.Ordinal);
        public AccessibilityProfileSettings Accessibility { get; set; } = AccessibilityProfileSettings.CreateDefault();
        public string EquippedOpticReticleId { get; set; } = ArmoryCosmeticCatalog.DefaultReticleId;
        public string EquippedDefaultCamoId { get; set; } = ArmoryCosmeticCatalog.DefaultCamoId;
        public string EquippedPlayerTitleId { get; set; } = ArmoryCosmeticCatalog.DefaultTitleId;
        public Dictionary<string, string> EquippedWeaponCamos { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public HashSet<string> CommittedSessionIds { get; } = new HashSet<string>(StringComparer.Ordinal);

        public string GetEquippedCamoForWeapon(string weaponId)
        {
            if (!string.IsNullOrWhiteSpace(weaponId) &&
                EquippedWeaponCamos.TryGetValue(weaponId.Trim(), out string overrideCamo) &&
                !string.IsNullOrWhiteSpace(overrideCamo))
            {
                return overrideCamo;
            }

            return string.IsNullOrWhiteSpace(EquippedDefaultCamoId)
                ? ArmoryCosmeticCatalog.DefaultCamoId
                : EquippedDefaultCamoId;
        }
    }

    public readonly struct MatchOutcomeCommitReceipt
    {
        public bool IsVictoryExfil { get; }
        public long BaseXp { get; }
        public long FinalXp { get; }
        public long BonusXp { get; }
        public long AccountXpAfter { get; }
        public int AccountLevelAfter { get; }
        public int HighestWaveReached { get; }
        public float ExfilDurationSeconds { get; }
        public bool NewFastestExfilRecord { get; }
        public string ExfilBadgeId { get; }
        public long ProfileGeneration { get; }

        public MatchOutcomeCommitReceipt(
            bool isVictoryExfil,
            long baseXp,
            long finalXp,
            long bonusXp,
            long accountXpAfter,
            int accountLevelAfter,
            int highestWaveReached,
            float exfilDurationSeconds,
            bool newFastestExfilRecord,
            string exfilBadgeId,
            long profileGeneration)
        {
            IsVictoryExfil = isVictoryExfil;
            BaseXp = baseXp;
            FinalXp = finalXp;
            BonusXp = bonusXp;
            AccountXpAfter = accountXpAfter;
            AccountLevelAfter = accountLevelAfter;
            HighestWaveReached = highestWaveReached;
            ExfilDurationSeconds = exfilDurationSeconds;
            NewFastestExfilRecord = newFastestExfilRecord;
            ExfilBadgeId = exfilBadgeId ?? string.Empty;
            ProfileGeneration = profileGeneration;
        }

        public MatchOutcomeCommitReceipt WithDisplayXpBreakdown(long totalBaseXp, long totalFinalXp, long totalBonusXp)
        {
            return new MatchOutcomeCommitReceipt(
                IsVictoryExfil,
                totalBaseXp,
                totalFinalXp,
                totalBonusXp,
                AccountXpAfter,
                AccountLevelAfter,
                HighestWaveReached,
                ExfilDurationSeconds,
                NewFastestExfilRecord,
                ExfilBadgeId,
                ProfileGeneration);
        }
    }

    public enum ProfileLoadStatus
    {
        LoadedPrimary = 0,
        RecoveredFromBackupQuarantinedPrimary = 1,
        CreatedFresh = 2
    }

    public readonly struct ProfileLoadResult
    {
        public ProfileLoadStatus Status { get; }
        public MetaProfileData Profile { get; }
        public string QuarantinedFilePath { get; }
        public string TelemetryCode { get; }
        public bool RecoveredFromBackup => Status == ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary;

        public ProfileLoadResult(
            ProfileLoadStatus status,
            MetaProfileData profile,
            string quarantinedFilePath = null,
            string telemetryCode = null)
        {
            Status = status;
            Profile = profile;
            QuarantinedFilePath = quarantinedFilePath;
            TelemetryCode = telemetryCode ?? string.Empty;
        }
    }

    /// <summary>
    /// Atomic 2-phase SHA-256 Meta-Profile Store with corrupted payload quarantine and backup rollback
    /// (LS-DOC-17, REQ-SAV-001). Uses pure .NET Standard 2.1 APIs for Unity & standalone compatibility.
    /// </summary>
    public sealed class MetaProfileStore
    {
        public const int MaxStoredCommittedSessionIds = 128;

        private readonly string _directoryPath;
        private readonly string _primaryPath;
        private readonly string _backupPath;
        private readonly string _tempPath;
        private readonly string _quarantineDir;
        private readonly Action<string> _telemetryCallback;

        public string DirectoryPath => _directoryPath;
        public string PrimaryFilePath => _primaryPath;
        public string BackupFilePath => _backupPath;
        public string TempFilePath => _tempPath;

        public MetaProfileStore(string directoryPath, Action<string> telemetryCallback = null)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                throw new ArgumentException("Directory path cannot be empty.", nameof(directoryPath));
            _directoryPath = directoryPath;
            _primaryPath = Path.Combine(directoryPath, "meta_profile.dat");
            _backupPath = Path.Combine(directoryPath, "meta_profile.bak");
            _tempPath = Path.Combine(directoryPath, "meta_profile.tmp");
            _quarantineDir = Path.Combine(directoryPath, "quarantine");
            _telemetryCallback = telemetryCallback;
        }

        public void SaveAtomic(MetaProfileData profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            Directory.CreateDirectory(_directoryPath);

            profile.SchemaVersion = Math.Max(MetaProfileData.CurrentSchemaVersion, profile.SchemaVersion);
            profile.Accessibility = profile.Accessibility.Sanitize();
            if (string.IsNullOrWhiteSpace(profile.EquippedOpticReticleId))
                profile.EquippedOpticReticleId = ArmoryCosmeticCatalog.DefaultReticleId;
            if (string.IsNullOrWhiteSpace(profile.EquippedDefaultCamoId))
                profile.EquippedDefaultCamoId = ArmoryCosmeticCatalog.DefaultCamoId;
            if (string.IsNullOrWhiteSpace(profile.EquippedPlayerTitleId))
                profile.EquippedPlayerTitleId = ArmoryCosmeticCatalog.DefaultTitleId;

            profile.Generation++;
            string body = SerializeCanonical(profile);
            string sha = ComputeSha256Hex(body);
            string envelope = "SHA256=" + sha + "\n" + body;

            using (var fs = new FileStream(_tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                writer.Write(envelope);
                writer.Flush();
                fs.Flush(flushToDisk: true);
            }

            // Verify written temp file before touching primary/backup
            string verifyText = File.ReadAllText(_tempPath, Encoding.UTF8);
            if (!TryParseAndVerify(verifyText, out _))
                throw new IOException("Atomic write verification failed for temporary meta profile.");

            if (File.Exists(_primaryPath))
            {
                bool primaryValid = false;
                try
                {
                    string existingRaw = File.ReadAllText(_primaryPath, Encoding.UTF8);
                    primaryValid = TryParseAndVerify(existingRaw, out _);
                }
                catch (IOException)
                {
                    primaryValid = false;
                }
                catch (UnauthorizedAccessException)
                {
                    primaryValid = false;
                }

                if (primaryValid)
                {
                    if (File.Exists(_backupPath))
                        File.Delete(_backupPath);
                    File.Move(_primaryPath, _backupPath);
                }
                else
                {
                    // Preserve any intact .bak instead of overwriting it with an invalid primary file.
                    File.Delete(_primaryPath);
                }
            }

            File.Move(_tempPath, _primaryPath);
        }

        public ProfileLoadResult LoadOrRecover(SteamAccountId accountId)
        {
            bool sawAnyFile = false;
            string qPath = null;

            if (File.Exists(_primaryPath))
            {
                sawAnyFile = true;
                if (TryReadVerifiedProfile(_primaryPath, accountId.Value, out MetaProfileData primaryProfile))
                {
                    return new ProfileLoadResult(
                        ProfileLoadStatus.LoadedPrimary,
                        primaryProfile,
                        null,
                        "META_PROFILE_LOADED_PRIMARY");
                }

                // Primary corrupted, unreadable, or tampered -> quarantine and attempt backup rollback
                qPath = TryQuarantinePrimary();

                if (File.Exists(_backupPath) &&
                    TryReadVerifiedProfile(_backupPath, accountId.Value, out MetaProfileData backupProfile))
                {
                    TryCopyBackupToPrimary();
                    EmitTelemetry("META_PROFILE_RECOVERED_BAK_FROM_CORRUPT_PRIMARY");
                    return new ProfileLoadResult(
                        ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary,
                        backupProfile,
                        qPath,
                        "META_PROFILE_RECOVERED_BAK_FROM_CORRUPT_PRIMARY");
                }

                EmitTelemetry("META_PROFILE_BOTH_CORRUPT_RESET_DEFAULT");
                var freshAfterCorrupt = new MetaProfileData { SteamId = accountId.Value };
                return new ProfileLoadResult(
                    ProfileLoadStatus.CreatedFresh,
                    freshAfterCorrupt,
                    qPath,
                    "META_PROFILE_BOTH_CORRUPT_RESET_DEFAULT");
            }

            if (File.Exists(_backupPath))
            {
                sawAnyFile = true;
                if (TryReadVerifiedProfile(_backupPath, accountId.Value, out MetaProfileData backupProfile))
                {
                    TryCopyBackupToPrimary();
                    EmitTelemetry("META_PROFILE_RECOVERED_BAK_PRIMARY_MISSING");
                    return new ProfileLoadResult(
                        ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary,
                        backupProfile,
                        null,
                        "META_PROFILE_RECOVERED_BAK_PRIMARY_MISSING");
                }
            }

            string code = sawAnyFile ? "META_PROFILE_BOTH_CORRUPT_RESET_DEFAULT" : "META_PROFILE_CREATED_INITIAL";
            if (sawAnyFile)
                EmitTelemetry(code);

            return new ProfileLoadResult(
                ProfileLoadStatus.CreatedFresh,
                new MetaProfileData { SteamId = accountId.Value },
                qPath,
                code);
        }

        /// <summary>
        /// Immediately flushes client earned XP and weapon mastery on Host disconnect (REQ-SAV-001).
        /// </summary>
        public MetaProfileData FlushHostDropProgress(
            SteamAccountId accountId,
            long earnedXp,
            IReadOnlyDictionary<string, int> weaponKillsDelta)
        {
            return FlushHostDropProgress(accountId, earnedXp, weaponKillsDelta, null, null, 0);
        }

        /// <summary>
        /// Immediately flushes client earned XP, weapon kills, weapon headshots, and highest wave on Host disconnect (REQ-SAV-001).
        /// </summary>
        public MetaProfileData FlushHostDropProgress(
            SteamAccountId accountId,
            long earnedXp,
            IReadOnlyDictionary<string, int> weaponKillsDelta,
            IReadOnlyDictionary<string, int> weaponHeadshotsDelta,
            string mapId = null,
            int highestWaveReached = 0)
        {
            var load = LoadOrRecover(accountId);
            var profile = load.Profile;
            ApplyDeltas(profile, earnedXp, weaponKillsDelta, weaponHeadshotsDelta, mapId, highestWaveReached);
            SaveAtomic(profile);
            return profile;
        }

        public static string ResolveExfilBadgeId(string mapId)
        {
            string trimmed = string.IsNullOrWhiteSpace(mapId) ? "ash_creek" : mapId.Trim();
            if (trimmed.StartsWith("map_", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring(4);
            if (string.IsNullOrWhiteSpace(trimmed))
                trimmed = "ash_creek";
            return trimmed + "_exfil";
        }

        public MetaProfileData CommitMatchOutcome(
            SteamAccountId accountId,
            long baseEarnedXp,
            bool isVictoryExfil,
            IReadOnlyDictionary<string, int> weaponKillsDelta,
            IReadOnlyDictionary<string, int> weaponHeadshotsDelta,
            string mapId,
            int highestWaveReached,
            float exfilDurationSeconds,
            out MatchOutcomeCommitReceipt receipt)
        {
            long finalXp = CoopRelayQuestDomain.ComputeExfilMatchXp(baseEarnedXp, isVictoryExfil);
            long bonusXp = Math.Max(0L, finalXp - Math.Max(0L, baseEarnedXp));
            return CommitMatchOutcome(
                accountId,
                baseXpToAdd: Math.Max(0L, baseEarnedXp),
                isVictoryExfil,
                exfilBonusXpOverride: bonusXp,
                weaponKillsDelta,
                weaponHeadshotsDelta,
                mapId,
                highestWaveReached,
                exfilDurationSeconds,
                out receipt);
        }

        public MetaProfileData CommitMatchOutcome(
            SteamAccountId accountId,
            long baseXpToAdd,
            bool isVictoryExfil,
            long exfilBonusXpOverride,
            IReadOnlyDictionary<string, int> weaponKillsDelta,
            IReadOnlyDictionary<string, int> weaponHeadshotsDelta,
            string mapId,
            int highestWaveReached,
            float exfilDurationSeconds,
            out MatchOutcomeCommitReceipt receipt)
        {
            ProfileLoadResult load = LoadOrRecover(accountId);
            MetaProfileData profile = load.Profile;

            ApplyMatchOutcomeToProfile(
                profile,
                baseXpToAdd,
                isVictoryExfil,
                exfilBonusXpOverride,
                weaponKillsDelta,
                weaponHeadshotsDelta,
                mapId,
                highestWaveReached,
                exfilDurationSeconds,
                out receipt);

            SaveAtomic(profile);
            receipt = receipt.WithProfileGeneration(profile.Generation);
            return profile;
        }

        public MetaProfileData CommitMatchOutcomeIdempotent(
            SteamAccountId accountId,
            in MatchOutcomeSummary summary,
            out MatchOutcomeCommitReceipt receipt,
            out bool wasDuplicate,
            long? baseXpDeltaOverride = null,
            IReadOnlyDictionary<string, int> killsDeltaOverride = null,
            IReadOnlyDictionary<string, int> headshotsDeltaOverride = null)
        {
            ProfileLoadResult load = LoadOrRecover(accountId);
            MetaProfileData profile = load.Profile;

            string sessionId = SanitizeToken(summary.SessionId);
            if (!string.IsNullOrEmpty(sessionId) && profile.CommittedSessionIds.Contains(sessionId))
            {
                wasDuplicate = true;
                receipt = new MatchOutcomeCommitReceipt(
                    summary.IsVictoryExfil,
                    0L,
                    0L,
                    0L,
                    profile.AccountXp,
                    profile.AccountLevel,
                    summary.HighestWaveReached,
                    summary.ExfilDurationSeconds,
                    false,
                    summary.IsVictoryExfil ? ResolveExfilBadgeId(summary.MapId) : string.Empty,
                    profile.Generation);
                return profile;
            }

            long baseXpToAdd = baseXpDeltaOverride.HasValue
                ? Math.Max(0L, baseXpDeltaOverride.Value)
                : summary.BaseEarnedXp;

            long totalMatchFinal = CoopRelayQuestDomain.ComputeExfilMatchXp(summary.BaseEarnedXp, summary.IsVictoryExfil);
            long bonusXp = summary.IsVictoryExfil ? Math.Max(0L, totalMatchFinal - summary.BaseEarnedXp) : 0L;

            ApplyMatchOutcomeToProfile(
                profile,
                baseXpToAdd,
                summary.IsVictoryExfil,
                bonusXp,
                killsDeltaOverride ?? summary.WeaponKillsDelta,
                headshotsDeltaOverride ?? summary.WeaponHeadshotsDelta,
                summary.MapId,
                summary.HighestWaveReached,
                summary.ExfilDurationSeconds,
                out receipt);

            if (!string.IsNullOrEmpty(sessionId))
            {
                profile.CommittedSessionIds.Add(sessionId);
                TrimSessionIdHistory(profile.CommittedSessionIds);
            }

            SaveAtomic(profile);
            wasDuplicate = false;
            receipt = new MatchOutcomeCommitReceipt(
                receipt.IsVictoryExfil,
                receipt.BaseXp,
                receipt.FinalXp,
                receipt.BonusXp,
                profile.AccountXp,
                profile.AccountLevel,
                receipt.HighestWaveReached,
                receipt.ExfilDurationSeconds,
                receipt.NewFastestExfilRecord,
                receipt.ExfilBadgeId,
                profile.Generation);
            return profile;
        }

        private static void ApplyDeltas(
            MetaProfileData profile,
            long earnedXp,
            IReadOnlyDictionary<string, int> weaponKillsDelta,
            IReadOnlyDictionary<string, int> weaponHeadshotsDelta,
            string mapId,
            int highestWaveReached)
        {
            if (earnedXp > 0L)
                profile.AccountXp += earnedXp;

            if (weaponKillsDelta != null)
            {
                foreach (var kv in weaponKillsDelta)
                {
                    if (kv.Value <= 0 || string.IsNullOrWhiteSpace(kv.Key)) continue;
                    string key = SanitizeToken(kv.Key);
                    if (string.IsNullOrEmpty(key)) continue;
                    profile.WeaponKills.TryGetValue(key, out int existing);
                    profile.WeaponKills[key] = existing + kv.Value;
                }
            }

            if (weaponHeadshotsDelta != null)
            {
                foreach (var kv in weaponHeadshotsDelta)
                {
                    if (kv.Value <= 0 || string.IsNullOrWhiteSpace(kv.Key)) continue;
                    string key = SanitizeToken(kv.Key);
                    if (string.IsNullOrEmpty(key)) continue;
                    profile.WeaponHeadshots.TryGetValue(key, out int existing);
                    profile.WeaponHeadshots[key] = existing + kv.Value;
                }
            }

            if (!string.IsNullOrWhiteSpace(mapId) && highestWaveReached > 0)
            {
                string trimmedMapId = SanitizeToken(mapId);
                if (!string.IsNullOrEmpty(trimmedMapId))
                {
                    profile.MapHighestWave.TryGetValue(trimmedMapId, out int existingWave);
                    profile.MapHighestWave[trimmedMapId] = Math.Max(existingWave, highestWaveReached);
                }
            }
        }

        private static void ApplyMatchOutcomeToProfile(
            MetaProfileData profile,
            long baseXpToAdd,
            bool isVictoryExfil,
            long exfilBonusXpOverride,
            IReadOnlyDictionary<string, int> weaponKillsDelta,
            IReadOnlyDictionary<string, int> weaponHeadshotsDelta,
            string mapId,
            int highestWaveReached,
            float exfilDurationSeconds,
            out MatchOutcomeCommitReceipt receipt)
        {
            long safeBase = Math.Max(0L, baseXpToAdd);
            long safeBonus = isVictoryExfil ? Math.Max(0L, exfilBonusXpOverride) : 0L;
            long totalAdded = safeBase + safeBonus;

            string trimmedMapId = string.IsNullOrWhiteSpace(mapId)
                ? CoopSessionResilienceConstants.DefaultMapId
                : SanitizeToken(mapId);

            ApplyDeltas(profile, totalAdded, weaponKillsDelta, weaponHeadshotsDelta, trimmedMapId, highestWaveReached);

            bool newFastestRecord = false;
            string badgeId = string.Empty;
            float validExfilDuration = !float.IsNaN(exfilDurationSeconds) && !float.IsInfinity(exfilDurationSeconds) && exfilDurationSeconds > 0f
                ? exfilDurationSeconds
                : 0f;

            if (isVictoryExfil)
            {
                badgeId = ResolveExfilBadgeId(trimmedMapId);
                profile.MapExfilBadges.Add(badgeId);

                if (validExfilDuration > 0f)
                {
                    if (!profile.MapFastestExfilSeconds.TryGetValue(trimmedMapId, out float existingFastest) ||
                        validExfilDuration < existingFastest)
                    {
                        profile.MapFastestExfilSeconds[trimmedMapId] = validExfilDuration;
                        newFastestRecord = true;
                    }
                }
            }

            receipt = new MatchOutcomeCommitReceipt(
                isVictoryExfil,
                safeBase,
                totalAdded,
                safeBonus,
                profile.AccountXp,
                profile.AccountLevel,
                highestWaveReached,
                validExfilDuration,
                newFastestRecord,
                badgeId,
                profile.Generation);
        }

        private static void TrimSessionIdHistory(HashSet<string> sessionIds)
        {
            if (sessionIds == null || sessionIds.Count <= MaxStoredCommittedSessionIds)
                return;

            var sorted = new List<string>(sessionIds);
            sorted.Sort(StringComparer.Ordinal);
            int toRemove = sorted.Count - MaxStoredCommittedSessionIds;
            for (int i = 0; i < toRemove; i++)
                sessionIds.Remove(sorted[i]);
        }

        private bool TryReadVerifiedProfile(string filePath, ulong expectedSteamId, out MetaProfileData profile)
        {
            profile = null;
            try
            {
                string raw = File.ReadAllText(filePath, Encoding.UTF8);
                return TryParseAndVerify(raw, out profile) && profile.SteamId == expectedSteamId;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }

        private string TryQuarantinePrimary()
        {
            try
            {
                Directory.CreateDirectory(_quarantineDir);
                string qPath = Path.Combine(
                    _quarantineDir,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "corrupt_{0}_{1}.dat",
                        DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture),
                        Guid.NewGuid().ToString("N").Substring(0, 8)));
                File.Move(_primaryPath, qPath);
                return qPath;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private void TryCopyBackupToPrimary()
        {
            try
            {
                File.Copy(_backupPath, _primaryPath, overwrite: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private void EmitTelemetry(string code)
        {
            if (_telemetryCallback != null && !string.IsNullOrEmpty(code))
                _telemetryCallback.Invoke(code);
        }

        private static string SanitizeToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return value.Trim()
                .Replace('\n', '_')
                .Replace('\r', '_')
                .Replace('=', '_');
        }

        private static string SerializeCanonical(MetaProfileData p)
        {
            AccessibilityProfileSettings acc = p.Accessibility.Sanitize();
            var sb = new StringBuilder(640);
            sb.AppendFormat(CultureInfo.InvariantCulture, "SCHEMA={0}\n", p.SchemaVersion);
            sb.AppendFormat(CultureInfo.InvariantCulture, "STEAM_ID={0}\n", p.SteamId);
            sb.AppendFormat(CultureInfo.InvariantCulture, "GEN={0}\n", p.Generation);
            sb.AppendFormat(CultureInfo.InvariantCulture, "XP={0}\n", p.AccountXp);

            sb.AppendFormat(CultureInfo.InvariantCulture, "ACC_GORE={0}\n", acc.ReducedGore ? 1 : 0);
            sb.AppendFormat(CultureInfo.InvariantCulture, "ACC_CB={0}\n", (int)acc.ColorblindMode);
            sb.AppendFormat(CultureInfo.InvariantCulture, "ACC_SHAKE={0}\n", acc.ReducedCameraShake ? 1 : 0);
            sb.AppendFormat(CultureInfo.InvariantCulture, "ACC_SCALE={0:F3}\n", acc.UiScale);
            sb.AppendFormat(CultureInfo.InvariantCulture, "ACC_SUB={0}\n", acc.SubtitlesEnabled ? 1 : 0);
            sb.AppendFormat(CultureInfo.InvariantCulture, "ACC_STATIC_XHAIR={0}\n", acc.StaticCenterCrosshair ? 1 : 0);

            sb.Append("ARM_RET=").Append(SanitizeToken(p.EquippedOpticReticleId)).Append('\n');
            sb.Append("ARM_CAMO_DEF=").Append(SanitizeToken(p.EquippedDefaultCamoId)).Append('\n');
            sb.Append("ARM_TITLE=").Append(SanitizeToken(p.EquippedPlayerTitleId)).Append('\n');

            var camoKeys = new List<string>(p.EquippedWeaponCamos.Keys);
            camoKeys.Sort(StringComparer.Ordinal);
            foreach (string ck in camoKeys)
            {
                string safeKey = SanitizeToken(ck);
                string safeVal = SanitizeToken(p.EquippedWeaponCamos[ck]);
                if (!string.IsNullOrEmpty(safeKey) && !string.IsNullOrEmpty(safeVal))
                    sb.Append("ARM_CAMO:").Append(safeKey).Append('=').Append(safeVal).Append('\n');
            }

            var wKeys = new List<string>(p.WeaponKills.Keys);
            wKeys.Sort(StringComparer.Ordinal);
            foreach (string wk in wKeys)
                sb.AppendFormat(CultureInfo.InvariantCulture, "WK:{0}={1}\n", wk, p.WeaponKills[wk]);

            var whKeys = new List<string>(p.WeaponHeadshots.Keys);
            whKeys.Sort(StringComparer.Ordinal);
            foreach (string wh in whKeys)
                sb.AppendFormat(CultureInfo.InvariantCulture, "WH:{0}={1}\n", wh, p.WeaponHeadshots[wh]);

            var mKeys = new List<string>(p.MapHighestWave.Keys);
            mKeys.Sort(StringComparer.Ordinal);
            foreach (string mk in mKeys)
                sb.AppendFormat(CultureInfo.InvariantCulture, "MW:{0}={1}\n", mk, p.MapHighestWave[mk]);

            var meKeys = new List<string>(p.MapFastestExfilSeconds.Keys);
            meKeys.Sort(StringComparer.Ordinal);
            foreach (string mek in meKeys)
                sb.AppendFormat(CultureInfo.InvariantCulture, "ME:{0}={1:F3}\n", mek, p.MapFastestExfilSeconds[mek]);

            var badges = new List<string>(p.MapExfilBadges);
            badges.Sort(StringComparer.Ordinal);
            foreach (string b in badges)
                sb.Append("MB=").Append(b).Append('\n');

            var sessionIds = new List<string>(p.CommittedSessionIds);
            sessionIds.Sort(StringComparer.Ordinal);
            foreach (string sid in sessionIds)
            {
                string safeSid = SanitizeToken(sid);
                if (!string.IsNullOrEmpty(safeSid))
                    sb.Append("SID=").Append(safeSid).Append('\n');
            }

            return sb.ToString();
        }

        private static bool TryParseAndVerify(string raw, out MetaProfileData profile)
        {
            profile = null;
            if (string.IsNullOrEmpty(raw)) return false;

            int nl = raw.IndexOf('\n');
            if (nl <= 7 || !raw.StartsWith("SHA256=", StringComparison.Ordinal)) return false;

            string expectedSha = raw.Substring(7, nl - 7).Trim();
            string body = raw.Substring(nl + 1);
            string actualSha = ComputeSha256Hex(body);

            if (!string.Equals(expectedSha, actualSha, StringComparison.OrdinalIgnoreCase))
                return false;

            var parsed = new MetaProfileData();
            AccessibilityProfileSettings acc = AccessibilityProfileSettings.CreateDefault();
            string[] lines = body.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.StartsWith("SCHEMA=", StringComparison.Ordinal))
                {
                    if (!int.TryParse(line.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out int schemaVersion))
                        return false;
                    parsed.SchemaVersion = schemaVersion;
                }
                else if (line.StartsWith("STEAM_ID=", StringComparison.Ordinal))
                {
                    if (!ulong.TryParse(line.Substring(9), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong steamId))
                        return false;
                    parsed.SteamId = steamId;
                }
                else if (line.StartsWith("GEN=", StringComparison.Ordinal))
                {
                    if (!long.TryParse(line.Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out long generation))
                        return false;
                    parsed.Generation = generation;
                }
                else if (line.StartsWith("XP=", StringComparison.Ordinal))
                {
                    if (!long.TryParse(line.Substring(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out long accountXp))
                        return false;
                    parsed.AccountXp = accountXp;
                }
                else if (line.StartsWith("ACC_GORE=", StringComparison.Ordinal))
                {
                    if (!int.TryParse(line.Substring(9), NumberStyles.Integer, CultureInfo.InvariantCulture, out int gore))
                        return false;
                    acc.ReducedGore = gore != 0;
                }
                else if (line.StartsWith("ACC_CB=", StringComparison.Ordinal))
                {
                    if (!int.TryParse(line.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cb))
                        return false;
                    acc.ColorblindMode = cb >= (int)ColorblindPaletteMode.Default && cb <= (int)ColorblindPaletteMode.Tritanopia
                        ? (ColorblindPaletteMode)cb
                        : ColorblindPaletteMode.Default;
                }
                else if (line.StartsWith("ACC_SHAKE=", StringComparison.Ordinal))
                {
                    if (!int.TryParse(line.Substring(10), NumberStyles.Integer, CultureInfo.InvariantCulture, out int shake))
                        return false;
                    acc.ReducedCameraShake = shake != 0;
                }
                else if (line.StartsWith("ACC_SCALE=", StringComparison.Ordinal))
                {
                    if (!float.TryParse(line.Substring(10), NumberStyles.Float, CultureInfo.InvariantCulture, out float scale) ||
                        float.IsNaN(scale) ||
                        float.IsInfinity(scale))
                    {
                        return false;
                    }
                    acc.UiScale = scale;
                }
                else if (line.StartsWith("ACC_SUB=", StringComparison.Ordinal))
                {
                    if (!int.TryParse(line.Substring(8), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sub))
                        return false;
                    acc.SubtitlesEnabled = sub != 0;
                }
                else if (line.StartsWith("ACC_STATIC_XHAIR=", StringComparison.Ordinal))
                {
                    if (!int.TryParse(line.Substring(17), NumberStyles.Integer, CultureInfo.InvariantCulture, out int staticXhair))
                        return false;
                    acc.StaticCenterCrosshair = staticXhair != 0;
                }
                else if (line.StartsWith("ARM_RET=", StringComparison.Ordinal))
                {
                    string id = line.Substring(8).Trim();
                    parsed.EquippedOpticReticleId = string.IsNullOrEmpty(id) ? ArmoryCosmeticCatalog.DefaultReticleId : id;
                }
                else if (line.StartsWith("ARM_CAMO_DEF=", StringComparison.Ordinal))
                {
                    string id = line.Substring(13).Trim();
                    parsed.EquippedDefaultCamoId = string.IsNullOrEmpty(id) ? ArmoryCosmeticCatalog.DefaultCamoId : id;
                }
                else if (line.StartsWith("ARM_TITLE=", StringComparison.Ordinal))
                {
                    string id = line.Substring(10).Trim();
                    parsed.EquippedPlayerTitleId = string.IsNullOrEmpty(id) ? ArmoryCosmeticCatalog.DefaultTitleId : id;
                }
                else if (line.StartsWith("ARM_CAMO:", StringComparison.Ordinal))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 9)
                        return false;
                    string wKey = line.Substring(9, eq - 9).Trim();
                    string cVal = line.Substring(eq + 1).Trim();
                    if (!string.IsNullOrEmpty(wKey) && !string.IsNullOrEmpty(cVal))
                        parsed.EquippedWeaponCamos[wKey] = cVal;
                }
                else if (line.StartsWith("WK:", StringComparison.Ordinal))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 3 || !int.TryParse(line.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int kills))
                        return false;
                    parsed.WeaponKills[line.Substring(3, eq - 3)] = kills;
                }
                else if (line.StartsWith("WH:", StringComparison.Ordinal))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 3 || !int.TryParse(line.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int headshots))
                        return false;
                    parsed.WeaponHeadshots[line.Substring(3, eq - 3)] = headshots;
                }
                else if (line.StartsWith("MW:", StringComparison.Ordinal))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 3 || !int.TryParse(line.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int highestWave))
                        return false;
                    parsed.MapHighestWave[line.Substring(3, eq - 3)] = highestWave;
                }
                else if (line.StartsWith("ME:", StringComparison.Ordinal))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 3 ||
                        !float.TryParse(line.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float fastestExfil) ||
                        float.IsNaN(fastestExfil) ||
                        float.IsInfinity(fastestExfil) ||
                        fastestExfil <= 0f)
                    {
                        return false;
                    }
                    parsed.MapFastestExfilSeconds[line.Substring(3, eq - 3)] = fastestExfil;
                }
                else if (line.StartsWith("MB=", StringComparison.Ordinal))
                {
                    parsed.MapExfilBadges.Add(line.Substring(3));
                }
                else if (line.StartsWith("SID=", StringComparison.Ordinal))
                {
                    string sid = line.Substring(4).Trim();
                    if (!string.IsNullOrEmpty(sid))
                        parsed.CommittedSessionIds.Add(sid);
                }
            }

            if (parsed.SteamId == 0UL) return false;
            parsed.Accessibility = acc.Sanitize();
            profile = parsed;
            return true;
        }

        private static string ComputeSha256Hex(string input)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(64);
                for (int i = 0; i < bytes.Length; i++)
                    sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }

    internal static class MatchOutcomeCommitReceiptExtensions
    {
        public static MatchOutcomeCommitReceipt WithProfileGeneration(this MatchOutcomeCommitReceipt src, long generation)
        {
            return new MatchOutcomeCommitReceipt(
                src.IsVictoryExfil,
                src.BaseXp,
                src.FinalXp,
                src.BonusXp,
                src.AccountXpAfter,
                src.AccountLevelAfter,
                src.HighestWaveReached,
                src.ExfilDurationSeconds,
                src.NewFastestExfilRecord,
                src.ExfilBadgeId,
                generation);
        }
    }
}
