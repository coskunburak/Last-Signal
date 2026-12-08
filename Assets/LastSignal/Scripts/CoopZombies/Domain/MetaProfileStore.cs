using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LastSignal.CoopZombies.Domain
{
    public sealed class MetaProfileData
    {
        public int SchemaVersion { get; set; } = 1;
        public ulong SteamId { get; set; }
        public long Generation { get; set; }
        public long AccountXp { get; set; }
        public int AccountLevel => 1 + (int)(AccountXp / 1000L);
        public Dictionary<string, int> WeaponKills { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, int> WeaponHeadshots { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, int> MapHighestWave { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, float> MapFastestExfilSeconds { get; } = new Dictionary<string, float>(StringComparer.Ordinal);
        public HashSet<string> MapExfilBadges { get; } = new HashSet<string>(StringComparer.Ordinal);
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

        public ProfileLoadResult(ProfileLoadStatus status, MetaProfileData profile, string quarantinedFilePath = null)
        {
            Status = status;
            Profile = profile;
            QuarantinedFilePath = quarantinedFilePath;
        }
    }

    /// <summary>
    /// Atomic 2-phase SHA-256 Meta-Profile Store with corrupted payload quarantine and backup rollback
    /// (LS-DOC-17, REQ-SAV-001). Uses pure .NET Standard 2.1 APIs for Unity & standalone compatibility.
    /// </summary>
    public sealed class MetaProfileStore
    {
        private readonly string _directoryPath;
        private readonly string _primaryPath;
        private readonly string _backupPath;
        private readonly string _tempPath;
        private readonly string _quarantineDir;

        public MetaProfileStore(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                throw new ArgumentException("Directory path cannot be empty.", nameof(directoryPath));
            _directoryPath = directoryPath;
            _primaryPath = Path.Combine(directoryPath, "meta_profile.dat");
            _backupPath = Path.Combine(directoryPath, "meta_profile.bak");
            _tempPath = Path.Combine(directoryPath, "meta_profile.tmp");
            _quarantineDir = Path.Combine(directoryPath, "quarantine");
        }

        public void SaveAtomic(MetaProfileData profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            Directory.CreateDirectory(_directoryPath);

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
                if (File.Exists(_backupPath)) File.Delete(_backupPath);
                File.Move(_primaryPath, _backupPath);
            }

            File.Move(_tempPath, _primaryPath);
        }

        public ProfileLoadResult LoadOrRecover(SteamAccountId accountId)
        {
            if (File.Exists(_primaryPath))
            {
                string primaryRaw = File.ReadAllText(_primaryPath, Encoding.UTF8);
                if (TryParseAndVerify(primaryRaw, out var primaryProfile) && primaryProfile.SteamId == accountId.Value)
                    return new ProfileLoadResult(ProfileLoadStatus.LoadedPrimary, primaryProfile);

                // Primary corrupted or tampered -> quarantine and attempt backup rollback
                Directory.CreateDirectory(_quarantineDir);
                string qPath = Path.Combine(_quarantineDir, $"corrupt_{DateTime.UtcNow:yyyyMMddHHmmssfff}.dat");
                File.Move(_primaryPath, qPath);

                if (File.Exists(_backupPath))
                {
                    string backupRaw = File.ReadAllText(_backupPath, Encoding.UTF8);
                    if (TryParseAndVerify(backupRaw, out var backupProfile) && backupProfile.SteamId == accountId.Value)
                    {
                        File.Copy(_backupPath, _primaryPath, overwrite: true);
                        return new ProfileLoadResult(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary, backupProfile, qPath);
                    }
                }

                var freshAfterCorrupt = new MetaProfileData { SteamId = accountId.Value };
                return new ProfileLoadResult(ProfileLoadStatus.CreatedFresh, freshAfterCorrupt, qPath);
            }

            if (File.Exists(_backupPath))
            {
                string backupRaw = File.ReadAllText(_backupPath, Encoding.UTF8);
                if (TryParseAndVerify(backupRaw, out var backupProfile) && backupProfile.SteamId == accountId.Value)
                {
                    File.Copy(_backupPath, _primaryPath, overwrite: true);
                    return new ProfileLoadResult(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary, backupProfile);
                }
            }

            return new ProfileLoadResult(ProfileLoadStatus.CreatedFresh, new MetaProfileData { SteamId = accountId.Value });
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
            if (earnedXp > 0) profile.AccountXp += earnedXp;

            if (weaponKillsDelta != null)
            {
                foreach (var kv in weaponKillsDelta)
                {
                    if (kv.Value <= 0 || string.IsNullOrWhiteSpace(kv.Key)) continue;
                    profile.WeaponKills.TryGetValue(kv.Key, out int existing);
                    profile.WeaponKills[kv.Key] = existing + kv.Value;
                }
            }

            if (weaponHeadshotsDelta != null)
            {
                foreach (var kv in weaponHeadshotsDelta)
                {
                    if (kv.Value <= 0 || string.IsNullOrWhiteSpace(kv.Key)) continue;
                    profile.WeaponHeadshots.TryGetValue(kv.Key, out int existing);
                    profile.WeaponHeadshots[kv.Key] = existing + kv.Value;
                }
            }

            if (!string.IsNullOrWhiteSpace(mapId) && highestWaveReached > 0)
            {
                string trimmedMapId = mapId.Trim();
                profile.MapHighestWave.TryGetValue(trimmedMapId, out int existingWave);
                profile.MapHighestWave[trimmedMapId] = Math.Max(existingWave, highestWaveReached);
            }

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

            long safeBase = Math.Max(0L, baseXpToAdd);
            long safeBonus = isVictoryExfil ? Math.Max(0L, exfilBonusXpOverride) : 0L;
            long totalAdded = safeBase + safeBonus;
            if (totalAdded > 0L)
                profile.AccountXp += totalAdded;

            if (weaponKillsDelta != null)
            {
                foreach (var kv in weaponKillsDelta)
                {
                    if (kv.Value <= 0 || string.IsNullOrWhiteSpace(kv.Key)) continue;
                    profile.WeaponKills.TryGetValue(kv.Key, out int existing);
                    profile.WeaponKills[kv.Key] = existing + kv.Value;
                }
            }

            if (weaponHeadshotsDelta != null)
            {
                foreach (var kv in weaponHeadshotsDelta)
                {
                    if (kv.Value <= 0 || string.IsNullOrWhiteSpace(kv.Key)) continue;
                    profile.WeaponHeadshots.TryGetValue(kv.Key, out int existing);
                    profile.WeaponHeadshots[kv.Key] = existing + kv.Value;
                }
            }

            string trimmedMapId = string.IsNullOrWhiteSpace(mapId)
                ? CoopSessionResilienceConstants.DefaultMapId
                : mapId.Trim();

            if (highestWaveReached > 0)
            {
                profile.MapHighestWave.TryGetValue(trimmedMapId, out int existingWave);
                profile.MapHighestWave[trimmedMapId] = Math.Max(existingWave, highestWaveReached);
            }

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

            SaveAtomic(profile);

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
            return profile;
        }

        private static string SerializeCanonical(MetaProfileData p)
        {
            var sb = new StringBuilder(512);
            sb.AppendFormat(CultureInfo.InvariantCulture, "SCHEMA={0}\n", p.SchemaVersion);
            sb.AppendFormat(CultureInfo.InvariantCulture, "STEAM_ID={0}\n", p.SteamId);
            sb.AppendFormat(CultureInfo.InvariantCulture, "GEN={0}\n", p.Generation);
            sb.AppendFormat(CultureInfo.InvariantCulture, "XP={0}\n", p.AccountXp);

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
            }

            if (parsed.SteamId == 0UL) return false;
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
}
