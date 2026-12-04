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
        private float _strideAccumulated;
        private uint _stepSeed;
        private int _lastManualTickFrame = -1;
        private Vector3 _lastPosition;
        private bool _hasLastPosition;

        public CoopSurfaceAudioTag LastDetectedSurface { get; private set; }
        public int FootstepCount { get; private set; }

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

            StepDistanceInternal(traveled, _playerController.IsGrounded, _playerController.IsSprinting, Time.deltaTime);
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

        private void EmitFootstep(bool isSprinting)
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
                _director.PlayClip(
                    AudioPriorityTier.AmbienceFoley,
                    clip,
                    transform.position,
                    spatial: true,
                    baseVolume: isSprinting ? 0.68f : 0.48f,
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
