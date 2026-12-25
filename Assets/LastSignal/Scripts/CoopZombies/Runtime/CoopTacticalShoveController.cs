using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    internal static class CoopProceduralShoveSfx
    {
        private const int SampleRate = 22050;

        private static AudioClip _airWhoosh;
        private static AudioClip _stockThud;
        private static AudioClip _heavyInterrupt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedClips()
        {
            _airWhoosh = null;
            _stockThud = null;
            _heavyInterrupt = null;
        }

        public static AudioClip GetAirWhooshClip()
        {
            if (_airWhoosh != null)
                return _airWhoosh;

            const float dur = 0.16f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x5407E1u;
            float lp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float u = (float)i / samples;
                float env = Mathf.Sin(Mathf.PI * u);
                float n = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, n, Mathf.Lerp(0.08f, 0.24f, u));
                data[i] = Mathf.Clamp(lp * env * 0.50f, -1f, 1f);
            }

            _airWhoosh = CreateClip("SFeel06_ShoveAirWhoosh", data);
            return _airWhoosh;
        }

        public static AudioClip GetStockThudClip()
        {
            if (_stockThud != null)
                return _stockThud;

            const float dur = 0.12f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x570C70u;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 28f);
                float body = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(135f, 54f, t / dur) * t) * 0.80f;
                float snap = NextNoise(ref seed) * Mathf.Exp(-t * 70f) * 0.40f;
                data[i] = Mathf.Clamp((body + snap) * env * 0.88f, -1f, 1f);
            }

            _stockThud = CreateClip("SFeel06_ShoveStockThud", data);
            return _stockThud;
        }

        public static AudioClip GetHeavyInterruptClip()
        {
            if (_heavyInterrupt != null)
                return _heavyInterrupt;

            const float dur = 0.16f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x4E477u;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 20f);
                float metallic = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.35f
                               + Mathf.Sin(2f * Mathf.PI * 1180f * t) * 0.25f;
                float crunch = NextNoise(ref seed) * Mathf.Exp(-t * 45f) * 0.55f;
                float sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(150f, 48f, t / dur) * t) * 0.65f;
                data[i] = Mathf.Clamp((sub + metallic * env + crunch) * env * 0.90f, -1f, 1f);
            }

            _heavyInterrupt = CreateClip("SFeel06_ShoveHeavyInterrupt", data);
            return _heavyInterrupt;
        }

        private static AudioClip CreateClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            return clip;
        }

        private static float NextNoise(ref uint seed)
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return ((seed & 0xFFFFu) / 32767.5f) - 1.0f;
        }
    }

    /// <summary>
    /// S-FEEL-06 WP-02 / WP-03 / WP-04: Zero-GC multi-target [V] Tactical Cone Shove controller.
    /// Sweeps up to 5 deduplicated zombies in a 2.45m / 42-deg half-angle forward cone via a
    /// pre-allocated Collider[12] buffer, interrupts active ZombieMeleeWindupState swings,
    /// drives local 30ms ViewModel micro-hitstop + HeadBobPivot punch + layered SFX, and supports
    /// host-authoritative 4P Co-op RPCs under #if LS_HAS_NGO.
    /// </summary>
    [DisallowMultipleComponent]
#if LS_HAS_NGO
    public sealed class CoopTacticalShoveController : NetworkBehaviour
#else
    public sealed class CoopTacticalShoveController : MonoBehaviour
#endif
    {
        public const int OverlapBufferSize = 12;

        [Header("Optional Audio Clip Overrides (Procedural Fallback if Unset)")]
        [SerializeField] private AudioClip _airWhooshClip;
        [SerializeField] private AudioClip _stockThudClip;
        [SerializeField] private AudioClip _heavyInterruptClip;

        [Header("Mix Volumes")]
        [SerializeField] [Range(0f, 1f)] private float _whooshVolume = 0.55f;
        [SerializeField] [Range(0f, 1f)] private float _stockThudVolume = 0.85f;
        [SerializeField] [Range(0f, 1f)] private float _interruptAccentVolume = 0.80f;

        private readonly Collider[] _overlapBuffer = new Collider[OverlapBufferSize];
        private readonly CoopZombieAgent[] _dedupAgents = new CoopZombieAgent[OverlapBufferSize];

        private CoopPlayerController _player;
        private CoopProceduralViewModelAnimator _viewModelAnimator;
        private CoopFirstPersonCameraBob _cameraBob;
        private AudioSource _shoveSfxSource;
        private AudioSource _interruptAccentSource;
        private AudioClip _resolvedWhooshClip;
        private AudioClip _resolvedStockThudClip;
        private AudioClip _resolvedHeavyInterruptClip;
        private bool _initialized;
        private int _zombieLayerMask;
        private int _lastManualUpdateFrame = -1;

        private TacticalShoveCooldownState _cooldownState;
#if LS_HAS_NGO
        private TacticalShoveCooldownState _serverCooldownState;
#endif

        public float CooldownRemainingSec => _cooldownState.CooldownRemainingSec;
        public float NormalizedReadiness => _cooldownState.NormalizedReadiness;
        public bool IsReady => _cooldownState.IsReady;
        public int LastHitCount { get; private set; }
        public int LastInterruptedCount { get; private set; }
        public int TotalShovesExecuted { get; private set; }
        public int AirWhooshSfxCount { get; private set; }
        public int StockThudSfxCount { get; private set; }
        public int HeavyInterruptSfxCount { get; private set; }
        public int OverlapBufferCapacity => _overlapBuffer.Length;
        public int MaxTargetsPerSwing => TacticalShoveDomain.MaxTargetsPerSwing;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            ResetShoveState();
        }

#if LS_HAS_NGO
        public override void OnNetworkDespawn()
        {
            ResetShoveState();
            base.OnNetworkDespawn();
        }
#endif

        public void Configure(
            CoopPlayerController player,
            CoopProceduralViewModelAnimator viewModelAnimator = null,
            CoopFirstPersonCameraBob cameraBob = null)
        {
            _player = player;
            if (viewModelAnimator != null)
                _viewModelAnimator = viewModelAnimator;
            if (cameraBob != null)
                _cameraBob = cameraBob;
            EnsureInitialized();
        }

        public bool TryExecuteShove(Vector3 origin, Vector3 forward, bool triggerViewModelAnimation = true)
        {
            EnsureInitialized();

#if LS_HAS_NGO
            if (IsSpawned && !IsOwner)
                return false;
#endif
            if (!_cooldownState.TryConsume(TacticalShoveDomain.DefaultCooldownSeconds))
                return false;

            if (triggerViewModelAnimation && _viewModelAnimator != null)
                _viewModelAnimator.TriggerMeleeStrike();

#if LS_HAS_NGO
            if (IsSpawned && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !IsServer)
            {
                SubmitTacticalShoveServerRpc(origin, forward);
                return true;
            }
#endif

            ExecuteAuthoritativeShoveSweep(origin, forward, out int hitCount, out int interruptedCount);
            ApplyLocalShoveFeedback(hitCount, interruptedCount);
            return true;
        }

        public void ExecuteAuthoritativeShoveSweep(
            Vector3 origin,
            Vector3 forward,
            out int hitCount,
            out int interruptedCount)
        {
            EnsureInitialized();

            hitCount = 0;
            interruptedCount = 0;

            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 0.0001f)
                flatFwd = Vector3.forward;
            else
                flatFwd.Normalize();

            Vector3 sweepCenter = origin + flatFwd * 1.15f;
            int colCount = Physics.OverlapSphereNonAlloc(
                sweepCenter,
                1.65f,
                _overlapBuffer,
                _zombieLayerMask,
                QueryTriggerInteraction.Ignore);

            int seenCount = 0;
            Float3 playerPosF3 = new Float3(origin.x, origin.y, origin.z);
            Float3 playerFwdF3 = new Float3(flatFwd.x, 0f, flatFwd.z);

            for (int i = 0; i < colCount && i < _overlapBuffer.Length; i++)
            {
                Collider col = _overlapBuffer[i];
                _overlapBuffer[i] = null;
                if (col == null)
                    continue;

                CoopZombieAgent agent = col.GetComponentInParent<CoopZombieAgent>();
                if (agent == null || agent.IsDead)
                    continue;

                bool duplicate = false;
                for (int s = 0; s < seenCount; s++)
                {
                    if (ReferenceEquals(_dedupAgents[s], agent))
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate)
                    continue;

                if (seenCount < _dedupAgents.Length)
                    _dedupAgents[seenCount++] = agent;

                Vector3 targetPos = agent.transform.position;
                bool inWindup = agent.MeleeWindupPhase == ZombieMeleePhase.Windup;
                ShoveTargetEvaluation eval = TacticalShoveDomain.EvaluateTarget(
                    playerPosF3,
                    playerFwdF3,
                    new Float3(targetPos.x, targetPos.y, targetPos.z),
                    agent.Archetype,
                    agent.IsCrawler,
                    inWindup);

                if (!eval.IsInCone)
                    continue;

                Vector3 knockbackDir = new Vector3(eval.KnockbackDirectionXZ.X, 0f, eval.KnockbackDirectionXZ.Z);
                if (agent.ApplyTacticalShove(
                    eval.KnockbackDistanceMeters,
                    eval.StaggerDurationSec,
                    knockbackDir,
                    eval.InterruptedWindup))
                {
                    hitCount++;
                    if (eval.InterruptedWindup)
                        interruptedCount++;

                    if (hitCount >= TacticalShoveDomain.MaxTargetsPerSwing)
                        break;
                }
            }

            for (int i = 0; i < _overlapBuffer.Length; i++)
                _overlapBuffer[i] = null;
            for (int s = 0; s < seenCount; s++)
                _dedupAgents[s] = null;
        }

        public void ApplyLocalShoveFeedback(int hitCount, int interruptedCount)
        {
            EnsureInitialized();

            LastHitCount = hitCount;
            LastInterruptedCount = interruptedCount;
            TotalShovesExecuted++;

            if (hitCount > 0)
            {
                bool hasInterrupt = interruptedCount > 0;
                if (_viewModelAnimator != null)
                    _viewModelAnimator.TriggerMicroHitstop(TacticalShoveDomain.MicroHitstopSeconds);
                if (_cameraBob != null)
                    _cameraBob.ApplyShovePunch(hasInterrupt);

                if (_shoveSfxSource != null && _resolvedStockThudClip != null && _stockThudVolume > 0f)
                {
                    _shoveSfxSource.PlayOneShot(_resolvedStockThudClip, _stockThudVolume);
                    StockThudSfxCount++;
                }

                if (hasInterrupt && _interruptAccentSource != null && _resolvedHeavyInterruptClip != null && _interruptAccentVolume > 0f)
                {
                    _interruptAccentSource.PlayOneShot(_resolvedHeavyInterruptClip, _interruptAccentVolume);
                    HeavyInterruptSfxCount++;
                }

                if (_player != null)
                    _player.NotifyShoveHitConfirmed(hasInterrupt);
            }
            else
            {
                if (_shoveSfxSource != null && _resolvedWhooshClip != null && _whooshVolume > 0f)
                {
                    _shoveSfxSource.PlayOneShot(_resolvedWhooshClip, _whooshVolume);
                    AirWhooshSfxCount++;
                }
            }
        }

        public void TickCooldown(float dt)
        {
            if (_cooldownState.IsReady)
            {
#if LS_HAS_NGO
                if (!_serverCooldownState.IsReady)
                    _serverCooldownState.Step(dt);
#endif
                return;
            }

            _cooldownState.Step(dt);
#if LS_HAS_NGO
            if (!_serverCooldownState.IsReady)
                _serverCooldownState.Step(dt);
#endif
        }

        public void StepForTesting(float dt)
        {
            _lastManualUpdateFrame = Time.frameCount;
            TickCooldown(dt);
        }

        public void ResetShoveState()
        {
            _cooldownState.Reset();
#if LS_HAS_NGO
            _serverCooldownState.Reset();
#endif
            if (_viewModelAnimator != null)
                _viewModelAnimator.ClearMicroHitstop();
        }

#if LS_HAS_NGO
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Owner)]
        private void SubmitTacticalShoveServerRpc(Vector3 origin, Vector3 forward, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId)
                return;

            if (!_serverCooldownState.TryConsume(0.70f))
                return;

            Vector3 authOrigin = transform.position;
            Vector3 offset = origin - authOrigin;
            if (offset.sqrMagnitude > 2.25f)
                origin = authOrigin;

            ExecuteAuthoritativeShoveSweep(origin, forward, out int hitCount, out int interruptedCount);
            NotifyShoveResultOwnerRpc((byte)Mathf.Clamp(hitCount, 0, 255), (byte)Mathf.Clamp(interruptedCount, 0, 255));
        }

        [Rpc(SendTo.Owner, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Server)]
        private void NotifyShoveResultOwnerRpc(byte hitCount, byte interruptedCount)
        {
            ApplyLocalShoveFeedback(hitCount, interruptedCount);
        }
#endif

        private void Update()
        {
            if (!Application.isPlaying || _lastManualUpdateFrame == Time.frameCount)
                return;

            TickCooldown(Time.deltaTime);
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            _zombieLayerMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

            if (_player == null)
                _player = GetComponent<CoopPlayerController>();
            if (_viewModelAnimator == null)
                _viewModelAnimator = GetComponent<CoopProceduralViewModelAnimator>();
            if (_cameraBob == null)
                _cameraBob = GetComponentInChildren<CoopFirstPersonCameraBob>(true);

            AudioSource[] existingSources = GetComponents<AudioSource>();
            if (_shoveSfxSource == null)
            {
                for (int i = 0; i < existingSources.Length; i++)
                {
                    if (existingSources[i] != null && existingSources[i] != _interruptAccentSource)
                    {
                        _shoveSfxSource = existingSources[i];
                        break;
                    }
                }
            }
            if (_shoveSfxSource == null)
                _shoveSfxSource = gameObject.AddComponent<AudioSource>();

            if (_interruptAccentSource == null)
            {
                for (int i = 0; i < existingSources.Length; i++)
                {
                    if (existingSources[i] != null && existingSources[i] != _shoveSfxSource)
                    {
                        _interruptAccentSource = existingSources[i];
                        break;
                    }
                }
            }
            if (_interruptAccentSource == null)
                _interruptAccentSource = gameObject.AddComponent<AudioSource>();

            Configure2DAudioSource(_shoveSfxSource);
            Configure2DAudioSource(_interruptAccentSource);

            _resolvedWhooshClip = _airWhooshClip != null ? _airWhooshClip : CoopProceduralShoveSfx.GetAirWhooshClip();
            _resolvedStockThudClip = _stockThudClip != null ? _stockThudClip : CoopProceduralShoveSfx.GetStockThudClip();
            _resolvedHeavyInterruptClip = _heavyInterruptClip != null ? _heavyInterruptClip : CoopProceduralShoveSfx.GetHeavyInterruptClip();

            _initialized = true;
        }

        private static void Configure2DAudioSource(AudioSource source)
        {
            if (source == null)
                return;

            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0.0f;
            source.dopplerLevel = 0.0f;
            source.priority = 40;
        }
    }
}
