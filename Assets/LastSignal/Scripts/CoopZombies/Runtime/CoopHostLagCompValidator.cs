using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Host-authoritative S023 lag-compensation validator.
    /// Records up to 40 standing/crawler zombie hitbox frames per 30 Hz tick and rewinds/interpolates
    /// hitboxes strictly clamped to &lt;= 200 ms to resolve HitZone, damage, AmmoMod, and DismemberMask.
    /// </summary>
    public sealed class CoopHostLagCompValidator
    {
        public const int DefaultSafeEnvironmentMask = ~(1 << 2) & ~(1 << 29);
        public const float SwarmGraceDistanceMeters = 0.45f;

        private readonly ZombieHitboxFrame[] _recordScratch = new ZombieHitboxFrame[CoopSnapshotCodec.MaxZombies];
        private readonly RaycastHit[] _envHitBuffer = new RaycastHit[16];
        private readonly int[] _pelletHitEntityIds = new int[8];

        private LagCompensationBuffer _buffer;
        private BalanceCatalog _catalog;
        private CoopZombieMatchController _matchController;
        private Func<int, CoopZombieAgent> _agentLookup;
        private Func<uint> _serverTickProvider;
        private CoopAmmoModProcessor _ammoModProcessorOverride;
        private CoopArcDisruptorWeapon _arcDisruptorWeapon;
        private int _environmentMask = DefaultSafeEnvironmentMask;
        private float _tickDeltaSeconds = CoopSnapshotCodec.FixedTickStepSeconds;

        public LagCompensationBuffer Buffer => _buffer;
        public long TotalShotsValidated { get; private set; }
        public long TotalHitsConfirmed { get; private set; }
        public long TotalHeadshotsConfirmed { get; private set; }
        public long TotalLegSeversConfirmed { get; private set; }
        public long TotalClampedRewinds { get; private set; }
        public float LastRewindSeconds { get; private set; }
        public int LastRewoundTick { get; private set; }
        public bool LastWasClamped { get; private set; }

        public CoopHostLagCompValidator()
            : this(new LagCompensationBuffer(LagCompensationBuffer.DefaultCapacityTicks), BalanceCatalog.CreateDefaultV2())
        {
        }

        public CoopHostLagCompValidator(
            LagCompensationBuffer buffer,
            BalanceCatalog catalog = null,
            CoopZombieMatchController matchController = null,
            Func<int, CoopZombieAgent> agentLookup = null,
            Func<uint> serverTickProvider = null,
            CoopAmmoModProcessor ammoModProcessor = null,
            int environmentMask = DefaultSafeEnvironmentMask)
        {
            Configure(
                buffer,
                catalog,
                matchController,
                agentLookup,
                serverTickProvider,
                ammoModProcessor,
                environmentMask);
        }

        public void Configure(
            LagCompensationBuffer buffer,
            BalanceCatalog catalog = null,
            CoopZombieMatchController matchController = null,
            Func<int, CoopZombieAgent> agentLookup = null,
            Func<uint> serverTickProvider = null,
            CoopAmmoModProcessor ammoModProcessor = null,
            int environmentMask = DefaultSafeEnvironmentMask,
            float tickDeltaSeconds = CoopSnapshotCodec.FixedTickStepSeconds)
        {
            _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
            _catalog = catalog ?? BalanceCatalog.CreateDefaultV2();
            _matchController = matchController;
            _agentLookup = agentLookup;
            _serverTickProvider = serverTickProvider;
            _ammoModProcessorOverride = ammoModProcessor;
            _environmentMask = environmentMask == 0 ? DefaultSafeEnvironmentMask : environmentMask;
            _tickDeltaSeconds = tickDeltaSeconds > 0f && !float.IsNaN(tickDeltaSeconds)
                ? tickDeltaSeconds
                : CoopSnapshotCodec.FixedTickStepSeconds;
        }

        public void SetEnvironmentMask(int environmentMask)
        {
            _environmentMask = environmentMask == 0 ? DefaultSafeEnvironmentMask : environmentMask;
        }

        public int RecordHostTick(uint serverTick, IReadOnlyList<CoopZombieAgent> activeAgents)
        {
            if (_buffer == null)
                return 0;

            using (CoopProfilerMarkers.LagCompRecordFrame.Auto())
            {
                int count = 0;
                if (activeAgents != null)
                {
                    int limit = activeAgents.Count;
                    for (int i = 0; i < limit && count < _recordScratch.Length; i++)
                    {
                        CoopZombieAgent agent = activeAgents[i];
                        if (agent == null || agent.IsDead)
                            continue;

                        _recordScratch[count++] = agent.CaptureLagCompHitboxFrame();
                    }
                }

                _buffer.RecordTick(unchecked((int)serverTick), new ReadOnlySpan<ZombieHitboxFrame>(_recordScratch, 0, count));
                return count;
            }
        }

        public bool ValidateShot(in FireCommandPacket cmd, float clientRttMs, out BallisticHitResult hit)
        {
            return ValidateShot(in cmd, clientRttMs, out hit, out _, out _, out _);
        }

        public bool ValidateShot(
            in FireCommandPacket cmd,
            float clientRttMs,
            out BallisticHitResult hit,
            out HitConfirmPacket confirmPacket,
            out LimbSeverPacket severPacket,
            out bool hasLimbSever)
        {
            hit = default;
            severPacket = default;
            hasLimbSever = false;
            TotalShotsValidated++;

            if (_buffer == null ||
                !cmd.Origin.IsFinite ||
                !cmd.Direction.IsFinite ||
                cmd.Direction.LengthSq <= 1e-8f)
            {
                confirmPacket = new HitConfirmPacket(cmd.ShotId, 0, confirmed: false, isHeadshot: false, signalPointsDelta: 0);
                return false;
            }

            using (CoopProfilerMarkers.LagCompRewind.Auto())
            {
                EnsureCatalog();

                int currentServerTick = ResolveCurrentServerTick();
                LagCompRewindWindow rewindWindow = LagCompensationBuffer.ComputeRewindWindow(
                    currentServerTick,
                    cmd.ClientTick,
                    clientRttMs,
                    _tickDeltaSeconds,
                    cmd.SubTickAlpha);

                LastRewindSeconds = rewindWindow.ClampedRewindSeconds;
                LastRewoundTick = (int)Math.Round(rewindWindow.TargetServerTickExact);
                LastWasClamped = rewindWindow.WasClamped;
                if (rewindWindow.WasClamped)
                    TotalClampedRewinds++;

                WeaponId weaponId = CoopWeaponIndexMap.FromByte(cmd.WeaponIndex);
                WeaponSpec weaponSpec = _catalog.Weapons.TryGetValue(weaponId, out WeaponSpec foundSpec)
                    ? foundSpec
                    : _catalog.Weapons[CoopWeaponLoadout.StarterWeaponId];
                WeaponBallisticsSpec ballistics = _catalog.GetBallistics(weaponSpec.Id);

                ResolveAuthoritativePerks(cmd, out bool hasDeadEye, out bool hasHollowPoint);
                int bodyDamage = ComputeEffectiveWeaponDamage(weaponSpec, cmd.OverclockTier, isHeadshot: false, hasHollowPoint);
                int headshotDamage = ComputeEffectiveWeaponDamage(weaponSpec, cmd.OverclockTier, isHeadshot: true, hasHollowPoint);

                int pellets = ballistics.PelletCount > 0 ? ballistics.PelletCount : 1;
                int perPelletBody = Mathf.Max(1, bodyDamage / pellets);
                int perPelletHead = Mathf.Max(1, headshotDamage / pellets);
                float spreadDeg = ballistics.GetEffectiveSpreadDegrees(cmd.IsAiming, hasDeadEye);
                float maxRange = ballistics.MaxRangeMeters;
                if (cmd.MaxRangeMeters > 0f && !float.IsNaN(cmd.MaxRangeMeters) && !float.IsInfinity(cmd.MaxRangeMeters))
                    maxRange = Mathf.Min(maxRange, cmd.MaxRangeMeters);

                int maxPenetration = ballistics.GetEffectivePenetration(cmd.OverclockTier);
                int maxTargetsPerPellet = Mathf.Min(_pelletHitEntityIds.Length, 1 + Mathf.Max(0, maxPenetration));

                Vec3 forward = cmd.Direction.Normalized();
                BuildBasis(forward, out Vec3 right, out Vec3 up);
                uint shotSeed = unchecked((uint)cmd.ShotId);

                HitFeedbackTier bestTier = HitFeedbackTier.None;
                int bestEntityId = 0;
                bool bestIsHeadshot = false;
                bool bestIsArmorDeflect = false;
                bool bestKilled = false;
                bool bestPenetrated = false;
                bool bestDismembered = false;
                bool bestHeadPopped = false;
                bool bestConvertedToCrawler = false;
                byte bestDismemberMask = DismemberFlags.None;
                float bestDistance = maxRange;
                HitZoneKind bestZone = HitZoneKind.Torso;
                Vec3 bestPoint = cmd.Origin + forward * maxRange;
                Vec3 bestNormal = forward * -1f;
                int bestRewoundTick = LastRewoundTick;
                int totalSpDelta = 0;
                bool anyConfirmed = false;

                for (int p = 0; p < pellets; p++)
                {
                    Vec3 pelletDir = forward;
                    if (spreadDeg > 0f)
                    {
                        DeterministicBallisticsPrng.ComputePelletSpreadRadians(
                            shotSeed,
                            p,
                            spreadDeg,
                            out float yawRad,
                            out float pitchRad);
                        pelletDir = (forward + right * yawRad + up * pitchRad).Normalized();
                    }

                    float envLimit = ResolveEnvironmentLimit(cmd.Origin, pelletDir, maxRange);
                    int recordedForPellet = 0;

                    for (int pass = 0; pass < maxTargetsPerPellet; pass++)
                    {
                        ReadOnlySpan<int> ignoreSlice = recordedForPellet > 0
                            ? new ReadOnlySpan<int>(_pelletHitEntityIds, 0, recordedForPellet)
                            : ReadOnlySpan<int>.Empty;

                        LagCompHitResult lagHit = _buffer.ValidateShotInterpolated(
                            cmd.ClientTick,
                            currentServerTick,
                            clientRttMs,
                            _tickDeltaSeconds,
                            cmd.Origin,
                            pelletDir,
                            maxRange,
                            cmd.SubTickAlpha,
                            ignoreSlice);

                        bestRewoundTick = lagHit.RewoundServerTick;
                        if (!lagHit.Hit)
                            break;

                        // Respect solid world geometry unless within 0.45 m Swarm Grace close-quarters radius.
                        if (lagHit.Distance > envLimit && lagHit.Distance > SwarmGraceDistanceMeters)
                            break;

                        if (recordedForPellet < _pelletHitEntityIds.Length)
                            _pelletHitEntityIds[recordedForPellet++] = lagHit.EntityId;

                        CoopZombieAgent agent = ResolveAgent(lagHit.EntityId);
                        if (agent == null || agent.IsDead)
                            continue;

                        bool isPenetrated = pass > 0;
                        HitZoneKind zone = lagHit.HitZone;
                        bool isArmorDeflect = agent.IsArmoredTorsoHit(zone, cmd.AmmoMod);
                        int baseZoneDamage = zone == HitZoneKind.Head ? perPelletHead : perPelletBody;
                        float zoneMultiplier = (agent.Archetype == ZombieArchetype.ArmoredRiot &&
                                                (zone == HitZoneKind.ArmorVest || zone == HitZoneKind.Torso))
                            ? BalanceCatalog.ComputeArmoredTorsoDamageMultiplier(!isArmorDeflect, hasHollowPoint)
                            : (zone == HitZoneKind.Head
                                ? 1.0f
                                : CoopDismembermentState.GetZoneDamageMultiplier(zone, isArmorDeflect));

                        HitZoneKind feedbackZone = (agent.Archetype == ZombieArchetype.ArmoredRiot &&
                                                    zone == HitZoneKind.ArmorVest &&
                                                    !isArmorDeflect)
                            ? HitZoneKind.Torso
                            : zone;

                        int zoneDamage = Mathf.Max(1, Mathf.RoundToInt(baseZoneDamage * zoneMultiplier));
                        int appliedDamage = isPenetrated ? Mathf.Max(1, Mathf.RoundToInt(zoneDamage * 0.75f)) : zoneDamage;
                        bool isHeadshot = feedbackZone == HitZoneKind.Head || feedbackZone == HitZoneKind.BossNodule;

                        CoopAmmoModProcessor ammoModProcessor = ResolveAmmoModProcessor();
                        bool hasAmmoModProcessor = ammoModProcessor != null;
                        AmmoModType directMod = (cmd.AmmoMod == AmmoModType.CryoSlow && hasAmmoModProcessor)
                            ? AmmoModType.None
                            : cmd.AmmoMod;

                        Vector3 hitPointUnity = ToUnity(lagHit.HitPoint);
                        Vector3 pelletDirUnity = ToUnity(pelletDir);

                        bool killed = agent.ApplyDamage(
                            appliedDamage,
                            feedbackZone,
                            isHeadshot,
                            directMod,
                            attacker: ResolveAttackerController(cmd.PlayerSlot),
                            hitPointUnity,
                            pelletDirUnity,
                            out DismemberHitOutcome outcome,
                            attackerSlot: cmd.PlayerSlot,
                            out int awardedSp);

                        if (awardedSp == 0 && _matchController == null)
                        {
                            awardedSp = killed
                                ? (isHeadshot ? BalanceCatalog.HeadshotKillSpReward : BalanceCatalog.BodyKillSpReward)
                                : BalanceCatalog.MeleeHitSpReward;
                        }

                        if (cmd.AmmoMod != AmmoModType.None && hasAmmoModProcessor)
                            ammoModProcessor.OnZombieHit(cmd.AmmoMod, agent, appliedDamage, Time.time);

                        totalSpDelta += awardedSp;
                        HitFeedbackTier tier = HitFeedbackTierResolver.Resolve(
                            hit: true,
                            killedOrDismembered: killed || outcome.LimbSevered || outcome.HeadPopped,
                            zone: feedbackZone,
                            armorMitigated: isArmorDeflect);

                        if (outcome.LimbSevered || outcome.ConvertedToCrawler || outcome.HeadPopped)
                        {
                            hasLimbSever = true;
                            severPacket = new LimbSeverPacket(
                                lagHit.EntityId,
                                outcome.ResultingDismemberMask,
                                outcome.ConvertedToCrawler,
                                feedbackZone,
                                lagHit.HitPoint,
                                pelletDir);

                            if (outcome.ConvertedToCrawler ||
                                (outcome.NewlySeveredFlag & DismemberFlags.AllLegs) != 0)
                            {
                                TotalLegSeversConfirmed++;
                            }
                        }

                        bool promoteBest = !anyConfirmed ||
                                           tier > bestTier ||
                                           (tier == bestTier && isHeadshot && !bestIsHeadshot) ||
                                           (tier == bestTier && isHeadshot == bestIsHeadshot && lagHit.Distance < bestDistance);

                        if (promoteBest)
                        {
                            bestTier = tier;
                            bestEntityId = lagHit.EntityId;
                            bestIsHeadshot = isHeadshot;
                            bestIsArmorDeflect = isArmorDeflect;
                            bestKilled = killed;
                            bestPenetrated = isPenetrated;
                            bestDismembered = outcome.LimbSevered;
                            bestHeadPopped = outcome.HeadPopped;
                            bestConvertedToCrawler = outcome.ConvertedToCrawler;
                            bestDismemberMask = outcome.ResultingDismemberMask;
                            bestDistance = lagHit.Distance;
                            bestZone = feedbackZone;
                            bestPoint = lagHit.HitPoint;
                            bestNormal = lagHit.HitNormal;
                            bestRewoundTick = lagHit.RewoundServerTick;
                        }

                        anyConfirmed = true;
                    }
                }

                if (!anyConfirmed)
                {
                    confirmPacket = new HitConfirmPacket(
                        cmd.ShotId,
                        targetEntityId: 0,
                        confirmed: false,
                        isHeadshot: false,
                        signalPointsDelta: 0,
                        hitTier: HitFeedbackTier.None,
                        hitZone: HitZoneKind.Torso,
                        dismemberMask: DismemberFlags.None,
                        killed: false,
                        dismembered: false,
                        headPopped: false,
                        isArmorDeflect: false,
                        wasRewindClamped: rewindWindow.WasClamped,
                        hitPoint: bestPoint,
                        hitNormal: bestNormal,
                        rewoundServerTick: bestRewoundTick);
                    return false;
                }

                TotalHitsConfirmed++;
                if (bestIsHeadshot)
                    TotalHeadshotsConfirmed++;

                if (string.Equals(weaponId.Value, BalanceCatalog.ArcDisruptorWeaponId, StringComparison.Ordinal))
                {
                    CoopZombieAgent primaryArcAgent = ResolveAgent(bestEntityId);
                    CoopArcDisruptorWeapon arcWeapon = ResolveArcDisruptorWeapon();
                    if (primaryArcAgent != null && arcWeapon != null)
                    {
                        arcWeapon.ExecuteChainFromPrimary(
                            primaryArcAgent,
                            ToUnity(cmd.Origin),
                            ToUnity(bestPoint),
                            cmd.OverclockTier,
                            ResolveAttackerController(cmd.PlayerSlot),
                            cmd.PlayerSlot,
                            unchecked((uint)cmd.ShotId),
                            applyPrimaryDamage: false,
                            out _);
                    }
                }

                hit = new BallisticHitResult(
                    hit: true,
                    zombieEntityId: bestEntityId,
                    isHeadshot: bestIsHeadshot,
                    isArmorDeflect: bestIsArmorDeflect,
                    killed: bestKilled,
                    distanceMeters: bestDistance,
                    isPenetrated: bestPenetrated,
                    point: ToUnity(bestPoint),
                    normal: ToUnity(bestNormal),
                    hitZone: bestZone,
                    isEnvironmentHit: false,
                    dismembered: bestDismembered,
                    headPopped: bestHeadPopped,
                    dismemberMask: bestDismemberMask,
                    convertedToCrawler: bestConvertedToCrawler,
                    hitTier: bestTier,
                    signalPointsDelta: totalSpDelta,
                    rewoundServerTick: bestRewoundTick,
                    wasRewindClamped: rewindWindow.WasClamped);

                confirmPacket = new HitConfirmPacket(
                    cmd.ShotId,
                    bestEntityId,
                    confirmed: true,
                    bestIsHeadshot,
                    totalSpDelta,
                    bestTier,
                    bestZone,
                    bestDismemberMask,
                    bestKilled,
                    bestDismembered,
                    bestHeadPopped,
                    bestIsArmorDeflect,
                    rewindWindow.WasClamped,
                    bestPoint,
                    bestNormal,
                    bestRewoundTick);
                return true;
            }
        }

        private void EnsureCatalog()
        {
            if (_catalog == null)
                _catalog = BalanceCatalog.CreateDefaultV2();
        }

        private int ResolveCurrentServerTick()
        {
            if (_serverTickProvider != null)
                return unchecked((int)_serverTickProvider());

            if (_matchController != null)
                return unchecked((int)_matchController.CurrentSimulationTick);

            return Math.Max(0, _buffer.LatestRecordedTick);
        }

        private void ResolveAuthoritativePerks(in FireCommandPacket cmd, out bool hasDeadEye, out bool hasHollowPoint)
        {
            if (_matchController != null &&
                _matchController.Escrow != null &&
                cmd.PlayerSlot >= 1 &&
                cmd.PlayerSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                var pid = new MatchPlayerId(cmd.PlayerSlot);
                if (_matchController.Escrow.HasPlayer(pid))
                {
                    PlayerMatchLedger ledger = _matchController.Escrow.GetPlayer(pid);
                    hasDeadEye = ledger.HasPerk(PerkType.DeadEye);
                    hasHollowPoint = ledger.HasPerk(PerkType.HollowPoint);
                    return;
                }
            }

            hasDeadEye = cmd.HasDeadEye;
            hasHollowPoint = cmd.HasHollowPoint;
        }

        private static int ComputeEffectiveWeaponDamage(
            WeaponSpec spec,
            OverclockTier overclockTier,
            bool isHeadshot,
            bool hasHollowPoint)
        {
            float dmg = spec.BodyDamage * BalanceCatalog.GetOverclockDamageMultiplier(overclockTier);
            if (isHeadshot)
            {
                float headMult = spec.HeadshotMultiplier;
                if (hasHollowPoint)
                    headMult *= 1.25f;
                dmg *= headMult;
            }

            return Math.Max(1, (int)Math.Round(dmg, MidpointRounding.AwayFromZero));
        }

        private float ResolveEnvironmentLimit(Vec3 origin, Vec3 dir, float maxRange)
        {
            Vector3 uOrigin = ToUnity(origin);
            Vector3 uDir = ToUnity(dir);
            int rawCount = Physics.RaycastNonAlloc(
                uOrigin,
                uDir,
                _envHitBuffer,
                maxRange,
                _environmentMask,
                QueryTriggerInteraction.Ignore);

            float minEnvDist = maxRange;
            for (int i = 0; i < rawCount; i++)
            {
                RaycastHit candidate = _envHitBuffer[i];
                if (candidate.collider == null)
                    continue;
                if (candidate.collider.GetComponent<CoopZombieHitbox>() != null ||
                    candidate.collider.GetComponentInParent<CoopZombieAgent>() != null ||
                    candidate.collider.GetComponentInParent<CoopPlayerController>() != null)
                {
                    continue;
                }

                if (candidate.distance < minEnvDist)
                    minEnvDist = candidate.distance;
            }

            return minEnvDist;
        }

        private CoopZombieAgent ResolveAgent(int entityId)
        {
            if (_agentLookup != null)
                return _agentLookup(entityId);

            return _matchController != null ? _matchController.FindActiveAgentByEntityId(entityId) : null;
        }

        private CoopAmmoModProcessor ResolveAmmoModProcessor()
        {
            if (_ammoModProcessorOverride != null)
                return _ammoModProcessorOverride;

            return _matchController != null && _matchController.LocalPlayer != null
                ? _matchController.LocalPlayer.AmmoModProcessor
                : null;
        }

        private CoopArcDisruptorWeapon ResolveArcDisruptorWeapon()
        {
            if (_arcDisruptorWeapon != null)
                return _arcDisruptorWeapon;

            if (_matchController != null)
            {
                _arcDisruptorWeapon = _matchController.GetComponent<CoopArcDisruptorWeapon>();
                if (_arcDisruptorWeapon == null && _matchController.LocalPlayer != null)
                    _arcDisruptorWeapon = _matchController.LocalPlayer.GetComponent<CoopArcDisruptorWeapon>();
            }
            return _arcDisruptorWeapon;
        }

        private CoopPlayerController ResolveAttackerController(byte playerSlot)
        {
            if (_matchController != null &&
                _matchController.LocalPlayer != null &&
                _matchController.LocalPlayerId.Slot == playerSlot)
            {
                return _matchController.LocalPlayer;
            }

            return null;
        }

        private static Vector3 ToUnity(Vec3 v) => new Vector3(v.X, v.Y, v.Z);

        private static void BuildBasis(Vec3 forward, out Vec3 right, out Vec3 up)
        {
            Vec3 refUp = Math.Abs(forward.Y) > 0.99f ? new Vec3(0f, 0f, 1f) : new Vec3(0f, 1f, 0f);
            right = Cross(refUp, forward).Normalized();
            up = Cross(forward, right).Normalized();
        }

        private static Vec3 Cross(Vec3 a, Vec3 b)
        {
            return new Vec3(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }
    }
}
