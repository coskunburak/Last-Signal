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
    public sealed class CoopWeaponAudioPresenter : MonoBehaviour, ICoopShotFeedbackSink, ICoopCombatFeedbackSink, IBallisticSurfaceImpactListener
    {
        public const float SurfaceImpactThrottleSeconds = 0.045f;

        [SerializeField] private CoopPriorityAudioDirector _director;
        [SerializeField] private CoopAudioCatalogAsset _catalog;

        private readonly CombatFeedbackAudioDomain _combatFeedbackDomain = new CombatFeedbackAudioDomain();
        private uint _cueSeed;
        private uint _lastEnvImpactShotId;
        private float _lastEnvImpactTime = -10f;
        private bool _hasLastEnvImpactShot;
        private AudioClip _proceduralRicochetFallbackClip;
        private AudioClip _proceduralSurfaceFallbackClip;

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
        public int SurfaceImpactAudioCount { get; private set; }
        public BallisticSurfaceKind LastSurfaceAudioKind { get; private set; }
        public float LastSurfaceAudioPitch { get; private set; }

        private void Awake()
        {
            ResolveDependencies();
            EnsureProceduralFallbackClips();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            EnsureProceduralFallbackClips();
            CoopBallisticProjectilePool.Instance?.RegisterImpactListener(this);
        }

        private void OnDisable()
        {
            CoopBallisticProjectilePool.Instance?.UnregisterImpactListener(this);
            _combatFeedbackDomain.Reset();
        }

        private void OnDestroy()
        {
            _combatFeedbackDomain.Reset();
            if (_proceduralRicochetFallbackClip != null)
            {
                Destroy(_proceduralRicochetFallbackClip);
                _proceduralRicochetFallbackClip = null;
            }
            if (_proceduralSurfaceFallbackClip != null)
            {
                Destroy(_proceduralSurfaceFallbackClip);
                _proceduralSurfaceFallbackClip = null;
            }
        }

        public void ResetSurfaceImpactAudioState()
        {
            _hasLastEnvImpactShot = false;
            _lastEnvImpactShotId = 0u;
            _lastEnvImpactTime = -10f;
            SurfaceImpactAudioCount = 0;
            LastSurfaceAudioPitch = 0f;
        }

        public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            ResolveDependencies();
            if (_director == null)
                return;

            float now = _director.SimTime;
            bool isRicochet = impact.Role == BallisticImpactRole.RicochetGouge;
            if (_hasLastEnvImpactShot &&
                impact.ShotId == _lastEnvImpactShotId &&
                !isRicochet &&
                Mathf.Abs(now - _lastEnvImpactTime) < SurfaceImpactThrottleSeconds)
            {
                return;
            }

            _hasLastEnvImpactShot = true;
            _lastEnvImpactShotId = impact.ShotId;
            _lastEnvImpactTime = now;

            EnsureProceduralFallbackClips();
            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(
                impact.WeaponId, impact.OverclockTier, impact.AmmoMod);

            AudioClip[] clips = _catalog != null
                ? _catalog.GetSurfaceImpactClips(impact.SurfaceKind, isRicochet)
                : null;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, impact.ShotId ^ (uint)(impact.PelletIndex * 73856093));
            if (clip == null)
                clip = isRicochet ? _proceduralRicochetFallbackClip : _proceduralSurfaceFallbackClip;

            float basePitch = 1.0f;
            if (isRicochet)
            {
                basePitch = 1.32f;
            }
            else
            {
                switch (caliber.CaliberClass)
                {
                    case WeaponCaliberClass.BattleRifle762:
                    case WeaponCaliberClass.Magnum357:
                        basePitch = 0.86f;
                        break;
                    case WeaponCaliberClass.Shotgun12GaugeBuckshot:
                        basePitch = 0.90f;
                        break;
                    case WeaponCaliberClass.LightPistol9mm:
                        basePitch = 1.08f;
                        break;
                }
            }

            float volume = isRicochet
                ? 0.72f
                : (impact.Role == BallisticImpactRole.ShotgunClusterCenter ? 0.85f : 0.64f);

            if (_director.PlayClip(
                AudioPriorityTier.AmbienceFoley,
                clip,
                impact.Point,
                spatial: true,
                baseVolume: volume,
                basePitch: basePitch,
                pitchVariation: 0.04f,
                fallbackDurationSeconds: isRicochet ? 0.18f : 0.22f,
                cueKey: isRicochet ? "ImpactRicochet" : "ImpactSurface"))
            {
                SurfaceImpactAudioCount++;
                LastSurfaceAudioKind = impact.SurfaceKind;
                LastSurfaceAudioPitch = basePitch;
            }
        }

        private void EnsureProceduralFallbackClips()
        {
            if (_proceduralRicochetFallbackClip == null)
            {
                const int sampleRate = 22050;
                const int sampleCount = 3528; // 0.16s crisp metallic whizz
                var samples = new float[sampleCount];
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = i / (float)sampleRate;
                    float env = Mathf.Exp(-t * 22f);
                    float freq = Mathf.Lerp(2650f, 1180f, t / 0.16f);
                    samples[i] = Mathf.Sin(t * freq * Mathf.PI * 2f) * env * 0.35f;
                }

                _proceduralRicochetFallbackClip = AudioClip.Create(
                    "ProceduralRicochetZing", sampleCount, 1, sampleRate, stream: false);
                _proceduralRicochetFallbackClip.SetData(samples, 0);
            }

            if (_proceduralSurfaceFallbackClip == null)
            {
                const int sampleRate = 22050;
                const int sampleCount = 1764; // 0.08s crisp transient thud
                var samples = new float[sampleCount];
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = i / (float)sampleRate;
                    float env = Mathf.Exp(-t * 42f);
                    samples[i] = Mathf.Sin(t * 240f * Mathf.PI * 2f) * env * 0.25f;
                }

                _proceduralSurfaceFallbackClip = AudioClip.Create(
                    "ProceduralSurfaceImpactFallback", sampleCount, 1, sampleRate, stream: false);
                _proceduralSurfaceFallbackClip.SetData(samples, 0);
            }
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
