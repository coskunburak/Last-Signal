using System;
using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Controlled micro-destruction prop supporting LightFixture, WoodenCrate, GlassPane,
    /// and PressurizedExplosiveBarrel with zero-destroy match reset and Host-authoritative 4-byte sync.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDestructibleProp : MonoBehaviour
    {
        private const int MaxBlastHitAgents = 16;

        private static readonly Collider[] BlastOverlapBuffer = new Collider[32];
        private static readonly int[] BlastHitAgentIds = new int[MaxBlastHitAgents];
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private ushort _propNetId;
        [SerializeField] private DestructiblePropArchetype _archetype = DestructiblePropArchetype.WoodenCrate;
        [SerializeField] private GameObject _intactVisualRoot;
        [SerializeField] private GameObject _damagedVisualRoot;
        [SerializeField] private GameObject _destroyedRemnantRoot;
        [SerializeField] private Collider[] _solidColliders = Array.Empty<Collider>();
        [SerializeField] private Light _controlledLight;
        [SerializeField] private Renderer _bulbEmissiveRenderer;
        [SerializeField] private float _barrelBlastRadiusMeters = 5.5f;
        [SerializeField] private float _barrelBlastDamage = 260f;
        [SerializeField] private bool _isAuthoritative = true;

        private DestructiblePropState _state;
        private MaterialPropertyBlock _emissiveBlock;
        private float _initialLightIntensity = 1f;
        private float _flickerClock;
        private float _jetEmitCooldown;
        private bool _initialized;
        private bool _steppedExternally;

        public ushort PropNetId => _propNetId;
        public DestructiblePropArchetype Archetype => _archetype;
        public DestructiblePropStage Stage => _state.Stage;
        public float CurrentHp => _state.CurrentHp;
        public float MaxHp => _state.MaxHp;
        public float FuseRemainingSec => _state.FuseRemainingSec;
        public bool IsFuseActive => _state.IsFuseActive;
        public bool IsAuthoritative => _isAuthoritative;
        public int BlastDamagedZombieCount { get; private set; }
        public Vector3 LastPuncturePoint { get; private set; }
        public Vector3 LastPunctureNormal { get; private set; } = Vector3.up;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticBuffers()
        {
            Array.Clear(BlastOverlapBuffer, 0, BlastOverlapBuffer.Length);
            Array.Clear(BlastHitAgentIds, 0, BlastHitAgentIds.Length);
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            CoopDestructiblePropRegistry.Instance?.RegisterProp(this);
        }

        private void OnDisable()
        {
            CoopDestructiblePropRegistry.Instance?.UnregisterProp(this);
        }

        private void Update()
        {
            if (_steppedExternally)
            {
                _steppedExternally = false;
                return;
            }

            StepPropInternal(Time.deltaTime);
        }

        public void AssignNetId(ushort netId)
        {
            _propNetId = netId;
        }

        public void Configure(
            DestructiblePropArchetype archetype,
            ushort propNetId = 0,
            bool isAuthoritative = true,
            Light controlledLight = null,
            Renderer bulbRenderer = null,
            float blastRadiusMeters = 5.5f,
            float blastDamage = 260f)
        {
            _archetype = archetype;
            if (propNetId != 0)
                _propNetId = propNetId;
            _isAuthoritative = isAuthoritative;
            if (controlledLight != null)
                _controlledLight = controlledLight;
            if (bulbRenderer != null)
                _bulbEmissiveRenderer = bulbRenderer;
            _barrelBlastRadiusMeters = Mathf.Max(1f, blastRadiusMeters);
            _barrelBlastDamage = Mathf.Max(10f, blastDamage);

            _initialized = false;
            EnsureInitialized();
            ApplyVisualState(_state.Stage, isArcShort: false);
        }

        public void ApplyImpactDamage(
            float structuralDamage,
            bool isEnergyArc,
            Vector3 hitPoint,
            Vector3 hitNormal,
            out bool stageChanged,
            out bool triggeredDetonation)
        {
            EnsureInitialized();

            if (!_isAuthoritative)
            {
                stageChanged = false;
                triggeredDetonation = false;
                return;
            }

            LastPuncturePoint = hitPoint;
            LastPunctureNormal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;

            _state.ApplyStructuralDamage(structuralDamage, isEnergyArc, out stageChanged, out triggeredDetonation);
            if (!stageChanged)
                return;

            ApplyStageVisualsAndEffects(
                _state.Stage,
                triggeredDetonation,
                _state.WasArcShortCircuit,
                runAuthoritativeBlast: true);

            CoopDestructiblePropRegistry.Instance?.NotifyAuthoritativeStageChanged(
                this,
                triggeredDetonation,
                _state.WasArcShortCircuit);
        }

        public void StepProp(float dt)
        {
            _steppedExternally = true;
            StepPropInternal(dt);
        }

        public void ApplyAuthoritativeStage(DestructiblePropStage stage, bool isExplosion, bool isArcShort)
        {
            EnsureInitialized();
            if (_state.Stage == stage)
                return;

            _state.Stage = stage;
            if (stage == DestructiblePropStage.Destroyed)
            {
                _state.CurrentHp = 0f;
                _state.IsFuseActive = false;
                _state.FuseRemainingSec = 0f;
            }
            else if (stage == DestructiblePropStage.DamagedOrIgnited)
            {
                _state.CurrentHp = Mathf.Min(_state.CurrentHp, _state.DamagedThresholdHp);
                if (_archetype == DestructiblePropArchetype.PressurizedExplosiveBarrel)
                {
                    _state.IsFuseActive = true;
                    _state.FuseRemainingSec = _state.FuseDurationSec;
                }
            }
            else
            {
                _state.Reset();
            }

            _state.WasArcShortCircuit = isArcShort;
            _state.WasExplosiveDetonation = isExplosion;

            ApplyStageVisualsAndEffects(
                stage,
                isExplosion,
                isArcShort,
                runAuthoritativeBlast: _isAuthoritative);
        }

        public void ResetForNewMatch()
        {
            EnsureInitialized();
            _state.Reset();
            _flickerClock = 0f;
            _jetEmitCooldown = 0f;
            BlastDamagedZombieCount = 0;

            SetSolidCollidersEnabled(true);
            if (_controlledLight != null)
            {
                _controlledLight.enabled = true;
                _controlledLight.intensity = _initialLightIntensity;
            }
            if (_bulbEmissiveRenderer != null && _emissiveBlock != null)
            {
                _emissiveBlock.SetColor(EmissionColorId, Color.white);
                _bulbEmissiveRenderer.SetPropertyBlock(_emissiveBlock);
            }

            ApplyVisualState(DestructiblePropStage.Intact, isArcShort: false);
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;
            _initialized = true;

            _state = DestructiblePropState.Create(_archetype);

            if (_solidColliders == null || _solidColliders.Length == 0)
                _solidColliders = GetComponentsInChildren<Collider>(includeInactive: true);

            if (_archetype == DestructiblePropArchetype.LightFixture && _controlledLight == null)
                _controlledLight = GetComponentInChildren<Light>(includeInactive: true);

            if (_controlledLight != null)
                _initialLightIntensity = Mathf.Max(0.1f, _controlledLight.intensity);

            if (_bulbEmissiveRenderer != null && _emissiveBlock == null)
                _emissiveBlock = new MaterialPropertyBlock();

            if (LastPuncturePoint == Vector3.zero)
                LastPuncturePoint = transform.position;
        }

        private void StepPropInternal(float dt)
        {
            if (dt <= 0f)
                return;

            if (_archetype == DestructiblePropArchetype.LightFixture &&
                _state.Stage == DestructiblePropStage.DamagedOrIgnited &&
                _controlledLight != null)
            {
                _flickerClock += dt;
                float pulse = Mathf.Sin(_flickerClock * 42f) * Mathf.Cos(_flickerClock * 17f);
                bool on = pulse > -0.25f;
                _controlledLight.enabled = on;
                _controlledLight.intensity = on ? _initialLightIntensity * (0.45f + 0.55f * Mathf.Abs(pulse)) : 0f;
            }

            if (_archetype == DestructiblePropArchetype.PressurizedExplosiveBarrel &&
                _state.Stage == DestructiblePropStage.DamagedOrIgnited)
            {
                _jetEmitCooldown -= dt;
                if (_jetEmitCooldown <= 0f)
                {
                    _jetEmitCooldown = 0.14f;
                    CoopImpactDebrisPool debrisPool = CoopImpactDebrisPool.Instance;
                    if (debrisPool != null)
                    {
                        var jetImpact = new BallisticSurfaceImpactEvent(
                            0u,
                            0,
                            1,
                            new WeaponId("wpn_ar556_carbine"),
                            OverclockTier.Tier0,
                            AmmoModType.Incendiary,
                            LastPuncturePoint,
                            LastPunctureNormal,
                            -LastPunctureNormal,
                            LastPunctureNormal,
                            1.0f,
                            90f,
                            1.0f,
                            2.0f,
                            0f,
                            BallisticSurfaceKind.Metal,
                            BallisticImpactRole.RicochetGouge,
                            hitCollider: null,
                            attachedRigidbody: null,
                            isRemoteCosmeticOnly: true);
                        debrisPool.OnBallisticSurfaceImpact(in jetImpact);
                    }
                }

                if (_isAuthoritative && _state.StepFuse(dt, out bool triggeredDetonation))
                {
                    ApplyStageVisualsAndEffects(
                        DestructiblePropStage.Destroyed,
                        triggeredDetonation,
                        isArcShort: false,
                        runAuthoritativeBlast: true);

                    CoopDestructiblePropRegistry.Instance?.NotifyAuthoritativeStageChanged(
                        this,
                        triggeredDetonation,
                        isArcShortCircuit: false);
                }
            }
        }

        private void ApplyStageVisualsAndEffects(
            DestructiblePropStage stage,
            bool isExplosion,
            bool isArcShort,
            bool runAuthoritativeBlast)
        {
            ApplyVisualState(stage, isArcShort);

            if (stage == DestructiblePropStage.Destroyed)
            {
                SetSolidCollidersEnabled(false);

                if (_controlledLight != null)
                {
                    _controlledLight.intensity = 0f;
                    _controlledLight.enabled = false;
                }

                if (_bulbEmissiveRenderer != null && _emissiveBlock != null)
                {
                    _emissiveBlock.SetColor(EmissionColorId, Color.black);
                    _bulbEmissiveRenderer.SetPropertyBlock(_emissiveBlock);
                }

                EmitDestructionBurst(isExplosion, isArcShort);

                if (isExplosion && runAuthoritativeBlast)
                    ExecuteAuthoritativeBarrelBlast();
            }
        }

        private void ApplyVisualState(DestructiblePropStage stage, bool isArcShort)
        {
            bool isIntact = stage == DestructiblePropStage.Intact;
            bool isDamaged = stage == DestructiblePropStage.DamagedOrIgnited;
            bool isDestroyed = stage == DestructiblePropStage.Destroyed;

            if (_intactVisualRoot != null)
                _intactVisualRoot.SetActive(isIntact || (isDamaged && _damagedVisualRoot == null));

            if (_damagedVisualRoot != null)
                _damagedVisualRoot.SetActive(isDamaged);

            if (_destroyedRemnantRoot != null)
                _destroyedRemnantRoot.SetActive(isDestroyed);
        }

        private void SetSolidCollidersEnabled(bool enabled)
        {
            if (_solidColliders == null)
                return;

            for (int i = 0; i < _solidColliders.Length; i++)
            {
                if (_solidColliders[i] != null)
                    _solidColliders[i].enabled = enabled;
            }
        }

        private void EmitDestructionBurst(bool isExplosion, bool isArcShort)
        {
            Vector3 center = transform.position;
            CoopImpactDebrisPool debrisPool = CoopImpactDebrisPool.Instance;
            if (debrisPool != null)
            {
                BallisticSurfaceKind surface = BallisticSurfaceKind.Wood;
                WeaponId wpn = new WeaponId("wpn_m870_pump");
                AmmoModType mod = AmmoModType.None;
                BallisticImpactRole role = BallisticImpactRole.ShotgunClusterCenter;

                if (_archetype == DestructiblePropArchetype.GlassPane || _archetype == DestructiblePropArchetype.LightFixture)
                {
                    surface = BallisticSurfaceKind.Glass;
                    if (isArcShort)
                    {
                        wpn = new WeaponId("wpn_arc_disruptor");
                        mod = AmmoModType.ArcChain;
                    }
                }
                else if (_archetype == DestructiblePropArchetype.PressurizedExplosiveBarrel)
                {
                    surface = BallisticSurfaceKind.Metal;
                    role = BallisticImpactRole.RicochetGouge;
                    mod = AmmoModType.Incendiary;
                }

                var burstEvent = new BallisticSurfaceImpactEvent(
                    (uint)(PropNetId + 1000u),
                    0,
                    1,
                    wpn,
                    OverclockTier.Tier0,
                    mod,
                    center,
                    Vector3.up,
                    Vector3.up,
                    Vector3.up,
                    2.0f,
                    90f,
                    1.0f,
                    10f,
                    0f,
                    surface,
                    role,
                    hitCollider: null,
                    attachedRigidbody: null,
                    isRemoteCosmeticOnly: true);
                debrisPool.OnBallisticSurfaceImpact(in burstEvent);
            }

            if (isExplosion)
            {
                CoopVfxPoolManager.Instance?.SpawnExplosionBurst(center, _barrelBlastRadiusMeters);
                CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.FragExplosion, center, Vector3.zero);
            }
        }

        private void ExecuteAuthoritativeBarrelBlast()
        {
            Vector3 center = transform.position;
            int overlapCount = Physics.OverlapSphereNonAlloc(
                center,
                _barrelBlastRadiusMeters,
                BlastOverlapBuffer,
                ~0,
                QueryTriggerInteraction.Ignore);

            int hitAgentsCount = 0;
            int damagedCount = 0;

            for (int i = 0; i < overlapCount; i++)
            {
                Collider col = BlastOverlapBuffer[i];
                if (col == null)
                    continue;

                CoopZombieAgent agent = col.GetComponentInParent<CoopZombieAgent>();
                if (agent == null || agent.IsDead)
                    continue;

                int key = agent.EntityId != 0 ? agent.EntityId : RuntimeHelpers.GetHashCode(agent);
                if (ContainsId(BlastHitAgentIds, hitAgentsCount, key))
                    continue;

                if (hitAgentsCount < BlastHitAgentIds.Length)
                    BlastHitAgentIds[hitAgentsCount++] = key;

                uint blastSeed = unchecked((uint)RuntimeHelpers.GetHashCode(this) ^ (uint)(key * 19349663));
                Vector3 agentPos = agent.transform.position;
                ZombieBlastEvaluation blastEval = ExplosivePhysicsDomain.EvaluateZombieBlast(
                    new Float3(agentPos.x, agentPos.y, agentPos.z),
                    1.75f,
                    new Float3(center.x, center.y, center.z),
                    Mathf.RoundToInt(_barrelBlastDamage),
                    _barrelBlastRadiusMeters,
                    ExplosivePhysicsDomain.DefaultFragMaxLaunchSpeedMps,
                    blastSeed);

                agent.ApplyExplosiveBlastDamage(in blastEval, center, attacker: null, 0, out _, out _);
                damagedCount++;
            }

            BlastDamagedZombieCount += damagedCount;
        }

        private static bool ContainsId(int[] buffer, int count, int id)
        {
            for (int i = 0; i < count; i++)
            {
                if (buffer[i] == id)
                    return true;
            }
            return false;
        }
    }
}
