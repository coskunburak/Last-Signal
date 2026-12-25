using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC surface-aware footstep presenter (stride-driven Physics.RaycastNonAlloc
    /// resolving CoopAudioSurfaceTag -> Tier 5 AmbienceFoley clips).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopFootstepAudioPresenter : MonoBehaviour
    {
        public const float WalkStrideMeters = 1.55f;
        public const float SprintStrideMeters = 1.90f;
        public const int DefaultGroundMask = ~(1 << 2) & ~(1 << 29);

        [SerializeField] private CoopPriorityAudioDirector _director;
        [SerializeField] private CoopAudioCatalogAsset _catalog;
        [SerializeField] private LayerMask _groundMask = DefaultGroundMask;

        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private CoopPlayerController _playerController;
        private CoopGaitCadenceDriver _boundGaitDriver;
        private bool _isSubscribedToGaitDriver;
        private float _strideAccumulated;
        private uint _stepSeed;
        private int _lastManualTickFrame = -1;
        private Vector3 _lastPosition;
        private bool _hasLastPosition;
        private int _activeSlideStartSlot = -1;
        private int _activeSlideScrapeSlot = -1;

        public CoopSurfaceAudioTag LastDetectedSurface { get; private set; }
        public int FootstepCount { get; private set; }
        public int SlideFoleyPlayCount { get; private set; }
        public int LandingThudCount { get; private set; }

        private void Awake()
        {
            _playerController = GetComponent<CoopPlayerController>();
            _lastPosition = transform.position;
            _hasLastPosition = true;
            ResolveDependencies();
        }

        private void OnEnable()
        {
            _lastPosition = transform.position;
            _hasLastPosition = true;
            SubscribeToBoundGaitDriver();
        }

        private void OnDisable()
        {
            UnsubscribeFromBoundGaitDriver();
        }

        private void OnDestroy()
        {
            UnbindGaitDriver();
        }

        public void BindGaitDriver(CoopGaitCadenceDriver driver)
        {
            if (ReferenceEquals(_boundGaitDriver, driver))
            {
                SubscribeToBoundGaitDriver();
                return;
            }

            UnsubscribeFromBoundGaitDriver();
            _boundGaitDriver = driver;
            SubscribeToBoundGaitDriver();
        }

        public void UnbindGaitDriver()
        {
            UnsubscribeFromBoundGaitDriver();
            _boundGaitDriver = null;
        }

        private void SubscribeToBoundGaitDriver()
        {
            if (_boundGaitDriver != null && !_isSubscribedToGaitDriver && isActiveAndEnabled)
            {
                _boundGaitDriver.OnFootstepPlanted += HandleFootstepPlanted;
                _isSubscribedToGaitDriver = true;
            }
        }

        private void UnsubscribeFromBoundGaitDriver()
        {
            if (_boundGaitDriver != null && _isSubscribedToGaitDriver)
            {
                _boundGaitDriver.OnFootstepPlanted -= HandleFootstepPlanted;
                _isSubscribedToGaitDriver = false;
            }
        }

        private void HandleFootstepPlanted(bool isLeftFoot, float impactStrength)
        {
            if (_playerController != null && _playerController.IsSliding)
                return;

            bool isSprinting = _playerController != null && _playerController.IsSprinting;
            EmitFootstep(isSprinting, impactStrength);
        }

        public void Configure(CoopPriorityAudioDirector director, CoopAudioCatalogAsset catalog = null)
        {
            _director = director;
            if (catalog != null)
                _catalog = catalog;
            else if (_catalog == null && director != null)
                _catalog = director.Catalog;
        }

        public void ResetStride()
        {
            _strideAccumulated = 0f;
            _lastPosition = transform.position;
            _hasLastPosition = true;
        }

        public void TickMovement(Vector3 horizontalVelocity, bool isGrounded, bool isSprinting, float dt)
        {
            _lastManualTickFrame = Time.frameCount;
            _lastPosition = transform.position;
            _hasLastPosition = true;
            StepInternal(horizontalVelocity, isGrounded, isSprinting, dt);
        }

        private void LateUpdate()
        {
            if (_boundGaitDriver != null && _boundGaitDriver.isActiveAndEnabled)
            {
                _lastPosition = transform.position;
                _hasLastPosition = true;
                return;
            }

            if (_lastManualTickFrame == Time.frameCount || _playerController == null)
            {
                _lastPosition = transform.position;
                _hasLastPosition = true;
                return;
            }

            Vector3 currentPos = transform.position;
            if (!_hasLastPosition)
            {
                _lastPosition = currentPos;
                _hasLastPosition = true;
                return;
            }

            Vector3 currentXz = new Vector3(currentPos.x, 0f, currentPos.z);
            Vector3 lastXz = new Vector3(_lastPosition.x, 0f, _lastPosition.z);
            float traveled = Vector3.Distance(currentXz, lastXz);
            _lastPosition = currentPos;

            if (_playerController.IsSliding)
            {
                _strideAccumulated = 0f;
                return;
            }

            StepDistanceInternal(traveled, _playerController.IsGrounded, _playerController.IsSprinting, Time.deltaTime);
        }

        public void PlaySlideFoley()
        {
            ResolveDependencies();
            if (_director == null || _catalog == null)
                return;

            AudioClip startClip = CoopAudioCatalogAsset.PickClip(_catalog.SlideStartClips, ++_stepSeed);
            AudioClip scrapeClip = CoopAudioCatalogAsset.PickClip(_catalog.SlideScrapeClips, ++_stepSeed);

            _activeSlideStartSlot = _director.PlayLocalSlideClip(startClip, baseVolume: 0.62f, pitchVariation: 0.05f, cueKey: "SlideStart");
            _activeSlideScrapeSlot = _director.PlayLocalSlideClip(scrapeClip, baseVolume: 0.56f, pitchVariation: 0.05f, cueKey: "SlideScrape");

            if (_activeSlideStartSlot >= 0 || _activeSlideScrapeSlot >= 0)
                SlideFoleyPlayCount++;
        }

        public void StopSlideFoley(float fadeOutSeconds = 0.06f)
        {
            if (_director == null)
                return;

            if (_activeSlideStartSlot >= 0)
            {
                _director.FadeOutVoiceSlot(_activeSlideStartSlot, fadeOutSeconds);
                _activeSlideStartSlot = -1;
            }
            if (_activeSlideScrapeSlot >= 0)
            {
                _director.FadeOutVoiceSlot(_activeSlideScrapeSlot, fadeOutSeconds);
                _activeSlideScrapeSlot = -1;
            }
        }

        public void NotifyLandingImpact(float preLandVerticalVelocity)
        {
            if (float.IsNaN(preLandVerticalVelocity) || float.IsInfinity(preLandVerticalVelocity))
                return;
            if (Mathf.Abs(preLandVerticalVelocity) < 1.8f)
                return;

            _strideAccumulated = 0f;
            EmitFootstep(isSprinting: Mathf.Abs(preLandVerticalVelocity) >= 6.0f);
            LandingThudCount++;
        }

        private void StepInternal(Vector3 horizontalVelocity, bool isGrounded, bool isSprinting, float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            float speedSq = horizontalVelocity.x * horizontalVelocity.x + horizontalVelocity.z * horizontalVelocity.z;
            if (speedSq <= 0.0001f)
            {
                if (!isGrounded)
                    _strideAccumulated = 0f;
                return;
            }

            float traveled = Mathf.Sqrt(speedSq) * dt;
            StepDistanceInternal(traveled, isGrounded, isSprinting, dt);
        }

        private void StepDistanceInternal(float traveled, bool isGrounded, bool isSprinting, float dt)
        {
            if (!isGrounded)
            {
                _strideAccumulated = 0f;
                return;
            }

            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            if (float.IsNaN(traveled) || float.IsInfinity(traveled) || traveled <= 0.00001f || traveled > 4.0f)
                return;

            _strideAccumulated += traveled;
            float stride = isSprinting ? SprintStrideMeters : WalkStrideMeters;
            if (_strideAccumulated < stride)
                return;

            _strideAccumulated %= stride;
            EmitFootstep(isSprinting);
        }

        private void EmitFootstep(bool isSprinting, float impactStrength = 1.0f)
        {
            ResolveDependencies();

            Vector3 origin = transform.position + Vector3.up * 0.5f;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                _hits,
                1.8f,
                _groundMask,
                QueryTriggerInteraction.Ignore);

            Collider nearestCollider = null;
            float nearestDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _hits[i].collider;
                if (col == null)
                    continue;

                if (col.transform.IsChildOf(transform))
                    continue;

                if (_hits[i].distance < nearestDist)
                {
                    nearestDist = _hits[i].distance;
                    nearestCollider = col;
                }
            }

            CoopSurfaceAudioTag surface = CoopAudioSurfaceTag.Resolve(nearestCollider);
            LastDetectedSurface = surface;

            AudioClip clip = _catalog != null
                ? CoopAudioCatalogAsset.PickClip(_catalog.GetFootstepClips(surface), ++_stepSeed)
                : null;

            if (_director != null)
            {
                float strengthScale = Mathf.Lerp(0.70f, 1.05f, Mathf.Clamp01(impactStrength));
                float baseVol = (isSprinting ? 0.68f : 0.48f) * strengthScale;
                _director.PlayClip(
                    AudioPriorityTier.AmbienceFoley,
                    clip,
                    transform.position,
                    spatial: true,
                    baseVolume: baseVol,
                    basePitch: 1.00f,
                    pitchVariation: AudioBusPriorityConfig.DefaultPitchVariation,
                    fallbackDurationSeconds: 0.25f,
                    cueKey: "Footstep");
            }

            FootstepCount++;
        }

        private void ResolveDependencies()
        {
            if (_director == null)
                _director = GetComponent<CoopPriorityAudioDirector>() ?? GetComponentInParent<CoopPriorityAudioDirector>();

            if (_catalog == null && _director != null)
                _catalog = _director.Catalog;
        }
    }
}
