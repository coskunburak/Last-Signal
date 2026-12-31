using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEngine;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// Concrete S005-S007 adapter implementing ICoopWeaponDriver inside LastSignal.CoopZombies.Bridge,
    /// keeping LastSignal.CoopZombies.Runtime free of direct LastSignal.Runtime assembly references.
    /// </summary>
    public sealed class WeaponRuntimeAdapter : MonoBehaviour, ICoopWeaponDriver, ICoopWeaponDriverBinder, ICoopQuickMeleeDriver, ICoopShotFeedbackRegistrar, ICoopMaxAmmoResettable
    {
        [SerializeField] private WeaponController _optionalLegacyWeaponController;
        [SerializeField] private WeaponRecoilController _optionalRecoilController;
        [SerializeField] private int _hitMask = CoopBallisticsResolver.DefaultSafeHitMask;

        private readonly CoopBallisticsResolver _ballistics = new CoopBallisticsResolver();
        private readonly CoopQuickMeleeResolver _quickMelee = new CoopQuickMeleeResolver();
        private readonly ICoopShotFeedbackSink[] _shotFeedbackSinks = new ICoopShotFeedbackSink[4];

        private BalanceCatalog _catalog;
        private CoopWeaponLoadout _loadout;
        private PlayerMatchLedger _ledger;
        private CoopPlayerController _owner;

        private float _fireCooldownRemaining;
        private float _recoilPitchDegrees;
        private float _recoilYawDegrees;
        private bool _isAiming;
        private bool _tickedExternallyThisFrame;
        private bool _lastReloadActive;
        private MechanicalReloadStage _lastReloadStage = MechanicalReloadStage.Ready;
        private bool _lastReloadWasEmpty;

        public WeaponId ActiveWeaponId => _loadout?.ActiveSlot?.Spec != null
            ? _loadout.ActiveSlot.Spec.Id
            : CoopWeaponLoadout.StarterWeaponId;

        public bool IsReloading => _loadout?.ActiveSlot != null && _loadout.ActiveSlot.IsReloading;

        public byte CurrentReloadStage => _loadout?.ActiveSlot != null
            ? (byte)_loadout.ActiveSlot.ActiveReloadStage
            : (byte)MechanicalReloadStage.Ready;

        public byte SavedReloadStage => _loadout?.ActiveSlot != null
            ? (byte)_loadout.ActiveSlot.SavedReloadStage
            : (byte)MechanicalReloadStage.Ready;

        public float CurrentRecoilPitchDegrees => _recoilPitchDegrees;
        public float CurrentRecoilYawDegrees => _recoilYawDegrees;
        public float CurrentSpreadDegrees
        {
            get
            {
                if (_catalog == null || _loadout?.ActiveSlot?.Spec == null)
                    return 0f;
                WeaponBallisticsSpec ballistics = _catalog.GetBallistics(_loadout.ActiveSlot.Spec.Id);
                bool hasDeadEye = _ledger != null && _ledger.HasPerk(PerkType.DeadEye);
                return ballistics.GetEffectiveSpreadDegrees(_isAiming, hasDeadEye) + (_recoilPitchDegrees * 0.5f);
            }
        }
        public bool IsActiveWeaponAutomatic => IsAutomaticWeapon(ActiveWeaponId);
        public Vector3 LastImpactPoint => _quickMelee.LastImpactPoint;
        public CoopBallisticsResolver Ballistics => _ballistics;
        public CoopQuickMeleeResolver QuickMelee => _quickMelee;

        public void RegisterShotFeedbackSink(ICoopShotFeedbackSink sink)
        {
            if (sink == null)
                return;

            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                if (ReferenceEquals(_shotFeedbackSinks[i], sink))
                    return;
            }

            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                if (_shotFeedbackSinks[i] == null)
                {
                    _shotFeedbackSinks[i] = sink;
                    return;
                }
            }
        }

        public void UnregisterShotFeedbackSink(ICoopShotFeedbackSink sink)
        {
            if (sink == null)
                return;

            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                if (ReferenceEquals(_shotFeedbackSinks[i], sink))
                    _shotFeedbackSinks[i] = null;
            }
        }

        public void BindLoadout(
            CoopWeaponLoadout loadout,
            BalanceCatalog catalog,
            PlayerMatchLedger ledger = null,
            CoopPlayerController owner = null)
        {
            _catalog = catalog ?? BalanceCatalog.CreateDefaultV2();
            _loadout = loadout ?? new CoopWeaponLoadout(_catalog);
            _ledger = ledger;
            _owner = owner != null ? owner : GetComponent<CoopPlayerController>();
        }

        public void SetAiming(bool aiming)
        {
            _isAiming = aiming;
        }

        public void SetHitMask(int hitMask)
        {
            _hitMask = hitMask == 0 ? CoopBallisticsResolver.DefaultSafeHitMask : hitMask;
        }

        public void EquipWeapon(WeaponId weaponId, OverclockTier overclockTier, AmmoModType ammoMod, byte savedReloadStage)
        {
            EnsureInitialized();

            if (_catalog.Weapons.TryGetValue(weaponId, out WeaponSpec spec))
            {
                int existingIdx = _loadout.FindSlotIndex(weaponId);
                if (existingIdx >= 0)
                    _loadout.SwitchSlot(existingIdx);
                else
                    _loadout.EquipOrBuyWeapon(spec, out _);
            }

            _loadout.SetActiveOverclockTier(overclockTier);
            _loadout.SetActiveAmmoMod(ammoMod);
            _loadout.RestoreActiveSavedReloadStage(savedReloadStage);
            _fireCooldownRemaining = 0f;
            _lastReloadActive = false;
            _lastReloadStage = MechanicalReloadStage.Ready;
            _lastReloadWasEmpty = false;
            DispatchWeaponEquipped(weaponId);
        }

        public bool TryFire(uint shotId, Vector3 eyeOrigin, Vector3 eyeDirection, out CoopWeaponShotResult result)
        {
            EnsureInitialized();
            result = default;

            WeaponSlotState slot = _loadout.ActiveSlot;
            if (slot == null || slot.Spec == null)
                return false;

            if (_fireCooldownRemaining > 0f)
                return false;

            if (slot.AmmoInMag <= 0)
            {
                if (!slot.IsReloading)
                    DispatchWeaponDryFire(slot.Spec.Id);
                return false;
            }

            if (slot.IsReloading)
            {
                if (!slot.TryFireCancelReload())
                    return false;
                _lastReloadActive = false;
                _lastReloadStage = MechanicalReloadStage.Ready;
            }

            if (!_loadout.TryConsumeRound())
            {
                DispatchWeaponDryFire(slot.Spec.Id);
                return false;
            }

            float cadence = GetWeaponCadenceSeconds(slot.Spec.Id);
            if (_ledger != null && _ledger.HasPerk(PerkType.Overdrive))
                cadence *= 0.80f;
            _fireCooldownRemaining = cadence;

            WeaponBallisticsSpec ballistics = _catalog.GetBallistics(slot.Spec.Id);
            bool hasDeadEye = _ledger != null && _ledger.HasPerk(PerkType.DeadEye);
            bool hasHollowPoint = _ledger != null && _ledger.HasPerk(PerkType.HollowPoint);
            int bodyDamage = _loadout.GetEffectiveDamage(isHeadshot: false, _ledger);
            int headshotDamage = _loadout.GetEffectiveDamage(isHeadshot: true, _ledger);

            _ballistics.ResolveShot(
                shotId,
                eyeOrigin,
                eyeDirection,
                ballistics,
                slot.OverclockTier,
                _isAiming,
                hasDeadEye,
                _hitMask,
                bodyDamage,
                headshotDamage,
                slot.AmmoMod,
                _owner,
                gameObject,
                out int hitCount,
                hasHollowPoint);

            Vector3 dir = eyeDirection.sqrMagnitude > 0.000001f ? eyeDirection.normalized : Vector3.forward;
            Vector3 muzzleOrigin = (_owner != null && _owner.ActiveMuzzleSocket != null)
                ? _owner.ActiveMuzzleSocket.position
                : eyeOrigin;

            CoopBallisticProjectilePool projectilePool = CoopBallisticProjectilePool.Instance;
            int envHitCount = _ballistics.LastEnvironmentHitCount;
            if (projectilePool != null && envHitCount > 0)
            {
                projectilePool.BeginResolvedShot(
                    shotId,
                    muzzleOrigin,
                    ballistics,
                    slot.OverclockTier,
                    slot.AmmoMod,
                    _hitMask,
                    gameObject,
                    envHitCount);
                for (int e = 0; e < envHitCount; e++)
                    projectilePool.StageResolvedEnvironmentHit(e, _ballistics.GetEnvironmentHit(e));
                projectilePool.CommitResolvedShot();
            }

            ApplyShotRecoil(shotId, ballistics);

            Transform ejectionPort = _owner != null ? _owner.ActiveEjectionPort : null;
            DispatchWeaponFired(
                slot.Spec.Id,
                slot.OverclockTier,
                muzzleOrigin,
                dir,
                _ballistics.LastShotEndPoint,
                ejectionPort,
                shotId);

            if (string.Equals(slot.Spec.Id.Value, BalanceCatalog.ArcDisruptorWeaponId, System.StringComparison.Ordinal) &&
                _ballistics.LastPrimaryHitAgent != null &&
                _owner != null)
            {
                _owner.NotifyArcDisruptorPrimaryHit(
                    _ballistics.LastPrimaryHitAgent,
                    muzzleOrigin,
                    _ballistics.LastShotEndPoint,
                    slot.OverclockTier,
                    shotId);
            }

            bool isMultiPellet = ballistics.PelletCount > 1;
            CoopHitFeedbackTier bestTier = CoopHitFeedbackTier.None;
            int bestEntityId = 0;
            HitZoneKind bestZone = HitZoneKind.Torso;
            Vector3 bestPoint = _ballistics.LastShotEndPoint;
            Vector3 bestNormal = _ballistics.LastShotEndNormal;
            int bestSpDelta = 0;
            int clampedCount = Mathf.Min(hitCount, 16);

            for (int i = 0; i < clampedCount; i++)
            {
                BallisticHitResult hit = _ballistics.GetResult(i);
                if (!hit.Hit)
                    continue;

                HitFeedbackTier domainTier = HitFeedbackTierResolver.Resolve(
                    hit: true,
                    killedOrDismembered: hit.Killed || hit.Dismembered || hit.HeadPopped,
                    zone: hit.HitZone,
                    armorMitigated: hit.IsArmorDeflect);
                CoopHitFeedbackTier tier = CoopHitFeedbackTierExtensions.FromDomainTier(domainTier);

                int spDelta = hit.Killed
                    ? (hit.IsHeadshot ? BalanceCatalog.HeadshotKillSpReward : BalanceCatalog.BodyKillSpReward)
                    : BalanceCatalog.MeleeHitSpReward;

                if (!isMultiPellet)
                {
                    DispatchWeaponHitConfirmed(
                        domainTier,
                        hit.HitZone,
                        hit.Point,
                        hit.Normal,
                        isEnvironment: false,
                        spDelta,
                        slot.OverclockTier);
                }

                bool bestIsHeadshot = bestZone == HitZoneKind.Head || bestZone == HitZoneKind.BossNodule;
                if (tier > bestTier || (tier == bestTier && hit.IsHeadshot && !bestIsHeadshot))
                {
                    bestTier = tier;
                    bestEntityId = hit.ZombieEntityId;
                    bestZone = hit.HitZone;
                    bestPoint = hit.Point;
                    bestNormal = hit.Normal;
                    bestSpDelta = spDelta;
                }
            }

            if (isMultiPellet && bestTier != CoopHitFeedbackTier.None)
            {
                DispatchWeaponHitConfirmed(
                    bestTier.ToDomainTier(),
                    bestZone,
                    bestPoint,
                    bestNormal,
                    isEnvironment: false,
                    bestSpDelta,
                    slot.OverclockTier);
            }
            else if (bestTier == CoopHitFeedbackTier.None && _ballistics.LastShotHitEnvironment)
            {
                DispatchWeaponHitConfirmed(
                    HitFeedbackTier.None,
                    HitZoneKind.Torso,
                    _ballistics.LastShotEndPoint,
                    _ballistics.LastShotEndNormal,
                    isEnvironment: true,
                    spDelta: 0,
                    slot.OverclockTier);
            }

            bool hitEnvironment = bestTier == CoopHitFeedbackTier.None && _ballistics.LastShotHitEnvironment;
            float shotRangeMeters = Vector3.Distance(eyeOrigin, bestPoint);
            result = new CoopWeaponShotResult(
                true,
                shotId,
                eyeOrigin,
                dir,
                bestTier,
                bestEntityId,
                bestZone,
                bestPoint,
                bestNormal,
                hitEnvironment,
                shotRangeMeters,
                slot.OverclockTier,
                slot.Spec.Id);
            return true;
        }

        public void BeginOrResumeReload(bool hasQuickHands)
        {
            EnsureInitialized();
            WeaponSlotState slot = _loadout.ActiveSlot;
            bool wasEmpty = slot != null && slot.AmmoInMag <= 0;
            if (_loadout.BeginOrResumeReloadActive(hasQuickHands) && slot != null)
            {
                if (!_lastReloadActive || slot.ActiveReloadStage != _lastReloadStage)
                {
                    _lastReloadActive = true;
                    _lastReloadStage = slot.ActiveReloadStage;
                    _lastReloadWasEmpty = wasEmpty;
                    DispatchReloadStageEntered(slot.Spec.Id, slot.ActiveReloadStage, _lastReloadWasEmpty);
                }
            }
        }

        public void InterruptReloadForAction()
        {
            EnsureInitialized();
            _loadout.InterruptReloadActive();
            _lastReloadActive = false;
            _lastReloadStage = MechanicalReloadStage.Ready;
        }

        public void NotifyMaxAmmoGranted()
        {
            EnsureInitialized();
            bool wasReloading = _lastReloadActive;
            _fireCooldownRemaining = 0f;
            _lastReloadActive = false;
            _lastReloadStage = MechanicalReloadStage.Ready;
            _lastReloadWasEmpty = false;
            WeaponSlotState slot = _loadout.ActiveSlot;
            if (wasReloading && slot != null && slot.Spec != null)
                DispatchReloadStageEntered(slot.Spec.Id, MechanicalReloadStage.Ready, false);
        }

        public bool TryQuickMelee(Vector3 eyeOrigin, Vector3 eyeDirection, out int hitZombieEntityId)
        {
            bool hit = TryQuickMeleeStrike(
                eyeOrigin,
                eyeDirection,
                BalanceCatalog.QuickMeleeRangeMeters,
                BalanceCatalog.QuickMeleeConeMinDot,
                BalanceCatalog.QuickMeleeDamage,
                BalanceCatalog.QuickMeleeShoveStaggerSeconds,
                out MeleeStrikeResult result);
            hitZombieEntityId = hit ? result.ZombieId : 0;
            return hit;
        }

        public bool TryQuickMeleeStrike(
            Vector3 eyeOrigin,
            Vector3 eyeDirection,
            float rangeMeters,
            float coneMinDot,
            int damage,
            float staggerSeconds,
            out MeleeStrikeResult result)
        {
            EnsureInitialized();
            _loadout.InterruptReloadActive();

            return _quickMelee.ResolveConeStrike(
                eyeOrigin,
                eyeDirection,
                rangeMeters,
                coneMinDot,
                damage,
                staggerSeconds,
                _hitMask,
                transform,
                _owner,
                gameObject,
                out result);
        }

        public void TickDriver(float deltaTime, bool hasQuickHands)
        {
            EnsureInitialized();
            _tickedExternallyThisFrame = true;
            StepSimulation(deltaTime, hasQuickHands);
        }

        private void Awake()
        {
            if (_optionalLegacyWeaponController == null)
                _optionalLegacyWeaponController = GetComponentInChildren<WeaponController>();
            if (_optionalRecoilController == null)
                _optionalRecoilController = GetComponentInChildren<WeaponRecoilController>();
            if (_owner == null)
                _owner = GetComponent<CoopPlayerController>();

            ICoopShotFeedbackSink[] localSinks = GetComponents<ICoopShotFeedbackSink>();
            for (int i = 0; i < localSinks.Length; i++)
                RegisterShotFeedbackSink(localSinks[i]);
        }

        private void Update()
        {
            if (_tickedExternallyThisFrame)
            {
                _tickedExternallyThisFrame = false;
                return;
            }

            if (_loadout == null)
                return;

            bool hasQuickHands = _ledger != null && _ledger.HasPerk(PerkType.QuickHands);
            StepSimulation(Time.deltaTime, hasQuickHands);
        }

        private void StepSimulation(float deltaTime, bool hasQuickHands)
        {
            if (deltaTime <= 0f)
                return;

            if (_fireCooldownRemaining > 0f)
                _fireCooldownRemaining = Mathf.Max(0f, _fireCooldownRemaining - deltaTime);

            WeaponSlotState slot = _loadout.ActiveSlot;
            bool wasReloading = slot != null && slot.IsReloading;
            bool completed = _loadout.TickReloadActive(deltaTime, hasQuickHands, out int roundsLoaded);

            if (slot != null)
            {
                if (slot.IsShellByShell && roundsLoaded > 0 && !completed)
                {
                    for (int s = 0; s < roundsLoaded; s++)
                        DispatchReloadStageEntered(slot.Spec.Id, MechanicalReloadStage.MagIn, _lastReloadWasEmpty);
                }

                if (slot.IsReloading)
                {
                    if (!_lastReloadActive || slot.ActiveReloadStage != _lastReloadStage)
                    {
                        _lastReloadActive = true;
                        _lastReloadStage = slot.ActiveReloadStage;
                        DispatchReloadStageEntered(slot.Spec.Id, slot.ActiveReloadStage, _lastReloadWasEmpty);
                    }
                }
                else if (completed || wasReloading || _lastReloadActive)
                {
                    _lastReloadActive = false;
                    _lastReloadStage = MechanicalReloadStage.Ready;
                    DispatchReloadStageEntered(slot.Spec.Id, MechanicalReloadStage.Ready, _lastReloadWasEmpty);
                }
            }

            WeaponBallisticsSpec ballistics = _catalog.GetBallistics(ActiveWeaponId);
            float recovery = ballistics.RecoilRecoveryPerSecond * deltaTime;
            _recoilPitchDegrees = Mathf.MoveTowards(_recoilPitchDegrees, 0f, recovery);
            _recoilYawDegrees = Mathf.MoveTowards(_recoilYawDegrees, 0f, recovery);
        }

        private void DispatchWeaponFired(
            WeaponId weaponId,
            OverclockTier overclockTier,
            Vector3 muzzleOrigin,
            Vector3 shotDirection,
            Vector3 endPoint,
            Transform ejectionPort,
            uint shotId)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnWeaponFired(weaponId, overclockTier, muzzleOrigin, shotDirection, endPoint, ejectionPort, shotId);
            }
        }

        private void DispatchWeaponHitConfirmed(
            HitFeedbackTier tier,
            HitZoneKind zone,
            Vector3 hitPoint,
            Vector3 hitNormal,
            bool isEnvironment,
            int spDelta,
            OverclockTier overclockTier)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnWeaponHitConfirmed(tier, zone, hitPoint, hitNormal, isEnvironment, spDelta, overclockTier);
            }
        }

        private void DispatchReloadStageEntered(WeaponId weaponId, MechanicalReloadStage stage, bool isEmptyReload)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnReloadStageEntered(weaponId, stage, isEmptyReload);
            }
        }

        private void DispatchWeaponDryFire(WeaponId weaponId)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnWeaponDryFire(weaponId);
            }
        }

        private void DispatchWeaponEquipped(WeaponId weaponId)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnWeaponEquipped(weaponId);
            }
        }

        private void ApplyShotRecoil(uint shotId, WeaponBallisticsSpec spec)
        {
            float aimScale = _isAiming ? 0.65f : 1.0f;
            uint rng = shotId ^ 0x517CC1B7u;
            float yawSigned = (DeterministicBallisticsPrng.NextUnitFloat(ref rng) * 2f) - 1f;

            _recoilPitchDegrees = Mathf.Min(18f, _recoilPitchDegrees + spec.RecoilPitchDegrees * aimScale);
            _recoilYawDegrees = Mathf.Clamp(_recoilYawDegrees + yawSigned * spec.RecoilYawDegrees * aimScale, -8f, 8f);
        }

        private void EnsureInitialized()
        {
            if (_catalog == null)
                _catalog = BalanceCatalog.CreateDefaultV2();
            if (_loadout == null)
                _loadout = new CoopWeaponLoadout(_catalog);
        }

        public static float GetWeaponCadenceSeconds(WeaponId weaponId)
        {
            return BalanceCatalog.GetWeaponFireIntervalSeconds(weaponId);
        }

        public static bool IsAutomaticWeapon(WeaponId weaponId)
        {
            string id = weaponId.Value;
            return id == "wpn_compact_45" || id == "wpn_ar556_carbine";
        }
    }
}
