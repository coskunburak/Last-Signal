using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Manages tactical Prone stance (Z toggle), ceiling headroom checks (Prone -> Crouch -> Stand),
    /// downward slope clearance, and safe 1P Camera nearClipPlane clamping to prevent ground clipping.
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopProneAndPostureController : MonoBehaviour
    {
        public const float HeadroomSphereRadius = 0.30f;
        public const int EnvironmentHeadroomMask = ~((1 << 2) | (1 << 29));

        private readonly RaycastHit[] _headroomHits = new RaycastHit[8];
        private readonly RaycastHit[] _groundProbeHits = new RaycastHit[4];

        private bool _isProne;
        private Camera _cachedCamera;
        private float _savedOriginalNearClip = 0.08f;
        private bool _hasOverriddenNearClip;

        public bool IsProne => _isProne;

        private void OnDisable()
        {
            ResetState();
        }

        public void ResetState()
        {
            _isProne = false;
            RestoreCameraNearClip();
        }

        public void SetProneImmediate(bool prone, Camera fpCamera = null)
        {
            if (fpCamera != null)
                _cachedCamera = fpCamera;

            _isProne = prone;
            UpdateCameraNearClip(_isProne);
        }

        public bool TryToggleProne(
            Transform playerTransform,
            CharacterController cc,
            Camera fpCamera,
            bool isDowned,
            bool isDead,
            bool isGrounded,
            bool isSliding,
            bool isRolling,
            out bool resultingCrouch)
        {
            resultingCrouch = false;
            if (fpCamera != null)
                _cachedCamera = fpCamera;

            if (!_isProne)
            {
                if (!PronePostureDomain.CanEnterProne(isDowned, isDead, isGrounded, isSliding, isRolling))
                    return false;

                _isProne = true;
                UpdateCameraNearClip(true);
                return true;
            }

            return TryExitProne(playerTransform, cc, out resultingCrouch);
        }

        public bool TryExitProne(Transform playerTransform, CharacterController cc, out bool resultingCrouch)
        {
            resultingCrouch = false;
            if (!_isProne)
                return true;

            bool hasStand = HasHeadroomForHeight(playerTransform, cc, CoopPlayerController.StandingColliderHeight);
            bool hasCrouch = hasStand || HasHeadroomForHeight(playerTransform, cc, CoopPlayerController.CrouchingColliderHeight);
            SoldierStanceKind exitTarget = PronePostureDomain.ResolveExitTarget(hasStand, hasCrouch);

            if (exitTarget == SoldierStanceKind.Prone)
                return false;

            _isProne = false;
            resultingCrouch = exitTarget == SoldierStanceKind.Crouching;
            UpdateCameraNearClip(false);
            return true;
        }

        public bool HasHeadroomForHeight(Transform playerTransform, CharacterController cc, float targetHeight)
        {
            if (playerTransform == null)
                return true;

            float radius = HeadroomSphereRadius;
            float originOffset = radius + 0.04f;
            float topClearance = targetHeight - 0.02f;
            float castDist = Mathf.Max(0.08f, topClearance - originOffset - radius);
            Vector3 origin = playerTransform.position + Vector3.up * originOffset;

            int count = Physics.SphereCastNonAlloc(
                origin,
                radius,
                Vector3.up,
                _headroomHits,
                castDist,
                EnvironmentHeadroomMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = _headroomHits[i].collider;
                if (col == null || col == cc || col.transform.IsChildOf(playerTransform))
                    continue;
                if (col.GetComponentInParent<CoopZombieHitbox>() != null)
                    continue;

                return false;
            }

            return true;
        }

        public float ComputeSafeProneEyeHeight(Transform playerTransform, CharacterController cc)
        {
            if (playerTransform == null)
                return PronePostureDomain.ProneEyeHeightMeters;

            Vector3 probeOrigin = playerTransform.position + Vector3.up * (PronePostureDomain.ProneEyeHeightMeters + 0.10f) + playerTransform.forward * 0.25f;
            int hits = Physics.SphereCastNonAlloc(
                probeOrigin,
                0.14f,
                Vector3.down,
                _groundProbeHits,
                1.0f,
                EnvironmentHeadroomMask,
                QueryTriggerInteraction.Ignore);

            float closestDist = -1f;
            for (int i = 0; i < hits; i++)
            {
                Collider col = _groundProbeHits[i].collider;
                if (col == null || col == cc || col.transform.IsChildOf(playerTransform))
                    continue;
                if (col.GetComponentInParent<CoopZombieHitbox>() != null)
                    continue;

                if (closestDist < 0f || _groundProbeHits[i].distance < closestDist)
                    closestDist = _groundProbeHits[i].distance;
            }

            float clearance = closestDist > 0f ? (closestDist - 0.10f) : PronePostureDomain.ProneEyeHeightMeters;
            return PronePostureDomain.ComputeSafeProneEyeHeight(PronePostureDomain.ProneEyeHeightMeters, clearance);
        }

        private void UpdateCameraNearClip(bool proneActive)
        {
            if (_cachedCamera == null)
                return;

            if (proneActive)
            {
                if (!_hasOverriddenNearClip)
                {
                    _savedOriginalNearClip = _cachedCamera.nearClipPlane;
                    _hasOverriddenNearClip = true;
                }
                _cachedCamera.nearClipPlane = Mathf.Min(_savedOriginalNearClip, PronePostureDomain.ProneSafeNearClipPlane);
            }
            else
            {
                RestoreCameraNearClip();
            }
        }

        private void RestoreCameraNearClip()
        {
            if (_hasOverriddenNearClip && _cachedCamera != null)
                _cachedCamera.nearClipPlane = _savedOriginalNearClip;
            _hasOverriddenNearClip = false;
        }
    }
}
