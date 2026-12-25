using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum CorpseCollapsePhase : byte
    {
        Inactive = 0,
        KnockbackCollapse = 1,
        GroundLinger = 2,
        GroundSink = 3,
        Recycled = 4
    }

    /// <summary>
    /// S032.5 Stage 1: Zero-GC directional death collapse, weapon/archetype-scaled knockback slide
    /// with single-ray wall clamp, lingering corpse presentation (capped at 16 FIFO), and smooth
    /// ground sink back into <see cref="CoopZombiePoolManager"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombieDeathCollapseDriver : MonoBehaviour
    {
        public const int MaxLingeringCorpses = 16;
        public const float PhaseACollapseDuration = 0.28f;
        public const float PhaseBLingerEndTime = 2.30f;
        public const float PhaseCSinkEndTime = 2.80f;
        public const float SinkDepthMeters = 0.85f;
        public const float ProceduralFallPitchDegrees = 82f;
        public const float WallPaddingMeters = 0.35f;
        public const float WallProbeHeightMeters = 0.90f;
        public const float DeathAnimPlaybackSpeed = 1.15f;
        public const float PostClipLingerBufferSeconds = 0.90f;
        public const float GroundProbeStartOffsetY = 0.65f;
        public const float GroundProbeMaxDistance = 2.20f;

        private static readonly int DieHash = Animator.StringToHash("Die");
        private static readonly int DeathHash = Animator.StringToHash("Death");
        private static readonly int FlyingBackDeathHash = Animator.StringToHash("FlyingBackDeath");

        private static readonly RaycastHit[] WallProbeHits = new RaycastHit[1];
        private static readonly RaycastHit[] GroundProbeHits = new RaycastHit[1];
        private static readonly CoopZombieDeathCollapseDriver[] ActiveCorpses =
            new CoopZombieDeathCollapseDriver[MaxLingeringCorpses];
        private static int _activeCorpseCount;
        private static int _cachedEnvironmentMask;

        private CoopZombieAgent _agent;
        private CoopZombiePoolManager _poolManager;
        private Animator _cachedAnimator;
        private bool _animatorCached;
        private bool _savedApplyRootMotion;
        private bool _modifiedAnimatorRootMotion;

        private Vector3 _startPos;
        private Quaternion _startRot;
        private Vector3 _slideDir;
        private Vector3 _fallAxisWorld;
        private float _rollDegrees;
        private float _elapsed;
        private float _targetSlideDistance;
        private float _clampedSlideDistance;
        private bool _wasWallClamped;
        private bool _usingAnimatorDeathState;
        private bool _isActive;
        private CorpseCollapsePhase _phase;
        private int _environmentLayerMaskOverride;
        private float _groundY;
        private bool _hasGroundSnap;
        private float _effectiveLingerEndTime = PhaseBLingerEndTime;
        private float _effectiveSinkEndTime = PhaseCSinkEndTime;
        private float _detectedClipDuration;

        public CorpseCollapsePhase Phase => _phase;
        public bool IsCollapsing => _isActive;
        public float ElapsedSeconds => _elapsed;
        public float TargetSlideDistanceMeters => _targetSlideDistance;
        public float ClampedSlideDistanceMeters => _clampedSlideDistance;
        public bool WasWallClamped => _wasWallClamped;
        public bool UsingAnimatorDeathState => _usingAnimatorDeathState;
        public float EffectiveLingerEndTime => _effectiveLingerEndTime;
        public float EffectiveSinkEndTime => _effectiveSinkEndTime;
        public bool HasGroundSnap => _hasGroundSnap;
        public float GroundSnapY => _groundY;

        public int EnvironmentLayerMaskOverride
        {
            get => _environmentLayerMaskOverride;
            set => _environmentLayerMaskOverride = value;
        }

        public static int ActiveCorpseCount
        {
            get
            {
                CompactNullEntries();
                return _activeCorpseCount;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ClearActiveCorpseRegistryForTests();
            _cachedEnvironmentMask = 0;
        }

        public static void ClearActiveCorpseRegistryForTests()
        {
            for (int i = 0; i < ActiveCorpses.Length; i++)
                ActiveCorpses[i] = null;
            _activeCorpseCount = 0;
        }

        public static int GetDefaultEnvironmentLayerMask()
        {
            if (_cachedEnvironmentMask == 0)
            {
                int enemyLayer = LayerMask.NameToLayer("EnemyHitRegion");
                if (enemyLayer < 0)
                    enemyLayer = 8;
                _cachedEnvironmentMask = ~(1 << 2) & ~(1 << 29) & ~(1 << enemyLayer);
            }

            return _cachedEnvironmentMask;
        }

        public static float GetWeaponKnockbackMeters(string weaponId, bool isMelee)
        {
            if (isMelee || string.Equals(weaponId, BalanceCatalog.QuickMeleeWeaponId, StringComparison.Ordinal))
                return 1.05f;

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal))
                return 0.40f;
            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal))
                return 0.45f;
            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.Ordinal))
                return 0.55f;
            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal))
                return 0.75f;
            if (string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.Ordinal))
                return 0.85f;
            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
                return 0.95f;
            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
                return 1.45f;

            return 0.45f;
        }

        public static float GetArchetypeMassScale(ZombieArchetype archetype)
        {
            switch (archetype)
            {
                case ZombieArchetype.Shambler:
                case ZombieArchetype.Runner:
                case ZombieArchetype.Stalker:
                    return 1.00f;
                case ZombieArchetype.Howler:
                    return 1.10f;
                case ZombieArchetype.ArmoredRiot:
                    return 0.55f;
                case ZombieArchetype.SignalHusk:
                    return 0.35f;
                default:
                    return 1.00f;
            }
        }

        public static float ComputeTargetSlideDistance(string weaponId, bool isMelee, ZombieArchetype archetype)
        {
            return GetWeaponKnockbackMeters(weaponId, isMelee) * GetArchetypeMassScale(archetype);
        }

        public void CacheAnimator()
        {
            _cachedAnimator = GetComponentInChildren<Animator>(true);
            _animatorCached = true;
        }

        public void BeginDeathCollapse(
            CoopZombieAgent agent,
            CoopZombiePoolManager poolManager,
            Vector3 hitDirectionWorld,
            string weaponId,
            bool isMelee,
            ZombieArchetype archetype,
            bool wasHeadPopped,
            int entityId)
        {
            if (_isActive)
                return;

            if (!_animatorCached)
                CacheAnimator();

            _agent = agent;
            _poolManager = poolManager;

            RegisterActiveCorpse(this);

            Vector3 slideDir = new Vector3(hitDirectionWorld.x, 0f, hitDirectionWorld.z);
            if (slideDir.sqrMagnitude < 0.0001f)
            {
                Vector3 fallbackForward = -transform.forward;
                slideDir = new Vector3(fallbackForward.x, 0f, fallbackForward.z);
            }

            if (slideDir.sqrMagnitude < 0.0001f)
                slideDir = Vector3.back;
            else
                slideDir.Normalize();

            _targetSlideDistance = ComputeTargetSlideDistance(weaponId, isMelee, archetype);

            int mask = _environmentLayerMaskOverride != 0
                ? _environmentLayerMaskOverride
                : GetDefaultEnvironmentLayerMask();
            Vector3 probeOrigin = transform.position + Vector3.up * WallProbeHeightMeters;
            int hitCount = Physics.RaycastNonAlloc(
                probeOrigin,
                slideDir,
                WallProbeHits,
                _targetSlideDistance + WallPaddingMeters,
                mask,
                QueryTriggerInteraction.Ignore);

            if (hitCount > 0)
            {
                _clampedSlideDistance = Mathf.Max(0f, WallProbeHits[0].distance - WallPaddingMeters);
                _wasWallClamped = true;
            }
            else
            {
                _clampedSlideDistance = _targetSlideDistance;
                _wasWallClamped = false;
            }

            _startPos = transform.position;
            _startRot = transform.rotation;
            _slideDir = slideDir;

            Vector3 groundOrigin = new Vector3(
                _startPos.x + _slideDir.x * (_clampedSlideDistance * 0.5f),
                _startPos.y + GroundProbeStartOffsetY,
                _startPos.z + _slideDir.z * (_clampedSlideDistance * 0.5f));
            int groundHits = Physics.RaycastNonAlloc(
                groundOrigin,
                Vector3.down,
                GroundProbeHits,
                GroundProbeMaxDistance,
                mask,
                QueryTriggerInteraction.Ignore);
            if (groundHits > 0 && GroundProbeHits[0].point.y <= _startPos.y + 0.15f)
            {
                _groundY = GroundProbeHits[0].point.y;
                _hasGroundSnap = true;
            }
            else
            {
                _groundY = _startPos.y;
                _hasGroundSnap = false;
            }

            _fallAxisWorld = Vector3.Cross(Vector3.up, _slideDir);
            if (_fallAxisWorld.sqrMagnitude < 0.0001f)
                _fallAxisWorld = Vector3.right;
            else
                _fallAxisWorld.Normalize();

            int absId = entityId < 0 ? -entityId : entityId;
            float sign = ((absId * 73) & 1) == 0 ? 1f : -1f;
            _rollDegrees = sign * (6f + ((absId * 37) % 6));

            TriggerAnimatorDeathState(wasHeadPopped);

            _elapsed = 0f;
            _isActive = true;
            _phase = CorpseCollapsePhase.KnockbackCollapse;
        }

        private void Update()
        {
            if (!_isActive || !Application.isPlaying)
                return;

            AdvanceCollapse(Time.deltaTime);
        }

        public void AdvanceCollapse(float dt)
        {
            if (!_isActive)
                return;

            if (dt > 0f)
                _elapsed += dt;

            float u = Mathf.Clamp01(_elapsed / PhaseACollapseDuration);
            float oneMinusU = 1f - u;
            float slideT = 1f - oneMinusU * oneMinusU;
            float fallT = u * u;

            float baseY = _hasGroundSnap ? Mathf.Lerp(_startPos.y, _groundY, fallT) : _startPos.y;

            float sinkOffset = 0f;
            if (_elapsed > _effectiveLingerEndTime)
            {
                float sinkDuration = Mathf.Max(0.1f, _effectiveSinkEndTime - _effectiveLingerEndTime);
                float sinkU = Mathf.Clamp01((_elapsed - _effectiveLingerEndTime) / sinkDuration);
                float sinkT = sinkU * sinkU * (3f - 2f * sinkU);
                sinkOffset = -SinkDepthMeters * sinkT;
            }

            Vector3 horiz = _startPos + _slideDir * (_clampedSlideDistance * slideT);
            transform.position = new Vector3(horiz.x, baseY + sinkOffset, horiz.z);

            if (_usingAnimatorDeathState)
            {
                transform.rotation = _startRot;
            }
            else
            {
                Quaternion pitchRot = Quaternion.AngleAxis(ProceduralFallPitchDegrees * fallT, _fallAxisWorld);
                Quaternion rollRot = Quaternion.AngleAxis(_rollDegrees * fallT, _slideDir);
                transform.rotation = rollRot * pitchRot * _startRot;
            }

            if (_elapsed < PhaseACollapseDuration)
                _phase = CorpseCollapsePhase.KnockbackCollapse;
            else if (_elapsed < _effectiveLingerEndTime)
                _phase = CorpseCollapsePhase.GroundLinger;
            else if (_elapsed < _effectiveSinkEndTime)
                _phase = CorpseCollapsePhase.GroundSink;
            else
                CompleteRecycle();
        }

        public void ForceImmediateRecycle()
        {
            CompleteRecycle();
        }

        public void ResetStateOnly()
        {
            UnregisterActiveCorpse(this);
            RestoreAnimatorRootMotion();

            _isActive = false;
            _phase = CorpseCollapsePhase.Inactive;
            _elapsed = 0f;
            _targetSlideDistance = 0f;
            _clampedSlideDistance = 0f;
            _wasWallClamped = false;
            _usingAnimatorDeathState = false;
            _groundY = 0f;
            _hasGroundSnap = false;
            _detectedClipDuration = 0f;
            _effectiveLingerEndTime = PhaseBLingerEndTime;
            _effectiveSinkEndTime = PhaseCSinkEndTime;
            _agent = null;
            _poolManager = null;
        }

        private void OnDestroy()
        {
            UnregisterActiveCorpse(this);
        }

        private void TriggerAnimatorDeathState(bool wasHeadPopped)
        {
            _usingAnimatorDeathState = false;
            _modifiedAnimatorRootMotion = false;
            _detectedClipDuration = 0f;
            _effectiveLingerEndTime = PhaseBLingerEndTime;
            _effectiveSinkEndTime = PhaseCSinkEndTime;

            if (_cachedAnimator == null || _cachedAnimator.runtimeAnimatorController == null)
                return;

            if (!_cachedAnimator.enabled)
                _cachedAnimator.enabled = true;
            if (!gameObject.activeInHierarchy)
                return;

            _cachedAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            bool preferFlying = wasHeadPopped || _targetSlideDistance >= 0.90f;
            int first = preferFlying ? FlyingBackDeathHash : DeathHash;
            int second = preferFlying ? DeathHash : DieHash;
            int third = preferFlying ? DieHash : FlyingBackDeathHash;

            int chosenHash = 0;
            if (_cachedAnimator.HasState(0, first))
                chosenHash = first;
            else if (_cachedAnimator.HasState(0, second))
                chosenHash = second;
            else if (_cachedAnimator.HasState(0, third))
                chosenHash = third;

            if (chosenHash == 0)
                return;

            _savedApplyRootMotion = _cachedAnimator.applyRootMotion;
            _modifiedAnimatorRootMotion = true;
            _cachedAnimator.applyRootMotion = false;
            _cachedAnimator.speed = DeathAnimPlaybackSpeed;
            if (_cachedAnimator.layerCount > 1)
                _cachedAnimator.SetLayerWeight(1, 0f);
            _cachedAnimator.Play(chosenHash, 0, 0f);
            _cachedAnimator.Update(0f);

            AnimatorStateInfo info = _cachedAnimator.GetCurrentAnimatorStateInfo(0);
            float rawClipLen = info.length > 0.1f && info.length < 10f ? info.length : 1.6f;
            _detectedClipDuration = rawClipLen / DeathAnimPlaybackSpeed;
            _effectiveLingerEndTime = Mathf.Max(PhaseBLingerEndTime, _detectedClipDuration + PostClipLingerBufferSeconds);
            _effectiveSinkEndTime = _effectiveLingerEndTime + (PhaseCSinkEndTime - PhaseBLingerEndTime);
            _usingAnimatorDeathState = true;
        }

        private void RestoreAnimatorRootMotion()
        {
            if (_modifiedAnimatorRootMotion && _cachedAnimator != null)
            {
                _cachedAnimator.applyRootMotion = _savedApplyRootMotion;
                _cachedAnimator.speed = 1f;
            }
            _modifiedAnimatorRootMotion = false;
        }

        private void CompleteRecycle()
        {
            UnregisterActiveCorpse(this);
            RestoreAnimatorRootMotion();

            CoopZombieAgent agent = _agent;
            CoopZombiePoolManager pool = _poolManager;

            _isActive = false;
            _phase = CorpseCollapsePhase.Recycled;
            _elapsed = 0f;
            _agent = null;
            _poolManager = null;

            if (pool != null && agent != null && pool.ReturnZombieAgentToPool(agent))
                return;

            if (agent != null)
                agent.ResetForPool();

            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
        }

        private static void CompactNullEntries()
        {
            int writeIdx = 0;
            for (int i = 0; i < _activeCorpseCount; i++)
            {
                CoopZombieDeathCollapseDriver entry = ActiveCorpses[i];
                if (entry != null)
                    ActiveCorpses[writeIdx++] = entry;
            }

            for (int i = writeIdx; i < _activeCorpseCount; i++)
                ActiveCorpses[i] = null;

            _activeCorpseCount = writeIdx;
        }

        private static void RegisterActiveCorpse(CoopZombieDeathCollapseDriver driver)
        {
            if (driver == null)
                return;

            CompactNullEntries();

            for (int i = 0; i < _activeCorpseCount; i++)
            {
                if (ReferenceEquals(ActiveCorpses[i], driver))
                    return;
            }

            while (_activeCorpseCount >= MaxLingeringCorpses)
            {
                CoopZombieDeathCollapseDriver oldest = ActiveCorpses[0];
                for (int i = 1; i < _activeCorpseCount; i++)
                    ActiveCorpses[i - 1] = ActiveCorpses[i];
                _activeCorpseCount--;
                ActiveCorpses[_activeCorpseCount] = null;

                if (oldest != null)
                    oldest.ForceImmediateRecycle();
            }

            ActiveCorpses[_activeCorpseCount++] = driver;
        }

        private static void UnregisterActiveCorpse(CoopZombieDeathCollapseDriver driver)
        {
            if (driver == null)
                return;

            for (int i = 0; i < _activeCorpseCount; i++)
            {
                if (ReferenceEquals(ActiveCorpses[i], driver))
                {
                    for (int j = i + 1; j < _activeCorpseCount; j++)
                        ActiveCorpses[j - 1] = ActiveCorpses[j];
                    _activeCorpseCount--;
                    ActiveCorpses[_activeCorpseCount] = null;
                    break;
                }
            }
        }
    }
}
