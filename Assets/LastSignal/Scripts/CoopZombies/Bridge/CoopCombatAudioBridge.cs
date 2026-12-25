using LastSignal.Audio;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEngine;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// Zero-allocation combat and shot feedback bridge routing quick-melee, weapon fire,
    /// reload stage, and 4-tier hitmarker events into S011 CoopPriorityAudioDirector /
    /// CoopWeaponAudioPresenter while preserving S015 ProductionAudio fallback.
    /// </summary>
    public sealed class CoopCombatAudioBridge : MonoBehaviour, ICoopCombatFeedbackSink, ICoopShotFeedbackSink
    {
        [SerializeField] private ProductionAudio _productionAudio;
        [SerializeField] private Transform _listenerTransform;
        [SerializeField] private CoopPriorityAudioDirector _priorityDirector;
        [SerializeField] private CoopWeaponAudioPresenter _weaponPresenter;

        private readonly CombatFeedbackAudioDomain _fallbackCombatFeedbackDomain = new CombatFeedbackAudioDomain();
        private bool _hasSiblingShotDiscovery;

        public int SwingAudioCount { get; private set; }
        public int ImpactAudioCount { get; private set; }
        public int RejectedAudioCount { get; private set; }
        public int FiredAudioCount { get; private set; }
        public int HitAudioCount { get; private set; }
        public int ReloadAudioCount { get; private set; }
        public int DryFireAudioCount { get; private set; }
        public int EquipAudioCount { get; private set; }
        public AudioCue LastTriggeredCue { get; private set; }
        public CoopPriorityAudioDirector PriorityDirector => _priorityDirector;
        public CoopWeaponAudioPresenter WeaponPresenter => _weaponPresenter;

        public void ConfigureEditorAudio(UnityEngine.Object audioCatalogAsset, Transform listenerTransform)
        {
            _listenerTransform = listenerTransform;

            if (audioCatalogAsset is CoopAudioCatalogAsset coopCatalog)
            {
                if (_priorityDirector == null)
                    _priorityDirector = GetComponent<CoopPriorityAudioDirector>() ?? gameObject.AddComponent<CoopPriorityAudioDirector>();
                if (Application.isPlaying)
                    _priorityDirector.Configure(coopCatalog, listenerTransform);

                if (_weaponPresenter == null)
                    _weaponPresenter = GetComponent<CoopWeaponAudioPresenter>() ?? gameObject.AddComponent<CoopWeaponAudioPresenter>();
                _weaponPresenter.Configure(_priorityDirector, coopCatalog);
                RefreshSiblingDiscovery();
                return;
            }

            if (_priorityDirector == null)
                _priorityDirector = GetComponent<CoopPriorityAudioDirector>() ?? GetComponentInParent<CoopPriorityAudioDirector>();

            if (_priorityDirector != null || !Application.isPlaying)
                return;

            if (_productionAudio == null)
                _productionAudio = GetComponent<ProductionAudio>() ?? gameObject.AddComponent<ProductionAudio>();

            if (audioCatalogAsset is AudioCatalog catalog)
                _productionAudio.Configure(catalog);
        }

        public void ConfigurePriorityAudio(CoopPriorityAudioDirector director, CoopWeaponAudioPresenter presenter = null)
        {
            _priorityDirector = director;
            _weaponPresenter = presenter ?? (_priorityDirector != null ? _priorityDirector.GetComponent<CoopWeaponAudioPresenter>() : null);
            RefreshSiblingDiscovery();
        }

        private void Awake()
        {
            if (_productionAudio == null)
                _productionAudio = GetComponent<ProductionAudio>();
            if (_priorityDirector == null)
                _priorityDirector = GetComponent<CoopPriorityAudioDirector>() ?? GetComponentInParent<CoopPriorityAudioDirector>();
            if (_weaponPresenter == null)
                _weaponPresenter = GetComponent<CoopWeaponAudioPresenter>();
            RefreshSiblingDiscovery();
        }

        private void Start()
        {
            if (_priorityDirector != null)
            {
                _priorityDirector.StartAmbienceLoop();
                return;
            }

            EnsureSession();
        }

        private void OnDisable()
        {
            _fallbackCombatFeedbackDomain.Reset();
        }

        private void OnDestroy()
        {
            _fallbackCombatFeedbackDomain.Reset();
        }

        private void RefreshSiblingDiscovery()
        {
            _hasSiblingShotDiscovery =
                _weaponPresenter != null &&
                _weaponPresenter.gameObject == gameObject &&
                (GetComponent<CoopPlayerController>() != null || GetComponent<WeaponRuntimeAdapter>() != null);
        }

        private void EnsureSession()
        {
            if (_priorityDirector != null || _productionAudio == null || _productionAudio.Active || _productionAudio.Catalog == null)
                return;

            Transform listener = _listenerTransform;
            if (listener == null && Camera.main != null)
                listener = Camera.main.transform;
            if (listener == null)
                listener = transform;

            _productionAudio.BeginSession(listener, gameObject);
        }

        public void OnQuickMeleeSwing(Vector3 origin)
        {
            SwingAudioCount++;
            LastTriggeredCue = AudioCue.MeleeSwing;

            if (_weaponPresenter != null)
            {
                _weaponPresenter.OnQuickMeleeSwing(origin);
                return;
            }

            if (_priorityDirector != null)
            {
                AudioClip clip = _priorityDirector.Catalog != null
                    ? CoopAudioCatalogAsset.PickClip(_priorityDirector.Catalog.MeleeSwingClips, (uint)SwingAudioCount)
                    : null;
                _priorityDirector.PlayClip(
                    AudioPriorityTier.WeaponsPlayer,
                    clip,
                    origin,
                    spatial: true,
                    baseVolume: 0.85f,
                    cueKey: "MeleeSwing");
                return;
            }

            EnsureSession();
            _productionAudio?.Play(AudioCue.MeleeSwing, transform, 0.85f);
        }

        public void OnQuickMeleeImpact(Vector3 hitPoint, bool isKill, int shoveTargetCount)
        {
            ImpactAudioCount++;
            LastTriggeredCue = AudioCue.MeleeImpact;

            if (_weaponPresenter != null)
            {
                _weaponPresenter.OnQuickMeleeImpact(hitPoint, isKill, shoveTargetCount);
                return;
            }

            if (_priorityDirector != null)
            {
                CoopAudioCatalogAsset cat = _priorityDirector.Catalog;
                AudioClip clip = cat != null
                    ? CoopAudioCatalogAsset.PickClip(cat.MeleeImpactClips, (uint)ImpactAudioCount)
                    : null;
                _priorityDirector.PlayClip(
                    AudioPriorityTier.CombatFeedback,
                    clip,
                    hitPoint,
                    spatial: true,
                    baseVolume: isKill ? 0.95f : 0.82f,
                    cueKey: "MeleeImpact");

                if (isKill)
                {
                    AudioClip killClip = cat != null
                        ? CoopAudioCatalogAsset.PickClip(cat.MeleeKillClips, (uint)ImpactAudioCount)
                        : null;
                    _priorityDirector.PlayClip(
                        AudioPriorityTier.CombatFeedback,
                        killClip,
                        hitPoint,
                        spatial: true,
                        baseVolume: 0.78f,
                        cueKey: "MeleeKill");
                }
                return;
            }

            EnsureSession();
            _productionAudio?.PlayAt(AudioCue.MeleeImpact, transform, hitPoint, isKill ? 1.0f : 0.80f);
            if (isKill)
                _productionAudio?.PlayAt(AudioCue.ZombieDeath, transform, hitPoint, 0.70f);
        }

        public void OnQuickMeleeRejected(bool insufficientStamina)
        {
            RejectedAudioCount++;
            if (insufficientStamina)
                LastTriggeredCue = AudioCue.DryFire;

            if (_weaponPresenter != null)
            {
                _weaponPresenter.OnQuickMeleeRejected(insufficientStamina);
                return;
            }

            if (_priorityDirector != null)
            {
                if (insufficientStamina)
                {
                    AudioClip rejectClip = ResolveWeaponDryFireClip(default);
                    _priorityDirector.PlayClip(
                        AudioPriorityTier.WeaponsPlayer,
                        rejectClip,
                        transform.position,
                        spatial: false,
                        baseVolume: 0.35f,
                        cueKey: "MeleeReject");
                }
                return;
            }

            EnsureSession();
            if (insufficientStamina)
                _productionAudio?.Play(AudioCue.DryFire, transform, 0.35f);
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
            FiredAudioCount++;
            LastTriggeredCue = AudioCue.Fire;

            if (_hasSiblingShotDiscovery)
                return;

            if (_weaponPresenter != null)
            {
                _weaponPresenter.OnWeaponFired(weaponId, overclockTier, muzzleOrigin, shotDirection, endPoint, ejectionPort, shotId);
                return;
            }

            if (_priorityDirector != null)
            {
                AudioClip punchClip = null;
                if (_priorityDirector.Catalog != null &&
                    _priorityDirector.Catalog.TryGetWeaponProfile(weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile))
                {
                    punchClip = CoopAudioCatalogAsset.PickClip(profile.FirePunchClips, shotId);
                }

                _priorityDirector.PlayClip(
                    AudioPriorityTier.WeaponsPlayer,
                    punchClip,
                    muzzleOrigin,
                    spatial: true,
                    baseVolume: 0.90f,
                    basePitch: 1f + ((int)overclockTier * 0.05f),
                    cueKey: "WeaponPunch");
                return;
            }

            EnsureSession();
            _productionAudio?.PlayAt(AudioCue.Fire, transform, muzzleOrigin, 0.90f);
        }

        public void OnLocalHitConfirmed(bool isHeadshot, bool isArmor, bool isKill, Vector3 hitPoint)
        {
            HitFeedbackTier tier = isKill
                ? HitFeedbackTier.KillOrDismember
                : (isHeadshot ? HitFeedbackTier.CriticalHead : (isArmor ? HitFeedbackTier.ArmorDeflect : HitFeedbackTier.Body));

            HitZoneKind zone = isHeadshot
                ? HitZoneKind.Head
                : (isArmor ? HitZoneKind.ArmorVest : HitZoneKind.Torso);

            if (_weaponPresenter != null)
            {
                HitAudioCount++;
                LastTriggeredCue = isArmor ? AudioCue.ImpactMetal : AudioCue.ImpactFlesh;
                _weaponPresenter.OnWeaponHitConfirmed(tier, zone, hitPoint, Vector3.up, false, 0, OverclockTier.Tier0);
                return;
            }

            OnWeaponHitConfirmed(tier, zone, hitPoint, Vector3.up, false, 0, OverclockTier.Tier0);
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

            HitAudioCount++;
            LastTriggeredCue = tier == HitFeedbackTier.ArmorDeflect ? AudioCue.ImpactMetal : AudioCue.ImpactFlesh;

            if (_hasSiblingShotDiscovery)
                return;

            if (_weaponPresenter != null)
            {
                _weaponPresenter.OnWeaponHitConfirmed(tier, zone, hitPoint, hitNormal, isEnvironment, spDelta, overclockTier);
                return;
            }

            if (_priorityDirector != null)
            {
                bool isKill = tier == HitFeedbackTier.KillOrDismember;
                bool isHeadshot = tier == HitFeedbackTier.CriticalHead ||
                                  zone == HitZoneKind.Head ||
                                  zone == HitZoneKind.BossNodule;
                bool isArmor = tier == HitFeedbackTier.ArmorDeflect ||
                               zone == HitZoneKind.ArmorVest;

                uint seed = (uint)HitAudioCount;
                HitAudioDispatchPlan plan = _fallbackCombatFeedbackDomain.EvaluateHit(
                    _priorityDirector.SimTime,
                    isHeadshot,
                    isArmor,
                    isKill,
                    seed);

                if (plan.HasAnyAudio)
                    _priorityDirector.PlayCombatFeedbackPlan(in plan, seed);
                return;
            }

            EnsureSession();
            _productionAudio?.PlayAt(LastTriggeredCue, transform, hitPoint, 0.80f);
        }

        public void OnReloadStageEntered(WeaponId weaponId, MechanicalReloadStage stage, bool isEmptyReload)
        {
            ReloadAudioCount++;
            switch (stage)
            {
                case MechanicalReloadStage.ReserveLocked: LastTriggeredCue = AudioCue.ReloadStart; break;
                case MechanicalReloadStage.MagOut: LastTriggeredCue = AudioCue.MagazineOut; break;
                case MechanicalReloadStage.MagIn: LastTriggeredCue = AudioCue.MagazineIn; break;
                case MechanicalReloadStage.Chambered: LastTriggeredCue = AudioCue.Bolt; break;
                default: LastTriggeredCue = AudioCue.Confirm; break;
            }

            if (_hasSiblingShotDiscovery)
                return;

            if (_weaponPresenter != null)
            {
                _weaponPresenter.OnReloadStageEntered(weaponId, stage, isEmptyReload);
                return;
            }

            if (_priorityDirector != null)
            {
                AudioClip clip = ResolveReloadStageClip(weaponId, stage);
                _priorityDirector.PlayClip(
                    AudioPriorityTier.CombatFeedback,
                    clip,
                    transform.position,
                    spatial: false,
                    baseVolume: 0.75f,
                    cueKey: "ReloadStage");
                return;
            }

            EnsureSession();
            _productionAudio?.Play(LastTriggeredCue, transform, 0.75f);
        }

        public void OnWeaponDryFire(WeaponId weaponId)
        {
            DryFireAudioCount++;
            LastTriggeredCue = AudioCue.DryFire;

            if (_hasSiblingShotDiscovery)
                return;

            if (_weaponPresenter != null)
            {
                _weaponPresenter.OnWeaponDryFire(weaponId);
                return;
            }

            if (_priorityDirector != null)
            {
                AudioClip clip = ResolveWeaponDryFireClip(weaponId);
                _priorityDirector.PlayClip(
                    AudioPriorityTier.WeaponsPlayer,
                    clip,
                    transform.position,
                    spatial: false,
                    baseVolume: 0.55f,
                    cueKey: "DryFire");
                return;
            }

            EnsureSession();
            _productionAudio?.Play(AudioCue.DryFire, transform, 0.55f);
        }

        public void OnWeaponEquipped(WeaponId weaponId)
        {
            EquipAudioCount++;
            LastTriggeredCue = AudioCue.Equip;

            if (_hasSiblingShotDiscovery)
                return;

            if (_weaponPresenter != null)
            {
                _weaponPresenter.OnWeaponEquipped(weaponId);
                return;
            }

            if (_priorityDirector != null)
            {
                AudioClip clip = ResolveWeaponEquipClip(weaponId);
                _priorityDirector.PlayClip(
                    AudioPriorityTier.WeaponsPlayer,
                    clip,
                    transform.position,
                    spatial: false,
                    baseVolume: 0.65f,
                    cueKey: "WeaponEquip");
                return;
            }

            EnsureSession();
            _productionAudio?.Play(AudioCue.Equip, transform, 0.65f);
        }

        private bool TryResolveCatalogProfile(WeaponId weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile)
        {
            CoopAudioCatalogAsset cat = _priorityDirector != null ? _priorityDirector.Catalog : null;
            if (cat == null)
            {
                profile = default;
                return false;
            }

            if (cat.TryGetWeaponProfile(weaponId, out profile))
                return true;

            if (cat.Weapons != null && cat.Weapons.Length > 0)
            {
                profile = cat.Weapons[0];
                return true;
            }

            profile = default;
            return false;
        }

        private AudioClip ResolveWeaponDryFireClip(WeaponId weaponId)
        {
            return TryResolveCatalogProfile(weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile)
                ? CoopAudioCatalogAsset.PickClip(profile.DryFireClips, (uint)(DryFireAudioCount + RejectedAudioCount + 1))
                : null;
        }

        private AudioClip ResolveWeaponEquipClip(WeaponId weaponId)
        {
            return TryResolveCatalogProfile(weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile)
                ? CoopAudioCatalogAsset.PickClip(profile.EquipClips, (uint)(EquipAudioCount + 1))
                : null;
        }

        private AudioClip ResolveReloadStageClip(WeaponId weaponId, MechanicalReloadStage stage)
        {
            if (!TryResolveCatalogProfile(weaponId, out CoopAudioCatalogAsset.WeaponAudioProfile profile))
                return null;

            AudioClip[] clips;
            switch (stage)
            {
                case MechanicalReloadStage.ReserveLocked: clips = profile.ReloadStartClips; break;
                case MechanicalReloadStage.MagOut: clips = profile.ReloadMagOutClips; break;
                case MechanicalReloadStage.MagIn: clips = profile.ReloadMagInClips; break;
                case MechanicalReloadStage.Chambered: clips = profile.ReloadChamberClips; break;
                default: clips = profile.EquipClips; break;
            }

            return CoopAudioCatalogAsset.PickClip(clips, (uint)(ReloadAudioCount + 1));
        }
    }
}
