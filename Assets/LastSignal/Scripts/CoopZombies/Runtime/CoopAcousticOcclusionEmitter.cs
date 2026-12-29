using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if STEAMAUDIO_ENABLED
using SteamAudio;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Staggered zero-GC 3D acoustic raycast occlusion emitter for zombie voices and footsteps.
    /// Uses Steam Audio dynamic HRTF + raycast occlusion when <c>STEAMAUDIO_ENABLED</c> is defined,
    /// or a smooth <see cref="AudioLowPassFilter"/> fallback otherwise. Never uses baked audio probes.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class CoopAcousticOcclusionEmitter : MonoBehaviour
    {
        private static readonly List<CoopAcousticOcclusionEmitter> ActiveEmitters =
            new List<CoopAcousticOcclusionEmitter>(32);

        private static int _lastPriorityFrame = -1;
        private static Transform _listenerOverride;
        private static AudioListener _cachedAudioListener;

        [SerializeField] private LayerMask _occlusionLayerMask = ~0;
        [SerializeField] private float _baseVolume = 1f;
        [SerializeField] private float _smoothingSpeed = 14f;
        [SerializeField] private bool _autoUpdate = true;

        private readonly RaycastHit[] _rayHits =
            new RaycastHit[AcousticOcclusionAndRoutingDomain.MaxRaycastHitsPerEmitter];

        private AudioSource _audioSource;
        private AudioLowPassFilter _lowPassFilter;
#if STEAMAUDIO_ENABLED
        private SteamAudioSource _steamAudioSource;
#endif
        private bool _initialized;
        private bool _hasExplicitInitialTimer;
        private float _timeSinceLastSample;
        private float _cachedSqrDistance;
        private int _assignedVoiceIndex = -1;
        private int _lastWallHitCount;
        private int _raycastSampleCount;
        private float _currentCutoffHz = AcousticOcclusionAndRoutingDomain.ClearCutoffHz;
        private float _currentVolumeScale01 = AcousticOcclusionAndRoutingDomain.ClearVolumeScale01;
        private AcousticOcclusionResult _targetResult = new AcousticOcclusionResult(
            AcousticOcclusionAndRoutingDomain.ClearCutoffHz,
            AcousticOcclusionAndRoutingDomain.ClearVolumeScale01,
            false);

        public static int ActiveEmitterCount => ActiveEmitters.Count;

        public static int ActiveOccludedVoiceCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < ActiveEmitters.Count; i++)
                {
                    CoopAcousticOcclusionEmitter emitter = ActiveEmitters[i];
                    if (emitter != null
                        && emitter._assignedVoiceIndex >= 0
                        && emitter._assignedVoiceIndex < AcousticOcclusionAndRoutingDomain.MaxSimultaneousOccludedVoices
                        && emitter._targetResult.ShouldSampleRay)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public int AssignedVoiceIndex => _assignedVoiceIndex;
        public int LastWallHitCount => _lastWallHitCount;
        public AcousticOcclusionResult TargetOcclusionResult => _targetResult;
        public float CurrentCutoffHz => _currentCutoffHz;
        public float CurrentVolumeScale01 => _currentVolumeScale01;
        public int RaycastSampleCount => _raycastSampleCount;

        public bool IsUsingSteamAudio
        {
            get
            {
#if STEAMAUDIO_ENABLED
                return _steamAudioSource != null;
#else
                return false;
#endif
            }
        }

        public static void SetListenerOverride(Transform listenerTransform)
        {
            _listenerOverride = listenerTransform;
        }

        public static void ResetRegistryForTests()
        {
            ActiveEmitters.Clear();
            _lastPriorityFrame = -1;
            _listenerOverride = null;
            _cachedAudioListener = null;
        }

        /// <summary>
        /// Sorts active emitters in-place by squared distance to the listener with zero GC allocations,
        /// assigning priority indices so only the closest 12 voices sample occlusion rays.
        /// </summary>
        public static void RecomputeActiveVoicePriorities(Vector3 listenerPosition)
        {
            int count = ActiveEmitters.Count;
            for (int i = count - 1; i >= 0; i--)
            {
                CoopAcousticOcclusionEmitter emitter = ActiveEmitters[i];
                if (emitter == null)
                {
                    ActiveEmitters.RemoveAt(i);
                    continue;
                }

                Vector3 delta = emitter.transform.position - listenerPosition;
                emitter._cachedSqrDistance = delta.sqrMagnitude;
            }

            count = ActiveEmitters.Count;
            for (int i = 1; i < count; i++)
            {
                CoopAcousticOcclusionEmitter key = ActiveEmitters[i];
                float keySqrDist = key._cachedSqrDistance;
                int j = i - 1;

                while (j >= 0 && ActiveEmitters[j]._cachedSqrDistance > keySqrDist)
                {
                    ActiveEmitters[j + 1] = ActiveEmitters[j];
                    j--;
                }

                ActiveEmitters[j + 1] = key;
            }

            for (int i = 0; i < count; i++)
            {
                ActiveEmitters[i]._assignedVoiceIndex = i;
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();

            if (!ActiveEmitters.Contains(this))
            {
                ActiveEmitters.Add(this);
                _assignedVoiceIndex = ActiveEmitters.Count - 1;
            }

            if (!_hasExplicitInitialTimer)
            {
                _timeSinceLastSample = AcousticOcclusionAndRoutingDomain.ComputeStaggeredPhaseOffsetSeconds(
                    _assignedVoiceIndex >= 0 ? _assignedVoiceIndex : 0);
            }
        }

        private void OnDisable()
        {
            ActiveEmitters.Remove(this);
            _assignedVoiceIndex = -1;
        }

        public void Configure(
            LayerMask occlusionLayerMask,
            float baseVolume = 1f,
            bool autoUpdate = true,
            float initialSampleTimer = 0f)
        {
            EnsureInitialized();
            _occlusionLayerMask = occlusionLayerMask;
            _baseVolume = Mathf.Clamp01(baseVolume);
            _autoUpdate = autoUpdate;
            _timeSinceLastSample = Mathf.Max(0f, initialSampleTimer);
            _hasExplicitInitialTimer = true;
        }

        private void Update()
        {
            if (!_autoUpdate)
                return;

            Vector3 listenerPos = ResolveListenerPosition();
            int currentFrame = Time.frameCount;
            if (_lastPriorityFrame != currentFrame)
            {
                _lastPriorityFrame = currentFrame;
                RecomputeActiveVoicePriorities(listenerPos);
            }

            StepOcclusion(Time.deltaTime, listenerPos);
        }

        public void StepOcclusion(float deltaTime, Vector3 listenerPosition)
        {
            EnsureInitialized();

            if (deltaTime < 0f)
                deltaTime = 0f;

            _timeSinceLastSample += deltaTime;
            if (_timeSinceLastSample >= AcousticOcclusionAndRoutingDomain.OcclusionSampleIntervalSeconds)
            {
                _timeSinceLastSample -= AcousticOcclusionAndRoutingDomain.OcclusionSampleIntervalSeconds;
                if (_timeSinceLastSample >= AcousticOcclusionAndRoutingDomain.OcclusionSampleIntervalSeconds)
                    _timeSinceLastSample = 0f;

                SampleOcclusion(listenerPosition);
            }

            float alpha = AcousticOcclusionAndRoutingDomain.ComputeSmoothingAlpha(deltaTime, _smoothingSpeed);
            _currentCutoffHz = Mathf.Lerp(_currentCutoffHz, _targetResult.LowPassCutoffHz, alpha);
            _currentVolumeScale01 = Mathf.Lerp(_currentVolumeScale01, _targetResult.VolumeScale01, alpha);

            ApplyAudioOutput();
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            _audioSource = GetComponent<AudioSource>();

#if STEAMAUDIO_ENABLED
            _steamAudioSource = GetComponent<SteamAudioSource>();
            if (_steamAudioSource != null)
            {
                _steamAudioSource.directBinaural = true;
                _steamAudioSource.occlusion = true;
                _steamAudioSource.occlusionType = OcclusionType.Raycast;
                _steamAudioSource.reflections = false;
                _steamAudioSource.pathing = false;
            }
            else
            {
                EnsureFallbackLowPassFilter();
            }
#else
            EnsureFallbackLowPassFilter();
#endif

            _targetResult = new AcousticOcclusionResult(
                AcousticOcclusionAndRoutingDomain.ClearCutoffHz,
                AcousticOcclusionAndRoutingDomain.ClearVolumeScale01,
                false);
            _currentCutoffHz = AcousticOcclusionAndRoutingDomain.ClearCutoffHz;
            _currentVolumeScale01 = AcousticOcclusionAndRoutingDomain.ClearVolumeScale01;
        }

        private void EnsureFallbackLowPassFilter()
        {
            _lowPassFilter = GetComponent<AudioLowPassFilter>();
            if (_lowPassFilter == null)
                _lowPassFilter = gameObject.AddComponent<AudioLowPassFilter>();

            if (_lowPassFilter != null)
            {
                _lowPassFilter.cutoffFrequency = AcousticOcclusionAndRoutingDomain.ClearCutoffHz;
                _lowPassFilter.enabled = false;
            }
        }

        private void SampleOcclusion(Vector3 listenerPosition)
        {
            Vector3 emitterPos = transform.position;
            Vector3 toListener = listenerPosition - emitterPos;
            float distance = toListener.magnitude;

            if (!AcousticOcclusionAndRoutingDomain.ShouldSampleOcclusionRay(distance, _assignedVoiceIndex))
            {
                _lastWallHitCount = 0;
                _targetResult = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(0, distance, _assignedVoiceIndex);
                return;
            }

            int wallHits = 0;
            if (distance > 0.001f)
            {
                Vector3 direction = toListener / distance;
                int rawHits = Physics.RaycastNonAlloc(
                    emitterPos,
                    direction,
                    _rayHits,
                    distance,
                    _occlusionLayerMask,
                    QueryTriggerInteraction.Ignore);

                _raycastSampleCount++;

                for (int i = 0; i < rawHits; i++)
                {
                    Transform hitTransform = _rayHits[i].transform;
                    if (hitTransform == null || hitTransform == transform || hitTransform.IsChildOf(transform))
                        continue;

                    wallHits++;
                }
            }
            else
            {
                _raycastSampleCount++;
            }

            _lastWallHitCount = wallHits;
            _targetResult = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(wallHits, distance, _assignedVoiceIndex);
        }

        private void ApplyAudioOutput()
        {
            if (_audioSource != null)
                _audioSource.volume = _baseVolume * _currentVolumeScale01;

#if STEAMAUDIO_ENABLED
            if (_steamAudioSource != null)
            {
                _steamAudioSource.occlusion = _targetResult.ShouldSampleRay;
                return;
            }
#endif
            if (_lowPassFilter != null)
            {
                bool shouldEnable = _currentCutoffHz < AcousticOcclusionAndRoutingDomain.ClearCutoffHz - 10f;
                int sampleRate = AudioSettings.outputSampleRate;
                float nyquistSafeMax = sampleRate > 0 ? Mathf.Max(800f, sampleRate * 0.45f) : AcousticOcclusionAndRoutingDomain.ClearCutoffHz;
                _lowPassFilter.enabled = shouldEnable;
                _lowPassFilter.cutoffFrequency = shouldEnable
                    ? Mathf.Min(_currentCutoffHz, nyquistSafeMax)
                    : AcousticOcclusionAndRoutingDomain.ClearCutoffHz;
            }
        }

        private static Vector3 ResolveListenerPosition()
        {
            if (_listenerOverride != null)
                return _listenerOverride.position;

            if (_cachedAudioListener == null || !_cachedAudioListener.isActiveAndEnabled)
                _cachedAudioListener = FindAnyObjectByType<AudioListener>();

            return _cachedAudioListener != null ? _cachedAudioListener.transform.position : Vector3.zero;
        }
    }
}
