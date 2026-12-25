using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Routes weapon fire layers (punch + tail with Overclock pitch harmonic),
    /// 5-stage mechanical reload foley, 4-tier hitmarkers, dry-fire, equip, and quick-melee
    /// feedback into CoopPriorityAudioDirector with zero steady-state allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopWeaponAudioPresenter : MonoBehaviour, ICoopShotFeedbackSink, ICoopCombatFeedbackSink
    {
        [SerializeField] private CoopPriorityAudioDirector _director;
        [SerializeField] private CoopAudioCatalogAsset _catalog;

        private readonly CombatFeedbackAudioDomain _combatFeedbackDomain = new CombatFeedbackAudioDomain();
        private uint _cueSeed;

        public CombatFeedbackAudioDomain CombatFeedbackDomain => _combatFeedbackDomain;
        public HitAudioDispatchPlan LastHitDispatchPlan { get; private set; }
        public int MultiKillAccentCount { get; private set; }
        public HitFeedbackTier LastHitTierPlayed { get; private set; }
        public float LastHitPitchPlayed { get; private set; }
        public MechanicalReloadStage LastReloadStagePlayed { get; private set; }
        public int FiredLayerCount { get; private set; }
        public int HitFeedbackCount { get; private set; }
        public int ReloadStageCount { get; private set; }
        public int DryFireCount { get; private set; }
        public int EquipCount { get; private set; }
        public int MeleeAudioCount { get; private set; }

        private void Awake()
        {
            ResolveDependencies();
        }

        private void OnDisable()
        {
            _combatFeedbackDomain.Reset();
        }

        private void OnDestroy()
        {
            _combatFeedbackDomain.Reset();
        }

        public void Configure(CoopPriorityAudioDirector director, CoopAudioCatalogAsset catalog = null)
        {
            _director = director;
            if (catalog != null)
                _catalog = catalog;
            else if (_catalog == null && director != null)
                _catalog = director.Catalog;
        }

        public void OnWeaponFired(
            WeaponId weaponId,
            OverclockTier overclockTier,
            Vector3 muzzleOrigin,
            Vector3 shotDirection,
            Vector3 endPoint,
            Transform ejectionPort,
            uint shotId)
        {
            ResolveDependencies();
            if (_director == null)
                return;

            bool hasProfile = TryResolveProfile(weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile);
            float basePitch = (hasProfile && profile.BasePitch > 0f) ? profile.BasePitch : 1f;
            float overclockPitch = basePitch * (1f + ((int)overclockTier * 0.05f));

            AudioClip punchClip = hasProfile ? CoopAudioCatalogAsset.PickClip(profile.FirePunchClips, shotId) : null;
            if (_director.PlayClip(
                AudioPriorityTier.WeaponsPlayer,
                punchClip,
                muzzleOrigin,
                spatial: true,
                baseVolume: 0.90f,
                basePitch: overclockPitch,
                pitchVariation: AudioBusPriorityConfig.DefaultPitchVariation,
                fallbackDurationSeconds: 0.25f,
                cueKey: "WeaponPunch"))
            {
                FiredLayerCount++;
            }

            AudioClip tailClip = hasProfile ? CoopAudioCatalogAsset.PickClip(profile.FireTailClips, shotId ^ 0x9E3779B9u) : null;
            if (_director.PlayClip(
                AudioPriorityTier.WeaponsPlayer,
                tailClip,
                muzzleOrigin,
                spatial: true,
                baseVolume: 0.55f,
                basePitch: overclockPitch * 0.98f,
                pitchVariation: AudioBusPriorityConfig.DefaultPitchVariation,
                fallbackDurationSeconds: 0.45f,
                cueKey: "WeaponTail"))
            {
                FiredLayerCount++;
            }
        }

        public void OnWeaponHitConfirmed(
            HitFeedbackTier tier,
            HitZoneKind zone,
            Vector3 hitPoint,
            Vector3 hitNormal,
            bool isEnvironment,
            int spDelta,
            OverclockTier overclockTier)
        {
            if (tier == HitFeedbackTier.None || isEnvironment)
                return;

            ResolveDependencies();
            if (_director == null)
                return;

            bool isKill = tier == HitFeedbackTier.KillOrDismember;
            bool isHeadshot = tier == HitFeedbackTier.CriticalHead ||
                              zone == HitZoneKind.Head ||
                              zone == HitZoneKind.BossNodule;
            bool isArmor = tier == HitFeedbackTier.ArmorDeflect ||
                           zone == HitZoneKind.ArmorVest;

            uint seed = ++_cueSeed;
            HitAudioDispatchPlan plan = _combatFeedbackDomain.EvaluateHit(
                _director.SimTime,
                isHeadshot,
                isArmor,
                isKill,
                seed);

            LastHitDispatchPlan = plan;
            if (!plan.HasAnyAudio)
                return;

            if (_director.PlayCombatFeedbackPlan(in plan, seed))
            {
                LastHitTierPlayed = tier;
                LastHitPitchPlayed = _director.LastPlayedPitch;
                HitFeedbackCount++;
                if (plan.AccentLayer == HitConfirmLayer.MultiKillAccent)
                    MultiKillAccentCount++;
            }
        }

        public void OnReloadStageEntered(WeaponId weaponId, MechanicalReloadStage stage, bool isEmptyReload)
        {
            LastReloadStagePlayed = stage;
            ReloadStageCount++;

            ResolveDependencies();
            if (_director == null)
                return;

            bool hasProfile = TryResolveProfile(weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile);
            AudioClip[] stageClips;
            float volume;
            float pitch;
            string cueKey;

            switch (stage)
            {
                case MechanicalReloadStage.ReserveLocked:
                    stageClips = hasProfile ? profile.ReloadStartClips : null;
                    volume = 0.72f;
                    pitch = 1.00f;
                    cueKey = "ReloadStart";
                    break;
                case MechanicalReloadStage.MagOut:
                    stageClips = hasProfile ? profile.ReloadMagOutClips : null;
                    volume = 0.78f;
                    pitch = 1.00f;
                    cueKey = "ReloadMagOut";
                    break;
                case MechanicalReloadStage.MagIn:
                    stageClips = hasProfile ? profile.ReloadMagInClips : null;
                    volume = 0.82f;
                    pitch = 1.00f;
                    cueKey = "ReloadMagIn";
                    break;
                case MechanicalReloadStage.Chambered:
                    stageClips = hasProfile ? profile.ReloadChamberClips : null;
                    volume = 0.85f;
                    pitch = 1.00f;
                    cueKey = "ReloadChamber";
                    break;
                default:
                    stageClips = hasProfile ? profile.EquipClips : null;
                    volume = 0.42f;
                    pitch = 1.06f;
                    cueKey = "ReloadReady";
                    break;
            }

            AudioClip clip = CoopAudioCatalogAsset.PickClip(stageClips, ++_cueSeed);
            _director.PlayClip(
                AudioPriorityTier.CombatFeedback,
                clip,
                transform.position,
                spatial: false,
                baseVolume: volume,
                basePitch: pitch,
                pitchVariation: 0.03f,
                fallbackDurationSeconds: 0.20f,
                cueKey: cueKey);
        }

        public void OnWeaponDryFire(WeaponId weaponId)
        {
            DryFireCount++;
            ResolveDependencies();
            if (_director == null)
                return;

            TryResolveProfile(weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile);
            AudioClip clip = CoopAudioCatalogAsset.PickClip(profile.DryFireClips, ++_cueSeed);
            _director.PlayClip(
                AudioPriorityTier.WeaponsPlayer,
                clip,
                transform.position,
                spatial: false,
                baseVolume: 0.55f,
                basePitch: 1.00f,
                pitchVariation: 0.03f,
                fallbackDurationSeconds: 0.14f,
                cueKey: "DryFire");
        }

        public void OnWeaponEquipped(WeaponId weaponId)
        {
            EquipCount++;
            ResolveDependencies();
            if (_director == null)
                return;

            TryResolveProfile(weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile);
            AudioClip clip = CoopAudioCatalogAsset.PickClip(profile.EquipClips, ++_cueSeed);
            _director.PlayClip(
                AudioPriorityTier.WeaponsPlayer,
                clip,
                transform.position,
                spatial: false,
                baseVolume: 0.65f,
                basePitch: 1.00f,
                pitchVariation: 0.03f,
                fallbackDurationSeconds: 0.22f,
                cueKey: "WeaponEquip");
        }

        public void OnQuickMeleeSwing(Vector3 origin)
        {
            MeleeAudioCount++;
            ResolveDependencies();
            if (_director == null)
                return;

            AudioClip clip = _catalog != null ? CoopAudioCatalogAsset.PickClip(_catalog.MeleeSwingClips, ++_cueSeed) : null;
            _director.PlayClip(
                AudioPriorityTier.WeaponsPlayer,
                clip,
                origin,
                spatial: true,
                baseVolume: 0.85f,
                basePitch: 1.00f,
                pitchVariation: 0.04f,
                fallbackDurationSeconds: 0.22f,
                cueKey: "MeleeSwing");
        }

        public void OnQuickMeleeImpact(Vector3 hitPoint, bool isKill, int shoveTargetCount)
        {
            MeleeAudioCount++;
            ResolveDependencies();
            if (_director == null)
                return;

            AudioClip impactClip = _catalog != null ? CoopAudioCatalogAsset.PickClip(_catalog.MeleeImpactClips, ++_cueSeed) : null;
            _director.PlayClip(
                AudioPriorityTier.CombatFeedback,
                impactClip,
                hitPoint,
                spatial: true,
                baseVolume: isKill ? 0.95f : 0.82f,
                basePitch: isKill ? 1.08f : 1.00f,
                pitchVariation: 0.04f,
                fallbackDurationSeconds: 0.24f,
                cueKey: "MeleeImpact");

            if (isKill)
            {
                AudioClip killClip = _catalog != null ? CoopAudioCatalogAsset.PickClip(_catalog.MeleeKillClips, ++_cueSeed) : null;
                _director.PlayClip(
                    AudioPriorityTier.CombatFeedback,
                    killClip,
                    hitPoint,
                    spatial: true,
                    baseVolume: 0.78f,
                    basePitch: 1.00f,
                    pitchVariation: 0.04f,
                    fallbackDurationSeconds: 0.30f,
                    cueKey: "MeleeKill");
            }
        }

        public void OnQuickMeleeRejected(bool insufficientStamina)
        {
            if (!insufficientStamina)
                return;

            MeleeAudioCount++;
            ResolveDependencies();
            if (_director == null)
                return;

            AudioClip clip = null;
            if (_catalog != null && _catalog.Weapons != null && _catalog.Weapons.Length > 0)
                clip = CoopAudioCatalogAsset.PickClip(_catalog.Weapons[0].DryFireClips, ++_cueSeed);

            _director.PlayClip(
                AudioPriorityTier.WeaponsPlayer,
                clip,
                transform.position,
                spatial: false,
                baseVolume: 0.35f,
                basePitch: 0.92f,
                pitchVariation: 0.02f,
                fallbackDurationSeconds: 0.14f,
                cueKey: "MeleeReject");
        }

        private void ResolveDependencies()
        {
            if (_director == null)
                _director = GetComponent<CoopPriorityAudioDirector>() ?? GetComponentInParent<CoopPriorityAudioDirector>();

            if (_catalog == null && _director != null)
                _catalog = _director.Catalog;
        }

        private bool TryResolveProfile(WeaponId weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile)
        {
            if (_catalog == null)
            {
                profile = default;
                return false;
            }

            if (_catalog.TryGetWeaponProfile(weaponId, out profile))
                return true;

            if (_catalog.Weapons != null && _catalog.Weapons.Length > 0)
            {
                profile = _catalog.Weapons[0];
                return true;
            }

            profile = default;
            return false;
        }
    }
}
