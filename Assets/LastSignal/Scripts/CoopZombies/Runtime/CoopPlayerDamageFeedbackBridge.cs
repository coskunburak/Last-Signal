using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Authoritative owner-scoped damage feedback bridge (S-FEEL-01):
    /// - Dispatches zero-GC PlayerDamageHitEvent strictly to the struck local owner (Solo & NGO 2.x parity)
    /// - Computes deterministic directional impulses in Pure C# DamageFeedbackDomain
    /// - Feeds HeadBobPivot camera punch, ViewModel flinch, anti-stunlock hit-slow, and asymmetric haptics.
    /// </summary>
    [DisallowMultipleComponent]
#if LS_HAS_NGO
    public sealed class CoopPlayerDamageFeedbackBridge : NetworkBehaviour
#else
    public sealed class CoopPlayerDamageFeedbackBridge : MonoBehaviour
#endif
    {
        [Header("Profile & Targets")]
        [SerializeField] private DamageFeedbackProfile _profile;
        [SerializeField] private CoopFirstPersonCameraBob _cameraBob;
        [SerializeField] private CoopProceduralViewModelAnimator _viewModelAnimator;
        [SerializeField] private CoopDamageHapticsDriver _hapticsDriver;
        [SerializeField] private Transform _playerHeadingTransform;

        public event Action<PlayerDamageHitEvent> OnLocalPlayerDamaged;

        private HitSlowState _hitSlowState;
        private DamageFeedbackTuning _cachedTuning = DamageFeedbackTuning.CreateDefault();
        private uint _sequenceId;
        private bool _forceSimulatedRemote;
        private int _lastTickFrame = -1;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public DamageFeedbackProfile ActiveProfile => _profile;
        public float CurrentHitSlowMultiplier => _hitSlowState.CurrentMultiplier > 0f ? _hitSlowState.CurrentMultiplier : 1.0f;
        public DamageBearingResult LastBearing { get; private set; }
        public DamagePunchImpulse LastImpulse { get; private set; }
        public PlayerDamageHitEvent LastHitEvent { get; private set; }

        public bool IsActiveLocalOwner
        {
            get
            {
                if (_forceSimulatedRemote)
                    return false;

#if LS_HAS_NGO
                if (IsSpawned)
                    return IsOwner;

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

        public float GetHitSlowSpeedMultiplier() => CurrentHitSlowMultiplier;

        private void Awake()
        {
            CacheReferencesIfNeeded();
            _hitSlowState.Reset();
            RefreshTuningAndApply();
        }

        private void OnEnable()
        {
            CacheReferencesIfNeeded();
            RefreshTuningAndApply();
        }

        private void Update()
        {
            if (_lastTickFrame == Time.frameCount)
                return;
            _lastTickFrame = Time.frameCount;

            TickFeedback(Time.deltaTime);
        }

        private void OnDisable()
        {
            ResetFeedbackState();
        }

#if LS_HAS_NGO
        public override void OnDestroy()
        {
            ResetFeedbackState();
            base.OnDestroy();
        }
#else
        private void OnDestroy()
        {
            ResetFeedbackState();
        }
#endif

#if LS_HAS_NGO
        public override void OnNetworkDespawn()
        {
            ResetFeedbackState();
            _hapticsDriver?.NotifyNetworkDespawn();
            base.OnNetworkDespawn();
        }
#endif

        public void SetSimulatedRemoteForTesting(bool isRemote)
        {
            _forceSimulatedRemote = isRemote;
            if (isRemote)
                ResetFeedbackState();
        }

        public void Configure(
            DamageFeedbackProfile profile,
            CoopFirstPersonCameraBob cameraBob,
            CoopProceduralViewModelAnimator viewModelAnimator,
            CoopDamageHapticsDriver hapticsDriver,
            Transform playerHeadingTransform = null)
        {
            if (profile != null)
                _profile = profile;
            if (cameraBob != null)
                _cameraBob = cameraBob;
            if (viewModelAnimator != null)
                _viewModelAnimator = viewModelAnimator;
            if (hapticsDriver != null)
                _hapticsDriver = hapticsDriver;
            if (playerHeadingTransform != null)
                _playerHeadingTransform = playerHeadingTransform;

            CacheReferencesIfNeeded();
            RefreshTuningAndApply();
        }

        public void SetProfile(DamageFeedbackProfile profile)
        {
            _profile = profile;
            RefreshTuningAndApply();
        }

        public void ReportAuthoritativeDamage(
            Vector3 attackerWorldPos,
            float damageAmount,
            float armorAbsorbed,
            float healthLost,
            float remainingHealthRatio,
            bool isArmorBreak,
            bool hasValidAttackerPosition = true)
        {
            if (float.IsNaN(damageAmount) || float.IsInfinity(damageAmount) || damageAmount <= 0f)
                return;

#if LS_HAS_NGO
            if (IsSpawned)
            {
                if (IsServer)
                {
                    DeliverOwnerDamageFeedbackRpc(
                        attackerWorldPos,
                        damageAmount,
                        armorAbsorbed,
                        healthLost,
                        remainingHealthRatio,
                        isArmorBreak,
                        hasValidAttackerPosition);
                    return;
                }

                if (!IsOwner)
                    return;
            }
#endif

            if (!IsActiveLocalOwner)
                return;

            DispatchLocalDamageFeedback(
                attackerWorldPos,
                damageAmount,
                armorAbsorbed,
                healthLost,
                remainingHealthRatio,
                isArmorBreak,
                hasValidAttackerPosition);
        }

#if LS_HAS_NGO
        [Rpc(SendTo.Owner, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Server)]
        private void DeliverOwnerDamageFeedbackRpc(
            Vector3 attackerWorldPos,
            float damageAmount,
            float armorAbsorbed,
            float healthLost,
            float remainingHealthRatio,
            bool isArmorBreak,
            bool hasValidAttackerPosition)
        {
            if (!IsOwner || _forceSimulatedRemote)
                return;

            DispatchLocalDamageFeedback(
                attackerWorldPos,
                damageAmount,
                armorAbsorbed,
                healthLost,
                remainingHealthRatio,
                isArmorBreak,
                hasValidAttackerPosition);
        }
#endif

        public void TickFeedback(float dt)
        {
            if (!IsActiveLocalOwner)
                return;

            _hitSlowState.Step(dt);
        }

        public void ResetFeedbackState()
        {
            _hitSlowState.Reset();
            _cameraBob?.ResetDamagePunch();
            _viewModelAnimator?.ResetDamageFlinch();
            _hapticsDriver?.StopRumbleImmediate();
        }

        private void DispatchLocalDamageFeedback(
            Vector3 attackerWorldPos,
            float damageAmount,
            float armorAbsorbed,
            float healthLost,
            float remainingHealthRatio,
            bool isArmorBreak,
            bool hasValidAttackerPosition)
        {
            CacheReferencesIfNeeded();

            var hitEvent = new PlayerDamageHitEvent(
                new Float3(attackerWorldPos.x, attackerWorldPos.y, attackerWorldPos.z),
                damageAmount,
                armorAbsorbed,
                healthLost,
                remainingHealthRatio,
                isArmorBreak,
                hasValidAttackerPosition,
                ++_sequenceId);

            Transform heading = _playerHeadingTransform != null ? _playerHeadingTransform : transform;
            Vector3 pPos = heading.position;
            Vector3 pFwd = heading.forward;
            Vector3 pRight = heading.right;

            DamageBearingResult bearing = hasValidAttackerPosition
                ? DamageFeedbackDomain.ComputeBearing(
                    new Float3(pPos.x, pPos.y, pPos.z),
                    new Float3(pFwd.x, pFwd.y, pFwd.z),
                    new Float3(pRight.x, pRight.y, pRight.z),
                    hitEvent.AttackerWorldPosition)
                : new DamageBearingResult(0f, 0f, 1f, DamageDirectionSector.Front);

            DamagePunchImpulse impulse = DamageFeedbackDomain.ComputeImpulses(
                in hitEvent,
                in bearing,
                in _cachedTuning);

            LastHitEvent = hitEvent;
            LastBearing = bearing;
            LastImpulse = impulse;

            _cameraBob?.ApplyDamagePunch(in impulse);
            _viewModelAnimator?.ApplyDamageFlinch(impulse.ToViewModelFlinch());

            float slowMult = _profile != null ? _profile.HitSlowMultiplier : HitSlowState.DefaultSlowMultiplier;
            float slowDur = _profile != null ? _profile.HitSlowDurationSec : HitSlowState.DefaultDurationSec;
            float slowFloor = _profile != null ? _profile.HitSlowMinFloorMultiplier : HitSlowState.DefaultMinFloorMultiplier;
            float slowGrace = _profile != null ? _profile.HitSlowRetriggerGraceSec : HitSlowState.DefaultRetriggerGraceSec;
            _hitSlowState.TriggerHit(slowMult, slowDur, slowFloor, slowGrace);

            _hapticsDriver?.TriggerDamageRumble(
                impulse.LeftMotorWeight,
                impulse.RightMotorWeight,
                impulse.HapticsDurationSec);

            OnLocalPlayerDamaged?.Invoke(hitEvent);
        }

        private void CacheReferencesIfNeeded()
        {
            if (_playerHeadingTransform == null)
                _playerHeadingTransform = transform;
            if (_cameraBob == null)
                _cameraBob = GetComponentInChildren<CoopFirstPersonCameraBob>(true);
            if (_viewModelAnimator == null)
            {
                _viewModelAnimator = GetComponent<CoopProceduralViewModelAnimator>();
                if (_viewModelAnimator == null)
                    _viewModelAnimator = GetComponentInChildren<CoopProceduralViewModelAnimator>(true);
            }
            if (_hapticsDriver == null)
                _hapticsDriver = GetComponent<CoopDamageHapticsDriver>();
        }

        private void RefreshTuningAndApply()
        {
            if (_profile != null)
            {
                _cachedTuning = _profile.ToDomainTuning();
                _cameraBob?.ConfigureDamagePunchTuning(
                    _profile.CameraPunchSpringFrequencyHz,
                    _profile.CameraPunchSpringDamping,
                    _profile.MaxPitchPunchDeg,
                    _profile.MaxRollPunchDeg,
                    _profile.MaxYawPunchDeg,
                    _profile.MaxPosPunchMeters);
                _viewModelAnimator?.ConfigureDamageFlinchTuning(
                    _profile.ViewModelFlinchSpringFrequencyHz,
                    _profile.ViewModelFlinchSpringDamping,
                    _profile.ViewModelFlinchAdsScale);
            }
            else
            {
                _cachedTuning = DamageFeedbackTuning.CreateDefault();
            }
        }
    }
}
