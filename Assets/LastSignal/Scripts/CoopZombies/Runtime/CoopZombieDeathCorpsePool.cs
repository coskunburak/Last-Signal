using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LastSignal.CoopZombies.Runtime
{
    public enum PooledCorpsePhase : byte
    {
        Inactive = 0,
        MicroHitStop = 1,
        KnockbackCollapse = 2,
        GroundHold = 3,
        GroundSink = 4
    }

    /// <summary>
    /// S032C WP-04: Pre-allocated 12-corpse FIFO ring-buffer pool replacing instant Destroy(gameObject).
    /// Handles directional knockback slide with RaycastNonAlloc wall-stop (0.35 m skin buffer),
    /// 25 ms local zombie Animator micro hit-stop on lethal shotgun/melee kills, Animator pause at 0.85 s,
    /// 1.50 s ground hold, 0.45 s / 0.65 m ground sink, and clean ResetVisualState() on recycle.
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombieDeathCorpsePool : MonoBehaviour
    {
        public const int MaxCorpsePoolCap = 12;
        public const float KnockbackSlideDurationSeconds = 0.28f;
        public const float CloseShotgunKnockbackMeters = 1.80f;
        public const float FarShotgunKnockbackMeters = 1.20f;
        public const float CloseShotgunRangeMeters = 6.0f;
        public const float RifleKnockbackMeters = 0.40f;
        public const float MeleeKnockbackMeters = 1.25f;
        public const float WallSkinBufferMeters = 0.35f;
        public const float WallProbeHeightMeters = 0.90f;
        public const float GroundProbeStartOffsetY = 0.65f;
        public const float GroundProbeMaxDistance = 2.20f;
        public const float AnimatorPauseAfterCollapseSeconds = 0.85f;
        public const float CorpseHoldDurationSeconds = 1.50f;
        public const float CorpseSinkDistanceMeters = 0.65f;
        public const float CorpseSinkDurationSeconds = 0.45f;
        public const float TotalCorpseLifetimeSeconds =
            AnimatorPauseAfterCollapseSeconds + CorpseHoldDurationSeconds + CorpseSinkDurationSeconds;
        public const float ProceduralFallPitchDegrees = 82f;
        public const float DeathAnimPlaybackSpeed = 1.15f;
        public const float MicroHitStopSeconds = 0.025f;

        private static readonly int ZombieDeathHash = Animator.StringToHash("Zombie Death");
        private static readonly int ZombieDyingHash = Animator.StringToHash("Zombie Dying");
        private static readonly int FlyingBackDeathHash = Animator.StringToHash("FlyingBackDeath");
        private static readonly int DeathHash = Animator.StringToHash("Death");
        private static readonly int DieHash = Animator.StringToHash("Die");

        public static CoopZombieDeathCorpsePool Instance { get; private set; }

        private sealed class CorpseSlot
        {
            public bool Active;
            public bool IsRagdollDriven;
            public PooledCorpsePhase Phase;
            public CoopZombieAgent Agent;
            public CoopRegionalRagdollController RagdollController;
            public CoopZombiePoolManager PoolManager;
            public CoopZombieHitReactionPresenter Presenter;
            public Animator Animator;
            public bool HasAnimator;
            public bool UsingAnimatorDeathState;
            public bool SavedApplyRootMotion;
            public bool ModifiedRootMotion;
            public bool AnimatorPaused;

            public Vector3 StartPos;
            public Quaternion StartRot;
            public Vector3 SlideDir;
            public Vector3 FallAxisWorld;
            public float RollDegrees;
            public float TargetSlideDistance;
            public float ClampedSlideDistance;
            public bool WasWallClamped;
            public float GroundY;
            public bool HasGroundSnap;
            public float LastSinkOffset;

            public float HitStopRemaining;
            public float Elapsed;
            public float AnimatorPauseTime;
            public float TotalLifetime;
        }

        private readonly CorpseSlot[] _slots = new CorpseSlot[MaxCorpsePoolCap];
        private readonly int[] _fifoOrder = new int[MaxCorpsePoolCap];
        private readonly RaycastHit[] _wallProbeHits = new RaycastHit[4];
        private readonly RaycastHit[] _groundProbeHits = new RaycastHit[4];

        private int _activeCount;
        private int _cachedEnvironmentMask;
        private int _environmentLayerMaskOverride;
        private int _lastManualStepFrame = -1;
        private bool _isSubscribed;

        public int ActiveCorpseCount => _activeCount;
        public int EvictionCount { get; private set; }
        public int RecycledCount { get; private set; }
        public float LastClampedSlideDistanceMeters { get; private set; }
        public bool LastWasWallClamped { get; private set; }
        public bool LastAnimatorPaused { get; private set; }

        public int EnvironmentLayerMaskOverride
        {
            get => _environmentLayerMaskOverride;
            set => _environmentLayerMaskOverride = value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
        }

        public static CoopZombieDeathCorpsePool EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            var go = new GameObject("CoopZombieDeathCorpsePool");
            Instance = go.AddComponent<CoopZombieDeathCorpsePool>();
            return Instance;
        }

        public static float ComputeKnockbackMeters(
            string weaponId,
            bool isMelee,
            float distanceToAttackerMeters,
            ZombieArchetype archetype)
        {
            float baseDist;
            if (isMelee || string.Equals(weaponId, BalanceCatalog.QuickMeleeWeaponId, StringComparison.Ordinal))
            {
                baseDist = MeleeKnockbackMeters;
            }
            else if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
            {
                bool isClose = float.IsNaN(distanceToAttackerMeters) ||
                               float.IsInfinity(distanceToAttackerMeters) ||
                               distanceToAttackerMeters <= CloseShotgunRangeMeters;
                baseDist = isClose ? CloseShotgunKnockbackMeters : FarShotgunKnockbackMeters;
            }
            else if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
            {
                baseDist = 0.85f;
            }
            else if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal) ||
                     string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.Ordinal))
            {
                baseDist = 0.65f;
            }
            else
            {
                baseDist = RifleKnockbackMeters;
            }

            float massScale = 1.0f;
            if (archetype == ZombieArchetype.ArmoredRiot)
                massScale = 0.55f;
            else if (archetype == ZombieArchetype.SignalHusk)
                massScale = 0.35f;

            return baseDist * massScale;
        }

        private void Awake()
        {
            Instance = this;
            EnsureSlotsAllocated();
            SubscribeSceneUnload();
        }

        private void OnEnable()
        {
            if (Instance == null)
                Instance = this;
            EnsureSlotsAllocated();
            SubscribeSceneUnload();
        }

        private void OnDisable()
        {
            UnsubscribeSceneUnload();
            ClearAll();
            if (Instance == this)
                Instance = null;
        }

        private void OnDestroy()
        {
            UnsubscribeSceneUnload();
            ClearAll();
            if (Instance == this)
                Instance = null;
        }

        public void SpawnPooledDeath(
            CoopZombieAgent agent,
            CoopZombiePoolManager poolManager,
            CoopZombieHitReactionPresenter presenter,
            Vector3 hitDirectionWorld,
            string weaponId,
            bool isMelee,
            float distanceToAttackerMeters,
            ZombieArchetype archetype,
            bool wasHeadPopped,
            int entityId)
        {
            if (agent == null)
                return;

            EnsureSlotsAllocated();

            if (presenter != null)
            {
                presenter.DisableAllColliders();
                presenter.ClearMicroHitStopForCorpseHandoff();
            }

            if (agent.TryGetComponent<NavMeshAgent>(out NavMeshAgent nav) && nav.enabled)
                nav.enabled = false;

            // Avoid duplicate tracking for the same agent
            ReleaseAgentIfTracked(agent);

            // Enforce hard 12-corpse FIFO cap
            while (_activeCount >= MaxCorpsePoolCap)
            {
                int oldestSlotIdx = _fifoOrder[0];
                EvictionCount++;
                RecycleSlotAtFifoIndex(0);
            }

            int freeIdx = FindFreeSlotIndex();
            if (freeIdx < 0)
                return;

            CorpseSlot slot = _slots[freeIdx];
            slot.Active = true;
            slot.Agent = agent;
            slot.PoolManager = poolManager;
            slot.Presenter = presenter;
            slot.Animator = presenter != null && presenter.CachedAnimator != null
                ? presenter.CachedAnimator
                : agent.GetComponentInChildren<Animator>(true);
            slot.HasAnimator = slot.Animator != null;
            slot.AnimatorPaused = false;
            slot.UsingAnimatorDeathState = false;
            slot.ModifiedRootMotion = false;
            slot.Elapsed = 0f;
            slot.AnimatorPauseTime = AnimatorPauseAfterCollapseSeconds;
            slot.TotalLifetime = TotalCorpseLifetimeSeconds;

            Vector3 slideDir = new Vector3(hitDirectionWorld.x, 0f, hitDirectionWorld.z);
            if (slideDir.sqrMagnitude < 0.0001f)
            {
                Vector3 back = -agent.transform.forward;
                slideDir = new Vector3(back.x, 0f, back.z);
            }

            if (slideDir.sqrMagnitude < 0.0001f)
                slideDir = Vector3.back;
            else
                slideDir.Normalize();

            slot.TargetSlideDistance = ComputeKnockbackMeters(weaponId, isMelee, distanceToAttackerMeters, archetype);

            int mask = _environmentLayerMaskOverride != 0
                ? _environmentLayerMaskOverride
                : GetDefaultEnvironmentLayerMask();

            Vector3 probeOrigin = agent.transform.position + Vector3.up * WallProbeHeightMeters;
            int wallHits = Physics.RaycastNonAlloc(
                probeOrigin,
                slideDir,
                _wallProbeHits,
                slot.TargetSlideDistance + WallSkinBufferMeters,
                mask,
                QueryTriggerInteraction.Ignore);

            if (TryFindClosestEnvironmentHit(wallHits, _wallProbeHits, out RaycastHit wallHit))
            {
                slot.ClampedSlideDistance = Mathf.Max(0f, wallHit.distance - WallSkinBufferMeters);
                slot.WasWallClamped = true;
            }
            else
            {
                slot.ClampedSlideDistance = slot.TargetSlideDistance;
                slot.WasWallClamped = false;
            }

            LastClampedSlideDistanceMeters = slot.ClampedSlideDistance;
            LastWasWallClamped = slot.WasWallClamped;

            slot.StartPos = agent.transform.position;
            slot.StartRot = agent.transform.rotation;
            slot.SlideDir = slideDir;

            Vector3 groundOrigin = new Vector3(
                slot.StartPos.x + slideDir.x * (slot.ClampedSlideDistance * 0.5f),
                slot.StartPos.y + GroundProbeStartOffsetY,
                slot.StartPos.z + slideDir.z * (slot.ClampedSlideDistance * 0.5f));
            int groundHits = Physics.RaycastNonAlloc(
                groundOrigin,
                Vector3.down,
                _groundProbeHits,
                GroundProbeMaxDistance,
                mask,
                QueryTriggerInteraction.Ignore);

            if (TryFindClosestEnvironmentHit(groundHits, _groundProbeHits, out RaycastHit groundHit) &&
                groundHit.point.y <= slot.StartPos.y + 0.15f)
            {
                slot.GroundY = groundHit.point.y;
                slot.HasGroundSnap = true;
            }
            else
            {
                slot.GroundY = slot.StartPos.y;
                slot.HasGroundSnap = false;
            }

            Vector3 fallAxis = Vector3.Cross(Vector3.up, slideDir);
            slot.FallAxisWorld = fallAxis.sqrMagnitude > 0.0001f ? fallAxis.normalized : Vector3.right;

            int absId = entityId < 0 ? -entityId : entityId;
            float sign = ((absId * 73) & 1) == 0 ? 1f : -1f;
            slot.RollDegrees = sign * (6f + ((absId * 37) % 6));

            bool isHeavyKill = isMelee || string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal);
            slot.HitStopRemaining = isHeavyKill ? MicroHitStopSeconds : 0f;

            TriggerAnimatorDeathState(slot, wasHeadPopped);

            if (isHeavyKill && slot.HasAnimator)
                slot.Animator.speed = 0f;

            slot.Phase = isHeavyKill ? PooledCorpsePhase.MicroHitStop : PooledCorpsePhase.KnockbackCollapse;
            _fifoOrder[_activeCount++] = freeIdx;
        }

        public void TrackActiveRagdollCorpse(
            CoopZombieAgent agent,
            CoopRegionalRagdollController ragdollController,
            CoopZombiePoolManager poolManager,
            CoopZombieHitReactionPresenter presenter,
            float holdDurationSeconds = 5.5f,
            float sinkDurationSeconds = 1.6f)
        {
            if (agent == null || ragdollController == null)
                return;

            EnsureSlotsAllocated();
            ReleaseAgentIfTracked(agent);

            if (_activeCount >= MaxCorpsePoolCap)
            {
                EvictionCount++;
                RecycleSlotAtFifoIndex(0);
            }

            int freeIdx = FindFreeSlotIndex();
            if (freeIdx < 0)
                return;

            CorpseSlot slot = _slots[freeIdx];
            ClearSlotFields(slot);

            float safeHold = float.IsNaN(holdDurationSeconds) || float.IsInfinity(holdDurationSeconds) || holdDurationSeconds < 0.5f
                ? 5.5f
                : holdDurationSeconds;
            float safeSink = float.IsNaN(sinkDurationSeconds) || float.IsInfinity(sinkDurationSeconds) || sinkDurationSeconds < 0.2f
                ? 1.6f
                : sinkDurationSeconds;

            slot.Active = true;
            slot.IsRagdollDriven = true;
            slot.Agent = agent;
            slot.RagdollController = ragdollController;
            slot.PoolManager = poolManager;
            slot.Presenter = presenter;
            slot.StartPos = agent.transform.position;
            slot.StartRot = agent.transform.rotation;
            slot.GroundY = agent.transform.position.y;
            slot.LastSinkOffset = 0f;
            slot.AnimatorPauseTime = safeHold;
            slot.TotalLifetime = safeHold + safeSink;
            slot.Phase = PooledCorpsePhase.KnockbackCollapse;
            _fifoOrder[_activeCount++] = freeIdx;
        }

        public int ApplyBlastToActiveRagdolls(Vector3 blastCenter, float blastRadiusMeters, float maxLaunchSpeedMps)
        {
            int blasted = 0;
            for (int i = 0; i < _activeCount; i++)
            {
                CorpseSlot slot = _slots[_fifoOrder[i]];
                if (slot == null || !slot.Active || !slot.IsRagdollDriven || slot.RagdollController == null)
                    continue;

                if (slot.RagdollController.ApplyBlastImpulseToActiveRagdoll(blastCenter, blastRadiusMeters, maxLaunchSpeedMps))
                {
                    slot.Elapsed = 0f;
                    slot.LastSinkOffset = 0f;
                    slot.Phase = PooledCorpsePhase.KnockbackCollapse;
                    blasted++;
                }
            }
            return blasted;
        }

        public bool TryGetAgentPhase(CoopZombieAgent agent, out PooledCorpsePhase phase, out bool animatorPaused)
        {
            for (int i = 0; i < _activeCount; i++)
            {
                CorpseSlot slot = _slots[_fifoOrder[i]];
                if (slot != null && slot.Active && ReferenceEquals(slot.Agent, agent))
                {
                    phase = slot.Phase;
                    animatorPaused = slot.AnimatorPaused;
                    return true;
                }
            }

            phase = PooledCorpsePhase.Inactive;
            animatorPaused = false;
            return false;
        }

        public void ReleaseAgentIfTracked(CoopZombieAgent agent)
        {
            if (agent == null)
                return;

            for (int i = 0; i < _activeCount; i++)
            {
                CorpseSlot slot = _slots[_fifoOrder[i]];
                if (slot != null && slot.Active && ReferenceEquals(slot.Agent, agent))
                {
                    RestoreSlotAnimator(slot);
                    slot.RagdollController?.ResetForPool();
                    ClearSlotFields(slot);
                    RemoveFifoEntryAt(i);
                    return;
                }
            }
        }

        public void ClearAll()
        {
            for (int i = _activeCount - 1; i >= 0; i--)
            {
                CorpseSlot slot = _slots[_fifoOrder[i]];
                if (slot != null && slot.Active)
                {
                    RestoreSlotAnimator(slot);
                    slot.RagdollController?.ResetForPool();
                    slot.Presenter?.ResetVisualState();
                    ClearSlotFields(slot);
                }
                _fifoOrder[i] = 0;
            }
            _activeCount = 0;
        }

        private void Update()
        {
            if (!Application.isPlaying || _lastManualStepFrame == Time.frameCount || _activeCount == 0)
                return;

            StepAllInternal(Time.deltaTime);
        }

        /// <summary>
        /// Deterministic simulation step for PlayMode tests.
        /// </summary>
        public void StepAll(float dt)
        {
            _lastManualStepFrame = Time.frameCount;
            StepAllInternal(dt);
        }

        private void StepAllInternal(float dt)
        {
            if (_activeCount == 0 || dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt))
                return;

            int i = 0;
            while (i < _activeCount)
            {
                int slotIdx = _fifoOrder[i];
                CorpseSlot slot = _slots[slotIdx];
                if (slot == null || !slot.Active || slot.Agent == null)
                {
                    RemoveFifoEntryAt(i);
                    continue;
                }

                float remainingDt = dt;
                if (slot.IsRagdollDriven)
                {
                    slot.Elapsed += remainingDt;
                    float sinkStart = slot.AnimatorPauseTime;
                    if (slot.Elapsed < sinkStart)
                    {
                        bool stillFalling = slot.RagdollController != null &&
                                            slot.RagdollController.IsRagdollActive &&
                                            !slot.RagdollController.IsAutoSlept;
                        slot.Phase = stillFalling ? PooledCorpsePhase.KnockbackCollapse : PooledCorpsePhase.GroundHold;
                        i++;
                    }
                    else if (slot.Elapsed < slot.TotalLifetime)
                    {
                        slot.RagdollController?.FreezeForSink();
                        float sinkDuration = Mathf.Max(0.05f, slot.TotalLifetime - sinkStart);
                        float sinkU = Mathf.Clamp01((slot.Elapsed - sinkStart) / sinkDuration);
                        float sinkSmooth = sinkU * sinkU * (3.0f - 2.0f * sinkU);
                        float targetOffset = -CorpseSinkDistanceMeters * sinkSmooth;
                        float deltaY = targetOffset - slot.LastSinkOffset;
                        slot.LastSinkOffset = targetOffset;
                        if (Mathf.Abs(deltaY) > 0.00001f)
                            slot.Agent.transform.position += new Vector3(0f, deltaY, 0f);
                        slot.Phase = PooledCorpsePhase.GroundSink;
                        i++;
                    }
                    else
                    {
                        RecycleSlotAtFifoIndex(i);
                    }
                    continue;
                }

                if (slot.HitStopRemaining > 0f)
                {
                    if (remainingDt < slot.HitStopRemaining)
                    {
                        slot.HitStopRemaining -= remainingDt;
                        slot.Phase = PooledCorpsePhase.MicroHitStop;
                        i++;
                        continue;
                    }

                    remainingDt -= slot.HitStopRemaining;
                    slot.HitStopRemaining = 0f;
                    if (slot.HasAnimator && slot.Animator != null && !slot.AnimatorPaused)
                        slot.Animator.speed = slot.UsingAnimatorDeathState ? DeathAnimPlaybackSpeed : 1.0f;
                }

                slot.Elapsed += remainingDt;

                float u = Mathf.Clamp01(slot.Elapsed / KnockbackSlideDurationSeconds);
                float invU = 1.0f - u;
                float slideT = 1.0f - invU * invU;
                float fallT = u * u;

                float baseY = slot.HasGroundSnap ? Mathf.Lerp(slot.StartPos.y, slot.GroundY, fallT) : slot.StartPos.y;

                float sinkOffset = 0f;
                float sinkStartTime = slot.AnimatorPauseTime + CorpseHoldDurationSeconds;
                if (slot.Elapsed > sinkStartTime)
                {
                    float sinkU = Mathf.Clamp01((slot.Elapsed - sinkStartTime) / CorpseSinkDurationSeconds);
                    float sinkSmooth = sinkU * sinkU * (3.0f - 2.0f * sinkU);
                    sinkOffset = -CorpseSinkDistanceMeters * sinkSmooth;
                }

                Vector3 horiz = slot.StartPos + slot.SlideDir * (slot.ClampedSlideDistance * slideT);
                slot.Agent.transform.position = new Vector3(horiz.x, baseY + sinkOffset, horiz.z);

                if (slot.UsingAnimatorDeathState)
                {
                    slot.Agent.transform.rotation = slot.StartRot;
                }
                else
                {
                    Quaternion pitchRot = Quaternion.AngleAxis(ProceduralFallPitchDegrees * fallT, slot.FallAxisWorld);
                    Quaternion rollRot = Quaternion.AngleAxis(slot.RollDegrees * fallT, slot.SlideDir);
                    slot.Agent.transform.rotation = rollRot * pitchRot * slot.StartRot;
                }

                if (!slot.AnimatorPaused && slot.Elapsed >= slot.AnimatorPauseTime)
                {
                    slot.AnimatorPaused = true;
                    LastAnimatorPaused = true;
                    if (slot.HasAnimator && slot.Animator != null)
                        slot.Animator.speed = 0f;
                }

                if (slot.Elapsed < slot.AnimatorPauseTime)
                {
                    slot.Phase = PooledCorpsePhase.KnockbackCollapse;
                    i++;
                }
                else if (slot.Elapsed < sinkStartTime)
                {
                    slot.Phase = PooledCorpsePhase.GroundHold;
                    i++;
                }
                else if (slot.Elapsed < slot.TotalLifetime)
                {
                    slot.Phase = PooledCorpsePhase.GroundSink;
                    i++;
                }
                else
                {
                    RecycleSlotAtFifoIndex(i);
                }
            }
        }

        private void RecycleSlotAtFifoIndex(int fifoIdx)
        {
            if (fifoIdx < 0 || fifoIdx >= _activeCount)
                return;

            int slotIdx = _fifoOrder[fifoIdx];
            CorpseSlot slot = _slots[slotIdx];
            RemoveFifoEntryAt(fifoIdx);

            if (slot == null || !slot.Active)
                return;

            CoopZombieAgent agent = slot.Agent;
            CoopZombiePoolManager pool = slot.PoolManager;
            CoopZombieHitReactionPresenter presenter = slot.Presenter;
            CoopRegionalRagdollController ragdoll = slot.RagdollController;

            RestoreSlotAnimator(slot);
            ragdoll?.ResetForPool();
            ClearSlotFields(slot);

            presenter?.ResetVisualState();
            RecycledCount++;

            if (agent == null)
                return;

            if (pool != null && pool.ReturnZombieAgentToPool(agent))
                return;

            agent.ResetForPool();
            if (agent.gameObject.activeSelf)
                agent.gameObject.SetActive(false);
        }

        private void TriggerAnimatorDeathState(CorpseSlot slot, bool wasHeadPopped)
        {
            Animator anim = slot.Animator;
            if (anim == null || anim.runtimeAnimatorController == null)
                return;

            if (!anim.enabled)
                anim.enabled = true;
            if (!slot.Agent.gameObject.activeInHierarchy)
                return;

            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            int chosenHash = 0;
            if (wasHeadPopped && anim.HasState(0, FlyingBackDeathHash))
                chosenHash = FlyingBackDeathHash;
            else if (anim.HasState(0, ZombieDeathHash))
                chosenHash = ZombieDeathHash;
            else if (anim.HasState(0, ZombieDyingHash))
                chosenHash = ZombieDyingHash;
            else if (anim.HasState(0, DeathHash))
                chosenHash = DeathHash;
            else if (anim.HasState(0, DieHash))
                chosenHash = DieHash;
            else if (anim.HasState(0, FlyingBackDeathHash))
                chosenHash = FlyingBackDeathHash;

            if (chosenHash == 0)
                return;

            slot.SavedApplyRootMotion = anim.applyRootMotion;
            slot.ModifiedRootMotion = true;
            anim.applyRootMotion = false;
            anim.speed = DeathAnimPlaybackSpeed;
            if (anim.layerCount > 1)
                anim.SetLayerWeight(1, 0f);
            anim.Play(chosenHash, 0, 0f);
            anim.Update(0f);

            AnimatorStateInfo info = anim.GetCurrentAnimatorStateInfo(0);
            float rawClipLen = info.length > 0.1f && info.length < 10f ? info.length : 1.8f;
            slot.AnimatorPauseTime = Mathf.Clamp((rawClipLen / DeathAnimPlaybackSpeed) * 0.96f, AnimatorPauseAfterCollapseSeconds, 3.20f);
            slot.TotalLifetime = slot.AnimatorPauseTime + CorpseHoldDurationSeconds + CorpseSinkDurationSeconds;

            slot.UsingAnimatorDeathState = true;
        }

        private static void RestoreSlotAnimator(CorpseSlot slot)
        {
            if (slot.HasAnimator && slot.Animator != null)
            {
                if (slot.ModifiedRootMotion)
                    slot.Animator.applyRootMotion = slot.SavedApplyRootMotion;
                slot.Animator.speed = 1.0f;
            }
            slot.ModifiedRootMotion = false;
            slot.AnimatorPaused = false;
        }

        private static void ClearSlotFields(CorpseSlot slot)
        {
            slot.Active = false;
            slot.IsRagdollDriven = false;
            slot.Phase = PooledCorpsePhase.Inactive;
            slot.Agent = null;
            slot.RagdollController = null;
            slot.PoolManager = null;
            slot.Presenter = null;
            slot.Animator = null;
            slot.HasAnimator = false;
            slot.UsingAnimatorDeathState = false;
            slot.LastSinkOffset = 0f;
            slot.HitStopRemaining = 0f;
            slot.Elapsed = 0f;
        }

        private void EnsureSlotsAllocated()
        {
            for (int i = 0; i < MaxCorpsePoolCap; i++)
            {
                if (_slots[i] == null)
                    _slots[i] = new CorpseSlot();
            }
        }

        private int FindFreeSlotIndex()
        {
            for (int i = 0; i < MaxCorpsePoolCap; i++)
            {
                if (_slots[i] != null && !_slots[i].Active)
                    return i;
            }
            return -1;
        }

        private void RemoveFifoEntryAt(int fifoIdx)
        {
            for (int j = fifoIdx + 1; j < _activeCount; j++)
                _fifoOrder[j - 1] = _fifoOrder[j];
            _activeCount--;
            _fifoOrder[_activeCount] = 0;
        }

        private int GetDefaultEnvironmentLayerMask()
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

        private static bool TryFindClosestEnvironmentHit(int hitCount, RaycastHit[] buffer, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = buffer[i];
                Collider col = candidate.collider;
                if (col == null || col.isTrigger)
                    continue;
                if (col.TryGetComponent<CoopZombieHitbox>(out _))
                    continue;
                if (col.GetComponentInParent<CoopZombieAgent>() != null)
                    continue;

                if (candidate.distance < bestDist)
                {
                    bestDist = candidate.distance;
                    bestHit = candidate;
                    found = true;
                }
            }

            return found;
        }

        private void SubscribeSceneUnload()
        {
            if (_isSubscribed)
                return;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            _isSubscribed = true;
        }

        private void UnsubscribeSceneUnload()
        {
            if (!_isSubscribed)
                return;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            _isSubscribed = false;
        }

        private void OnSceneUnloaded(Scene scene)
        {
            ClearAll();
        }
    }
}
