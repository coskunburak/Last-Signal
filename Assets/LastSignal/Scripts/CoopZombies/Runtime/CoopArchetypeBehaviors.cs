using LastSignal.CoopZombies.Domain;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    public interface ICoopAuditoryMemoryBridge
    {
        bool HasActiveStimulus { get; }
        Vector3 StimulusPosition { get; }
        float StimulusConfidence { get; }
        bool WasReloadStimulus { get; }
        void BindAgent(CoopZombieAgent agent, ZombieArchetype archetype);
        void RecordNoiseEvent(Vector3 position, float radiusMeters, float intensity, bool isReload);
        void TickMemory(float dt);
        void ConsumeStimulus();
        void ResetMemory();
    }

    /// <summary>
    /// Zero-allocation runtime behavior coordinator for S015 archetypes:
    /// Shambler W4+ speed mix, Runner low-cover vaulting, Howler 1.2s telegraphed scream &amp; Head-Pop cancel,
    /// ArmoredRiot 60% torso mitigation &amp; ArmorShred debuff, and Stalker flanking, cyan eye glint &amp; auditory ambush.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopArchetypeBehaviors : MonoBehaviour
    {
        private static readonly ProfilerMarker ArchetypeAbilityMarker =
            new ProfilerMarker("LastSignal.AI.ArchetypeAbility");

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private const int WorldLosMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
        private const int MaxEyeRenderers = 4;

        private readonly RaycastHit[] _probeHits = new RaycastHit[8];
        private readonly RunnerVaultAbility _runnerAbility = new RunnerVaultAbility();
        private readonly HowlerScreamAbility _howlerAbility = new HowlerScreamAbility();
        private readonly ArmoredRiotArmorState _armorState = new ArmoredRiotArmorState();
        private readonly StalkerAmbushAbility _stalkerAbility = new StalkerAmbushAbility();
        private readonly Renderer[] _stalkerEyeRenderers = new Renderer[MaxEyeRenderers];

        private CoopZombieAgent _agent;
        private CoopZombieMatchController _match;
        private CoopPolygonThemeCatalog _catalog;
        private CoopPriorityAudioDirector _audioDirector;
        private ICoopAuditoryMemoryBridge _auditoryBridge;
        private MaterialPropertyBlock _propBlock;

        private Renderer _howlerThroatRenderer;
        private Renderer _armorVestRenderer;
        private Renderer _armorHelmetRenderer;
        private int _stalkerEyeCount;
        private int _legacyStalkerEyeCount;
        private readonly Renderer[] _legacyStalkerEyeRenderers = new Renderer[MaxEyeRenderers];

        private ZombieArchetype _archetype;
        private float _howlerBuffTimer;
        private float _howlerBuffMultiplier = 1.0f;
        private int _activeScreamVoiceSlot = -1;
        private Vector3 _vaultStartPos;
        private Vector3 _vaultEndPos;
        private float _vaultArcHeight = 0.65f;
        private int _enemyHitRegionLayer = 8;
        private bool _audioDirectorSearched;
        private bool _initialized;

        public RunnerVaultAbility RunnerAbility => _runnerAbility;
        public HowlerScreamAbility HowlerAbility => _howlerAbility;
        public ArmoredRiotArmorState ArmorState => _armorState;
        public StalkerAmbushAbility StalkerAbility => _stalkerAbility;
        public ICoopAuditoryMemoryBridge AuditoryBridge => _auditoryBridge;

        public IArchetypeAbility ActiveAbility
        {
            get
            {
                switch (_archetype)
                {
                    case ZombieArchetype.Runner: return _runnerAbility;
                    case ZombieArchetype.Howler: return _howlerAbility;
                    case ZombieArchetype.Stalker: return _stalkerAbility;
                    default: return null;
                }
            }
        }

        public bool HasHowlerSpeedBuff => _howlerBuffTimer > 0f;
        public float HowlerSpeedBuffMultiplier => _howlerBuffTimer > 0f ? _howlerBuffMultiplier : 1.0f;
        public float ActiveSpeedBuffMultiplier => HowlerSpeedBuffMultiplier;
        public float AmbushSpeedMultiplier =>
            _archetype == ZombieArchetype.Stalker ? _stalkerAbility.CurrentSpeedMultiplier : 1.0f;
        public bool IsArmorShredded =>
            _archetype == ZombieArchetype.ArmoredRiot && _armorState.IsArmorShredded;
        public bool IsAmbushActive =>
            _archetype == ZombieArchetype.Stalker && _stalkerAbility.IsAmbushActive;
        public bool IsVaultingCover =>
            _archetype == ZombieArchetype.Runner && _runnerAbility.IsVaulting;
        public bool IsRunnerVaultingCover =>
            _archetype == ZombieArchetype.Runner && _runnerAbility.IsVaulting;
        public bool IsTelegraphingHowler =>
            _archetype == ZombieArchetype.Howler && _howlerAbility.IsTelegraphing;
        public float FlashlightGlintIntensity =>
            _archetype == ZombieArchetype.Stalker ? _stalkerAbility.FlashlightGlintIntensity01 : 0f;

        public int HowlerScreamsCompleted { get; private set; }
        public int HowlerScreamsInterrupted { get; private set; }
        public int LastHowlerBuffedCount { get; private set; }
        public int RunnerVaultCount { get; private set; }

        private void Awake()
        {
            RefreshHitRegionLayer();
            ResolveAudioDirector();
        }

        private void OnDisable()
        {
            CancelHowlerTelegraph();
        }

        public void SetAuditoryBridge(ICoopAuditoryMemoryBridge bridge)
        {
            _auditoryBridge = bridge;
        }

        public void BindAndReset(
            CoopZombieAgent agent,
            CoopZombieMatchController match,
            CoopPolygonThemeCatalog catalog,
            ZombieArchetype archetype,
            int entityId)
        {
            _agent = agent;
            _match = match;
            _catalog = catalog;
            _archetype = archetype;

            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            if (_auditoryBridge == null)
                _auditoryBridge = GetComponent<ICoopAuditoryMemoryBridge>();
            _auditoryBridge?.BindAgent(agent, archetype);

            RefreshHitRegionLayer();
            if (_audioDirector == null)
                _audioDirectorSearched = false;
            ResolveAudioDirector();
            CacheOrCreateSignifiers();

            _runnerAbility.Reset();
            _howlerAbility.Reset();
            _armorState.Reset();
            _stalkerAbility.Reset();
            _stalkerAbility.Configure(entityId);
            _auditoryBridge?.ResetMemory();

            _howlerBuffTimer = 0f;
            _howlerBuffMultiplier = 1.0f;
            _activeScreamVoiceSlot = -1;
            HowlerScreamsCompleted = 0;
            HowlerScreamsInterrupted = 0;
            LastHowlerBuffedCount = 0;
            RunnerVaultCount = 0;
            _initialized = true;

            if (_howlerThroatRenderer != null)
                _howlerThroatRenderer.enabled = archetype == ZombieArchetype.Howler;
            if (_armorVestRenderer != null)
                _armorVestRenderer.enabled = archetype == ZombieArchetype.ArmoredRiot;
            if (_armorHelmetRenderer != null)
                _armorHelmetRenderer.enabled = archetype == ZombieArchetype.ArmoredRiot;

            UpdateVisualSignifiers();
        }

        public void OnOwnerDied()
        {
            StopActiveScreamAudio();
            if (_howlerAbility.IsTelegraphing)
                _howlerAbility.Reset();

            if (_howlerThroatRenderer != null)
            {
                if (_propBlock == null)
                    _propBlock = new MaterialPropertyBlock();
                _howlerThroatRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(EmissionColorId, Color.black);
                _howlerThroatRenderer.SetPropertyBlock(_propBlock);
                _howlerThroatRenderer.enabled = false;
            }

            for (int i = 0; i < _legacyStalkerEyeCount; i++)
            {
                if (_legacyStalkerEyeRenderers[i] != null)
                    _legacyStalkerEyeRenderers[i].enabled = false;
            }
        }

        public void CancelHowlerTelegraph()
        {
            StopActiveScreamAudio();
            if (_archetype != ZombieArchetype.Howler)
                return;

            if (_howlerAbility.IsTelegraphing)
                _howlerAbility.Reset();

            if (_agent != null && !_agent.IsDead)
                _agent.SetSpecialTelegraphState(false, transform.position + transform.forward);

            UpdateHowlerThroatVisual(0f);
        }

        public void ResetForDespawn()
        {
            StopActiveScreamAudio();
            _runnerAbility.Reset();
            _howlerAbility.Reset();
            _armorState.Reset();
            _stalkerAbility.Reset();
            _auditoryBridge?.ResetMemory();
            _howlerBuffTimer = 0f;
            _howlerBuffMultiplier = 1.0f;
            UpdateVisualSignifiers();
        }

        public void ApplyHowlerSpeedBuff(float multiplier, float durationSeconds)
        {
            if (_agent != null && _agent.IsDead)
                return;

            float safeMult = float.IsNaN(multiplier) || float.IsInfinity(multiplier) || multiplier <= 1f
                ? BalanceCatalog.HowlerScreamSpeedBuffMultiplier
                : multiplier;
            float safeDur = float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds) || durationSeconds <= 0f
                ? BalanceCatalog.HowlerScreamBuffDurationSeconds
                : durationSeconds;

            _howlerBuffMultiplier = Mathf.Max(_howlerBuffMultiplier, safeMult);
            _howlerBuffTimer = Mathf.Max(_howlerBuffTimer, safeDur);
        }

        public bool IsArmoredTorsoMitigated(HitZoneKind zone, AmmoModType ammoMod)
        {
            if (_archetype != ZombieArchetype.ArmoredRiot)
                return false;
            return _armorState.IsTorsoHitMitigated(zone, ammoMod);
        }

        public void NotifyArmorShredApplied()
        {
            if (_archetype != ZombieArchetype.ArmoredRiot)
                return;

            _armorState.ApplyArmorShred(BalanceCatalog.ArmoredRiotArmorShredDurationSeconds);
            UpdateArmorSignifierVisual();
        }

        public void NotifyPermanentArmorShatter()
        {
            if (_archetype != ZombieArchetype.ArmoredRiot)
                return;

            _armorState.ApplyPermanentArmorShatter();
            if (_armorVestRenderer != null)
                _armorVestRenderer.enabled = false;
            UpdateArmorSignifierVisual();
        }

        public void NotifyPlayerAuditoryEvent(Vector3 position, float radiusMeters, float intensity, bool isReload)
        {
            if (_archetype != ZombieArchetype.Stalker || _agent == null || _agent.IsDead || _agent.IsCrawler)
                return;

            float distSq = (position - transform.position).sqrMagnitude;
            if (distSq > radiusMeters * radiusMeters)
                return;

            _auditoryBridge?.RecordNoiseEvent(position, radiusMeters, intensity, isReload);
            _stalkerAbility.NotifyAuditoryStimulus(new Vec3(position.x, position.y, position.z), isReload);
        }

        public void OnHeadshotInterrupt()
        {
            switch (_archetype)
            {
                case ZombieArchetype.Runner:
                    if (_runnerAbility.IsVaulting)
                    {
                        _runnerAbility.OnHeadshotInterrupt();
                        _agent?.SetVaultCoverState(false);
                    }
                    break;

                case ZombieArchetype.Howler:
                    bool wasTelegraphing = _howlerAbility.IsTelegraphing;
                    _howlerAbility.OnHeadshotInterrupt();
                    if (wasTelegraphing || _howlerAbility.WasInterruptedThisTick)
                    {
                        HowlerScreamsInterrupted++;
                        StopActiveScreamAudio();
                        PlayHurtCutoffCue();
                        _agent?.SetSpecialTelegraphState(false, transform.position + transform.forward);
                        UpdateHowlerThroatVisual(0f);
                    }
                    break;

                case ZombieArchetype.Stalker:
                    _stalkerAbility.OnHeadshotInterrupt();
                    break;
            }
        }

        public bool TickTimeSliced(
            in ZombieContext ctx,
            float sliceDt,
            Transform targetPlayer,
            bool hasValidTarget,
            ref Vector3 steeringDestination,
            out bool holdsMovement)
        {
            holdsMovement = false;
            if (!_initialized || _agent == null || _agent.IsDead)
                return false;

            using (ArchetypeAbilityMarker.Auto())
            {
                if (_howlerBuffTimer > 0f)
                {
                    _howlerBuffTimer = Mathf.Max(0f, _howlerBuffTimer - sliceDt);
                    if (_howlerBuffTimer <= 0f)
                        _howlerBuffMultiplier = 1.0f;
                }

                switch (_archetype)
                {
                    case ZombieArchetype.Runner:
                        return TickRunnerOnSlice(in ctx, targetPlayer, hasValidTarget, out holdsMovement);

                    case ZombieArchetype.Howler:
                        return TickHowlerOnSlice(in ctx, targetPlayer, hasValidTarget, out holdsMovement);

                    case ZombieArchetype.ArmoredRiot:
                        _armorState.Tick(sliceDt);
                        UpdateArmorSignifierVisual();
                        return false;

                    case ZombieArchetype.Stalker:
                        TickStalkerOnSlice(in ctx, sliceDt, targetPlayer, hasValidTarget, ref steeringDestination);
                        return false;

                    default:
                        return false;
                }
            }
        }

        public void TickFrameUpdate(float dt)
        {
            if (!_initialized || _agent == null || _agent.IsDead || dt <= 0f)
                return;

            switch (_archetype)
            {
                case ZombieArchetype.Runner:
                    if (_runnerAbility.IsVaulting)
                    {
                        _runnerAbility.ExecuteAbility(dt);
                        float t = _runnerAbility.IsVaulting ? _runnerAbility.VaultProgress01 : 1f;
                        Vector3 pos = Vector3.Lerp(_vaultStartPos, _vaultEndPos, t);
                        pos.y += _vaultArcHeight * Mathf.Sin(t * Mathf.PI);
                        transform.position = pos;

                        if (_runnerAbility.JustCompletedVaultThisTick || !_runnerAbility.IsVaulting)
                        {
                            transform.position = _vaultEndPos;
                            _agent.SetVaultCoverState(false);
                        }
                    }
                    else
                    {
                        _runnerAbility.ExecuteAbility(dt);
                    }
                    break;

                case ZombieArchetype.Howler:
                    if (_howlerAbility.IsTelegraphing)
                    {
                        _howlerAbility.ExecuteAbility(dt);
                        UpdateHowlerThroatVisual(1f + _howlerAbility.TelegraphProgress01 * 2.5f);
                        if (_howlerAbility.JustCompletedScreamThisTick)
                            CompleteHowlerScream();
                    }
                    else
                    {
                        _howlerAbility.ExecuteAbility(dt);
                        UpdateHowlerThroatVisual(0f);
                    }
                    break;

                case ZombieArchetype.Stalker:
                    _stalkerAbility.ExecuteAbility(dt);
                    _auditoryBridge?.TickMemory(dt);
                    UpdateStalkerEyeGlint();
                    break;
            }
        }

        private bool TickRunnerOnSlice(in ZombieContext ctx, Transform targetPlayer, bool hasValidTarget, out bool holdsMovement)
        {
            holdsMovement = false;
            if (_runnerAbility.IsVaulting)
            {
                holdsMovement = true;
                return true;
            }

            if (!hasValidTarget || targetPlayer == null || ctx.IsCrawler || ctx.IsStaggered || !ctx.HasEnteredInterior)
                return false;

            if (_runnerAbility.CooldownRemainingSeconds > 0f)
                return false;

            if (TryDetectVaultableLowCover(targetPlayer.position, out Vector3 landingPos, out float obstacleTopY))
            {
                var vaultCtx = new ZombieContext(
                    ctx.EntityId,
                    ctx.Archetype,
                    ctx.SelfPosition,
                    ctx.TargetPosition,
                    ctx.DistanceToTarget,
                    ctx.HasLineOfSight,
                    ctx.IsAlive,
                    ctx.IsCrawler,
                    ctx.IsStaggered,
                    ctx.HasEnteredInterior,
                    obstacleAheadVaultable: true,
                    currentWave: ctx.CurrentWave,
                    isBlackoutWave: ctx.IsBlackoutWave);

                if (_runnerAbility.CanTrigger(in vaultCtx) && _runnerAbility.BeginVault())
                {
                    _vaultStartPos = transform.position;
                    _vaultEndPos = landingPos;
                    _vaultArcHeight = Mathf.Clamp((obstacleTopY - transform.position.y) + 0.35f, 0.45f, 1.85f);
                    RunnerVaultCount++;
                    _agent.SetVaultCoverState(true);
                    holdsMovement = true;
                    return true;
                }
            }

            return false;
        }

        private bool TryDetectVaultableLowCover(Vector3 targetPos, out Vector3 landingPos, out float obstacleTopY)
        {
            landingPos = transform.position;
            obstacleTopY = transform.position.y;

            Vector3 forward = targetPos - transform.position;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
                return false;
            forward.Normalize();

            Vector3 lowOrigin = transform.position + Vector3.up * 0.55f;
            if (!FindSolidObstacleAhead(lowOrigin, forward, 1.35f, out RaycastHit lowHit))
                return false;

            // High clearance check: if there is still solid wall at 1.70m, it is a full wall, NOT vaultable low cover.
            Vector3 highOrigin = transform.position + Vector3.up * (BalanceCatalog.RunnerVaultMaxHeightMeters + 0.10f);
            if (FindSolidObstacleAhead(highOrigin, forward, 1.55f, out _))
                return false;

            // Measure top height of obstacle
            Vector3 topProbeStart = lowHit.point + forward * 0.25f + Vector3.up * (BalanceCatalog.RunnerVaultMaxHeightMeters + 0.35f);
            float topY = transform.position.y + 0.8f;
            int topHits = Physics.RaycastNonAlloc(topProbeStart, Vector3.down, _probeHits, BalanceCatalog.RunnerVaultMaxHeightMeters + 0.5f, WorldLosMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < topHits; i++)
            {
                if (IsValidStaticCover(_probeHits[i].collider))
                {
                    topY = _probeHits[i].point.y;
                    break;
                }
            }

            float height = topY - transform.position.y;
            if (!RunnerVaultAbility.CanVaultObstacleHeight(height))
                return false;

            // Find clear landing spot past obstacle
            Vector3 landProbeStart = lowHit.point + forward * 1.45f + Vector3.up * 2.0f;
            int landHits = Physics.RaycastNonAlloc(landProbeStart, Vector3.down, _probeHits, 3.2f, WorldLosMask, QueryTriggerInteraction.Ignore);
            bool foundFloor = false;
            float floorY = transform.position.y;
            for (int i = 0; i < landHits; i++)
            {
                if (IsValidStaticCover(_probeHits[i].collider))
                {
                    floorY = _probeHits[i].point.y;
                    foundFloor = true;
                    break;
                }
            }

            if (!foundFloor)
                return false;

            obstacleTopY = topY;
            landingPos = new Vector3(landProbeStart.x, floorY, landProbeStart.z);
            return true;
        }

        private bool FindSolidObstacleAhead(Vector3 origin, Vector3 direction, float maxDist, out RaycastHit firstHit)
        {
            firstHit = default;
            int count = Physics.RaycastNonAlloc(origin, direction, _probeHits, maxDist, WorldLosMask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _probeHits[i];
                if (!IsValidStaticCover(hit.collider))
                    continue;

                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    firstHit = hit;
                    found = true;
                }
            }

            return found;
        }

        private bool IsValidStaticCover(Collider col)
        {
            if (col == null || col.isTrigger)
                return false;
            int layer = col.gameObject.layer;
            if (layer == 2 || layer == _enemyHitRegionLayer || layer == CoopWeaponViewModelRig.ViewModelLayer)
                return false;
            Transform root = col.transform.root;
            if (root == transform.root)
                return false;
            if (_match != null && _match.LocalPlayer != null && root == _match.LocalPlayer.transform.root)
                return false;
            if (col.GetComponent<CoopZombieHitbox>() != null || col.GetComponentInParent<CoopZombieAgent>() != null)
                return false;
            return true;
        }

        private bool TickHowlerOnSlice(in ZombieContext ctx, Transform targetPlayer, bool hasValidTarget, out bool holdsMovement)
        {
            holdsMovement = false;
            if (_howlerAbility.IsTelegraphing)
            {
                holdsMovement = true;
                _agent.SetSpecialTelegraphState(true, targetPlayer != null ? targetPlayer.position : transform.position + transform.forward);
                return true;
            }

            if (!hasValidTarget || targetPlayer == null)
                return false;

            bool los = HasClearLineOfSight(targetPlayer.position + Vector3.up * 1.4f);
            var howlerCtx = new ZombieContext(
                ctx.EntityId,
                ctx.Archetype,
                ctx.SelfPosition,
                ctx.TargetPosition,
                ctx.DistanceToTarget,
                hasLineOfSight: los,
                isAlive: ctx.IsAlive,
                isCrawler: ctx.IsCrawler,
                isStaggered: ctx.IsStaggered,
                hasEnteredInterior: ctx.HasEnteredInterior,
                currentWave: ctx.CurrentWave,
                isBlackoutWave: ctx.IsBlackoutWave);

            if (_howlerAbility.CanTrigger(in howlerCtx) && _howlerAbility.BeginTelegraph())
            {
                _agent.SetSpecialTelegraphState(true, targetPlayer.position);
                UpdateHowlerThroatVisual(2.5f);
                StartHowlerScreamAudioAndSubtitle();
                holdsMovement = true;
                return true;
            }

            return false;
        }

        private void CompleteHowlerScream()
        {
            HowlerScreamsCompleted++;
            _activeScreamVoiceSlot = -1;
            _agent?.SetSpecialTelegraphState(false, transform.position + transform.forward);
            UpdateHowlerThroatVisual(0f);

            if (_match != null && _match.SpawnDirector != null)
            {
                LastHowlerBuffedCount = _match.SpawnDirector.ApplyHowlerSpeedBuffInRadius(
                    transform.position,
                    BalanceCatalog.HowlerScreamBuffRadiusMeters,
                    BalanceCatalog.HowlerScreamSpeedBuffMultiplier,
                    BalanceCatalog.HowlerScreamBuffDurationSeconds,
                    _agent != null ? _agent.EntityId : 0);
            }
        }

        private void StartHowlerScreamAudioAndSubtitle()
        {
            ResolveAudioDirector();
            if (_audioDirector != null && _audioDirector.Catalog != null)
            {
                AudioClip[] clips = _audioDirector.Catalog.HowlerScreamClips;
                if (clips != null && clips.Length > 0)
                    _audioDirector.PlayThreatCueTracked(clips, transform.position, out _activeScreamVoiceSlot);
            }

            _match?.EmitDirectionalThreatSubtitle("HOWLER SCREAM", transform.position);
        }

        private void StopActiveScreamAudio()
        {
            if (_activeScreamVoiceSlot >= 0)
            {
                ResolveAudioDirector();
                _audioDirector?.StopVoiceSlot(_activeScreamVoiceSlot);
                _activeScreamVoiceSlot = -1;
            }
        }

        private void PlayHurtCutoffCue()
        {
            ResolveAudioDirector();
            if (_audioDirector != null && _audioDirector.Catalog != null)
                _audioDirector.PlayZombieAudio(_audioDirector.Catalog.ZombieHurtClips, transform.position, AudioPriorityTier.CombatFeedback);
        }

        private void TickStalkerOnSlice(
            in ZombieContext ctx,
            float sliceDt,
            Transform targetPlayer,
            bool hasValidTarget,
            ref Vector3 steeringDestination)
        {
            if (!hasValidTarget || targetPlayer == null || ctx.IsCrawler)
                return;

            CoopPlayerController player = _match != null ? _match.LocalPlayer : null;
            if (player != null && player.IsReloading && !_stalkerAbility.IsAmbushActive)
            {
                Vector3 pPos = player.transform.position;
                _auditoryBridge?.RecordNoiseEvent(pPos, 18f, 0.75f, isReload: true);
                _stalkerAbility.NotifyAuditoryStimulus(new Vec3(pPos.x, pPos.y, pPos.z), isReload: true);
            }
            else if (_auditoryBridge != null && _auditoryBridge.HasActiveStimulus && _auditoryBridge.WasReloadStimulus && !_stalkerAbility.IsAmbushActive)
            {
                Vector3 stimPos = _auditoryBridge.StimulusPosition;
                _stalkerAbility.NotifyAuditoryStimulus(new Vec3(stimPos.x, stimPos.y, stimPos.z), isReload: true);
                _auditoryBridge.ConsumeStimulus();
            }

            UpdateStalkerEyeGlint();

            if (_stalkerAbility.IsAmbushActive)
            {
                steeringDestination = targetPlayer.position;
                return;
            }

            Vector3 fwd = targetPlayer.forward;
            Vec3 waypoint = _stalkerAbility.ComputeFlankWaypoint(
                new Vec3(transform.position.x, transform.position.y, transform.position.z),
                new Vec3(targetPlayer.position.x, targetPlayer.position.y, targetPlayer.position.z),
                new Vec3(fwd.x, fwd.y, fwd.z));
            steeringDestination = new Vector3(waypoint.X, targetPlayer.position.y, waypoint.Z);
        }

        private void UpdateStalkerEyeGlint()
        {
            if (_archetype != ZombieArchetype.Stalker)
                return;

            CoopPlayerController player = _match != null ? _match.LocalPlayer : null;
            bool lightOn = player != null && player.IsFlashlightOn;
            Vector3 lightOrigin = player != null ? player.FlashlightOrigin : Vector3.zero;
            Vector3 lightForward = player != null ? player.FlashlightForward : Vector3.forward;
            Vector3 headPos = _agent != null ? _agent.HeadWorldCenter : transform.position + Vector3.up * 1.55f;

            float intensity = _stalkerAbility.EvaluateFlashlightGlint(
                new Vec3(headPos.x, headPos.y, headPos.z),
                new Vec3(lightOrigin.x, lightOrigin.y, lightOrigin.z),
                new Vec3(lightForward.x, lightForward.y, lightForward.z),
                lightOn);

            float emissionScale = 0.35f + intensity * 3.2f;
            Color cyan = new Color(0.10f * emissionScale, 0.85f * emissionScale, 1.00f * emissionScale, 1f);
            for (int i = 0; i < _stalkerEyeCount; i++)
            {
                Renderer r = _stalkerEyeRenderers[i];
                if (r == null)
                    continue;
                r.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(EmissionColorId, cyan);
                r.SetPropertyBlock(_propBlock);
            }
        }

        private bool HasClearLineOfSight(Vector3 targetHeadPos)
        {
            Vector3 origin = _agent != null ? _agent.HeadWorldCenter : transform.position + Vector3.up * 1.5f;
            Vector3 delta = targetHeadPos - origin;
            float dist = delta.magnitude;
            if (dist <= 0.1f)
                return true;

            int hits = Physics.RaycastNonAlloc(origin, delta / dist, _probeHits, dist, WorldLosMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                Collider col = _probeHits[i].collider;
                if (IsValidStaticCover(col))
                    return false;
            }
            return true;
        }

        private void RefreshHitRegionLayer()
        {
            int hitLayer = LayerMask.NameToLayer("EnemyHitRegion");
            _enemyHitRegionLayer = hitLayer >= 0 ? hitLayer : 8;
        }

        private void ResolveAudioDirector()
        {
            if (_audioDirector != null || _audioDirectorSearched)
                return;

            if (_match != null && _match.LocalPlayer != null)
                _audioDirector = _match.LocalPlayer.GetComponent<CoopPriorityAudioDirector>()
                    ?? _match.LocalPlayer.GetComponentInChildren<CoopPriorityAudioDirector>();

            if (_audioDirector == null && _match != null)
                _audioDirector = _match.GetComponent<CoopPriorityAudioDirector>()
                    ?? _match.GetComponentInChildren<CoopPriorityAudioDirector>();

            if (_audioDirector == null)
                _audioDirector = FindAnyObjectByType<CoopPriorityAudioDirector>();

            _audioDirectorSearched = true;
        }

        private void CacheOrCreateSignifiers()
        {
            _stalkerEyeCount = 0;
            _legacyStalkerEyeCount = 0;
            _howlerThroatRenderer = null;
            _armorVestRenderer = null;
            _armorHelmetRenderer = null;

            Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null)
                    continue;

                string n = r.gameObject.name;
                if (n.IndexOf("HowlerThroat", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _howlerThroatRenderer = r;
                else if (n.IndexOf("RiotVest", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _armorVestRenderer = r;
                else if (n.IndexOf("RiotHelmet", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _armorHelmetRenderer = r;
                else if (n.IndexOf("StalkerEye", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    r.enabled = false;
                    if (_legacyStalkerEyeCount < MaxEyeRenderers)
                        _legacyStalkerEyeRenderers[_legacyStalkerEyeCount++] = r;
                }
                else if (_stalkerEyeCount < MaxEyeRenderers &&
                         n.IndexOf("EyeGlow", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _stalkerEyeRenderers[_stalkerEyeCount++] = r;
                }
            }

            // Fallback to legacy StalkerEyeGlow renderers only if bone-mounted LeftEyeGlow/RightEyeGlow are absent
            if (_stalkerEyeCount == 0 && _legacyStalkerEyeCount > 0)
            {
                for (int i = 0; i < _legacyStalkerEyeCount && _stalkerEyeCount < MaxEyeRenderers; i++)
                {
                    if (_legacyStalkerEyeRenderers[i] != null)
                        _stalkerEyeRenderers[_stalkerEyeCount++] = _legacyStalkerEyeRenderers[i];
                }
            }

            if (_archetype == ZombieArchetype.Howler && _howlerThroatRenderer == null)
                _howlerThroatRenderer = CreateNonBlockingSignifier(
                    "HowlerThroatGlow",
                    PrimitiveType.Sphere,
                    new Vector3(0f, 1.44f, 0.14f),
                    new Vector3(0.16f, 0.14f, 0.14f),
                    new Color(0.45f, 0.20f, 0.05f, 1f),
                    new Color(0.35f, 0.16f, 0.03f, 1f),
                    ResolveSignifierParentBone("B-neck", "B-chest"));

            if (_archetype == ZombieArchetype.Stalker && _stalkerEyeCount == 0)
            {
                Transform headBone = ResolveSignifierParentBone("B-head", null);
                for (int side = -1; side <= 1 && _stalkerEyeCount < MaxEyeRenderers; side += 2)
                {
                    Renderer eye = CreateNonBlockingSignifier(
                        side < 0 ? "StalkerEyeGlow_L" : "StalkerEyeGlow_R",
                        PrimitiveType.Cube,
                        new Vector3(side * 0.09f, 1.66f, 0.16f),
                        new Vector3(0.06f, 0.04f, 0.04f),
                        new Color(0.12f, 0.88f, 1.0f, 1f),
                        new Color(0.15f, 0.90f, 1.2f, 1f),
                        headBone);
                    _stalkerEyeRenderers[_stalkerEyeCount++] = eye;
                }
            }
        }

        private Transform ResolveSignifierParentBone(string primaryBoneName, string fallbackBoneName)
        {
            Transform found = FindChildBoneRecursive(transform, primaryBoneName);
            if (found != null)
                return found;
            if (!string.IsNullOrEmpty(fallbackBoneName))
            {
                found = FindChildBoneRecursive(transform, fallbackBoneName);
                if (found != null)
                    return found;
            }
            return transform;
        }

        private static Transform FindChildBoneRecursive(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName))
                return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (string.Equals(c.name, targetName, System.StringComparison.Ordinal))
                    return c;
                Transform nested = FindChildBoneRecursive(c, targetName);
                if (nested != null)
                    return nested;
            }
            return null;
        }

        private Renderer CreateNonBlockingSignifier(
            string childName,
            PrimitiveType primitive,
            Vector3 rootLocalPos,
            Vector3 localScale,
            Color baseColor,
            Color emissionColor,
            Transform parentBone)
        {
            var go = GameObject.CreatePrimitive(primitive);
            go.name = childName;
            go.layer = 2; // Ignore Raycast
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Destroy(col);

            Transform resolvedParent = parentBone != null ? parentBone : transform;
            if (resolvedParent != transform)
            {
                Vector3 worldPos = transform.TransformPoint(rootLocalPos);
                go.transform.SetParent(resolvedParent, false);
                go.transform.localPosition = resolvedParent.InverseTransformPoint(worldPos);
                go.transform.localRotation = Quaternion.Inverse(resolvedParent.rotation) * transform.rotation;
            }
            else
            {
                go.transform.SetParent(transform, false);
                go.transform.localPosition = rootLocalPos;
            }
            go.transform.localScale = localScale;

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.shadowCastingMode = ShadowCastingMode.Off;
                if (_catalog != null)
                    rend.sharedMaterial = _catalog.CreateRuntimeLitMaterial(baseColor, 0.25f, emissionColor);
            }
            return rend;
        }

        private void UpdateVisualSignifiers()
        {
            UpdateHowlerThroatVisual(0f);
            UpdateArmorSignifierVisual();
            UpdateStalkerEyeGlint();
        }

        private void UpdateHowlerThroatVisual(float boost)
        {
            if (_howlerThroatRenderer == null)
                return;

            if (_agent != null && _agent.IsDead)
            {
                _howlerThroatRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(EmissionColorId, Color.black);
                _howlerThroatRenderer.SetPropertyBlock(_propBlock);
                _howlerThroatRenderer.enabled = false;
                return;
            }

            float scale = boost > 0.001f ? (0.55f + boost) : 0.28f;
            _howlerThroatRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(EmissionColorId, new Color(1.0f * scale, 0.55f * scale, 0.06f * scale, 1f));
            _howlerThroatRenderer.SetPropertyBlock(_propBlock);
        }

        private void UpdateArmorSignifierVisual()
        {
            if (_armorVestRenderer == null)
                return;

            _armorVestRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(
                BaseColorId,
                IsArmorShredded ? new Color(0.55f, 0.28f, 0.26f, 1f) : new Color(0.14f, 0.17f, 0.22f, 1f));
            _armorVestRenderer.SetPropertyBlock(_propBlock);
        }
    }
}
