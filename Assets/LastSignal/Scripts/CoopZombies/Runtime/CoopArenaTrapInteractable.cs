using System;
using System.Collections.Generic;
using System.Text;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum ArenaTrapState : byte
    {
        Idle = 0,
        Active = 1,
        Cooldown = 2
    }

    /// <summary>
    /// Ash Creek Powered Arena Trap (High-Voltage Electric Fence: 1000 SP, 18s active, 45s cooldown).
    /// Deals instant lethal ArcChain damage to standard/special zombies inside its hazard box,
    /// stuns + damages SignalHusk bosses with per-boss 1.0s throttle, and deals 0 damage to players (D-005).
    /// </summary>
    public sealed class CoopArenaTrapInteractable : CoopInteractable
    {
        private static readonly int EmissionColorShaderId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color IdlePoweredColor = new Color(0.22f, 0.74f, 0.97f, 1f);
        private static readonly Color ActiveArcColor = new Color(0.45f, 0.92f, 1.00f, 1f);
        private static readonly Color CooldownAmberColor = new Color(0.85f, 0.50f, 0.14f, 1f);
        private static readonly Color OfflineDimColor = new Color(0.18f, 0.20f, 0.22f, 1f);

        private const float TrapTickIntervalSeconds = 0.10f;
        private const float BossHitCooldownSeconds = 1.0f;
        private const int BossHitDamage = 180;
        private const int BossTrackCapacity = 4;

        [SerializeField] private string _trapName = "Electric Fence";
        [SerializeField] private Vector3 _hazardBoxHalfExtents = new Vector3(2.8f, 1.5f, 1.2f);
        [SerializeField] private Transform _hazardCenter;
        [SerializeField] private Renderer[] _arcRenderers = Array.Empty<Renderer>();
        [SerializeField] private Light _trapLight;

        private readonly int[] _bossEntityIds = new int[BossTrackCapacity];
        private readonly float[] _bossNextHitTimes = new float[BossTrackCapacity];
        private readonly StringBuilder _promptSb = new StringBuilder(64);

        private const float MatchResolveIntervalSeconds = 0.5f;
        private MaterialPropertyBlock _propBlock;
        private CoopZombieMatchController _subscribedMatch;
        private float _damageTickAccumulator;
        private float _hostSyncPublishAccumulator;
        private float _nextMatchResolveTime;

        private bool _hasPromptCache;
        private ArenaTrapState _cachedPromptState;
        private bool _cachedPowerOnline;
        private bool _cachedAffordable;
        private bool _cachedPowerSurge;
        private int _cachedPromptSecs = int.MinValue;
        private string _cachedTrapName = string.Empty;
        private string _cachedPrompt = string.Empty;

        public ArenaTrapState State { get; private set; } = ArenaTrapState.Idle;
        public float StateRemainingSeconds { get; private set; }
        public int LastActivatorPlayerSlot { get; private set; }
        public bool IsPowerVisualOnline { get; private set; }
        public string TrapName => string.IsNullOrEmpty(_trapName) ? "Electric Fence" : _trapName;
        public Vector3 HazardBoxHalfExtents => _hazardBoxHalfExtents;
        public Transform HazardCenter => _hazardCenter != null ? _hazardCenter : transform;

        public event Action<CoopArenaTrapInteractable, bool> HostStateChanged;

        private void Awake()
        {
            _propBlock = new MaterialPropertyBlock();
            if (_trapLight == null)
                _trapLight = GetComponentInChildren<Light>(true);
            ApplyVisualState(false);
        }

        private void OnEnable()
        {
            EnsureMatchRegistration();
        }

        private void Start()
        {
            EnsureMatchRegistration();
        }

        private void OnDisable()
        {
            UnsubscribeMatch();
        }

        private void OnDestroy()
        {
            UnsubscribeMatch();
            HostStateChanged = null;
        }

        public void Configure(
            string trapName,
            Vector3 hazardBoxHalfExtents,
            Transform hazardCenter,
            Renderer[] arcRenderers = null,
            Light trapLight = null)
        {
            _trapName = string.IsNullOrEmpty(trapName) ? "Electric Fence" : trapName;
            _hazardBoxHalfExtents = hazardBoxHalfExtents;
            _hazardCenter = hazardCenter;
            if (arcRenderers != null)
                _arcRenderers = arcRenderers;
            if (trapLight != null)
                _trapLight = trapLight;
            _hasPromptCache = false;
            ApplyVisualState(_subscribedMatch != null && _subscribedMatch.PowerGridOnline);
        }

        public void BeginActive()
        {
            BeginActive(1);
        }

        public void BeginActive(int activatorPlayerSlot)
        {
            State = ArenaTrapState.Active;
            StateRemainingSeconds = BalanceCatalog.ArenaTrapActiveSeconds;
            LastActivatorPlayerSlot = activatorPlayerSlot;
            _damageTickAccumulator = 0f;
            _hostSyncPublishAccumulator = 0f;
            ClearBossHitHistory();
            _hasPromptCache = false;
            ApplyVisualState(true);
            StepHazardDamageTick();
            if (_subscribedMatch == null || !_subscribedMatch.IsRemoteCoopClient)
                HostStateChanged?.Invoke(this, true);
        }

        public bool IsWorldPositionInsideHazard(Vector3 worldPos)
        {
            Transform center = HazardCenter;
            Vector3 localPos = center.InverseTransformPoint(worldPos);
            return Mathf.Abs(localPos.x) <= _hazardBoxHalfExtents.x
                && Mathf.Abs(localPos.y) <= _hazardBoxHalfExtents.y
                && Mathf.Abs(localPos.z) <= _hazardBoxHalfExtents.z;
        }

        public int EvaluatePlayerFriendlyFireDamage(Vector3 playerWorldPos)
        {
            return CoopArenaTrapDamageRules.EvaluateHazardDamage(
                targetIsPlayer: true,
                archetype: ZombieArchetype.Shambler,
                zombieCurrentHealth: 0f,
                bossOnCooldown: false,
                out _,
                out _);
        }

        public void ApplyAuthoritativeState(
            ArenaTrapState state,
            float remainingSeconds,
            bool powerOnline,
            bool isInitialSync = false,
            CoopPriorityAudioDirector audio = null,
            int activatorSlot = 0)
        {
            ArenaTrapState prev = State;
            State = state;
            StateRemainingSeconds = Mathf.Max(0f, remainingSeconds);
            LastActivatorPlayerSlot = activatorSlot;
            _hasPromptCache = false;
            ApplyVisualState(powerOnline);

            if (!isInitialSync && prev != ArenaTrapState.Active && state == ArenaTrapState.Active)
                audio?.PlayTrapActivation(HazardCenter.position);
        }

        public void ClearCooldownForPowerSurge()
        {
            if (State == ArenaTrapState.Cooldown)
            {
                State = ArenaTrapState.Idle;
                StateRemainingSeconds = 0f;
                _hostSyncPublishAccumulator = 0f;
                _hasPromptCache = false;
                ApplyVisualState(_subscribedMatch != null && _subscribedMatch.PowerGridOnline);
                if (_subscribedMatch == null || !_subscribedMatch.IsRemoteCoopClient)
                    HostStateChanged?.Invoke(this, true);
            }
        }

        public void ResetState()
        {
            State = ArenaTrapState.Idle;
            StateRemainingSeconds = 0f;
            LastActivatorPlayerSlot = 0;
            _damageTickAccumulator = 0f;
            _hostSyncPublishAccumulator = 0f;
            ClearBossHitHistory();
            _hasPromptCache = false;
            ApplyVisualState(_subscribedMatch != null && _subscribedMatch.PowerGridOnline);
            if (_subscribedMatch == null || !_subscribedMatch.IsRemoteCoopClient)
                HostStateChanged?.Invoke(this, true);
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || !match.PowerGridOnline || State != ArenaTrapState.Idle)
                return false;

            PlayerMatchLedger ledger = match.GetLocalLedger();
            if (ledger == null || ledger.IsDowned || ledger.IsDead)
                return false;

            int cost = match.IsPowerSurgeActive ? 0 : BalanceCatalog.ArenaTrapCostSp;
            return ledger.SignalPoints >= cost;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null)
                return string.Empty;

            bool powerOnline = match.PowerGridOnline;
            bool powerSurge = match.IsPowerSurgeActive;
            PlayerMatchLedger ledger = match.GetLocalLedger();
            int cost = powerSurge ? 0 : BalanceCatalog.ArenaTrapCostSp;
            bool affordable = ledger == null || ledger.SignalPoints >= cost;
            int secs = (State == ArenaTrapState.Active || State == ArenaTrapState.Cooldown)
                ? Mathf.Max(0, Mathf.CeilToInt(StateRemainingSeconds))
                : 0;
            string name = TrapName;

            if (!_hasPromptCache ||
                _cachedPromptState != State ||
                _cachedPowerOnline != powerOnline ||
                _cachedAffordable != affordable ||
                _cachedPowerSurge != powerSurge ||
                _cachedPromptSecs != secs ||
                !string.Equals(_cachedTrapName, name, StringComparison.Ordinal))
            {
                _hasPromptCache = true;
                _cachedPromptState = State;
                _cachedPowerOnline = powerOnline;
                _cachedAffordable = affordable;
                _cachedPowerSurge = powerSurge;
                _cachedPromptSecs = secs;
                _cachedTrapName = name;

                _promptSb.Clear();
                if (!powerOnline)
                {
                    _promptSb.Append(name);
                    _promptSb.Append(" [REQUIRES FACILITY POWER]");
                }
                else if (State == ArenaTrapState.Active)
                {
                    _promptSb.Append(name);
                    _promptSb.Append(" ACTIVE (");
                    _promptSb.Append(secs);
                    _promptSb.Append("s)");
                }
                else if (State == ArenaTrapState.Cooldown)
                {
                    _promptSb.Append(name);
                    _promptSb.Append(" COOLING DOWN (");
                    _promptSb.Append(secs);
                    _promptSb.Append("s)");
                }
                else if (powerSurge)
                {
                    _promptSb.Append("[E] ");
                    _promptSb.Append(name);
                    _promptSb.Append(" [FREE — POWER SURGE]");
                }
                else if (affordable)
                {
                    _promptSb.Append("[E] ");
                    _promptSb.Append(name);
                    _promptSb.Append("  (");
                    _promptSb.Append(BalanceCatalog.ArenaTrapCostSp);
                    _promptSb.Append(" SP)");
                }
                else
                {
                    _promptSb.Append(name);
                    _promptSb.Append(" [NEED ");
                    _promptSb.Append(BalanceCatalog.ArenaTrapCostSp);
                    _promptSb.Append(" SP]");
                }

                _cachedPrompt = _promptSb.ToString();
            }

            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.TryActivateArenaTrap(this);
        }

        private void Update()
        {
            EnsureMatchRegistration();

            if (State == ArenaTrapState.Idle)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            if (_subscribedMatch != null && _subscribedMatch.IsRemoteCoopClient)
            {
                StateRemainingSeconds = Mathf.Max(0f, StateRemainingSeconds - dt);
                if (State == ArenaTrapState.Active && _trapLight != null)
                    _trapLight.intensity = 2.6f + Mathf.Sin(Time.time * 42f) * 1.1f;
                return;
            }

            StateRemainingSeconds -= dt;

            if (State == ArenaTrapState.Active)
            {
                _damageTickAccumulator += dt;
                while (_damageTickAccumulator >= TrapTickIntervalSeconds)
                {
                    _damageTickAccumulator -= TrapTickIntervalSeconds;
                    StepHazardDamageTick();
                }

                if (_trapLight != null)
                    _trapLight.intensity = 2.6f + Mathf.Sin(Time.time * 42f) * 1.1f;

                if (StateRemainingSeconds <= 0f)
                {
                    bool suppressCooldown = _subscribedMatch != null && _subscribedMatch.IsPowerSurgeActive;
                    State = suppressCooldown ? ArenaTrapState.Idle : ArenaTrapState.Cooldown;
                    StateRemainingSeconds = suppressCooldown ? 0f : BalanceCatalog.ArenaTrapCooldownSeconds;
                    _hostSyncPublishAccumulator = 0f;
                    _hasPromptCache = false;
                    ApplyVisualState(_subscribedMatch != null && _subscribedMatch.PowerGridOnline);
                    HostStateChanged?.Invoke(this, true);
                    return;
                }

                _hostSyncPublishAccumulator += dt;
                if (_hostSyncPublishAccumulator >= 1.0f)
                {
                    _hostSyncPublishAccumulator -= 1.0f;
                    HostStateChanged?.Invoke(this, false);
                }
            }
            else if (State == ArenaTrapState.Cooldown)
            {
                if (StateRemainingSeconds <= 0f)
                {
                    State = ArenaTrapState.Idle;
                    StateRemainingSeconds = 0f;
                    _hostSyncPublishAccumulator = 0f;
                    _hasPromptCache = false;
                    ApplyVisualState(_subscribedMatch != null && _subscribedMatch.PowerGridOnline);
                    HostStateChanged?.Invoke(this, true);
                    return;
                }

                _hostSyncPublishAccumulator += dt;
                if (_hostSyncPublishAccumulator >= 1.0f)
                {
                    _hostSyncPublishAccumulator -= 1.0f;
                    HostStateChanged?.Invoke(this, false);
                }
            }
        }

        private void StepHazardDamageTick()
        {
            CoopZombieMatchController match = _subscribedMatch ?? CoopZombieMatchController.Instance;
            if (match == null || match.IsRemoteCoopClient)
                return;

            IReadOnlyList<CoopZombieAgent> agents = match.ActiveAgents;
            if (agents == null || agents.Count == 0)
                return;

            CoopPlayerController localPlayer = match.LocalPlayer;
            float now = Time.time;

            for (int i = agents.Count - 1; i >= 0; i--)
            {
                CoopZombieAgent z = agents[i];
                if (z == null || z.IsDead)
                    continue;

                if (!IsWorldPositionInsideHazard(z.BodyWorldCenter))
                    continue;

                bool bossOnCooldown = z.Archetype == ZombieArchetype.SignalHusk && !CanHitBossNow(z.EntityId, now);
                int damage = CoopArenaTrapDamageRules.EvaluateHazardDamage(
                    targetIsPlayer: false,
                    z.Archetype,
                    z.CurrentHealth,
                    bossOnCooldown,
                    out bool shouldStagger,
                    out float staggerSecs);

                if (shouldStagger && staggerSecs > 0f)
                    z.ForceStagger(staggerSecs);

                if (damage > 0)
                {
                    bool headArc = z.Archetype != ZombieArchetype.SignalHusk;
                    z.ApplyDamage(
                        damage,
                        headArc ? HitZoneKind.Head : HitZoneKind.Torso,
                        isHeadshot: headArc,
                        AmmoModType.ArcChain,
                        localPlayer);
                }
            }
        }

        private bool CanHitBossNow(int entityId, float now)
        {
            int freeSlot = -1;
            for (int i = 0; i < BossTrackCapacity; i++)
            {
                if (_bossEntityIds[i] == entityId)
                {
                    if (now < _bossNextHitTimes[i])
                        return false;
                    _bossNextHitTimes[i] = now + BossHitCooldownSeconds;
                    return true;
                }
                if (freeSlot < 0 && _bossEntityIds[i] == 0)
                    freeSlot = i;
            }

            int writeSlot = freeSlot >= 0 ? freeSlot : 0;
            _bossEntityIds[writeSlot] = entityId;
            _bossNextHitTimes[writeSlot] = now + BossHitCooldownSeconds;
            return true;
        }

        private void ClearBossHitHistory()
        {
            for (int i = 0; i < BossTrackCapacity; i++)
            {
                _bossEntityIds[i] = 0;
                _bossNextHitTimes[i] = 0f;
            }
        }

        private void EnsureMatchRegistration()
        {
            CoopZombieMatchController match = _subscribedMatch != null ? _subscribedMatch : CoopZombieMatchController.Instance;
            if (match == null && Time.unscaledTime >= _nextMatchResolveTime)
            {
                _nextMatchResolveTime = Time.unscaledTime + MatchResolveIntervalSeconds;
                match = FindAnyObjectByType<CoopZombieMatchController>();
            }
            if (match == null)
                return;

            match.RegisterArenaTrap(this);

            if (!ReferenceEquals(_subscribedMatch, match))
            {
                UnsubscribeMatch();
                _subscribedMatch = match;
                _subscribedMatch.PowerGridChanged += OnPowerGridChanged;
                ApplyVisualState(_subscribedMatch.PowerGridOnline);
            }
        }

        private void UnsubscribeMatch()
        {
            if (_subscribedMatch != null)
            {
                _subscribedMatch.PowerGridChanged -= OnPowerGridChanged;
                _subscribedMatch.UnregisterArenaTrap(this);
                _subscribedMatch = null;
            }
        }

        private void OnPowerGridChanged(bool online)
        {
            _hasPromptCache = false;
            ApplyVisualState(online);
        }

        private void ApplyVisualState(bool powerOnline)
        {
            IsPowerVisualOnline = powerOnline;

            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            Color emission;
            float lightIntensity;
            bool lightEnabled;

            if (!powerOnline)
            {
                emission = OfflineDimColor * 0.1f;
                lightIntensity = 0f;
                lightEnabled = false;
            }
            else if (State == ArenaTrapState.Active)
            {
                emission = ActiveArcColor * 2.4f;
                lightIntensity = 3.2f;
                lightEnabled = true;
            }
            else if (State == ArenaTrapState.Cooldown)
            {
                emission = CooldownAmberColor * 0.7f;
                lightIntensity = 0.8f;
                lightEnabled = true;
            }
            else
            {
                emission = IdlePoweredColor * 0.65f;
                lightIntensity = 1.2f;
                lightEnabled = true;
            }

            if (_arcRenderers != null)
            {
                _propBlock.SetColor(EmissionColorShaderId, emission);
                for (int i = 0; i < _arcRenderers.Length; i++)
                {
                    Renderer r = _arcRenderers[i];
                    if (r != null)
                        r.SetPropertyBlock(_propBlock);
                }
            }

            if (_trapLight != null)
            {
                _trapLight.enabled = lightEnabled;
                _trapLight.color = State == ArenaTrapState.Cooldown ? CooldownAmberColor : IdlePoweredColor;
                _trapLight.intensity = lightIntensity;
            }
        }
    }
}
