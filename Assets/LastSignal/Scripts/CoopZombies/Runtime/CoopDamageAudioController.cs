using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    internal static class CoopProceduralDamageSfx
    {
        private const int SampleRate = 22050;

        private static AudioClip _zombieSnarl;
        private static AudioClip _zombieWhiff;
        private static AudioClip _armorThud;
        private static AudioClip _fleshTear;
        private static AudioClip _painGasp;
        private static AudioClip _heartbeatLoop;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedClips()
        {
            _zombieSnarl = null;
            _zombieWhiff = null;
            _armorThud = null;
            _fleshTear = null;
            _painGasp = null;
            _heartbeatLoop = null;
        }

        public static AudioClip GetZombieSnarlClip()
        {
            if (_zombieSnarl != null) return _zombieSnarl;
            const float dur = 0.24f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x51A7B1u;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / samples;
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.65f));
                float growl = Mathf.Sin(2f * Mathf.PI * (145f + 95f * u) * t) * 0.45f
                            + Mathf.Sin(2f * Mathf.PI * (290f + 160f * u) * t) * 0.25f;
                float grit = NextNoise(ref seed) * 0.35f;
                data[i] = Mathf.Clamp((growl + grit) * env * 0.65f, -1f, 1f);
            }
            _zombieSnarl = CreateClip("SFeel03_ZombieSnarl", data);
            return _zombieSnarl;
        }

        public static AudioClip GetZombieWhiffClip()
        {
            if (_zombieWhiff != null) return _zombieWhiff;
            const float dur = 0.16f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x771FFu;
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float u = (float)i / samples;
                float env = Mathf.Sin(Mathf.PI * u);
                float n = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.18f);
                data[i] = Mathf.Clamp(lp * env * 0.55f, -1f, 1f);
            }
            _zombieWhiff = CreateClip("SFeel03_ZombieWhiff", data);
            return _zombieWhiff;
        }

        public static AudioClip GetArmorKevlarThudClip()
        {
            if (_armorThud != null) return _armorThud;
            const float dur = 0.14f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xA2104u;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 32f);
                float body = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(210f, 75f, t / dur) * t) * 0.72f;
                float plateSnap = NextNoise(ref seed) * Mathf.Exp(-t * 65f) * 0.45f;
                data[i] = Mathf.Clamp((body + plateSnap) * env * 0.85f, -1f, 1f);
            }
            _armorThud = CreateClip("SFeel03_ArmorKevlarThud", data);
            return _armorThud;
        }

        public static AudioClip GetFleshClawTearClip()
        {
            if (_fleshTear != null) return _fleshTear;
            const float dur = 0.18f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xF1E54u;
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float thump = Mathf.Sin(2f * Mathf.PI * 95f * t) * Mathf.Exp(-t * 24f) * 0.55f;
                float tear = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, tear, 0.35f);
                float slashEnv = Mathf.Exp(-t * 16f);
                data[i] = Mathf.Clamp((thump + lp * slashEnv * 0.65f) * 0.85f, -1f, 1f);
            }
            _fleshTear = CreateClip("SFeel03_FleshClawTear", data);
            return _fleshTear;
        }

        public static AudioClip GetPlayerPainGaspClip()
        {
            if (_painGasp != null) return _painGasp;
            const float dur = 0.22f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x6A59u;
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / samples;
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.45f)) * Mathf.Exp(-t * 5.5f);
                float vocal = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(175f, 120f, u) * t) * 0.35f;
                lp = Mathf.Lerp(lp, NextNoise(ref seed), 0.25f);
                data[i] = Mathf.Clamp((vocal + lp * 0.55f) * env * 0.70f, -1f, 1f);
            }
            _painGasp = CreateClip("SFeel03_PlayerPainGasp", data);
            return _painGasp;
        }

        public static AudioClip GetLowHpHeartbeatLoopClip()
        {
            if (_heartbeatLoop != null) return _heartbeatLoop;
            const float dur = 0.85f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float lub = HeartThump(t, 0.02f, 52f, 0.85f);
                float dub = HeartThump(t, 0.20f, 44f, 0.58f);
                data[i] = Mathf.Clamp(lub + dub, -1f, 1f);
            }
            _heartbeatLoop = CreateClip("SFeel03_LowHpHeartbeat", data);
            return _heartbeatLoop;
        }

        private static float HeartThump(float t, float offsetSec, float freqHz, float gain)
        {
            float dt = t - offsetSec;
            if (dt < 0f || dt > 0.16f)
                return 0f;
            float env = Mathf.Sin(Mathf.PI * (dt / 0.16f)) * Mathf.Exp(-dt * 18f);
            return Mathf.Sin(2f * Mathf.PI * freqHz * dt) * env * gain;
        }

        private static float NextNoise(ref uint seed)
        {
            seed = seed * 1664525u + 1013904223u;
            return ((seed >> 16) / 32767.5f) - 1f;
        }

        private static AudioClip CreateClip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, stream: false);
            clip.hideFlags = HideFlags.DontSave;
            clip.SetData(samples, 0);
            return clip;
        }
    }

    /// <summary>
    /// 3-Layer Owner-Scoped Damage Audio Controller (S-FEEL-03):
    /// - Layer 1: Armor kevlar thud vs. Flesh claw tear (pitch 0.93..1.07, 0 B/frame GC)
    /// - Layer 2: Cooldown-gated (0.60s) player vocal effort / gasp
    /// - Layer 3: Continuous HP <= 35% heartbeat loop synced with S-FEEL-02 low-HP urgency
    /// Strictly local-owner only (#if LS_HAS_NGO IsOwner guard).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDamageAudioController : MonoBehaviour
    {
        public const float VocalEffortCooldownSec = 0.60f;
        public const float HeartbeatHpThreshold = DamageHudDomain.LowHpThreshold;

        [Header("Optional Clip Overrides (Procedural Fallback Used When Empty)")]
        [SerializeField] private AudioClip[] _armorImpactClips;
        [SerializeField] private AudioClip[] _fleshImpactClips;
        [SerializeField] private AudioClip[] _vocalEffortClips;
        [SerializeField] private AudioClip _heartbeatLoopClip;

        private CoopPlayerDamageFeedbackBridge _subscribedBridge;
        private CoopPlayerController _player;

        private AudioSource _impactSource;
        private AudioSource _vocalSource;
        private AudioSource _heartbeatSource;

        private float _vocalCooldownRemaining;
        private float _currentHeartbeatVolume;
        private bool _hasManualHealthRatio;
        private float _manualHealthRatio = 1f;
        private uint _rngSeed = 4099u;
        private int _lastUpdateFrame = -1;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public bool IsHeartbeatActive => _heartbeatSource != null && _heartbeatSource.isPlaying;
        public float HeartbeatVolume => _currentHeartbeatVolume;
        public float VocalCooldownRemaining => _vocalCooldownRemaining;
        public int ArmorImpactsPlayedCount { get; private set; }
        public int FleshImpactsPlayedCount { get; private set; }
        public int VocalEffortsPlayedCount { get; private set; }

        public bool IsActiveLocalOwner
        {
            get
            {
                if (_subscribedBridge != null && !_subscribedBridge.IsActiveLocalOwner)
                    return false;

#if LS_HAS_NGO
                if (!_networkObjectChecked)
                {
                    _cachedNetworkObject = GetComponentInParent<NetworkObject>();
                    _networkObjectChecked = true;
                }
                if (_cachedNetworkObject != null && _cachedNetworkObject.IsSpawned && !_cachedNetworkObject.IsOwner)
                    return false;
#endif
                return true;
            }
        }

        private void Awake()
        {
            EnsureAudioSources();
        }

        private void OnEnable()
        {
            EnsureAudioSources();
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
            }
        }

        private void Update()
        {
            if (_lastUpdateFrame == Time.frameCount)
                return;
            _lastUpdateFrame = Time.frameCount;

            TickAudio(Time.deltaTime);
        }

        private void OnDisable()
        {
            UnsubscribeBridge();
            ResetAudioState();
        }

        private void OnDestroy()
        {
            UnsubscribeBridge();
            ResetAudioState();
        }

        public void Configure(CoopPlayerDamageFeedbackBridge bridge, CoopPlayerController player = null)
        {
            if (player != null)
            {
                _player = player;
                _hasManualHealthRatio = false;
            }

            EnsureAudioSources();
            SubscribeBridge(bridge);
        }

        public void SetHealthRatio(float ratio01)
        {
            _hasManualHealthRatio = true;
            _manualHealthRatio = float.IsNaN(ratio01) || float.IsInfinity(ratio01)
                ? 1f
                : Mathf.Clamp01(ratio01);
        }

        public void ResetAudioState()
        {
            _vocalCooldownRemaining = 0f;
            _currentHeartbeatVolume = 0f;
            if (_heartbeatSource != null)
            {
                _heartbeatSource.volume = 0f;
                if (_heartbeatSource.isPlaying)
                    _heartbeatSource.Stop();
            }
        }

        public void TickAudio(float dt)
        {
            if (!IsActiveLocalOwner)
            {
                if (_currentHeartbeatVolume > 0f || IsHeartbeatActive)
                    ResetAudioState();
                return;
            }

            float clampedDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                ? 0f
                : Mathf.Min(dt, 0.05f);

            if (_vocalCooldownRemaining > 0f)
                _vocalCooldownRemaining = Mathf.Max(0f, _vocalCooldownRemaining - clampedDt);

            if (_heartbeatSource == null)
                return;

            float hpRatio = ResolveHealthRatio();
            bool shouldPlayHeartbeat = hpRatio > 0f && hpRatio <= HeartbeatHpThreshold;

            float targetVol = 0f;
            float targetPitch = 1f;
            if (shouldPlayHeartbeat)
            {
                float urgency = Mathf.Clamp01((HeartbeatHpThreshold - hpRatio) / HeartbeatHpThreshold);
                targetVol = 0.18f + 0.42f * urgency;
                targetPitch = 1.0f + 0.38f * urgency;

                if (_heartbeatSource.clip == null)
                    _heartbeatSource.clip = _heartbeatLoopClip != null
                        ? _heartbeatLoopClip
                        : CoopProceduralDamageSfx.GetLowHpHeartbeatLoopClip();

                if (!_heartbeatSource.isPlaying && _heartbeatSource.clip != null && gameObject.activeInHierarchy)
                    _heartbeatSource.Play();
            }

            float fadeRate = shouldPlayHeartbeat ? 4.5f : 6.0f;
            _currentHeartbeatVolume = Mathf.MoveTowards(_currentHeartbeatVolume, targetVol, fadeRate * clampedDt);
            _heartbeatSource.volume = _currentHeartbeatVolume;
            _heartbeatSource.pitch = targetPitch;

            if (!shouldPlayHeartbeat && _currentHeartbeatVolume <= 0.001f && _heartbeatSource.isPlaying)
                _heartbeatSource.Stop();
        }

        private void HandleLocalPlayerDamaged(PlayerDamageHitEvent hitEvent)
        {
            if (!IsActiveLocalOwner)
                return;

            EnsureAudioSources();

            if (_player == null)
                SetHealthRatio(hitEvent.RemainingHealthRatio);

            float severity = Mathf.Clamp(hitEvent.DamageAmount / 35f, 0.45f, 1.15f);

            // Layer 1: Armor kevlar thud vs. Flesh claw tear
            if (hitEvent.ArmorAbsorbed > 0f && _impactSource != null)
            {
                AudioClip armorClip = PickClip(_armorImpactClips, CoopProceduralDamageSfx.GetArmorKevlarThudClip());
                if (armorClip != null)
                {
                    _impactSource.pitch = NextRandomRange(0.93f, 1.07f);
                    _impactSource.PlayOneShot(armorClip, Mathf.Clamp01(0.75f * severity));
                    ArmorImpactsPlayedCount++;
                }
            }

            if (hitEvent.HealthLost > 0f && _impactSource != null)
            {
                AudioClip fleshClip = PickClip(_fleshImpactClips, CoopProceduralDamageSfx.GetFleshClawTearClip());
                if (fleshClip != null)
                {
                    _impactSource.pitch = NextRandomRange(0.93f, 1.07f);
                    _impactSource.PlayOneShot(fleshClip, Mathf.Clamp01(0.85f * severity));
                    FleshImpactsPlayedCount++;
                }
            }

            // Layer 2: Cooldown-gated player vocal effort / gasp
            if (_vocalCooldownRemaining <= 0f && _vocalSource != null && hitEvent.DamageAmount > 0f)
            {
                AudioClip gaspClip = PickClip(_vocalEffortClips, CoopProceduralDamageSfx.GetPlayerPainGaspClip());
                if (gaspClip != null)
                {
                    float lowHpBoost = hitEvent.RemainingHealthRatio <= HeartbeatHpThreshold ? 1.15f : 1.0f;
                    _vocalSource.pitch = NextRandomRange(0.95f, 1.05f);
                    _vocalSource.PlayOneShot(gaspClip, Mathf.Clamp01(0.55f * severity * lowHpBoost));
                    _vocalCooldownRemaining = VocalEffortCooldownSec;
                    VocalEffortsPlayedCount++;
                }
            }
        }

        private float ResolveHealthRatio()
        {
            if (!_hasManualHealthRatio && _player != null)
            {
                float maxHp = Mathf.Max(1f, _player.MaxHealth);
                return Mathf.Clamp01(_player.CurrentHealth / maxHp);
            }
            return _manualHealthRatio;
        }

        private AudioClip PickClip(AudioClip[] pool, AudioClip fallback)
        {
            if (pool != null && pool.Length > 0)
            {
                _rngSeed = _rngSeed * 1664525u + 1013904223u;
                int idx = (int)(_rngSeed % (uint)pool.Length);
                if (pool[idx] != null)
                    return pool[idx];
            }
            return fallback;
        }

        private float NextRandomRange(float min, float max)
        {
            _rngSeed = _rngSeed * 1664525u + 1013904223u;
            float u = (_rngSeed & 0xFFFFu) / 65535f;
            return Mathf.Lerp(min, max, u);
        }

        private void EnsureAudioSources()
        {
            if (_impactSource == null)
                _impactSource = CreateChildAudioSource("SFeel03_DamageImpactAudio", loop: false);
            if (_vocalSource == null)
                _vocalSource = CreateChildAudioSource("SFeel03_DamageVocalAudio", loop: false);
            if (_heartbeatSource == null)
            {
                _heartbeatSource = CreateChildAudioSource("SFeel03_LowHpHeartbeatAudio", loop: true);
                _heartbeatSource.volume = 0f;
            }
        }

        private AudioSource CreateChildAudioSource(string childName, bool loop)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.bypassListenerEffects = true; // Keep damage thuds, gasps & heartbeat crisp through low-pass ducking
            return src;
        }

        private void SubscribeBridge(CoopPlayerDamageFeedbackBridge bridge)
        {
            if (ReferenceEquals(_subscribedBridge, bridge))
                return;

            UnsubscribeBridge();
            _subscribedBridge = bridge;
            if (_subscribedBridge != null && isActiveAndEnabled)
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
        }

        private void UnsubscribeBridge()
        {
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge = null;
            }
        }
    }
}
