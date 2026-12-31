using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-03 WP-02: Pre-warmed 10-slot stump-attached pressurized arterial blood fountain pool
    /// (plus 4 subtle neutral mist slots for Reduced Gore). Parents emitters directly to severed stump
    /// transforms so fountains track stumbling headless zombies and rolling ragdolls with 0 B/frame GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopArterialSprayPool : MonoBehaviour
    {
        public const int PoolCapacity = 10;
        public const int ReducedMistCapacity = 4;
        public const int PacketPoolCapacity = 220;
        private const float MaxDrainDurationSec = 3.2f;
        private const int WorldCollisionExcludeMask = (1 << 2) | (1 << 8) | (1 << 9) | (1 << 29) | (1 << 30) | (1 << 31);

        private struct BloodPacket
        {
            public bool Active;
            public bool IsWallRunoff;
            public Vector3 Position;
            public Vector3 Velocity;
            public float AgeSec;
            public float VolumeAreaM2;
            public float SizeScale;
            public float HoldSec;
            public float FadeSec;
        }

        private struct FountainSlot
        {
            public GameObject Go;
            public Transform Tr;
            public ParticleSystem Ps;
            public ParticleSystem.MainModule Main;
            public ParticleSystem.EmissionModule Emission;
            public Transform AttachedStump;
            public float ElapsedSec;
            public float DurationSec;
            public float CurrentPressure;
            public float DripAccumSec;
            public float BallisticDropAccum;
            public float DrainElapsedSec;
            public bool Active;
            public bool Draining;
            public bool PendingReparent;
            public bool IsCorpseWoundBleed;
            public int AcquiredOrder;
        }

        public static CoopArterialSprayPool Instance { get; private set; }

        private readonly FountainSlot[] _fountains = new FountainSlot[PoolCapacity];
        private readonly ParticleSystem[] _reducedMists = new ParticleSystem[ReducedMistCapacity];
        private readonly BloodPacket[] _packets = new BloodPacket[PacketPoolCapacity];
        private readonly RaycastHit[] _packetHits = new RaycastHit[4];

        private Transform _poolRoot;
        private ParticleSystem _packetStreamPs;
        private Material _bloodParticleMat;
        private Material _reducedMistMat;
        private Texture2D _mistTex;
        private bool _prewarmed;
        private int _acquireSequence;
        private int _pendingReparentCount;
        private int _nextMistIndex;
        private int _nextPacketIndex;
        private int _lastManualFrame = -1;
        private int _worldCollisionMask = ~WorldCollisionExcludeMask;
        private uint _packetSeed = 0x7A91C3B5u;

        public bool IsPrewarmed => _prewarmed;
        public int ActiveFountainCount { get; private set; }
        public int DrainingFountainCount { get; private set; }
        public int ActivePacketCount { get; private set; }
        public int BallisticStreamParticleCount => _packetStreamPs != null ? _packetStreamPs.particleCount : 0;
        public int TotalFountainsTriggered { get; private set; }
        public int TotalReducedMistBursts { get; private set; }
        public int TotalPacketsSpawned { get; private set; }
        public int TotalPhysicsFloorHits { get; private set; }
        public int TotalPhysicsWallHits { get; private set; }

        public static CoopArterialSprayPool EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopArterialSprayPool>();
            if (Instance == null)
            {
                var go = new GameObject("CoopArterialSprayPool");
                Instance = go.AddComponent<CoopArterialSprayPool>();
            }
            Instance.EnsurePrewarmed();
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

            EnsurePrewarmed();
        }

        private void OnEnable()
        {
            CoopGoreSettings.ReducedGoreChanged += HandleReducedGoreChanged;
        }

        private void OnDisable()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ReleaseAll(deferReparent: true);
        }

        private void OnDestroy()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ReleaseAll(deferReparent: true);
            CleanupAssets();
            if (ReferenceEquals(Instance, this))
                Instance = null;
        }

        private void Update()
        {
            if (_lastManualFrame == Time.frameCount)
                return;

            StepPool(Time.deltaTime);
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;

            BuildMaterials();

            var rootGo = new GameObject("ArterialSprayPoolRoot");
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            for (int i = 0; i < PoolCapacity; i++)
                CreateFountainSlot(i);

            CreatePacketStreamSystem();

            for (int i = 0; i < ReducedMistCapacity; i++)
            {
                var go = new GameObject("ReducedGoreMist_" + i);
                go.SetActive(false);
                go.transform.SetParent(_poolRoot, false);

                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.35f;
                main.startLifetime = 0.25f;
                main.startSpeed = 1.4f;
                main.startSize = 0.16f;
                main.maxParticles = 12;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new Color(0.22f, 0.22f, 0.24f, 0.55f);

                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8) });

                var psr = go.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = _reducedMistMat;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;

                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _reducedMists[i] = ps;
            }

            ActiveFountainCount = 0;
            _pendingReparentCount = 0;
            _prewarmed = true;
        }

        private void CreateFountainSlot(int index)
        {
            var go = new GameObject("ArterialFountain_" + index);
            go.SetActive(false);
            go.transform.SetParent(_poolRoot, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = GoreAudioVfxDomain.DefaultArterialDurationSec;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.10f, 3.10f);
            main.startSpeed = 4.8f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.070f, 0.165f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 1.70f;
            main.maxParticles = 420;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.68f, 0.58f, 0.58f, 0.94f),
                new Color(1.00f, 0.92f, 0.92f, 0.98f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 260f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 42),
                new ParticleSystem.Burst(0.04f, 32),
                new ParticleSystem.Burst(0.10f, 26),
                new ParticleSystem.Burst(0.18f, 20)
            });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 13f;
            shape.radius = 0.030f;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.24f;
            noise.frequency = 2.4f;
            noise.scrollSpeed = 1.4f;
            noise.octaveCount = 2;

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
                    new GradientAlphaKey(1f, 0.94f),
                    new GradientAlphaKey(0f, 1f)
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(alphaGrad);

            var relay = go.AddComponent<CoopPhysicsBloodCollisionRelay>();
            relay.Configure(
                ps,
                _worldCollisionMask,
                volumeAreaPerHitM2: 0.020f,
                dropletSizeScale: 0.85f,
                minImpactIntervalSec: 0.008f,
                preferAnimatedWallDrip: true,
                bounce: 0.015f,
                dampen: 0.94f,
                lifetimeLoss: 0.84f);

            CoopBloodAssetLibrary.ConfigureTextureSheet4x4(ps);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _bloodParticleMat;
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.075f;
            psr.lengthScale = 2.90f;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            _fountains[index] = new FountainSlot
            {
                Go = go,
                Tr = go.transform,
                Ps = ps,
                Main = main,
                Emission = emission,
                AttachedStump = null,
                ElapsedSec = 0f,
                DurationSec = GoreAudioVfxDomain.DefaultArterialDurationSec,
                CurrentPressure = 0f,
                DripAccumSec = 0f,
                BallisticDropAccum = 0f,
                DrainElapsedSec = 0f,
                Active = false,
                Draining = false,
                PendingReparent = false,
                IsCorpseWoundBleed = false,
                AcquiredOrder = 0
            };
        }

        private void CreatePacketStreamSystem()
        {
            var go = new GameObject("BallisticBloodStreamParticles");
            go.transform.SetParent(_poolRoot, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.85f, 2.75f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.065f, 0.145f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 1.60f;
            main.maxParticles = 768;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.72f, 0.62f, 0.62f, 0.96f),
                new Color(1.00f, 0.94f, 0.94f, 0.99f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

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
                    new GradientAlphaKey(1f, 0.94f),
                    new GradientAlphaKey(0f, 1f)
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(alphaGrad);

            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.collidesWith = _worldCollisionMask;
            col.sendCollisionMessages = false;
            col.bounce = 0.01f;
            col.dampen = 0.96f;
            col.lifetimeLoss = 0.94f;
            col.radiusScale = 0.08f;
            col.quality = ParticleSystemCollisionQuality.High;

            CoopBloodAssetLibrary.ConfigureTextureSheet4x4(ps);
            CoopBloodAssetLibrary.ApplyAirDrag(ps, 5.5f, 0.08f);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _bloodParticleMat;
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.085f;
            psr.lengthScale = 3.10f;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _packetStreamPs = ps;
        }

        public void EmitVisualBloodStreamDroplet(Vector3 worldPos, Vector3 initialVelocity, float sizeScale = 0.85f)
        {
            if (CoopGoreSettings.ReducedGoreEnabled)
                return;

            EnsurePrewarmed();
            if (_packetStreamPs == null)
                return;

            float safeScale = (!float.IsNaN(sizeScale) && !float.IsInfinity(sizeScale) && sizeScale > 0.1f)
                ? Mathf.Clamp(sizeScale, 0.35f, 1.45f)
                : 0.85f;

            if (!_packetStreamPs.isPlaying)
                _packetStreamPs.Play(false);

            uint h = NextPacketSeed();
            float r1 = (h & 0xFFFFu) / 65535.0f;
            float r2 = ((h >> 16) & 0xFFFFu) / 65535.0f;

            ParticleSystem.EmitParams ep = default;
            ep.applyShapeToPosition = false;
            ep.position = worldPos;
            ep.velocity = initialVelocity;
            ep.startLifetime = 2.15f + 0.55f * r1;
            ep.startSize = (0.068f + 0.055f * r2) * safeScale;
            ep.startColor = CoopBloodAssetLibrary.EvaluateArterialColor(0.35f + 0.65f * r1, 0.96f);
            _packetStreamPs.Emit(ep, 1);

            // Emit a smaller trailing wake droplet along the same velocity arc so blood reads as a cohesive liquid stream
            ep.velocity = initialVelocity * 0.86f + Vector3.down * 0.12f;
            ep.startLifetime = 1.95f + 0.45f * r2;
            ep.startSize = (0.044f + 0.036f * r1) * safeScale;
            ep.startColor = CoopBloodAssetLibrary.EvaluateArterialColor(0.25f + 0.55f * r2, 0.92f);
            _packetStreamPs.Emit(ep, 1);
        }

        private void FlushPendingReparents()
        {
            if (_pendingReparentCount <= 0)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                ref FountainSlot slot = ref _fountains[i];
                if (!slot.PendingReparent)
                    continue;

                slot.PendingReparent = false;
                if (slot.Tr != null && _poolRoot != null)
                {
                    slot.Tr.SetParent(_poolRoot, false);
                    slot.Tr.localPosition = Vector3.zero;
                    slot.Tr.localRotation = Quaternion.identity;
                    if (slot.Go != null)
                        slot.Go.SetActive(false);
                }
            }

            _pendingReparentCount = 0;
        }

        public int AcquireArterialFountain(
            Transform stumpTransform,
            Vector3 fallbackWorldPos,
            Vector3 fallbackForward,
            bool? reducedGoreOverride = null,
            float durationOverrideSec = -1f,
            bool isCorpseWoundBleed = false)
        {
            EnsurePrewarmed();
            FlushPendingReparents();

            bool reducedGore = reducedGoreOverride ?? CoopGoreSettings.ReducedGoreEnabled;
            if (reducedGore)
            {
                ParticleSystem mist = _reducedMists[_nextMistIndex];
                _nextMistIndex = (_nextMistIndex + 1) % ReducedMistCapacity;
                if (mist != null)
                {
                    mist.transform.position = stumpTransform != null ? stumpTransform.position : fallbackWorldPos;
                    mist.gameObject.SetActive(true);
                    mist.Play(true);
                }
                TotalReducedMistBursts++;
                return -1;
            }

            int chosenSlot = -1;
            int oldestDrainingOrder = int.MaxValue;
            int oldestDrainingSlot = -1;
            int oldestActiveOrder = int.MaxValue;
            int oldestActiveSlot = 0;

            for (int i = 0; i < PoolCapacity; i++)
            {
                if (!_fountains[i].Active && !_fountains[i].Draining)
                {
                    chosenSlot = i;
                    break;
                }

                if (_fountains[i].Draining)
                {
                    if (_fountains[i].AcquiredOrder < oldestDrainingOrder)
                    {
                        oldestDrainingOrder = _fountains[i].AcquiredOrder;
                        oldestDrainingSlot = i;
                    }
                }
                else if (_fountains[i].AcquiredOrder < oldestActiveOrder)
                {
                    oldestActiveOrder = _fountains[i].AcquiredOrder;
                    oldestActiveSlot = i;
                }
            }

            if (chosenSlot < 0)
            {
                if (oldestDrainingSlot >= 0)
                {
                    chosenSlot = oldestDrainingSlot;
                    FinishDrainingFountainInternal(chosenSlot, deferReparent: false);
                }
                else
                {
                    chosenSlot = oldestActiveSlot;
                    ReleaseFountainInternal(chosenSlot, deferReparent: false);
                }
            }

            if (_fountains[chosenSlot].Go == null || _fountains[chosenSlot].Tr == null)
                CreateFountainSlot(chosenSlot);

            ref FountainSlot slot = ref _fountains[chosenSlot];
            slot.PendingReparent = false;
            slot.Draining = false;
            slot.DrainElapsedSec = 0f;
            slot.AttachedStump = stumpTransform;
            if (stumpTransform != null)
            {
                slot.Tr.SetParent(stumpTransform, false);
                if (isCorpseWoundBleed)
                {
                    slot.Tr.localPosition = new Vector3(0f, 0.02f, 0.08f);
                    float yawJitter = ((_acquireSequence * 47) % 80) - 40f;
                    slot.Tr.localRotation = Quaternion.Euler(28f, yawJitter, 0f);
                }
                else
                {
                    slot.Tr.localPosition = new Vector3(0f, 0.04f, 0f);
                    float pitchJitter = -90f + ((_acquireSequence % 5) - 2) * 7f;
                    float yawJitter = ((_acquireSequence * 47) % 60) - 30f;
                    slot.Tr.localRotation = Quaternion.Euler(pitchJitter, yawJitter, 0f);
                }
            }
            else
            {
                slot.Tr.SetParent(_poolRoot, false);
                Vector3 fwd = fallbackForward.sqrMagnitude > 0.0001f ? fallbackForward.normalized : Vector3.up;
                slot.Tr.SetPositionAndRotation(fallbackWorldPos, Quaternion.LookRotation(fwd, Vector3.up));
            }

            float duration = (durationOverrideSec > 0.1f && !float.IsNaN(durationOverrideSec) && !float.IsInfinity(durationOverrideSec))
                ? durationOverrideSec
                : GoreAudioVfxDomain.DefaultArterialDurationSec;

            slot.ElapsedSec = 0f;
            slot.DurationSec = duration;
            slot.CurrentPressure = GoreAudioVfxDomain.EvaluateArterialPressure(0f, slot.DurationSec);
            slot.DripAccumSec = 0f;
            slot.BallisticDropAccum = 0f;
            slot.IsCorpseWoundBleed = isCorpseWoundBleed;
            slot.Active = true;
            slot.AcquiredOrder = ++_acquireSequence;

            if (isCorpseWoundBleed)
            {
                slot.Emission.rateOverTimeMultiplier = 115f * slot.CurrentPressure;
                slot.Main.startSpeedMultiplier = 1.65f * (0.45f + 0.55f * slot.CurrentPressure);
            }
            else
            {
                slot.Emission.rateOverTimeMultiplier = 240f * slot.CurrentPressure;
                slot.Main.startSpeedMultiplier = 4.6f * (0.42f + 0.58f * slot.CurrentPressure);
            }

            slot.Go.SetActive(true);
            slot.Ps.Clear(true);
            slot.Ps.Play(true);

            ActiveFountainCount++;
            TotalFountainsTriggered++;

            int initPackets = isCorpseWoundBleed ? 2 : 4;
            Vector3 initOrigin = slot.Tr.position;
            Vector3 initForward = slot.Tr.forward;
            var stumpDirDomain = new Float3(initForward.x, initForward.y, initForward.z);
            for (int p = 0; p < initPackets; p++)
            {
                PhysicsBloodStreamDomain.ComputeArterialSpurtPacketVelocity(
                    stumpDirDomain,
                    slot.CurrentPressure * (isCorpseWoundBleed ? 0.55f : 1.0f),
                    p,
                    NextPacketSeed(),
                    out Float3 velDomain,
                    out float addedAreaM2);
                SpawnDrippingBloodPacket(
                    initOrigin,
                    new Vector3(velDomain.X, velDomain.Y, velDomain.Z),
                    addedAreaM2,
                    VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
                    VisceralBloodPersistenceDomain.DefaultFloorFadeSec,
                    sizeScale: isCorpseWoundBleed ? 0.72f : 0.88f,
                    isWallRunoff: false);
            }

            return chosenSlot;
        }

        /// <summary>
        /// Emits a zero-GC burst of ballistic blood packets along an exit/impact direction.
        /// Each packet flies with gravity &amp; drag and accumulates floor pools or wall splatters on impact.
        /// </summary>
        public int SpawnBallisticSprayBurst(
            Vector3 originWorld,
            Vector3 sprayDirWorld,
            int packetCount,
            bool isCriticalOrSever,
            float holdSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec)
        {
            if (CoopGoreSettings.ReducedGoreEnabled || packetCount <= 0)
                return 0;

            EnsurePrewarmed();

            int count = packetCount > 32 ? 32 : packetCount;
            var dirDomain = new Float3(sprayDirWorld.x, sprayDirWorld.y, sprayDirWorld.z);
            int spawned = 0;
            float sizeScale = isCriticalOrSever ? 1.0f : 0.78f;

            for (int i = 0; i < count; i++)
            {
                PhysicsBloodStreamDomain.ComputeKillImpactSprayVelocity(
                    dirDomain,
                    isCriticalOrSever,
                    i,
                    NextPacketSeed(),
                    out Float3 velDomain,
                    out float addedAreaM2);

                if (SpawnDrippingBloodPacket(
                    originWorld,
                    new Vector3(velDomain.X, velDomain.Y, velDomain.Z),
                    addedAreaM2,
                    holdSec,
                    fadeSec,
                    sizeScale,
                    isWallRunoff: false))
                {
                    spawned++;
                }
            }

            return spawned;
        }

        /// <summary>
        /// Emits a single zero-GC ballistic blood droplet packet into the pre-allocated ring buffer.
        /// </summary>
        public bool SpawnDrippingBloodPacket(
            Vector3 worldPos,
            Vector3 initialVelocity,
            float volumeAreaM2 = 0.055f,
            float holdSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec,
            float sizeScale = 0.72f,
            bool isWallRunoff = false)
        {
            if (CoopGoreSettings.ReducedGoreEnabled)
                return false;

            EnsurePrewarmed();

            int idx = _nextPacketIndex;
            _nextPacketIndex = (_nextPacketIndex + 1) % PacketPoolCapacity;

            ref BloodPacket pkt = ref _packets[idx];
            if (!pkt.Active)
                ActivePacketCount++;

            pkt.Active = true;
            pkt.IsWallRunoff = isWallRunoff;
            pkt.Position = worldPos;
            pkt.Velocity = initialVelocity;
            pkt.AgeSec = 0f;
            pkt.VolumeAreaM2 = (!float.IsNaN(volumeAreaM2) && !float.IsInfinity(volumeAreaM2) && volumeAreaM2 > 0.001f)
                ? volumeAreaM2
                : 0.045f;
            pkt.SizeScale = (!float.IsNaN(sizeScale) && !float.IsInfinity(sizeScale) && sizeScale > 0.1f)
                ? sizeScale
                : 0.72f;
            pkt.HoldSec = holdSec;
            pkt.FadeSec = fadeSec;

            EmitVisualBloodStreamDroplet(worldPos, initialVelocity, pkt.SizeScale);

            TotalPacketsSpawned++;
            return true;
        }

        public Transform GetEmitterTransform(int handle)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return null;
            return _fountains[handle].Active ? _fountains[handle].Tr : null;
        }

        public ParticleSystem GetFountainParticleSystem(int handle)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return null;
            return _fountains[handle].Ps;
        }

        public float GetSlotPressure(int handle)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return 0f;
            return _fountains[handle].Active ? _fountains[handle].CurrentPressure : 0f;
        }

        public void ReleaseFountain(int handle, bool deferReparent = false)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return;
            ReleaseFountainInternal(handle, deferReparent);
        }

        public void ClearPackets()
        {
            for (int i = 0; i < PacketPoolCapacity; i++)
                _packets[i].Active = false;
            ActivePacketCount = 0;
            if (_packetStreamPs != null)
                _packetStreamPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void ReleaseAll(bool deferReparent = false)
        {
            if (!_prewarmed)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                if (_fountains[i].Active)
                    ReleaseFountainInternal(i, deferReparent);
                else if (_fountains[i].Draining)
                    FinishDrainingFountainInternal(i, deferReparent);
            }
            ActiveFountainCount = 0;
            DrainingFountainCount = 0;
            ClearPackets();
        }

        public void StepPool(float dt)
        {
            _lastManualFrame = Time.frameCount;
            if (!_prewarmed)
                return;

            FlushPendingReparents();

            if (ActiveFountainCount <= 0 && DrainingFountainCount <= 0 && ActivePacketCount <= 0)
                return;

            float clampedDt = GoreAudioVfxDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            if (ActiveFountainCount > 0)
            {
                for (int i = 0; i < PoolCapacity; i++)
                {
                    ref FountainSlot slot = ref _fountains[i];
                    if (!slot.Active)
                        continue;

                    if (slot.Go == null || slot.Tr == null)
                    {
                        ReleaseFountainInternal(i, deferReparent: false);
                        continue;
                    }

                    if (slot.AttachedStump != null && !slot.AttachedStump.gameObject.activeInHierarchy)
                    {
                        BeginDrainingFountainInternal(i);
                        continue;
                    }

                    slot.ElapsedSec += clampedDt;
                    if (slot.ElapsedSec >= slot.DurationSec)
                    {
                        BeginDrainingFountainInternal(i);
                        continue;
                    }

                    float pressure = GoreAudioVfxDomain.EvaluateArterialPressure(slot.ElapsedSec, slot.DurationSec);
                    slot.CurrentPressure = pressure;
                    if (slot.IsCorpseWoundBleed)
                    {
                        slot.Emission.rateOverTimeMultiplier = 115f * pressure;
                        slot.Main.startSpeedMultiplier = 1.65f * (0.45f + 0.55f * pressure);
                    }
                    else
                    {
                        slot.Emission.rateOverTimeMultiplier = 240f * pressure;
                        slot.Main.startSpeedMultiplier = 4.6f * (0.42f + 0.58f * pressure);
                    }

                    if (!slot.IsCorpseWoundBleed && pressure > 0.22f && !CoopGoreSettings.ReducedGoreEnabled)
                    {
                        slot.BallisticDropAccum += clampedDt;
                        if (slot.BallisticDropAccum >= 0.18f)
                        {
                            slot.BallisticDropAccum -= 0.18f;
                            CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.Instance;
                            if (decalPool != null)
                            {
                                Vector3 sprayDir = slot.Tr.forward;
                                float jetSpeed = Mathf.Lerp(2.4f, 6.4f, pressure);
                                Vector3 jetVelocity = sprayDir * jetSpeed + Vector3.up * (0.85f * pressure);
                                decalPool.ScheduleBallisticBloodSpray(
                                    slot.Tr.position,
                                    jetVelocity,
                                    rayCount: 1,
                                    severity01: Mathf.Clamp01(0.45f + pressure * 0.55f),
                                    seed: NextPacketSeed(),
                                    isCastOffArc: true);
                            }
                        }
                    }

                    if (pressure > 0.08f && !CoopGoreSettings.ReducedGoreEnabled)
                    {
                        slot.DripAccumSec += clampedDt;
                        while (slot.DripAccumSec >= 0.065f)
                        {
                            slot.DripAccumSec -= 0.065f;
                            Vector3 emitPos = slot.Tr.position;
                            Vector3 sprayFwd = slot.Tr.forward;
                            var dirDomain = new Float3(sprayFwd.x, sprayFwd.y, sprayFwd.z);
                            PhysicsBloodStreamDomain.ComputeArterialSpurtPacketVelocity(
                                dirDomain,
                                pressure * (slot.IsCorpseWoundBleed ? 0.50f : 1.0f),
                                0,
                                NextPacketSeed(),
                                out Float3 velDomain,
                                out float addedAreaM2);
                            SpawnDrippingBloodPacket(
                                emitPos,
                                new Vector3(velDomain.X, velDomain.Y, velDomain.Z),
                                addedAreaM2,
                                VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
                                VisceralBloodPersistenceDomain.DefaultFloorFadeSec,
                                sizeScale: slot.IsCorpseWoundBleed ? 0.65f : (0.72f + 0.28f * pressure),
                                isWallRunoff: false);
                        }
                    }
                }
            }

            if (DrainingFountainCount > 0)
            {
                for (int i = 0; i < PoolCapacity; i++)
                {
                    ref FountainSlot slot = ref _fountains[i];
                    if (!slot.Draining)
                        continue;

                    slot.DrainElapsedSec += clampedDt;
                    if (slot.Ps == null || slot.Go == null || slot.Tr == null
                        || slot.Ps.particleCount == 0
                        || slot.DrainElapsedSec >= MaxDrainDurationSec)
                    {
                        FinishDrainingFountainInternal(i, deferReparent: false);
                    }
                }
            }

            if (ActivePacketCount > 0)
                StepBallisticPackets(clampedDt);
        }

        private void StepBallisticPackets(float clampedDt)
        {
            CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.Instance;

            for (int i = 0; i < PacketPoolCapacity; i++)
            {
                ref BloodPacket pkt = ref _packets[i];
                if (!pkt.Active)
                    continue;

                pkt.AgeSec += clampedDt;
                if (pkt.AgeSec >= PhysicsBloodStreamDomain.MaxPacketLifetimeSec)
                {
                    pkt.Active = false;
                    if (ActivePacketCount > 0)
                        ActivePacketCount--;
                    continue;
                }

                Vector3 prevPos = pkt.Position;
                var posDomain = new Float3(prevPos.x, prevPos.y, prevPos.z);
                var velDomain = new Float3(pkt.Velocity.x, pkt.Velocity.y, pkt.Velocity.z);
                PhysicsBloodStreamDomain.StepBallisticPacket(ref posDomain, ref velDomain, clampedDt);

                Vector3 nextPos = new Vector3(posDomain.X, posDomain.Y, posDomain.Z);
                pkt.Velocity = new Vector3(velDomain.X, velDomain.Y, velDomain.Z);

                Vector3 stepDelta = nextPos - prevPos;
                float stepDist = stepDelta.magnitude;

                if (stepDist > 0.0005f)
                {
                    int hitCount = Physics.RaycastNonAlloc(
                        prevPos,
                        stepDelta / stepDist,
                        _packetHits,
                        stepDist + 0.04f,
                        _worldCollisionMask,
                        QueryTriggerInteraction.Ignore);

                    if (TrySelectWorldHit(hitCount, out RaycastHit hit))
                    {
                        Vector3 hitPoint = hit.point;
                        Vector3 hitNormal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal.normalized : Vector3.up;
                        bool isWallRunoff = pkt.IsWallRunoff;
                        float volArea = pkt.VolumeAreaM2;
                        float sizeScale = pkt.SizeScale;
                        float holdSec = pkt.HoldSec;
                        float fadeSec = pkt.FadeSec;
                        Vector3 impactVel = pkt.Velocity;

                        pkt.Active = false;
                        if (ActivePacketCount > 0)
                            ActivePacketCount--;

                        if (decalPool == null)
                            decalPool = CoopExpandingBloodDecalPool.EnsureInstance();

                        if (hitNormal.y >= 0.55f)
                        {
                            float floorVol = Mathf.Clamp(volArea * 0.30f, 0.014f, 0.032f);
                            decalPool.AccumulateFloorBloodAtHit(hitPoint, hitNormal, floorVol, holdSec, fadeSec);
                            TotalPhysicsFloorHits++;
                        }
                        else
                        {
                            decalPool.HandlePhysicalBloodParticleImpact(
                                hitPoint,
                                hitNormal,
                                impactVel,
                                volArea,
                                sizeScale,
                                preferAnimatedWallDrip: !isWallRunoff,
                                isCastOffArc: !isWallRunoff);
                            if (isWallRunoff)
                                TotalPhysicsWallHits++;
                            else
                                TotalPhysicsWallHits++;

                            if (!isWallRunoff && prevPos.y < 2.4f && TryCheckFloorBelow(hitPoint + hitNormal * 0.06f, PhysicsBloodStreamDomain.WallRunoffMaxHeightM))
                            {
                                Vector3 runoffVel = new Vector3(0f, -0.55f, 0f) + hitNormal * 0.14f;
                                SpawnDrippingBloodPacket(
                                    hitPoint + hitNormal * 0.06f,
                                    runoffVel,
                                    volArea * 0.75f,
                                    holdSec,
                                    fadeSec,
                                    sizeScale * 0.72f,
                                    isWallRunoff: true);
                            }
                        }

                        continue;
                    }
                }

                pkt.Position = nextPos;
            }
        }

        private bool TrySelectWorldHit(int hitCount, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _packetHits[i];
                Collider col = candidate.collider;
                if (col == null || col.isTrigger || col is CharacterController)
                    continue;
                if (col.TryGetComponent<CoopZombieHitbox>(out _))
                    continue;
                if (col.GetComponentInParent<CoopZombieAgent>() != null)
                    continue;
                if (col.GetComponentInParent<CoopPlayerController>() != null)
                    continue;

                if (candidate.distance < bestDist)
                {
                    bestDist = candidate.distance;
                    bestHit = candidate;
                    found = true;
                }
            }

            return found;
        }

        private bool TryCheckFloorBelow(Vector3 origin, float maxDistance)
        {
            int count = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                _packetHits,
                maxDistance,
                _worldCollisionMask,
                QueryTriggerInteraction.Ignore);

            return TrySelectWorldHit(count, out _);
        }

        private uint NextPacketSeed()
        {
            _packetSeed ^= _packetSeed << 13;
            _packetSeed ^= _packetSeed >> 17;
            _packetSeed ^= _packetSeed << 5;
            return _packetSeed == 0u ? 0x6D2B79F5u : _packetSeed;
        }

        private void BeginDrainingFountainInternal(int index)
        {
            ref FountainSlot slot = ref _fountains[index];
            if (!slot.Active)
                return;

            slot.Active = false;
            slot.Draining = true;
            slot.DrainElapsedSec = 0f;
            slot.AttachedStump = null;
            slot.CurrentPressure = 0f;

            if (slot.Tr != null && _poolRoot != null && slot.Tr.parent != _poolRoot)
                slot.Tr.SetParent(_poolRoot, worldPositionStays: true);

            if (slot.Ps != null)
                slot.Ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            if (ActiveFountainCount > 0)
                ActiveFountainCount--;
            DrainingFountainCount++;
        }

        private void FinishDrainingFountainInternal(int index, bool deferReparent)
        {
            ref FountainSlot slot = ref _fountains[index];
            if (!slot.Draining)
                return;

            slot.Draining = false;
            slot.DrainElapsedSec = 0f;
            slot.AttachedStump = null;
            slot.CurrentPressure = 0f;

            if (slot.Ps != null)
                slot.Ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (deferReparent)
            {
                if (!slot.PendingReparent && slot.Tr != null && slot.Tr.parent != _poolRoot)
                {
                    slot.PendingReparent = true;
                    _pendingReparentCount++;
                }
            }
            else
            {
                if (slot.PendingReparent)
                {
                    slot.PendingReparent = false;
                    _pendingReparentCount = Mathf.Max(0, _pendingReparentCount - 1);
                }
                if (slot.Tr != null && _poolRoot != null)
                {
                    slot.Tr.SetParent(_poolRoot, false);
                    slot.Tr.localPosition = Vector3.zero;
                    slot.Tr.localRotation = Quaternion.identity;
                }
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            if (DrainingFountainCount > 0)
                DrainingFountainCount--;
        }

        private void ReleaseFountainInternal(int index, bool deferReparent)
        {
            ref FountainSlot slot = ref _fountains[index];
            if (slot.Draining)
            {
                FinishDrainingFountainInternal(index, deferReparent);
                return;
            }
            if (!slot.Active)
                return;

            slot.Active = false;
            slot.Draining = false;
            slot.DrainElapsedSec = 0f;
            slot.AttachedStump = null;
            slot.CurrentPressure = 0f;

            if (slot.Ps != null)
                slot.Ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (deferReparent)
            {
                if (!slot.PendingReparent && slot.Tr != null && slot.Tr.parent != _poolRoot)
                {
                    slot.PendingReparent = true;
                    _pendingReparentCount++;
                }
            }
            else
            {
                if (slot.PendingReparent)
                {
                    slot.PendingReparent = false;
                    _pendingReparentCount = Mathf.Max(0, _pendingReparentCount - 1);
                }
                if (slot.Tr != null && _poolRoot != null)
                {
                    slot.Tr.SetParent(_poolRoot, false);
                    slot.Tr.localPosition = Vector3.zero;
                    slot.Tr.localRotation = Quaternion.identity;
                }
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            if (ActiveFountainCount > 0)
                ActiveFountainCount--;
        }

        private void HandleReducedGoreChanged(bool reduced)
        {
            if (reduced)
                ReleaseAll();
        }

        private void BuildMaterials()
        {
            Texture2D atlas = CoopBloodAssetLibrary.GetSplatterAtlas4x4();
            Texture2D sprayTex;
            if (atlas != null)
            {
                _mistTex = BuildSoftMistTex();
                sprayTex = atlas;
            }
            else
            {
                _mistTex = BuildSoftMistTex();
                sprayTex = _mistTex;
            }

            _bloodParticleMat = CoopBloodAssetLibrary.CreateLitBloodParticleMaterial(
                "SGore03_ArterialSprayMat",
                sprayTex,
                smoothness: 0.90f,
                ambientFloor: 0.36f);

            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");

            Color mistCol = new Color(0.24f, 0.24f, 0.26f, 0.55f);
            _reducedMistMat = CreateConfiguredParticleMaterial(particleShader, "SGore03_ReducedMistMat", _mistTex, mistCol);
        }

        private static Texture2D BuildSoftMistTex()
        {
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false)
            {
                name = "SGore03_ArterialTex",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = 15.5f;
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float alpha = r < 0.9f ? Mathf.SmoothStep(0f, 1f, 1.0f - (r / 0.9f)) : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Material CreateConfiguredParticleMaterial(Shader shader, string matName, Texture2D tex, Color col)
        {
            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };
            mat.mainTexture = tex;
            mat.color = col;
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f);
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha"))
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha"))
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0.0f);
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", (float)CullMode.Off);
            if (mat.HasProperty("_AlphaClip"))
                mat.SetFloat("_AlphaClip", 0.0f);

            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private void CleanupAssets()
        {
            DestroyUnityObj(ref _bloodParticleMat);
            DestroyUnityObj(ref _reducedMistMat);
            DestroyUnityObj(ref _mistTex);
            _prewarmed = false;
        }

        private static void DestroyUnityObj<T>(ref T obj) where T : Object
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
            obj = null;
        }
    }
}
