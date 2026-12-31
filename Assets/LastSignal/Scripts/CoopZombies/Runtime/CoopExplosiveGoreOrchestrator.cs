using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-04 WP-04 / WP-05: 3-Wave Hydrostatic Head-Pop, Asymmetric Ragdoll Torque,
    /// 22ms Local ViewModel Micro-Hitstop &amp; 0.11s FOV Relief Micro-Pulse Orchestrator.
    /// Zero-GC steady state; never mutates Time.timeScale; restores FOV cleanly on OnDisable().
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopExplosiveGoreOrchestrator : MonoBehaviour
    {
        public const int MistPoolCapacity = 6;
        public const int PendingWaveCapacity = 16;
        public const float Wave1ArterialDelaySec = 0.016f;
        public const float Wave2FloorPoolDelaySec = 0.150f;

        private enum GoreWaveKind : byte
        {
            ArterialAndWallDecal = 0,
            ExpandingFloorPool = 1
        }

        private struct PendingGoreWave
        {
            public bool Active;
            public GoreWaveKind Kind;
            public KillFeedbackType FeedbackType;
            public float RemainingSec;
            public Transform StumpTransform;
            public Vector3 ImpactWorldPos;
            public Vector3 CorpseWorldPos;
            public Vector3 BulletDirWorld;
            public bool IsCritical;
        }

        public static CoopExplosiveGoreOrchestrator Instance { get; private set; }

        private readonly ParticleSystem[] _hydrostaticMists = new ParticleSystem[MistPoolCapacity];
        private readonly PendingGoreWave[] _pendingWaves = new PendingGoreWave[PendingWaveCapacity];

        private KillComboState _comboState;
        private Transform _poolRoot;
        private Material _mistMat;
        private Texture2D _mistTex;
        private bool _initialized;
        private int _nextMistIndex;
        private int _lastManualFrame = -1;
        private uint _rngSeed = 0x51A7F00Du;

        private bool _hasReducedShakeOverride;
        private bool _reducedShakeOverride;

        private bool _fallbackFovActive;
        private Camera _fallbackCamera;
        private float _fallbackBaseFov = 90f;
        private float _fallbackFovElapsedSec;
        private float _fallbackFovPeakDeg;
        private float _currentFallbackFovPulseDeg;

        public bool IsInitialized => _initialized;
        public KillComboState ComboState => _comboState;
        public int CurrentComboCount => _comboState.ComboCount;
        public float ComboWindowRemainingSec => _comboState.WindowRemainingSec;
        public int TotalKillsOrchestrated { get; private set; }
        public int TotalHydrostaticMistsSpawned { get; private set; }
        public int TotalWave1Executed { get; private set; }
        public int TotalWave2Executed { get; private set; }
        public int TotalLocalFovPulsesTriggered { get; private set; }
        public int TotalLocalMicroHitstopsTriggered { get; private set; }
        public bool IsFallbackFovPulseActive => _fallbackFovActive;
        public float CurrentFallbackFovPulseDegrees => _currentFallbackFovPulseDeg;
        public Bo6KillConfirmOutput LastLocalOutput { get; private set; }

        public static CoopExplosiveGoreOrchestrator EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopExplosiveGoreOrchestrator>();
            if (Instance == null)
            {
                var go = new GameObject("CoopExplosiveGoreOrchestrator");
                Instance = go.AddComponent<CoopExplosiveGoreOrchestrator>();
            }
            Instance.EnsureInitialized();
            return Instance;
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            else if (!ReferenceEquals(Instance, this))
            {
                Destroy(gameObject);
                return;
            }

            EnsureInitialized();
        }

        private void OnEnable()
        {
            CoopGoreSettings.ReducedGoreChanged += HandleReducedGoreChanged;
        }

        private void OnDisable()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ClearAll();
        }

        private void OnDestroy()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ClearAll();
            CleanupAssets();
            if (ReferenceEquals(Instance, this))
                Instance = null;
        }

        private void Update()
        {
            if (_lastManualFrame == Time.frameCount)
                return;

            StepOrchestrator(Time.deltaTime);
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            BuildMistAssets();

            var rootGo = new GameObject("ExplosiveGoreMistPoolRoot");
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            for (int i = 0; i < MistPoolCapacity; i++)
            {
                var go = new GameObject("HydrostaticMist_" + i);
                go.transform.SetParent(_poolRoot, false);
                go.SetActive(false);

                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.85f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.75f, 2.75f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 5.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.22f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = 1.65f;
                main.maxParticles = 96;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.68f, 0.58f, 0.58f, 0.90f),
                    new Color(1.00f, 0.92f, 0.92f, 0.96f));

                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[]
                {
                    new ParticleSystem.Burst(0f, 34),
                    new ParticleSystem.Burst(0.04f, 24),
                    new ParticleSystem.Burst(0.09f, 16)
                });

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.18f;

                var colOverLife = ps.colorOverLifetime;
                colOverLife.enabled = true;
                var alphaGrad = new Gradient();
                alphaGrad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(Color.white, 0f),
                        new GradientColorKey(Color.white, 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(1f, 0f),
                        new GradientAlphaKey(1f, 0.90f),
                        new GradientAlphaKey(0f, 1f)
                    });
                colOverLife.color = new ParticleSystem.MinMaxGradient(alphaGrad);

                int worldMask = ~((1 << 2) | (1 << 8) | (1 << 9) | (1 << 29) | (1 << 30) | (1 << 31));
                var relay = go.AddComponent<CoopPhysicsBloodCollisionRelay>();
                relay.Configure(
                    ps,
                    worldMask,
                    volumeAreaPerHitM2: 0.022f,
                    dropletSizeScale: 0.85f,
                    minImpactIntervalSec: 0.008f,
                    preferAnimatedWallDrip: true,
                    bounce: 0.015f,
                    dampen: 0.94f,
                    lifetimeLoss: 0.84f);

                CoopBloodAssetLibrary.ConfigureTextureSheet4x4(ps);
                CoopBloodAssetLibrary.ApplyAirDrag(ps, 3.8f, 0.14f);
                CoopBloodAssetLibrary.ApplyOrganicSizeOverLifetime(ps, 0.76f);

                var psr = go.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = _mistMat;
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = 0.055f;
                psr.lengthScale = 2.35f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;

                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _hydrostaticMists[i] = ps;
            }

            _initialized = true;
        }

        public void SetReducedCameraShake(bool reduced)
        {
            _hasReducedShakeOverride = true;
            _reducedShakeOverride = reduced;
        }

        public void ClearReducedCameraShakeOverride()
        {
            _hasReducedShakeOverride = false;
        }

        public void ResetComboForTesting()
        {
            _comboState.Reset();
            LastLocalOutput = default;
        }

        public void ClearAll()
        {
            RestoreStandaloneFovPulse();

            for (int i = 0; i < PendingWaveCapacity; i++)
                _pendingWaves[i].Active = false;

            if (_initialized)
            {
                for (int i = 0; i < MistPoolCapacity; i++)
                {
                    ParticleSystem ps = _hydrostaticMists[i];
                    if (ps != null)
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        if (ps.gameObject.activeSelf)
                            ps.gameObject.SetActive(false);
                    }
                }
            }
        }

        public Bo6KillConfirmOutput ExecuteExplosiveKill(
            KillFeedbackType feedbackType,
            LimbZone struckZone,
            Vector3 impactWorldPos,
            Vector3 corpseWorldPos,
            Vector3 bulletDirWorld,
            string weaponId,
            bool isLocalKiller,
            Transform stumpTransform = null,
            CoopRegionalRagdollController ragdollController = null,
            CoopZombieEyeGlowController eyeGlowController = null,
            CoopProceduralViewModelAnimator localViewModel = null,
            CoopCameraDynamicsPresenter cameraDynamics = null,
            Camera fallbackCamera = null,
            CoopBo6HitmarkerHud hitmarkerHud = null,
            int scorePoints = 0,
            float distanceMeters = 4.0f,
            float caliberBaseSpeedOverride = -1f)
        {
            EnsureInitialized();

            bool isCrit = feedbackType == KillFeedbackType.CriticalHeadKill ||
                          feedbackType == KillFeedbackType.ExplosiveOverkill;
            bool isLimbSever = feedbackType == KillFeedbackType.LimbSeverKill;
            bool reducedGore = CoopGoreSettings.ReducedGoreEnabled;
            bool reducedShake = ResolveReducedCameraShake(cameraDynamics);

            Bo6KillConfirmOutput output;
            if (isLocalKiller)
            {
                output = _comboState.RegisterKill(feedbackType, reducedShake);
                LastLocalOutput = output;

                CoopBo6HitmarkerHud resolvedHud = hitmarkerHud != null ? hitmarkerHud : CoopBo6HitmarkerHud.ActiveInstance;
                resolvedHud?.TriggerKillFeedback(in output, scorePoints);

                if (output.MicroHitstopSec > 0f && localViewModel != null)
                {
                    localViewModel.TriggerMicroHitstop(output.MicroHitstopSec);
                    TotalLocalMicroHitstopsTriggered++;
                }

                if (Mathf.Abs(output.FovPulseDeg) > 1e-5f)
                {
                    if (cameraDynamics != null)
                    {
                        cameraDynamics.TriggerKillFovPulse(output.FovPulseDeg);
                        TotalLocalFovPulsesTriggered++;
                    }
                    else if (fallbackCamera != null)
                    {
                        TriggerStandaloneFovPulse(fallbackCamera, output.FovPulseDeg);
                        TotalLocalFovPulsesTriggered++;
                    }
                }
            }
            else
            {
                output = new Bo6KillConfirmOutput(
                    feedbackType,
                    KillComboState.StandardBasePitch,
                    1.0f,
                    0f,
                    0f,
                    0f,
                    isCrit ? Bo6KillFeelDomain.HeadPopGibCount : (isLimbSever ? Bo6KillFeelDomain.LimbSeverGibCount : 0));
            }

            float caliberEnergy = isCrit ? 120f : (isLimbSever ? 85f : 45f);
            CoopBo6KillAudioController.EnsureInstance().TriggerKillAudio(
                impactWorldPos,
                feedbackType,
                output.ReliefChimePitch,
                caliberEnergy,
                isLocalKiller,
                scheduleFloorDrops: true);

            if (isCrit && eyeGlowController != null)
            {
                eyeGlowController.TriggerDeathExtinguish(0f);
                eyeGlowController.SetHeadPopped(true);
            }

            // Wave 0 (0ms): Hydrostatic mist + 3-tier ballistic gibs + real physics blood droplets + ragdoll torque
            if (!reducedGore)
            {
                SpawnHydrostaticMist(impactWorldPos);
                if (isCrit)
                    SpawnHydrostaticMist(impactWorldPos + new Vector3(0.22f, 0.14f, -0.18f));

                BloodSplatterEventKind wave0Kind = MapFeedbackTypeToSplatterKind(feedbackType);
                FloorBloodPersistencePlan wave0Plan = VisceralBloodPersistenceDomain.EvaluateFloorPersistence(wave0Kind, reducedGore: false);
                CoopArterialSprayPool.EnsureInstance().SpawnBallisticSprayBurst(
                    impactWorldPos,
                    bulletDirWorld,
                    packetCount: isCrit ? 14 : (isLimbSever ? 12 : 8),
                    isCriticalOrSever: isCrit || isLimbSever,
                    holdSec: wave0Plan.HoldDurationSec,
                    fadeSec: wave0Plan.FadeDurationSec);

                if (isCrit || isLimbSever)
                {
                    float caliberSpeed = caliberBaseSpeedOverride > 0.2f
                        ? caliberBaseSpeedOverride
                        : Bo6KillFeelDomain.GetCaliberBaseSpeedMps(weaponId);

                    CoopBallisticGibPool.EnsureInstance().SpawnTieredGibBurst(
                        impactWorldPos,
                        bulletDirWorld,
                        isCrit,
                        caliberSpeed,
                        corpseWorldPos.y,
                        NextSeed());
                }
            }

            if (ragdollController != null && ragdollController.HasRagdollBodies && !ragdollController.IsRagdollActive)
            {
                RagdollImpulseCalculator.GetWeaponImpulseProfile(weaponId, out float baseImpulseNs, out float falloffStartM, out float falloffEndM);
                var dirDomain = new Float3(bulletDirWorld.x, bulletDirWorld.y, bulletDirWorld.z);
                Float3 falloffImp = RagdollImpulseCalculator.ComputeClampedImpulse(
                    dirDomain,
                    baseImpulseNs,
                    distanceMeters,
                    falloffStartM,
                    falloffEndM);

                Bo6RagdollTorqueImpulse torqueImp = Bo6KillFeelDomain.ComputeRagdollTorqueImpulse(
                    struckZone,
                    dirDomain,
                    falloffImp.Magnitude,
                    NextSeed());

                ragdollController.ActivateRagdollWithTorque(
                    struckZone,
                    impactWorldPos,
                    new Vector3(torqueImp.LinearImpulseNs.X, torqueImp.LinearImpulseNs.Y, torqueImp.LinearImpulseNs.Z),
                    new Vector3(torqueImp.SpinTorqueNms.X, torqueImp.SpinTorqueNms.Y, torqueImp.SpinTorqueNms.Z));
            }

            // Wave 1 (+16ms) & Wave 2 (+150ms) across all kills (amplified for crits/overkills/severs)
            QueueWave(
                GoreWaveKind.ArterialAndWallDecal,
                feedbackType,
                Wave1ArterialDelaySec,
                stumpTransform,
                impactWorldPos,
                corpseWorldPos,
                bulletDirWorld,
                isCrit);

            QueueWave(
                GoreWaveKind.ExpandingFloorPool,
                feedbackType,
                Wave2FloorPoolDelaySec,
                stumpTransform,
                impactWorldPos,
                corpseWorldPos,
                bulletDirWorld,
                isCrit);

            if (isLocalKiller && !reducedGore && CoopLensBloodSplatterHud.ActiveInstance != null)
            {
                Camera localCam = fallbackCamera != null ? fallbackCamera : Camera.main;
                float effectiveDist = localCam != null
                    ? Vector3.Distance(localCam.transform.position, impactWorldPos)
                    : distanceMeters;

                if (effectiveDist < VisceralBloodPersistenceDomain.LensMaxTriggerDistanceMeters)
                {
                    float horizBias = 0f;
                    if (localCam != null)
                    {
                        Vector3 toImpact = impactWorldPos - localCam.transform.position;
                        if (toImpact.sqrMagnitude > 0.0001f)
                            horizBias = Mathf.Clamp(Vector3.Dot(localCam.transform.right, toImpact.normalized), -1f, 1f);
                    }

                    BloodSplatterEventKind lensKind = MapFeedbackTypeToSplatterKind(feedbackType);
                    CoopLensBloodSplatterHud.ActiveInstance.TriggerVisceralEvent(lensKind, effectiveDist, horizBias);
                }
            }

            TotalKillsOrchestrated++;
            return output;
        }

        public void StepOrchestrator(float dt)
        {
            _lastManualFrame = Time.frameCount;
            float clampedDt = Bo6KillFeelDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            _comboState.Step(clampedDt);
            StepStandaloneFovPulse(clampedDt);

            for (int i = 0; i < PendingWaveCapacity; i++)
            {
                ref PendingGoreWave wave = ref _pendingWaves[i];
                if (!wave.Active)
                    continue;

                wave.RemainingSec -= clampedDt;
                if (wave.RemainingSec <= 0f)
                {
                    wave.Active = false;
                    ExecuteWave(in wave);
                }
            }
        }

        private void ExecuteWave(in PendingGoreWave wave)
        {
            bool reducedGore = CoopGoreSettings.ReducedGoreEnabled;
            if (wave.Kind == GoreWaveKind.ArterialAndWallDecal)
            {
                Transform validStump = (wave.StumpTransform != null && wave.StumpTransform.gameObject.activeInHierarchy)
                    ? wave.StumpTransform
                    : null;

                bool isSeverOrCrit = wave.FeedbackType == KillFeedbackType.CriticalHeadKill
                    || wave.FeedbackType == KillFeedbackType.ExplosiveOverkill
                    || wave.FeedbackType == KillFeedbackType.LimbSeverKill;

                CoopArterialSprayPool.EnsureInstance().AcquireArterialFountain(
                    validStump,
                    wave.ImpactWorldPos,
                    wave.BulletDirWorld,
                    reducedGoreOverride: reducedGore,
                    durationOverrideSec: isSeverOrCrit ? 4.20f : 2.20f);

                if (!reducedGore && CoopExpandingBloodDecalPool.Instance != null)
                {
                    Vector3 exitDir = wave.BulletDirWorld.sqrMagnitude > 0.0001f
                        ? wave.BulletDirWorld.normalized
                        : Vector3.forward;
                    Vector3 exitVel = exitDir * (wave.IsCritical ? 9.4f : 7.0f)
                        + Vector3.up * (wave.IsCritical ? 1.05f : 0.60f);
                    CoopExpandingBloodDecalPool.Instance.ScheduleBallisticBloodSpray(
                        wave.ImpactWorldPos,
                        exitVel,
                        rayCount: wave.IsCritical ? 4 : 2,
                        severity01: wave.FeedbackType == KillFeedbackType.ExplosiveOverkill ? 1.0f : (wave.IsCritical ? 0.85f : 0.65f),
                        seed: NextSeed(),
                        isCastOffArc: wave.FeedbackType == KillFeedbackType.LimbSeverKill,
                        isShotgunOrExplosive: wave.FeedbackType == KillFeedbackType.ExplosiveOverkill || wave.IsCritical);
                }

                TotalWave1Executed++;
            }
            else if (wave.Kind == GoreWaveKind.ExpandingFloorPool)
            {
                if (!reducedGore)
                {
                    BloodSplatterEventKind eventKind = MapFeedbackTypeToSplatterKind(wave.FeedbackType);
                    FloorBloodPersistencePlan floorPlan = VisceralBloodPersistenceDomain.EvaluateFloorPersistence(eventKind, reducedGore: false);
                    Transform validStump = (wave.StumpTransform != null && wave.StumpTransform.gameObject.activeInHierarchy)
                        ? wave.StumpTransform
                        : null;
                    Vector3 drainOrigin = validStump != null ? validStump.position : wave.ImpactWorldPos;
                    Vector3 drainDir = (Vector3.down * 0.65f + (wave.BulletDirWorld.sqrMagnitude > 0.0001f ? wave.BulletDirWorld.normalized * 0.35f : Vector3.forward * 0.35f)).normalized;

                    CoopArterialSprayPool.EnsureInstance().SpawnBallisticSprayBurst(
                        drainOrigin,
                        drainDir,
                        packetCount: wave.IsCritical ? 10 : 6,
                        isCriticalOrSever: wave.IsCritical,
                        holdSec: floorPlan.HoldDurationSec,
                        fadeSec: floorPlan.FadeDurationSec);
                }
                TotalWave2Executed++;
            }
        }

        private void QueueWave(
            GoreWaveKind kind,
            KillFeedbackType feedbackType,
            float delaySec,
            Transform stumpTransform,
            Vector3 impactWorldPos,
            Vector3 corpseWorldPos,
            Vector3 bulletDirWorld,
            bool isCritical)
        {
            for (int i = 0; i < PendingWaveCapacity; i++)
            {
                if (!_pendingWaves[i].Active)
                {
                    _pendingWaves[i] = new PendingGoreWave
                    {
                        Active = true,
                        Kind = kind,
                        FeedbackType = feedbackType,
                        RemainingSec = delaySec,
                        StumpTransform = stumpTransform,
                        ImpactWorldPos = impactWorldPos,
                        CorpseWorldPos = corpseWorldPos,
                        BulletDirWorld = bulletDirWorld,
                        IsCritical = isCritical
                    };
                    return;
                }
            }

            var immediate = new PendingGoreWave
            {
                Active = true,
                Kind = kind,
                FeedbackType = feedbackType,
                RemainingSec = 0f,
                StumpTransform = stumpTransform,
                ImpactWorldPos = impactWorldPos,
                CorpseWorldPos = corpseWorldPos,
                BulletDirWorld = bulletDirWorld,
                IsCritical = isCritical
            };
            ExecuteWave(in immediate);
        }

        private static BloodSplatterEventKind MapFeedbackTypeToSplatterKind(KillFeedbackType feedbackType)
        {
            switch (feedbackType)
            {
                case KillFeedbackType.CriticalHeadKill: return BloodSplatterEventKind.HeadPopExplosion;
                case KillFeedbackType.ExplosiveOverkill: return BloodSplatterEventKind.ExplosiveOverkill;
                case KillFeedbackType.LimbSeverKill: return BloodSplatterEventKind.LimbSever;
                default: return BloodSplatterEventKind.StandardKill;
            }
        }

        private void SpawnHydrostaticMist(Vector3 worldPos)
        {
            ParticleSystem ps = _hydrostaticMists[_nextMistIndex];
            _nextMistIndex = (_nextMistIndex + 1) % MistPoolCapacity;
            if (ps == null)
                return;

            ps.transform.position = worldPos;
            ps.gameObject.SetActive(true);
            ps.Clear(true);
            ps.Play(true);
            TotalHydrostaticMistsSpawned++;
        }

        private void TriggerStandaloneFovPulse(Camera cam, float peakDeltaDeg)
        {
            if (cam == null)
                return;

            if (!_fallbackFovActive || !ReferenceEquals(_fallbackCamera, cam))
            {
                RestoreStandaloneFovPulse();
                _fallbackCamera = cam;
                _fallbackBaseFov = cam.fieldOfView;
            }

            _fallbackFovActive = true;
            _fallbackFovElapsedSec = 0f;
            _fallbackFovPeakDeg = peakDeltaDeg;
            _currentFallbackFovPulseDeg = 0f;
        }

        private void StepStandaloneFovPulse(float clampedDt)
        {
            if (!_fallbackFovActive)
                return;

            if (_fallbackCamera == null)
            {
                _fallbackFovActive = false;
                _currentFallbackFovPulseDeg = 0f;
                return;
            }

            _fallbackFovElapsedSec += clampedDt;
            if (_fallbackFovElapsedSec >= Bo6KillFeelDomain.FovPulseTotalDurationSec)
            {
                RestoreStandaloneFovPulse();
                return;
            }

            _currentFallbackFovPulseDeg = Bo6KillFeelDomain.EvaluateFovPulseDeltaDeg(
                _fallbackFovElapsedSec,
                _fallbackFovPeakDeg);
            _fallbackCamera.fieldOfView = Mathf.Clamp(
                _fallbackBaseFov + _currentFallbackFovPulseDeg,
                CameraDynamicsDomain.MinFovDegrees,
                CameraDynamicsDomain.MaxFovDegrees);
        }

        private void RestoreStandaloneFovPulse()
        {
            if (_fallbackFovActive && _fallbackCamera != null)
                _fallbackCamera.fieldOfView = _fallbackBaseFov;

            _fallbackFovActive = false;
            _fallbackFovElapsedSec = 0f;
            _fallbackFovPeakDeg = 0f;
            _currentFallbackFovPulseDeg = 0f;
            _fallbackCamera = null;
        }

        private bool ResolveReducedCameraShake(CoopCameraDynamicsPresenter cameraDynamics)
        {
            if (_hasReducedShakeOverride)
                return _reducedShakeOverride;

            if (cameraDynamics != null)
                return cameraDynamics.CameraMotionScale <= 0.30f;

            CoopMetaProfileService meta = CoopMetaProfileService.Instance;
            if (meta != null)
                return meta.CurrentProfile.Accessibility.ReducedCameraShake;

            return false;
        }

        private void HandleReducedGoreChanged(bool reduced)
        {
            if (!reduced || !_initialized)
                return;

            for (int i = 0; i < MistPoolCapacity; i++)
            {
                ParticleSystem ps = _hydrostaticMists[i];
                if (ps != null)
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    if (ps.gameObject.activeSelf)
                        ps.gameObject.SetActive(false);
                }
            }
        }

        private uint NextSeed()
        {
            _rngSeed ^= _rngSeed << 13;
            _rngSeed ^= _rngSeed >> 17;
            _rngSeed ^= _rngSeed << 5;
            return _rngSeed;
        }

        private void BuildMistAssets()
        {
            Texture2D atlas = CoopBloodAssetLibrary.GetSplatterAtlas4x4();
            Texture2D tex;
            if (atlas != null)
            {
                _mistTex = null;
                tex = atlas;
            }
            else
            {
                _mistTex = CoopBloodAssetLibrary.BuildFallbackSplatterAtlas();
                tex = _mistTex;
            }

            _mistMat = CoopBloodAssetLibrary.CreateLitBloodParticleMaterial(
                "SGore04_HydrostaticMistMat",
                tex,
                smoothness: 0.82f,
                ambientFloor: 0.18f);
        }

        private void CleanupAssets()
        {
            if (_mistMat != null)
            {
                if (Application.isPlaying) Destroy(_mistMat);
                else DestroyImmediate(_mistMat);
                _mistMat = null;
            }
            if (_mistTex != null)
            {
                if (Application.isPlaying) Destroy(_mistTex);
                else DestroyImmediate(_mistTex);
                _mistTex = null;
            }
            _initialized = false;
        }
    }
}
