using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    internal static class CoopProceduralHitConfirmSfx
    {
        private const int SampleRate = 22050;

        private static AudioClip _bodyThud;
        private static AudioClip _headshotCrunch;
        private static AudioClip _fatalKillTick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedClips()
        {
            _bodyThud = null;
            _headshotCrunch = null;
            _fatalKillTick = null;
        }

        public static AudioClip GetBodyThudClip()
        {
            if (_bodyThud != null)
                return _bodyThud;

            const float dur = 0.085f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xB0D71u;
            float lp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / samples;
                float env = Mathf.Exp(-t * 36f);
                float freq = Mathf.Lerp(115f, 62f, u);
                float thump = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.75f;
                float n = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.16f);
                float attack = u < 0.06f ? (u / 0.06f) : 1f;
                data[i] = Mathf.Clamp((thump + lp * 0.35f) * env * attack * 0.85f, -1f, 1f);
            }

            _bodyThud = CreateClip("SFeel05_BodyFleshThud", data);
            return _bodyThud;
        }

        public static AudioClip GetHeadshotCrunchClip()
        {
            if (_headshotCrunch != null)
                return _headshotCrunch;

            const float dur = 0.135f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xC20C4u;
            float prev = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float envMain = Mathf.Exp(-t * 24f);
                float crackEnv = Mathf.Exp(-t * 68f) + 0.65f * Mathf.Exp(-Mathf.Abs(t - 0.018f) * 95f);
                float wetEnv = Mathf.Exp(-Mathf.Max(0f, t - 0.010f) * 28f);

                float n = NextNoise(ref seed);
                float hp = n - prev * 0.72f;
                prev = n;

                float boneSnap = Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.30f
                               + Mathf.Sin(2f * Mathf.PI * 3420f * t) * 0.22f
                               + hp * 0.68f;
                float lowPunch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(170f, 68f, t / dur) * t) * 0.45f;

                float sample = boneSnap * crackEnv * 0.72f + (hp * 0.40f + lowPunch) * wetEnv * envMain;
                data[i] = Mathf.Clamp(sample * 0.88f, -1f, 1f);
            }

            _headshotCrunch = CreateClip("SFeel05_HeadshotSkullCrunch", data);
            return _headshotCrunch;
        }

        public static AudioClip GetFatalKillTickClip()
        {
            if (_fatalKillTick != null)
                return _fatalKillTick;

            const float dur = 0.075f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 58f);
                float chime = Mathf.Sin(2f * Mathf.PI * 3150f * t) * 0.58f
                            + Mathf.Sin(2f * Mathf.PI * 4720f * t) * 0.42f;
                data[i] = Mathf.Clamp(chime * env * 0.65f, -1f, 1f);
            }

            _fatalKillTick = CreateClip("SFeel05_FatalKillConfirmTick", data);
            return _fatalKillTick;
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
    /// S-FEEL-05 WP-04 / WP-05: Zero-GC layered local-shooter hit confirmation audio.
    /// Plays distinct 2D body-thud (pitch 0.94..1.06), layered skull-crunch on headshots
    /// (pitch 0.96..1.05), and a crisp high-frequency kill-confirm tick on fatal hits.
    /// Scoped strictly to the local shooting client (IsOwner / Solo).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopHitConfirmationAudio : MonoBehaviour
    {
        public const float BodyPitchMin = 0.94f;
        public const float BodyPitchMax = 1.06f;
        public const float HeadshotPitchMin = 0.96f;
        public const float HeadshotPitchMax = 1.05f;

        [Header("Optional Clip Overrides (Procedural Fallback if Unset)")]
        [SerializeField] private AudioClip _bodyThudClip;
        [SerializeField] private AudioClip _headshotCrunchClip;
        [SerializeField] private AudioClip _fatalKillTickClip;

        [Header("Mix Volumes")]
        [SerializeField] [Range(0f, 1f)] private float _bodyThudVolume = 0.58f;
        [SerializeField] [Range(0f, 1f)] private float _headshotCrunchVolume = 0.85f;
        [SerializeField] [Range(0f, 1f)] private float _killTickVolume = 0.62f;

        private CoopPlayerController _ownerPlayer;
#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
#endif
        private AudioSource _impactSource;
        private AudioSource _killTickSource;
        private AudioClip _resolvedBodyThudClip;
        private AudioClip _resolvedHeadshotCrunchClip;
        private AudioClip _resolvedKillTickClip;
        private bool _initialized;
        private uint _rngSeed = 0x9E3779B9u;

        public int PlayCount { get; private set; }
        public int BodyThudCount { get; private set; }
        public int HeadshotCrunchCount { get; private set; }
        public int FatalKillTickCount { get; private set; }
        public float LastPitchPlayed { get; private set; } = 1.0f;
        public bool LastWasHeadshot { get; private set; }
        public bool LastWasFatal { get; private set; }
        public AudioSource ImpactAudioSource => _impactSource;
        public AudioSource KillTickAudioSource => _killTickSource;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void Configure(CoopPlayerController ownerPlayer)
        {
            _ownerPlayer = ownerPlayer;
#if LS_HAS_NGO
            _cachedNetworkObject = ownerPlayer != null
                ? ownerPlayer.GetComponentInParent<NetworkObject>()
                : GetComponentInParent<NetworkObject>();
#endif
            EnsureInitialized();
        }

        public bool IsLocalShooterOwner()
        {
#if LS_HAS_NGO
            if (_cachedNetworkObject == null)
                _cachedNetworkObject = GetComponentInParent<NetworkObject>();
            if (_cachedNetworkObject != null && _cachedNetworkObject.IsSpawned && !_cachedNetworkObject.IsOwner)
                return false;
#endif
            if (_ownerPlayer != null && !_ownerPlayer.IsLocalShooterOwner)
                return false;

            return true;
        }

        public bool PlayHitConfirmation(bool isHeadshot, bool isFatal)
        {
            if (!IsLocalShooterOwner())
                return false;

            EnsureInitialized();
            if (_impactSource == null || _killTickSource == null)
                return false;

            float pitchMin = isHeadshot ? HeadshotPitchMin : BodyPitchMin;
            float pitchMax = isHeadshot ? HeadshotPitchMax : BodyPitchMax;
            float pitch = NextPitch(pitchMin, pitchMax);

            _impactSource.pitch = pitch;
            AudioClip impactClip = isHeadshot ? _resolvedHeadshotCrunchClip : _resolvedBodyThudClip;
            float impactVol = isHeadshot ? _headshotCrunchVolume : _bodyThudVolume;

            if (impactClip != null && impactVol > 0f)
                _impactSource.PlayOneShot(impactClip, impactVol);

            if (isFatal && _resolvedKillTickClip != null && _killTickVolume > 0f)
            {
                _killTickSource.pitch = 1.0f;
                _killTickSource.PlayOneShot(_resolvedKillTickClip, _killTickVolume);
                FatalKillTickCount++;
            }

            PlayCount++;
            if (isHeadshot)
                HeadshotCrunchCount++;
            else
                BodyThudCount++;

            LastPitchPlayed = pitch;
            LastWasHeadshot = isHeadshot;
            LastWasFatal = isFatal;
            return true;
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            if (_ownerPlayer == null)
                _ownerPlayer = GetComponent<CoopPlayerController>();
#if LS_HAS_NGO
            if (_cachedNetworkObject == null)
                _cachedNetworkObject = GetComponentInParent<NetworkObject>();
#endif

            AudioSource[] existingSources = GetComponents<AudioSource>();
            if (_impactSource == null)
            {
                for (int i = 0; i < existingSources.Length; i++)
                {
                    if (existingSources[i] != null && existingSources[i] != _killTickSource)
                    {
                        _impactSource = existingSources[i];
                        break;
                    }
                }
            }
            if (_impactSource == null)
                _impactSource = gameObject.AddComponent<AudioSource>();

            if (_killTickSource == null)
            {
                for (int i = 0; i < existingSources.Length; i++)
                {
                    if (existingSources[i] != null && existingSources[i] != _impactSource)
                    {
                        _killTickSource = existingSources[i];
                        break;
                    }
                }
            }
            if (_killTickSource == null)
                _killTickSource = gameObject.AddComponent<AudioSource>();

            Configure2DAudioSource(_impactSource);
            Configure2DAudioSource(_killTickSource);

            _resolvedBodyThudClip = _bodyThudClip != null ? _bodyThudClip : CoopProceduralHitConfirmSfx.GetBodyThudClip();
            _resolvedHeadshotCrunchClip = _headshotCrunchClip != null ? _headshotCrunchClip : CoopProceduralHitConfirmSfx.GetHeadshotCrunchClip();
            _resolvedKillTickClip = _fatalKillTickClip != null ? _fatalKillTickClip : CoopProceduralHitConfirmSfx.GetFatalKillTickClip();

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
            source.priority = 32;
        }

        private float NextPitch(float min, float max)
        {
            _rngSeed ^= _rngSeed << 13;
            _rngSeed ^= _rngSeed >> 17;
            _rngSeed ^= _rngSeed << 5;
            float u = (_rngSeed & 0xFFFFu) / 65535.0f;
            return min + (max - min) * u;
        }
    }
}
