using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-02 WP-03: Subscribes to CoopOrganicDismembermentController.OnDismembermentChanged to drive:
    /// 1) Live Leg-Sever -> Crawler transition (0.40x speed, 0.65m CapsuleCollider, 1.85m ankle-swipe reach)
    /// 2) HeadObliterated -> Melee windup cancel + deterministic 45% Headless Blind-Stumble (1.10-1.55s) -> Ragdoll collapse
    /// 3) 100% clean standing posture &amp; collider restoration on ResetForPool().
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombieCrawlerTransition : MonoBehaviour
    {
        private CoopOrganicDismembermentController _dismembermentController;
        private CoopRegionalRagdollController _ragdollController;
        private CoopZombieAgent _zombieAgent;
        private CapsuleCollider _bodyCapsule;
        private NavMeshAgent _navAgent;

        private HeadlessStumbleState _stumbleState;
        private readonly RaycastHit[] _stumbleWallHit = new RaycastHit[1];
        private bool _initialized;
        private bool _subscribed;

        private float _standingCapsuleHeight = 1.8f;
        private Vector3 _standingCapsuleCenter = new Vector3(0f, 0.9f, 0f);
        private float _standingNavHeight = 1.8f;
        private float _standingNavSpeed = 2.5f;

        private Vector3 _lastHitWorldPoint;
        private Vector3 _lastBulletDirWorld = Vector3.forward;
        private string _lastWeaponId = "wpn_m9_9mm";
        private float _lastDistanceMeters = 6.0f;
        private float _baseWalkSpeedMps = 2.5f;
        private uint _stumbleSeed = 0x517CC1B7u;

        public int ForcedStumbleModeForTesting { get; set; }
        public bool IsCrawlerActive { get; private set; }
        public bool IsHeadlessStumbling { get; private set; }
        public bool CanDealMeleeDamage { get; private set; } = true;
        public float MoveSpeedMultiplier { get; private set; } = 1.0f;
        public float EffectiveMeleeReachMeters { get; private set; } = CoopZombieAgent.BaseMeleeReachMeters;
        public float StandingCapsuleHeight => _standingCapsuleHeight;
        public HeadlessStumbleState CurrentStumbleState => _stumbleState;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            StepStumble(Time.deltaTime);
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _dismembermentController = GetComponent<CoopOrganicDismembermentController>();
            _ragdollController = GetComponent<CoopRegionalRagdollController>();
            _zombieAgent = GetComponent<CoopZombieAgent>();
            _bodyCapsule = GetComponent<CapsuleCollider>();
            _navAgent = GetComponent<NavMeshAgent>();

            CacheStandingDefaults();
            _initialized = true;
        }

        public void BindDependenciesForTesting(
            CoopOrganicDismembermentController dismembermentController,
            CoopRegionalRagdollController ragdollController,
            CapsuleCollider bodyCapsule,
            NavMeshAgent navAgent = null,
            CoopZombieAgent zombieAgent = null)
        {
            Unsubscribe();

            _dismembermentController = dismembermentController;
            _ragdollController = ragdollController;
            _bodyCapsule = bodyCapsule;
            _navAgent = navAgent;
            _zombieAgent = zombieAgent;

            CacheStandingDefaults();
            _initialized = true;
            if (isActiveAndEnabled)
                Subscribe();
        }

        public void SetLastImpactContext(
            Vector3 hitWorldPoint,
            Vector3 bulletDirWorld,
            string weaponId,
            float distanceMeters,
            float baseWalkSpeedMps = 2.5f)
        {
            _lastHitWorldPoint = hitWorldPoint;
            _lastBulletDirWorld = bulletDirWorld.sqrMagnitude > 0.0001f ? bulletDirWorld.normalized : transform.forward;
            _lastWeaponId = string.IsNullOrEmpty(weaponId) ? "wpn_m9_9mm" : weaponId;
            _lastDistanceMeters = (!float.IsNaN(distanceMeters) && !float.IsInfinity(distanceMeters) && distanceMeters >= 0f)
                ? distanceMeters
                : 6.0f;
            _baseWalkSpeedMps = (!float.IsNaN(baseWalkSpeedMps) && !float.IsInfinity(baseWalkSpeedMps) && baseWalkSpeedMps > 0f)
                ? baseWalkSpeedMps
                : 2.5f;
        }

        public void StepStumble(float dt)
        {
            if (!_stumbleState.IsActive)
                return;

            float clampedDt = HeadlessStumbleState.ClampDt(dt);
            HeadlessStumbleStepResult step = _stumbleState.Step(_baseWalkSpeedMps, clampedDt);

            if (step.IsStumbling)
            {
                Vector3 move = (transform.forward * step.ForwardSpeedMps + transform.right * step.LateralSwayMps) * clampedDt;
                float moveDist = move.magnitude;
                if (moveDist > 0.0005f)
                {
                    Vector3 origin = transform.position + Vector3.up * 0.90f;
                    int wallMask = CoopZombieDeathCollapseDriver.GetDefaultEnvironmentLayerMask();
                    int hits = Physics.RaycastNonAlloc(
                        origin,
                        move / moveDist,
                        _stumbleWallHit,
                        moveDist + 0.35f,
                        wallMask,
                        QueryTriggerInteraction.Ignore);

                    bool blocked = false;
                    for (int h = 0; h < hits; h++)
                    {
                        Collider col = _stumbleWallHit[h].collider;
                        if (col != null && !col.isTrigger && col.transform.root != transform.root)
                        {
                            blocked = true;
                            break;
                        }
                    }

                    if (!blocked)
                        transform.position += move;
                }
                return;
            }

            if (step.TriggerRagdollCollapse)
            {
                IsHeadlessStumbling = false;
                if (!TriggerRagdollCollapse(LimbZone.Head))
                    _zombieAgent?.CompleteDeferredDeathCollapse();
            }
        }

        public void CancelStumbleForDeath()
        {
            _stumbleState.Reset();
            IsHeadlessStumbling = false;
        }

        public void ApplyRemoteState(DismembermentMask mask, Vector3 impulseDirWorld)
        {
            EnsureInitialized();
            if (impulseDirWorld.sqrMagnitude > 0.0001f)
                _lastBulletDirWorld = impulseDirWorld.normalized;

            if ((mask & (DismembermentMask.LeftLeg | DismembermentMask.RightLeg)) != 0 &&
                (mask & DismembermentMask.HeadObliterated) == 0 &&
                !IsCrawlerActive)
            {
                EnterCrawlerState();
            }

            if ((mask & DismembermentMask.HeadObliterated) != 0)
            {
                _zombieAgent?.CancelMeleeWindupFromStagger();
                CanDealMeleeDamage = false;
                if (_ragdollController != null && !_ragdollController.IsRagdollActive && !IsHeadlessStumbling)
                    TriggerRagdollCollapse(LimbZone.Head);
            }
        }

        public void ResetForPool()
        {
            if (!_initialized)
                return;

            _stumbleState.Reset();
            IsHeadlessStumbling = false;
            IsCrawlerActive = false;
            CanDealMeleeDamage = true;
            MoveSpeedMultiplier = 1.0f;
            EffectiveMeleeReachMeters = CoopZombieAgent.BaseMeleeReachMeters;

            if (_bodyCapsule != null)
            {
                _bodyCapsule.height = _standingCapsuleHeight;
                _bodyCapsule.center = _standingCapsuleCenter;
            }

            if (_navAgent != null)
            {
                _navAgent.height = _standingNavHeight;
                _navAgent.speed = _standingNavSpeed;
            }
        }

        private void HandleDismembermentChanged(
            DismembermentMask newlySevered,
            DismembermentMask fullMask,
            LimbZone zone)
        {
            if ((newlySevered & DismembermentMask.HeadObliterated) != 0)
            {
                _zombieAgent?.CancelMeleeWindupFromStagger();
                CanDealMeleeDamage = false;

                bool isPointBlank = _lastDistanceMeters < RagdollImpulseCalculator.PointBlankDistanceThresholdMeters;
                byte archetypeId = _dismembermentController != null
                    ? _dismembermentController.ArchetypeId
                    : OrganicDismembermentCalculator.ArchetypeStandard;

                bool shouldStumble = false;
                float stumbleDuration = HeadlessStumbleState.DefaultDurationSec;

                if (ForcedStumbleModeForTesting > 0)
                {
                    shouldStumble = true;
                }
                else if (ForcedStumbleModeForTesting == 0)
                {
                    uint seed = NextSeed() ^ (uint)(_zombieAgent != null ? _zombieAgent.EntityId : 17);
                    shouldStumble = HeadlessStumbleState.ShouldTriggerHeadlessStumble(
                        archetypeId,
                        isPointBlank,
                        seed,
                        out stumbleDuration);
                }

                if (shouldStumble)
                {
                    if (_navAgent != null && _navAgent.enabled)
                        _navAgent.enabled = false;
                    _stumbleState.BeginStumble(stumbleDuration);
                    IsHeadlessStumbling = true;
                }
                else
                {
                    IsHeadlessStumbling = false;
                    TriggerRagdollCollapse(LimbZone.Head);
                }
                return;
            }

            if ((newlySevered & (DismembermentMask.LeftLeg | DismembermentMask.RightLeg)) != 0 &&
                (fullMask & DismembermentMask.HeadObliterated) == 0 &&
                !IsCrawlerActive)
            {
                EnterCrawlerState();
            }
        }

        private void EnterCrawlerState()
        {
            IsCrawlerActive = true;
            MoveSpeedMultiplier = RagdollImpulseCalculator.CrawlerSpeedMultiplier;
            EffectiveMeleeReachMeters = RagdollImpulseCalculator.CrawlerAnkleSwipeReachMeters;

            if (_bodyCapsule != null)
            {
                _bodyCapsule.height = RagdollImpulseCalculator.CrawlerCapsuleHeightMeters;
                _bodyCapsule.center = new Vector3(
                    _standingCapsuleCenter.x,
                    RagdollImpulseCalculator.CrawlerCapsuleCenterYMeters,
                    _standingCapsuleCenter.z);
            }

            if (_navAgent != null)
            {
                _navAgent.height = RagdollImpulseCalculator.CrawlerCapsuleHeightMeters;
                _navAgent.speed = _standingNavSpeed * RagdollImpulseCalculator.CrawlerSpeedMultiplier;
            }

            _zombieAgent?.ApplyOrganicCrawlerTransition();
        }

        private bool TriggerRagdollCollapse(LimbZone struckZone)
        {
            if (_ragdollController == null)
                _ragdollController = GetComponent<CoopRegionalRagdollController>();
            if (_ragdollController == null || !_ragdollController.HasRagdollBodies)
                return false;

            Vector3 impulse = ComputeCurrentWeaponImpulse();
            Vector3 hitPoint = _lastHitWorldPoint.sqrMagnitude > 0.0001f
                ? _lastHitWorldPoint
                : transform.position + Vector3.up * 1.4f;

            return _ragdollController.ActivateRagdoll(struckZone, hitPoint, impulse);
        }

        private Vector3 ComputeCurrentWeaponImpulse()
        {
            RagdollImpulseCalculator.GetWeaponImpulseProfile(
                _lastWeaponId,
                out float baseImpulseNs,
                out float falloffStartM,
                out float falloffEndM);

            var dir = new Float3(_lastBulletDirWorld.x, _lastBulletDirWorld.y, _lastBulletDirWorld.z);
            Float3 imp = RagdollImpulseCalculator.ComputeClampedImpulse(
                dir,
                baseImpulseNs,
                _lastDistanceMeters,
                falloffStartM,
                falloffEndM);

            return new Vector3(imp.X, imp.Y, imp.Z);
        }

        private void CacheStandingDefaults()
        {
            if (_bodyCapsule != null)
            {
                _standingCapsuleHeight = _bodyCapsule.height > 0.1f ? _bodyCapsule.height : 1.8f;
                _standingCapsuleCenter = _bodyCapsule.center;
            }
            else
            {
                _standingCapsuleHeight = 1.8f;
                _standingCapsuleCenter = new Vector3(0f, 0.9f, 0f);
            }

            if (_navAgent != null)
            {
                _standingNavHeight = _navAgent.height > 0.1f ? _navAgent.height : 1.8f;
                _standingNavSpeed = _navAgent.speed > 0.05f ? _navAgent.speed : 2.5f;
            }
            else
            {
                _standingNavHeight = 1.8f;
                _standingNavSpeed = 2.5f;
            }
        }

        private void Subscribe()
        {
            if (_subscribed || _dismembermentController == null)
                return;

            _dismembermentController.OnDismembermentChanged += HandleDismembermentChanged;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || _dismembermentController == null)
                return;

            _dismembermentController.OnDismembermentChanged -= HandleDismembermentChanged;
            _subscribed = false;
        }

        private uint NextSeed()
        {
            _stumbleSeed ^= _stumbleSeed << 13;
            _stumbleSeed ^= _stumbleSeed >> 17;
            _stumbleSeed ^= _stumbleSeed << 5;
            return _stumbleSeed;
        }
    }
}
