using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    internal static class CoopProceduralLowAmmoSfx
    {
        private const int SampleRate = 22050;

        private static AudioClip _followerPing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedClips()
        {
            _followerPing = null;
        }

        public static AudioClip GetFollowerPingClip()
        {
            if (_followerPing != null)
                return _followerPing;

            const float dur = 0.095f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 42f);
                float ring = Mathf.Sin(2f * Mathf.PI * 2640f * t) * 0.56f
                           + Mathf.Sin(2f * Mathf.PI * 4180f * t) * 0.34f
                           + Mathf.Sin(2f * Mathf.PI * 6200f * t) * 0.14f;
                float attack = t < 0.004f ? (t / 0.004f) : 1f;
                data[i] = Mathf.Clamp(ring * env * attack * 0.78f, -1f, 1f);
            }

            _followerPing = AudioClip.Create("SFeel07_LowAmmoFollowerPing", samples, 1, SampleRate, false);
            _followerPing.hideFlags = HideFlags.HideAndDontSave;
            _followerPing.SetData(data, 0);
            return _followerPing;
        }
    }

    /// <summary>
    /// S-FEEL-07 WP-04: Zero-GC Last-3-Rounds ascending-pitch metallic magazine-follower ping
    /// (pitch 1.00 -> 1.12 -> 1.26 -> 1.38) blended strictly for the local shooting player.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopLowAmmoAcousticCue : MonoBehaviour
    {
        [Header("Optional Clip Override (Procedural Fallback if Unset)")]
        [SerializeField] private AudioClip _followerPingClip;

        [Header("Mix Volume")]
        [SerializeField] [Range(0f, 1f)] private float _masterVolume = 0.65f;

        private CoopPlayerController _ownerPlayer;
#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
#endif
        private AudioSource _pingSource;
        private AudioClip _resolvedPingClip;
        private bool _initialized;

        public int PingCount { get; private set; }
        public float LastPitchPlayed { get; private set; }
        public float LastVolumePlayed { get; private set; }
        public int LastRoundsRemaining { get; private set; } = -1;
        public AudioSource PingAudioSource => _pingSource;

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
            return _ownerPlayer == null || _ownerPlayer.IsLocalShooterOwner;
        }

        public bool NotifyLocalShotFired(int roundsRemainingAfterShot, int magCapacity)
        {
            LowAmmoCueResult res = LowAmmoCueCalculator.Evaluate(roundsRemainingAfterShot, magCapacity);
            if (!res.ShouldPlay || !IsLocalShooterOwner())
                return false;

            EnsureInitialized();
            if (_pingSource == null || _resolvedPingClip == null)
                return false;

            float vol = res.VolumeScale * _masterVolume;
            if (vol <= 0f)
                return false;

            _pingSource.pitch = res.PitchMultiplier;
            _pingSource.PlayOneShot(_resolvedPingClip, vol);

            PingCount++;
            LastPitchPlayed = res.PitchMultiplier;
            LastVolumePlayed = vol;
            LastRoundsRemaining = roundsRemainingAfterShot;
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

            _pingSource = GetComponent<AudioSource>();
            if (_pingSource == null)
                _pingSource = gameObject.AddComponent<AudioSource>();

            _pingSource.playOnAwake = false;
            _pingSource.loop = false;
            _pingSource.spatialBlend = 0.0f;
            _pingSource.dopplerLevel = 0.0f;
            _pingSource.priority = 36;

            _resolvedPingClip = _followerPingClip != null
                ? _followerPingClip
                : CoopProceduralLowAmmoSfx.GetFollowerPingClip();

            _initialized = true;
        }
    }
}
