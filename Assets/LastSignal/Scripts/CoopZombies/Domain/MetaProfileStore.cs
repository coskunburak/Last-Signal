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
        public Dictionary<string, int> MapHighestWave { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public HashSet<string> MapExfilBadges { get; } = new HashSet<string>(StringComparer.Ordinal);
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

            File.WriteAllText(_tempPath, envelope, Encoding.UTF8);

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

            SaveAtomic(profile);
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

            var mKeys = new List<string>(p.MapHighestWave.Keys);
            mKeys.Sort(StringComparer.Ordinal);
            foreach (string mk in mKeys)
                sb.AppendFormat(CultureInfo.InvariantCulture, "MW:{0}={1}\n", mk, p.MapHighestWave[mk]);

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
                    parsed.SchemaVersion = int.Parse(line.Substring(7), CultureInfo.InvariantCulture);
                else if (line.StartsWith("STEAM_ID=", StringComparison.Ordinal))
                    parsed.SteamId = ulong.Parse(line.Substring(9), CultureInfo.InvariantCulture);
                else if (line.StartsWith("GEN=", StringComparison.Ordinal))
                    parsed.Generation = long.Parse(line.Substring(4), CultureInfo.InvariantCulture);
                else if (line.StartsWith("XP=", StringComparison.Ordinal))
                    parsed.AccountXp = long.Parse(line.Substring(3), CultureInfo.InvariantCulture);
                else if (line.StartsWith("WK:", StringComparison.Ordinal))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 3)
                        parsed.WeaponKills[line.Substring(3, eq - 3)] = int.Parse(line.Substring(eq + 1), CultureInfo.InvariantCulture);
                }
                else if (line.StartsWith("MW:", StringComparison.Ordinal))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 3)
                        parsed.MapHighestWave[line.Substring(3, eq - 3)] = int.Parse(line.Substring(eq + 1), CultureInfo.InvariantCulture);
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
