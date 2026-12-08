using System;
using System.Text;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Interactive Mystery Supply Box (950 SP, 4-state Cycle/Claim/Relocation machine, S018).
    /// Zero steady-state allocations via MaterialPropertyBlock and dirty-checked cached prompts.
    /// </summary>
    public class CoopSupplyBoxInteractable : CoopInteractable
    {
        private static readonly int BaseColorShaderId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorShaderId = Shader.PropertyToID("_EmissionColor");

        private static readonly string IdleAffordablePrompt = $"[E] Mystery Supply Box  ({BalanceCatalog.SupplyBoxCostSp} SP)";
        private static readonly string IdleNeedSpPrompt = $"Mystery Supply Box [NEED {BalanceCatalog.SupplyBoxCostSp} SP]";
        private const string RollingPrompt = "Mystery Box Cycling...";
        private const string RelocatingPrompt = "Mystery Box Relocating...";

        private static readonly Color StandardPreviewColor = new Color(0.76f, 0.78f, 0.82f, 1f);
        private static readonly Color WonderPreviewColor = new Color(0.20f, 0.80f, 0.98f, 1f);
        private static readonly Color[] CyclePreviewPalette =
        {
            new Color(0.75f, 0.78f, 0.82f, 1f),
            new Color(0.88f, 0.64f, 0.22f, 1f),
            new Color(0.24f, 0.76f, 0.96f, 1f),
            new Color(0.45f, 0.82f, 0.42f, 1f),
            new Color(0.84f, 0.36f, 0.34f, 1f)
        };

        [SerializeField] private CoopSupplyBoxAnchor[] _anchors = Array.Empty<CoopSupplyBoxAnchor>();
        [SerializeField] private Transform _lidPivot;
        [SerializeField] private Transform _weaponDisplayPivot;
        [SerializeField] private Light _beaconLight;
        [SerializeField] private Renderer _beaconBeamRenderer;

        private readonly int[] _unlockedAnchorIndices = new int[16];
        private readonly StringBuilder _promptSb = new StringBuilder(64);

        private MaterialPropertyBlock _propBlock;
        private Material _previewMaterial;
        private GameObject _previewRoot;
        private Renderer _previewBodyRenderer;
        private Renderer _previewBarrelRenderer;
        private Shader _fallbackUrpLitShader;

        private const float MatchResolveIntervalSeconds = 0.5f;

        private CoopZombieMatchController _match;
        private float _nextMatchResolveTime;
        private float _lidOpenAngle01;
        private float _cycleVisualTimer;
        private int _cyclePaletteIndex;
        private float _relocateFlareProgress;
        private bool _anchorsConfigured;

        private SupplyBoxState _cachedPromptState = (SupplyBoxState)byte.MaxValue;
        private bool _cachedAffordable;
        private bool _cachedIsRoller;
        private int _cachedClaimSecs = int.MinValue;
        private string _cachedWeaponName = string.Empty;
        private string _cachedPrompt = IdleAffordablePrompt;

        public CoopSupplyBoxAnchor[] Anchors => _anchors;
        public int CurrentVisualAnchorIndex { get; private set; }
        public event Action<SupplyBoxTickEvent> HostTickTransitionOccurred;

        protected virtual void Awake()
        {
            _propBlock = new MaterialPropertyBlock();
            if (_beaconLight == null)
                _beaconLight = GetComponentInChildren<Light>(true);
            EnsureVisualPivotsAndPreview();
        }

        protected virtual void Start()
        {
            EnsureMatchAndAnchors();
        }

        protected virtual void OnDisable()
        {
            CoopZombieMatchController match = _match != null ? _match : CoopZombieMatchController.Instance;
            if (match != null && !match.IsRemoteCoopClient && match.SupplyBox != null && match.SupplyBox.HasLockedRoller)
                match.SupplyBox.OnRollerDisconnected(match.SupplyBox.LockedRollerId);
        }

        protected virtual void OnDestroy()
        {
            HostTickTransitionOccurred = null;
            if (_previewMaterial != null)
            {
                if (Application.isPlaying)
                    Destroy(_previewMaterial);
                else
                    DestroyImmediate(_previewMaterial);
                _previewMaterial = null;
            }
        }

        public void ConfigureAnchors(CoopSupplyBoxAnchor[] anchors, int initialAnchorIndex = 0)
        {
            _anchors = anchors ?? Array.Empty<CoopSupplyBoxAnchor>();
            _anchorsConfigured = false;
            CoopZombieMatchController match = ResolveMatch();
            if (match != null && match.SupplyBox != null)
            {
                match.SupplyBox.ConfigureAnchors(Mathf.Max(1, _anchors.Length), initialAnchorIndex);
                _anchorsConfigured = true;
                SyncToAnchorIndex(match.SupplyBox.ActiveAnchorIndex);
            }
        }

        public void ConfigureVisuals(Transform lidPivot, Transform weaponDisplayPivot, Light beaconLight, Renderer beaconBeamRenderer)
        {
            _lidPivot = lidPivot;
            _weaponDisplayPivot = weaponDisplayPivot;
            _beaconLight = beaconLight;
            _beaconBeamRenderer = beaconBeamRenderer;
            EnsureVisualPivotsAndPreview();
        }

        public void NotifyPlayerDisconnected(MatchPlayerId playerId)
        {
            CoopZombieMatchController match = ResolveMatch();
            match?.SupplyBox?.OnRollerDisconnected(playerId);
        }

        public void ResetBoxState(int initialAnchorIndex = 0)
        {
            CoopZombieMatchController match = ResolveMatch();
            match?.SupplyBox?.ResetState(initialAnchorIndex);
            _lidOpenAngle01 = 0f;
            _relocateFlareProgress = 0f;
            ApplyLidRotation();
            SetPreviewActive(false);
            if (_anchors != null && _anchors.Length > 0 && match?.SupplyBox != null)
                SyncToAnchorIndex(match.SupplyBox.ActiveAnchorIndex);
            _cachedPromptState = (SupplyBoxState)byte.MaxValue;
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || match.SupplyBox == null)
                return false;

            PlayerMatchLedger ledger = match.GetLocalLedger();
            if (ledger == null || ledger.IsDowned || ledger.IsDead)
                return false;

            CoopSupplyBoxService sb = match.SupplyBox;
            if (sb.State == SupplyBoxState.Idle)
                return ledger.SignalPoints >= BalanceCatalog.SupplyBoxCostSp;

            if (sb.State == SupplyBoxState.Claimable)
                return sb.HasLockedRoller && sb.LockedRollerId == match.LocalPlayerId;

            return false;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || match.SupplyBox == null)
                return IdleAffordablePrompt;

            CoopSupplyBoxService sb = match.SupplyBox;
            SupplyBoxState state = sb.State;

            if (state == SupplyBoxState.Rolling)
            {
                if (_cachedPromptState != state)
                {
                    _cachedPromptState = state;
                    _cachedPrompt = RollingPrompt;
                }
                return _cachedPrompt;
            }

            if (state == SupplyBoxState.Relocating)
            {
                if (_cachedPromptState != state)
                {
                    _cachedPromptState = state;
                    _cachedPrompt = RelocatingPrompt;
                }
                return _cachedPrompt;
            }

            if (state == SupplyBoxState.Claimable)
            {
                string weaponName = sb.PendingWeapon != null ? sb.PendingWeapon.DisplayName : "Weapon";
                bool isRoller = sb.HasLockedRoller && sb.LockedRollerId == match.LocalPlayerId;
                int secs = Mathf.Max(0, Mathf.CeilToInt(sb.StateRemainingSeconds));

                if (_cachedPromptState != state ||
                    _cachedIsRoller != isRoller ||
                    _cachedClaimSecs != secs ||
                    !string.Equals(_cachedWeaponName, weaponName, StringComparison.Ordinal))
                {
                    _cachedPromptState = state;
                    _cachedIsRoller = isRoller;
                    _cachedClaimSecs = secs;
                    _cachedWeaponName = weaponName;

                    _promptSb.Clear();
                    if (isRoller)
                    {
                        _promptSb.Append("[E] Claim ");
                        _promptSb.Append(weaponName);
                        _promptSb.Append(" (");
                        _promptSb.Append(secs);
                        _promptSb.Append("s)");
                    }
                    else
                    {
                        _promptSb.Append("Reserved (");
                        _promptSb.Append(weaponName);
                        _promptSb.Append(')');
                    }
                    _cachedPrompt = _promptSb.ToString();
                }
                return _cachedPrompt;
            }

            PlayerMatchLedger ledger = match.GetLocalLedger();
            bool affordable = ledger == null || ledger.SignalPoints >= BalanceCatalog.SupplyBoxCostSp;
            if (_cachedPromptState != state || _cachedAffordable != affordable)
            {
                _cachedPromptState = state;
                _cachedAffordable = affordable;
                _cachedPrompt = affordable ? IdleAffordablePrompt : IdleNeedSpPrompt;
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || match.SupplyBox == null)
                return false;

            EnsureMatchAndAnchors();
            CoopSupplyBoxService sb = match.SupplyBox;

            if (sb.State == SupplyBoxState.Idle)
            {
                SupplyBoxBeginRollResult beginRes = match.TryBeginSupplyBoxRoll(player, this);
                if (!beginRes.Succeeded)
                    return false;

                CoopPriorityAudioDirector audio = match.PriorityAudio;
                if (beginRes.TriggeredRelocation)
                {
                    _relocateFlareProgress = 0f;
                    audio?.PlaySupplyBoxRelocate(transform.position);
                    return true;
                }

                _cycleVisualTimer = 0f;
                _cyclePaletteIndex = 0;
                SetPreviewActive(true);
                audio?.PlaySupplyBoxRoll(transform.position);
                return true;
            }

            if (sb.State == SupplyBoxState.Claimable)
            {
                if (!match.TryClaimSupplyBoxWeapon(player, this))
                    return false;

                SetPreviewActive(false);
                match.PriorityAudio?.PlaySupplyBoxClaim(transform.position);
                return true;
            }

            return false;
        }

        protected virtual void Update()
        {
            CoopZombieMatchController match = ResolveMatch();
            if (match == null || match.SupplyBox == null)
                return;

            EnsureMatchAndAnchors();

            float dt = Time.deltaTime;
            bool isRemoteClient = match.IsRemoteCoopClient;
            if (isRemoteClient)
            {
                match.SupplyBox.TickClientVisualCountdown(dt);
                UpdateBoxVisuals(match.SupplyBox, dt);
                return;
            }

            int unlockedCount = match.GetUnlockedSupplyBoxAnchorIndices(_anchors, _unlockedAnchorIndices);
            ReadOnlySpan<int> unlockedSpan = unlockedCount > 0
                ? new ReadOnlySpan<int>(_unlockedAnchorIndices, 0, unlockedCount)
                : ReadOnlySpan<int>.Empty;

            match.SupplyBox.Tick(dt, unlockedSpan, out SupplyBoxTickEvent tickEvent);

            if (tickEvent == SupplyBoxTickEvent.BecameClaimable)
            {
                SetPreviewActive(true);
                bool isWonder = match.SupplyBox.PendingWeapon != null && match.SupplyBox.PendingWeapon.IsWonderWeapon;
                ApplyPreviewColor(isWonder ? WonderPreviewColor : StandardPreviewColor);
            }
            else if (tickEvent == SupplyBoxTickEvent.ClaimExpired)
            {
                SetPreviewActive(false);
            }
            else if (tickEvent == SupplyBoxTickEvent.RelocationCompleted)
            {
                SyncToAnchorIndex(match.SupplyBox.ActiveAnchorIndex);
                SetPreviewActive(false);
                _relocateFlareProgress = 0f;
                RestoreBeaconVisuals();
                match.PriorityAudio?.PlaySupplyBoxRoll(transform.position);
                match.ShowRewardToastPublic("MYSTERY BOX ARRIVED");
            }

            if (tickEvent != SupplyBoxTickEvent.None)
                HostTickTransitionOccurred?.Invoke(tickEvent);

            UpdateBoxVisuals(match.SupplyBox, dt);
        }

        public void ApplyAuthoritativeVisualSync(
            SupplyBoxState previousState,
            in CoopSupplyBoxReplicatedState nextState,
            bool isInitialSync,
            CoopPriorityAudioDirector audio = null,
            CoopZombieMatchController match = null)
        {
            SyncToAnchorIndex(nextState.ActiveAnchorIndex);
            _cachedPromptState = (SupplyBoxState)byte.MaxValue;

            CoopZombieMatchController resolvedMatch = match != null ? match : ResolveMatch();
            WeaponSpec pendingSpec = resolvedMatch != null && resolvedMatch.SupplyBox != null
                ? resolvedMatch.SupplyBox.PendingWeapon
                : null;
            if (pendingSpec == null && nextState.HasPendingWeapon && resolvedMatch != null && resolvedMatch.Catalog != null)
                resolvedMatch.Catalog.Weapons.TryGetValue(CoopWeaponIndexMap.FromByte(nextState.PendingWeaponIndex), out pendingSpec);

            if (nextState.State == SupplyBoxState.Rolling)
            {
                _lidOpenAngle01 = 1f;
                ApplyLidRotation();
                SetPreviewActive(true);
            }
            else if (nextState.State == SupplyBoxState.Claimable)
            {
                _lidOpenAngle01 = 1f;
                ApplyLidRotation();
                SetPreviewActive(true);
                bool isWonder = pendingSpec != null && pendingSpec.IsWonderWeapon;
                ApplyPreviewColor(isWonder ? WonderPreviewColor : StandardPreviewColor);
            }
            else if (nextState.State == SupplyBoxState.Relocating)
            {
                _lidOpenAngle01 = 0f;
                ApplyLidRotation();
                SetPreviewActive(false);
                _relocateFlareProgress = Mathf.Clamp01(
                    1f - (nextState.StateRemainingSeconds / Mathf.Max(0.1f, BalanceCatalog.SupplyBoxRelocateTransitSeconds)));
                if (_beaconLight != null)
                    _beaconLight.intensity = Mathf.Lerp(5.5f, 0f, _relocateFlareProgress);
                ApplyBeamEmission(new Color(0.95f, 0.75f, 0.25f) * Mathf.Lerp(2.2f, 0f, _relocateFlareProgress));
            }
            else
            {
                _lidOpenAngle01 = 0f;
                ApplyLidRotation();
                SetPreviewActive(false);
                _relocateFlareProgress = 0f;
                RestoreBeaconVisuals();
            }

            if (!isInitialSync)
            {
                switch (nextState.LastTransition)
                {
                    case SupplyBoxTransitionEvent.RollStarted:
                        _cycleVisualTimer = 0f;
                        _cyclePaletteIndex = 0;
                        audio?.PlaySupplyBoxRoll(transform.position);
                        break;

                    case SupplyBoxTransitionEvent.RelocationStarted:
                        _relocateFlareProgress = 0f;
                        audio?.PlaySupplyBoxRelocate(transform.position);
                        break;

                    case SupplyBoxTransitionEvent.Claimed:
                        audio?.PlaySupplyBoxClaim(transform.position);
                        break;

                    case SupplyBoxTransitionEvent.RelocationCompleted:
                        _relocateFlareProgress = 0f;
                        RestoreBeaconVisuals();
                        audio?.PlaySupplyBoxRoll(transform.position);
                        resolvedMatch?.ShowRewardToastPublic("MYSTERY BOX ARRIVED");
                        break;
                }
            }
        }

        private void UpdateBoxVisuals(CoopSupplyBoxService sb, float dt)
        {
            bool lidShouldBeOpen = sb.State == SupplyBoxState.Rolling || sb.State == SupplyBoxState.Claimable;
            float targetLid01 = lidShouldBeOpen ? 1f : 0f;
            _lidOpenAngle01 = Mathf.MoveTowards(_lidOpenAngle01, targetLid01, dt * 4.5f);
            ApplyLidRotation();

            if (sb.State == SupplyBoxState.Rolling)
            {
                SetPreviewActive(true);
                _cycleVisualTimer += dt;
                if (_cycleVisualTimer >= 0.14f)
                {
                    _cycleVisualTimer = 0f;
                    _cyclePaletteIndex = (_cyclePaletteIndex + 1) % CyclePreviewPalette.Length;
                    ApplyPreviewColor(CyclePreviewPalette[_cyclePaletteIndex]);
                }

                if (_weaponDisplayPivot != null)
                {
                    float progress01 = 1f - Mathf.Clamp01(sb.StateRemainingSeconds / Mathf.Max(0.1f, BalanceCatalog.SupplyBoxCycleDurationSeconds));
                    Vector3 p = _weaponDisplayPivot.localPosition;
                    p.y = Mathf.Lerp(0.45f, 0.95f, progress01) + Mathf.Sin(Time.time * 18f) * 0.03f;
                    _weaponDisplayPivot.localPosition = p;
                    _weaponDisplayPivot.Rotate(0f, 240f * dt, 0f, Space.Self);
                }
            }
            else if (sb.State == SupplyBoxState.Claimable)
            {
                SetPreviewActive(true);
                bool isWonder = sb.PendingWeapon != null && sb.PendingWeapon.IsWonderWeapon;
                ApplyPreviewColor(isWonder ? WonderPreviewColor : StandardPreviewColor);

                if (_weaponDisplayPivot != null)
                {
                    float claimRatio = Mathf.Clamp01(sb.StateRemainingSeconds / Mathf.Max(0.1f, BalanceCatalog.SupplyBoxClaimWindowSeconds));
                    Vector3 p = _weaponDisplayPivot.localPosition;
                    p.y = Mathf.Lerp(0.42f, 0.95f, Mathf.Min(1f, claimRatio * 2.5f)) + Mathf.Sin(Time.time * 3.2f) * 0.04f;
                    _weaponDisplayPivot.localPosition = p;
                    _weaponDisplayPivot.Rotate(0f, 65f * dt, 0f, Space.Self);
                }
            }
            else if (sb.State == SupplyBoxState.Relocating)
            {
                SetPreviewActive(false);
                _relocateFlareProgress = Mathf.Clamp01(
                    1f - (sb.StateRemainingSeconds / Mathf.Max(0.1f, BalanceCatalog.SupplyBoxRelocateTransitSeconds)));
                if (_beaconLight != null)
                    _beaconLight.intensity = Mathf.Lerp(5.5f, 0f, _relocateFlareProgress);
                ApplyBeamEmission(new Color(0.95f, 0.75f, 0.25f) * Mathf.Lerp(2.2f, 0f, _relocateFlareProgress));
            }
            else
            {
                SetPreviewActive(false);
                RestoreBeaconVisuals();
            }
        }

        private void SyncToAnchorIndex(int anchorIndex)
        {
            if (_anchors == null || _anchors.Length == 0)
            {
                CurrentVisualAnchorIndex = Mathf.Max(0, anchorIndex);
                return;
            }

            int clamped = Mathf.Clamp(anchorIndex, 0, _anchors.Length - 1);
            CurrentVisualAnchorIndex = clamped;
            for (int i = 0; i < _anchors.Length; i++)
            {
                if (_anchors[i] != null)
                    _anchors[i].SetAnchorActive(i == clamped);
            }

            CoopSupplyBoxAnchor target = _anchors[clamped];
            if (target != null)
                transform.SetPositionAndRotation(target.transform.position, target.transform.rotation);
        }

        private void EnsureMatchAndAnchors()
        {
            CoopZombieMatchController match = ResolveMatch();
            if (match == null)
                return;

            match.RegisterSupplyBox(this);

            if (!_anchorsConfigured && match.SupplyBox != null)
            {
                _anchorsConfigured = true;
                if (_anchors != null && _anchors.Length > 0)
                {
                    int initialAnchor = match.IsRemoteCoopClient ? match.SupplyBox.ActiveAnchorIndex : 0;
                    match.SupplyBox.ConfigureAnchors(_anchors.Length, initialAnchor);
                    SyncToAnchorIndex(match.SupplyBox.ActiveAnchorIndex);
                }
            }
        }

        private CoopZombieMatchController ResolveMatch()
        {
            if (_match == null)
            {
                _match = CoopZombieMatchController.Instance;
                if (_match == null && Time.unscaledTime >= _nextMatchResolveTime)
                {
                    _nextMatchResolveTime = Time.unscaledTime + MatchResolveIntervalSeconds;
                    _match = FindAnyObjectByType<CoopZombieMatchController>();
                }
            }
            return _match;
        }

        private void EnsureVisualPivotsAndPreview()
        {
            if (_weaponDisplayPivot == null)
            {
                var pivotGo = new GameObject("WeaponDisplayPivot");
                pivotGo.layer = 2;
                pivotGo.transform.SetParent(transform, false);
                pivotGo.transform.localPosition = new Vector3(0f, 0.75f, 0f);
                _weaponDisplayPivot = pivotGo.transform;
            }

            if (_previewRoot == null)
            {
                _previewRoot = new GameObject("BoxWeaponPreview");
                _previewRoot.layer = 2;
                _previewRoot.transform.SetParent(_weaponDisplayPivot, false);
                _previewRoot.transform.localPosition = Vector3.zero;

                CoopPolygonThemeCatalog catalog = ResolveMatch()?.ThemeCatalog;
                _previewMaterial = catalog != null
                    ? catalog.CreateRuntimeLitMaterial(StandardPreviewColor, 0.45f, StandardPreviewColor * 0.4f)
                    : CreateFallbackUrpLitMaterial(StandardPreviewColor, 0.45f, StandardPreviewColor * 0.4f);

                var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.name = "PreviewReceiver";
                body.layer = 2;
                body.transform.SetParent(_previewRoot.transform, false);
                body.transform.localScale = new Vector3(0.09f, 0.12f, 0.52f);
                StripCollider(body);
                _previewBodyRenderer = body.GetComponent<Renderer>();
                if (_previewBodyRenderer != null && _previewMaterial != null)
                    _previewBodyRenderer.sharedMaterial = _previewMaterial;

                var barrel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                barrel.name = "PreviewBarrel";
                barrel.layer = 2;
                barrel.transform.SetParent(_previewRoot.transform, false);
                barrel.transform.localPosition = new Vector3(0f, 0.02f, 0.30f);
                barrel.transform.localScale = new Vector3(0.04f, 0.04f, 0.24f);
                StripCollider(barrel);
                _previewBarrelRenderer = barrel.GetComponent<Renderer>();
                if (_previewBarrelRenderer != null && _previewMaterial != null)
                    _previewBarrelRenderer.sharedMaterial = _previewMaterial;

                _previewRoot.SetActive(false);
            }
        }

        private Material CreateFallbackUrpLitMaterial(Color baseColor, float smoothness, Color emission)
        {
            if (_fallbackUrpLitShader == null)
            {
                _fallbackUrpLitShader = Shader.Find("Universal Render Pipeline/Lit");
                if (_fallbackUrpLitShader == null && GraphicsSettings.currentRenderPipeline != null)
                    _fallbackUrpLitShader = GraphicsSettings.currentRenderPipeline.defaultShader;
                if (_fallbackUrpLitShader == null)
                    _fallbackUrpLitShader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (_fallbackUrpLitShader == null)
                return null;

            var mat = new Material(_fallbackUrpLitShader);
            mat.SetColor(BaseColorShaderId, baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor(EmissionColorShaderId, emission);
            return mat;
        }

        private void ApplyLidRotation()
        {
            if (_lidPivot != null)
                _lidPivot.localRotation = Quaternion.Euler(-105f * _lidOpenAngle01, 0f, 0f);
        }

        private void SetPreviewActive(bool active)
        {
            if (_previewRoot != null && _previewRoot.activeSelf != active)
                _previewRoot.SetActive(active);
        }

        private void ApplyPreviewColor(Color color)
        {
            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            _propBlock.SetColor(BaseColorShaderId, color);
            _propBlock.SetColor(EmissionColorShaderId, color * 0.75f);

            if (_previewBodyRenderer != null)
                _previewBodyRenderer.SetPropertyBlock(_propBlock);
            if (_previewBarrelRenderer != null)
                _previewBarrelRenderer.SetPropertyBlock(_propBlock);
        }

        private void RestoreBeaconVisuals()
        {
            if (_beaconLight != null)
                _beaconLight.intensity = 2.4f;
            ApplyBeamEmission(new Color(0.851f, 0.608f, 0.149f) * 0.8f);
        }

        private void ApplyBeamEmission(Color emission)
        {
            if (_beaconBeamRenderer == null)
                return;
            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();
            _propBlock.SetColor(EmissionColorShaderId, emission);
            _beaconBeamRenderer.SetPropertyBlock(_propBlock);
        }

        private static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                if (Application.isPlaying)
                    Destroy(c);
                else
                    DestroyImmediate(c);
            }
        }
    }
}
