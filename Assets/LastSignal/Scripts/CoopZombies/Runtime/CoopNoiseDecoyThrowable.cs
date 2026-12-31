using LastSignal.CoopZombies.Domain;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Thrown tactical Noise Decoy device (S016):
    /// Ballistic travel -> NavMesh-clamped 18m lure for 6.0s -> accelerated final 1.5s beep ->
    /// 120 DMG / 5.5m AoE detonation. Zero steady-state heap allocations.
    /// </summary>
    public sealed class CoopNoiseDecoyThrowable : MonoBehaviour
    {
        private static readonly ProfilerMarker NoiseDecoyMarker =
            new ProfilerMarker("LastSignal.AI.NoiseDecoy");

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private const int SolidWorldMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
        private const float BallisticGravity = -20f;
        private const float MaxFlightSeconds = 5.0f;
        private const int MaxWallBounces = 2;

        private readonly RaycastHit[] _rayHits = new RaycastHit[8];
        private readonly RaycastHit[] _detonationLosHits = new RaycastHit[8];
        private readonly Collider[] _detonationHits = new Collider[64];
        private readonly int[] _damagedAgentIds = new int[64];
        private readonly NoiseDecoyDomainState _domainState = new NoiseDecoyDomainState();

        private Vector3 _velocity;
        private CoopZombieMatchController _match;
        private CoopPolygonThemeCatalog _catalog;
        private CoopPriorityAudioDirector _audioDirector;
        private ICoopGameplayNoiseBridge _noiseBridge;
        private CoopWaveSpawnDirector _spawnDirector;
        private CoopVfxPoolManager _vfxPool;
        private CoopPlayerController _thrower;
        private ulong _sourceId = 1UL;
        private int _hitRegionLayer = 8;

        private Renderer _beaconRenderer;
        private Light _beaconLight;
        private MaterialPropertyBlock _propBlock;
        private Material _bodyMat;
        private Material _beaconMat;
        private bool _visualBuilt;
        private float _flightElapsed;
        private int _bounceCount;
        private int _lastManualStepFrame = -1;

        public NoiseDecoyDomainState DomainState => _domainState;
        public Vector3 LurePosition { get; private set; }
        public bool HasNavMeshLurePoint { get; private set; }
        public bool HasLanded { get; private set; }
        public bool HasDetonated { get; private set; }
        public int BeepCount { get; private set; }
        public int LastDetonationDamageCount { get; private set; }
        public float RemainingSeconds => _domainState.RemainingSeconds;

        private void Awake()
        {
            int layer = LayerMask.NameToLayer("EnemyHitRegion");
            _hitRegionLayer = layer >= 0 ? layer : 8;
        }

        public void Launch(
            Vector3 origin,
            Vector3 velocity,
            CoopZombieMatchController match,
            CoopPolygonThemeCatalog catalog,
            CoopPriorityAudioDirector audioDirector,
            ICoopGameplayNoiseBridge noiseBridge,
            CoopWaveSpawnDirector spawnDirector,
            ulong sourceId = 1UL,
            CoopPlayerController thrower = null,
            CoopVfxPoolManager vfxPool = null)
        {
            transform.position = origin;
            transform.rotation = Quaternion.identity;
            _velocity = velocity;
            _match = match;
            _catalog = catalog;
            _audioDirector = audioDirector;
            _noiseBridge = noiseBridge;
            _spawnDirector = spawnDirector;
            _sourceId = sourceId == 0UL ? 1UL : sourceId;
            _thrower = thrower != null ? thrower : (_match != null ? _match.LocalPlayer : null);
            _vfxPool = vfxPool != null
                ? vfxPool
                : (_thrower != null ? _thrower.GetComponent<CoopVfxPoolManager>() : null);
            if (_vfxPool == null)
                _vfxPool = FindAnyObjectByType<CoopVfxPoolManager>();

            _domainState.Reset();
            LurePosition = origin;
            HasNavMeshLurePoint = false;
            HasLanded = false;
            HasDetonated = false;
            BeepCount = 0;
            LastDetonationDamageCount = 0;
            _flightElapsed = 0f;
            _bounceCount = 0;
            _lastManualStepFrame = -1;

            EnsureVisualBuilt();
            if (_beaconLight != null)
                _beaconLight.enabled = true;
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            _audioDirector?.PlayNoiseDecoyPinPull(origin);

            if (_velocity.sqrMagnitude <= 0.0001f)
                LandAt(origin);
        }

        public void ForceCancelAndRecycle()
        {
            _spawnDirector?.UnregisterActiveDecoy(this);
            _domainState.Reset();
            if (_beaconLight != null)
                _beaconLight.enabled = false;
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public void StepForTest(float dt)
        {
            _lastManualStepFrame = Time.frameCount;
            StepInternal(dt);
        }

        private void Update()
        {
            if (_lastManualStepFrame == Time.frameCount)
                return;

            StepInternal(Mathf.Min(Time.deltaTime, 0.1f));
        }

        private void OnDisable()
        {
            _spawnDirector?.UnregisterActiveDecoy(this);
            if (_beaconLight != null)
                _beaconLight.enabled = false;
        }

        private void OnDestroy()
        {
            _spawnDirector?.UnregisterActiveDecoy(this);

            if (_bodyMat != null)
            {
                if (Application.isPlaying) Destroy(_bodyMat);
                else DestroyImmediate(_bodyMat);
                _bodyMat = null;
            }

            if (_beaconMat != null)
            {
                if (Application.isPlaying) Destroy(_beaconMat);
                else DestroyImmediate(_beaconMat);
                _beaconMat = null;
            }
        }

        private void StepInternal(float dt)
        {
            if (HasDetonated || float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            using (NoiseDecoyMarker.Auto())
            {
                if (!HasLanded)
                {
                    StepBallisticFlight(dt);
                    return;
                }

                _domainState.Tick(dt);
                UpdateBeaconVisual();

                if (_domainState.JustEmittedBeepThisTick)
                {
                    BeepCount++;
                    PlayBeepAudio();
                    if (HasNavMeshLurePoint)
                    {
                        float pulseIntensity = _domainState.IsAcceleratedBeepPhase ? 1.0f : 0.85f;
                        float ttl = Mathf.Max(0.25f, _domainState.RemainingSeconds);
                        _noiseBridge?.EmitDecoyNoise(
                            _sourceId,
                            LurePosition,
                            BalanceCatalog.NoiseDecoyRadiusMeters,
                            pulseIntensity,
                            ttl);
                    }
                }

                if (_domainState.JustDetonatedThisTick)
                    Detonate();
            }
        }

        private void StepBallisticFlight(float dt)
        {
            _flightElapsed += dt;
            _velocity.y += BallisticGravity * dt;
            transform.Rotate(0f, 360f * dt, 180f * dt, Space.Self);

            Vector3 currentPos = transform.position;
            Vector3 displacement = _velocity * dt;
            float stepDist = displacement.magnitude;

            if (stepDist > 0.0001f)
            {
                int hitCount = Physics.RaycastNonAlloc(
                    currentPos,
                    displacement / stepDist,
                    _rayHits,
                    stepDist + 0.08f,
                    SolidWorldMask,
                    QueryTriggerInteraction.Ignore);

                float nearestDist = float.MaxValue;
                RaycastHit nearestHit = default;
                bool foundHit = false;

                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = _rayHits[i].collider;
                    if (IsIgnoredThrowCollider(col))
                        continue;

                    if (_rayHits[i].distance < nearestDist)
                    {
                        nearestDist = _rayHits[i].distance;
                        nearestHit = _rayHits[i];
                        foundHit = true;
                    }
                }

                if (foundHit)
                {
                    if (nearestHit.normal.y < 0.55f && _bounceCount < MaxWallBounces)
                    {
                        _velocity = Vector3.Reflect(_velocity, nearestHit.normal) * 0.42f;
                        transform.position = nearestHit.point + nearestHit.normal * 0.10f;
                        _bounceCount++;
                        _audioDirector?.PlayNoiseDecoyImpact(transform.position);
                        return;
                    }

                    Vector3 landPos = nearestHit.point + nearestHit.normal * 0.08f;
                    LandAt(landPos);
                    return;
                }
            }

            Vector3 nextPos = currentPos + displacement;
            if (nextPos.y <= 0f)
            {
                // In collider-less unit test scenes, settle cleanly on the ground plane y = 0.
                bool hasSolidBelow = HasSolidGroundBelow(new Vector3(nextPos.x, currentPos.y + 0.1f, nextPos.z), 10f);
                if (!hasSolidBelow)
                {
                    nextPos.y = 0f;
                    LandAt(nextPos);
                    return;
                }
            }

            if (_flightElapsed >= MaxFlightSeconds)
            {
                LandAt(nextPos);
                return;
            }

            transform.position = nextPos;
        }

        private bool HasSolidGroundBelow(Vector3 probeOrigin, float maxDist)
        {
            int hitCount = Physics.RaycastNonAlloc(
                probeOrigin,
                Vector3.down,
                _rayHits,
                maxDist,
                SolidWorldMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                if (!IsIgnoredThrowCollider(_rayHits[i].collider))
                    return true;
            }

            return false;
        }

        private bool IsIgnoredThrowCollider(Collider col)
        {
            if (col == null || col.isTrigger)
                return true;

            int layer = col.gameObject.layer;
            if (layer == 2 || layer == CoopWeaponViewModelRig.ViewModelLayer || layer == _hitRegionLayer)
                return true;

            if (col.transform.root == transform.root)
                return true;

            if (col.GetComponentInParent<CoopZombieHitbox>() != null ||
                col.GetComponentInParent<CoopZombieAgent>() != null ||
                col.GetComponentInParent<CoopPlayerController>() != null)
            {
                return true;
            }

            return false;
        }

        private void LandAt(Vector3 landPos)
        {
            HasLanded = true;
            transform.rotation = Quaternion.identity;

            if (NavMesh.SamplePosition(landPos, out NavMeshHit navHit, BalanceCatalog.NoiseDecoyNavMeshClampMeters, NavMesh.AllAreas))
            {
                LurePosition = navHit.position;
                HasNavMeshLurePoint = true;
            }
            else
            {
                LurePosition = landPos;
                HasNavMeshLurePoint = false;
            }

            transform.position = LurePosition;
            _domainState.Activate(new Vec3(LurePosition.x, LurePosition.y, LurePosition.z));

            if (HasNavMeshLurePoint)
            {
                _spawnDirector?.RegisterActiveDecoy(this);
                _noiseBridge?.EmitDecoyNoise(
                    _sourceId,
                    LurePosition,
                    BalanceCatalog.NoiseDecoyRadiusMeters,
                    1.0f,
                    BalanceCatalog.NoiseDecoyDurationSeconds);
            }

            _audioDirector?.PlayNoiseDecoyImpact(LurePosition);
            UpdateBeaconVisual();
        }

        private void Detonate()
        {
            if (HasDetonated)
                return;

            HasDetonated = true;
            LastDetonationDamageCount = 0;

            CoopPlayerController attacker = _thrower != null ? _thrower : (_match != null ? _match.LocalPlayer : null);
            float detRadius = BalanceCatalog.NoiseDecoyDetonationRadiusMeters;
            Vec3 decoyVec = new Vec3(LurePosition.x, LurePosition.y, LurePosition.z);
            int damagedCount = 0;
            bool anyKilled = false;
            HitFeedbackTier highestTier = HitFeedbackTier.None;

            // Zero-alloc OverlapSphereNonAlloc over zombie hit colliders first
            int overlapCount = Physics.OverlapSphereNonAlloc(
                LurePosition,
                detRadius,
                _detonationHits,
                ~0,
                QueryTriggerInteraction.Collide);

            for (int i = 0; i < overlapCount; i++)
            {
                Collider hitCol = _detonationHits[i];
                if (hitCol == null)
                    continue;

                CoopZombieAgent agent = hitCol.GetComponentInParent<CoopZombieAgent>();
                if (agent == null || agent.IsDead || !agent.isActiveAndEnabled)
                    continue;

                if (ContainsDamagedId(agent.EntityId, damagedCount))
                    continue;

                if (!HasLineOfSightToAgent(LurePosition, agent))
                    continue;

                if (damagedCount < _damagedAgentIds.Length)
                    _damagedAgentIds[damagedCount++] = agent.EntityId;

                ApplyDetonationDamageToAgent(agent, attacker, ref anyKilled, ref highestTier);
            }

            // Fallback scan for collider-less test agents inside ActiveAgents
            if (_spawnDirector != null && _spawnDirector.ActiveAgents != null)
            {
                var agents = _spawnDirector.ActiveAgents;
                for (int i = agents.Count - 1; i >= 0; i--)
                {
                    if (i >= agents.Count)
                        continue;

                    CoopZombieAgent agent = agents[i];
                    if (agent == null || agent.IsDead || !agent.isActiveAndEnabled)
                        continue;

                    if (ContainsDamagedId(agent.EntityId, damagedCount))
                        continue;

                    Vector3 agentPos = agent.transform.position;
                    if (!NoiseDecoyDomainState.IsWithinDetonationRadius(decoyVec, new Vec3(agentPos.x, agentPos.y, agentPos.z)))
                        continue;

                    if (!HasLineOfSightToAgent(LurePosition, agent))
                        continue;

                    if (damagedCount < _damagedAgentIds.Length)
                        _damagedAgentIds[damagedCount++] = agent.EntityId;

                    ApplyDetonationDamageToAgent(agent, attacker, ref anyKilled, ref highestTier);
                }
            }

            if (highestTier != HitFeedbackTier.None)
                attacker?.NotifyExternalHitConfirmed(highestTier, anyKilled);

            PlayDetonationAudio();
            if (_vfxPool != null)
                _vfxPool.SpawnExplosionBurst(LurePosition, detRadius);

            ForceCancelAndRecycle();
        }

        private bool ContainsDamagedId(int entityId, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (_damagedAgentIds[i] == entityId)
                    return true;
            }
            return false;
        }

        private void ApplyDetonationDamageToAgent(
            CoopZombieAgent agent,
            CoopPlayerController attacker,
            ref bool anyKilled,
            ref HitFeedbackTier highestTier)
        {
            int rawDamage = BalanceCatalog.NoiseDecoyDetonationDamage;
            bool armorMitigated = agent.Archetype == ZombieArchetype.ArmoredRiot;
            int effectiveDamage = armorMitigated ? Mathf.RoundToInt(rawDamage * 0.40f) : rawDamage;

            bool closeBrainBlast = agent.Archetype != ZombieArchetype.SignalHusk
                && Vector3.Distance(transform.position, agent.BodyWorldCenter) <= 2.5f;

            LastDetonationDamageCount++;
            bool killed = agent.ApplyDamage(
                effectiveDamage,
                closeBrainBlast ? HitZoneKind.Head : HitZoneKind.Torso,
                isHeadshot: closeBrainBlast,
                AmmoModType.None,
                attacker);

            if (killed)
                anyKilled = true;

            HitFeedbackTier tier = killed
                ? HitFeedbackTier.KillOrDismember
                : (armorMitigated ? HitFeedbackTier.ArmorDeflect : HitFeedbackTier.Body);
            if ((int)tier > (int)highestTier)
                highestTier = tier;
        }

        private bool HasLineOfSightToAgent(Vector3 explosionOrigin, CoopZombieAgent agent)
        {
            Vector3 rayStart = explosionOrigin + Vector3.up * 0.35f;
            Vector3 targetCenter = agent.BodyWorldCenter;
            if ((targetCenter - agent.transform.position).sqrMagnitude < 0.01f)
                targetCenter = agent.transform.position + Vector3.up * 0.9f;

            Vector3 delta = targetCenter - rayStart;
            float dist = delta.magnitude;
            if (dist <= 0.05f)
                return true;

            int hitCount = Physics.RaycastNonAlloc(
                rayStart,
                delta / dist,
                _detonationLosHits,
                dist,
                SolidWorldMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _detonationLosHits[i].collider;
                if (IsIgnoredThrowCollider(col))
                    continue;
                return false;
            }

            return true;
        }

        private void PlayBeepAudio()
        {
            _audioDirector?.PlayNoiseDecoyBeep(LurePosition, _domainState.IsAcceleratedBeepPhase);
        }

        private void PlayDetonationAudio()
        {
            _audioDirector?.PlayNoiseDecoyDetonation(LurePosition);
        }

        private void EnsureVisualBuilt()
        {
            if (_visualBuilt)
                return;

            _visualBuilt = true;
            _propBlock = new MaterialPropertyBlock();

            if (_catalog != null && _catalog.NoiseDecoyPrefab != null)
            {
                GameObject instance = Instantiate(_catalog.NoiseDecoyPrefab, transform, false);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                SetLayerAndStripColliders(instance);
                Transform beaconTr = FindChildRecursive(instance.transform, "DecoyBeacon");
                _beaconRenderer = beaconTr != null
                    ? beaconTr.GetComponent<Renderer>()
                    : instance.GetComponentInChildren<Renderer>(true);
                _beaconLight = beaconTr != null
                    ? beaconTr.GetComponent<Light>()
                    : instance.GetComponentInChildren<Light>(true);
            }
            else
            {
                Color bodyColor = _catalog != null ? _catalog.MetalAccentColor : new Color(0.22f, 0.26f, 0.30f, 1f);
                Color beaconColor = _catalog != null ? _catalog.EmergencyAmberColor : new Color(0.92f, 0.62f, 0.14f, 1f);

                _bodyMat = CreateLitMaterial(bodyColor, 0.32f, null);
                _beaconMat = CreateLitMaterial(beaconColor, 0.45f, beaconColor * 1.4f);

                GameObject canister = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                canister.name = "DecoyCanister";
                canister.transform.SetParent(transform, false);
                canister.transform.localPosition = new Vector3(0f, 0.10f, 0f);
                canister.transform.localScale = new Vector3(0.14f, 0.10f, 0.14f);
                DestroyColliderImmediateOrRuntime(canister.GetComponent<Collider>());
                Renderer canisterRend = canister.GetComponent<Renderer>();
                if (canisterRend != null && _bodyMat != null)
                    canisterRend.sharedMaterial = _bodyMat;

                GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                beacon.name = "DecoyBeacon";
                beacon.transform.SetParent(transform, false);
                beacon.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                beacon.transform.localScale = new Vector3(0.11f, 0.11f, 0.11f);
                DestroyColliderImmediateOrRuntime(beacon.GetComponent<Collider>());
                _beaconRenderer = beacon.GetComponent<Renderer>();
                if (_beaconRenderer != null && _beaconMat != null)
                    _beaconRenderer.sharedMaterial = _beaconMat;

                _beaconLight = beacon.AddComponent<Light>();
                _beaconLight.type = LightType.Point;
                _beaconLight.shadows = LightShadows.None;
                _beaconLight.range = 6.5f;
                _beaconLight.intensity = 2.4f;
                _beaconLight.color = new Color(0.133f, 0.827f, 0.933f, 1f);
            }

            SetLayerRecursive(gameObject, 2);
            UpdateBeaconVisual();
        }

        private void UpdateBeaconVisual()
        {
            if (_propBlock == null)
                return;

            float pulseHz = _domainState.IsAcceleratedBeepPhase ? 10.0f : 3.0f;
            float phase = HasLanded ? Mathf.Sin(_domainState.ElapsedSeconds * pulseHz * Mathf.PI * 2f) * 0.5f + 0.5f : 0.35f;

            Color amber = _catalog != null ? _catalog.EmergencyAmberColor : new Color(0.95f, 0.62f, 0.14f, 1f);
            Color cyan = _catalog != null ? _catalog.PowerActiveCyanColor : new Color(0.22f, 0.74f, 0.97f, 1f);
            Color urgentRed = new Color(1.0f, 0.35f, 0.12f, 1f);
            Color baseColor = _domainState.IsAcceleratedBeepPhase
                ? Color.Lerp(amber, urgentRed, phase)
                : Color.Lerp(amber, cyan, phase);
            float emissionBoost = _domainState.IsAcceleratedBeepPhase ? (1.4f + phase * 2.4f) : (0.7f + phase * 1.4f);

            if (_beaconRenderer != null)
            {
                _beaconRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorId, baseColor);
                _propBlock.SetColor(EmissionColorId, baseColor * emissionBoost);
                _beaconRenderer.SetPropertyBlock(_propBlock);
            }

            if (_beaconLight != null)
            {
                _beaconLight.color = baseColor;
                _beaconLight.intensity = _domainState.IsAcceleratedBeepPhase
                    ? (1.8f + phase * 2.6f)
                    : (0.9f + phase * 1.5f);
            }
        }

        private static Transform FindChildRecursive(Transform root, string childName)
        {
            if (root == null)
                return null;
            if (string.Equals(root.name, childName, System.StringComparison.Ordinal))
                return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), childName);
                if (found != null)
                    return found;
            }
            return null;
        }

        private Material CreateLitMaterial(Color baseColor, float smoothness, Color? emission)
        {
            if (_catalog != null)
                return _catalog.CreateRuntimeLitMaterial(baseColor, smoothness, emission);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null && GraphicsSettings.currentRenderPipeline != null)
                urpLit = GraphicsSettings.currentRenderPipeline.defaultShader;
            if (urpLit == null)
                return null;

            var mat = new Material(urpLit);
            mat.SetColor(BaseColorId, baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, emission.Value);
            }
            return mat;
        }

        private static void SetLayerAndStripColliders(GameObject root)
        {
            if (root == null)
                return;

            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
                DestroyColliderImmediateOrRuntime(colliders[i]);

            SetLayerRecursive(root, 2);
        }

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null)
                return;

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null)
                    transforms[i].gameObject.layer = layer;
            }
        }

        private static void DestroyColliderImmediateOrRuntime(Collider col)
        {
            if (col == null)
                return;

            if (Application.isPlaying)
                Destroy(col);
            else
                DestroyImmediate(col);
        }
    }
}
