using System;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Optional designer/test context override tag so graybox or themed scene props
    /// resolve deterministically on context-smart tap pings.
    /// </summary>
    public sealed class CoopPingContextTag : MonoBehaviour
    {
        [SerializeField] private TacticalPingType _pingType = TacticalPingType.GroupUp;
        [SerializeField] private ushort _entityId;

        public TacticalPingType PingType => _pingType;
        public ushort EntityId => _entityId;

        public void Configure(TacticalPingType pingType, ushort entityId = 0)
        {
            _pingType = pingType;
            _entityId = entityId;
        }
    }

    /// <summary>
    /// S035 WP-01 / WP-02: Tap-vs-Hold (0.18s) tactical ping input handler,
    /// context-smart Physics.RaycastNonAlloc classifier, and 6-slice UGUI radial ping wheel.
    /// Uses New Input System exclusively, zero Update() GC allocations, preserves mouse-look state on release.
    /// </summary>
    public sealed class CoopPingWheelController : MonoBehaviour
    {
        public const float DefaultMaxPingDistanceMeters = 120f;
        public const float WheelRadiusPixels = 128f;
        public const float VirtualPointerSensitivity = 0.0085f;

        [Header("Dependencies")]
        [SerializeField] private Camera _raycastCamera;
        [SerializeField] private CoopPlayerController _player;
        [SerializeField] private CoopPingNetworkBridge _networkBridge;
        [SerializeField] private CoopWorldPingMarkerPool _markerPool;
        [SerializeField] private InputActionReference _tacticalPingAction;

        [Header("Ping Tuning")]
        [SerializeField] private float _maxPingDistanceMeters = DefaultMaxPingDistanceMeters;
        [SerializeField] [Range(0, 3)] private int _localPlayerSlot;

        private readonly RaycastHit[] _raycastHits = new RaycastHit[4];
        private int _pingLayerMask;
        private bool _maskInitialized;

        private bool _isHoldingInput;
        private float _holdElapsedSeconds;
        private bool _isWheelOpen;
        private Vector2 _virtualPointerOffset;
        private bool _hasHoveredSlice;
        private TacticalPingType _hoveredSlice = TacticalPingType.GroupUp;

        private bool _savedCursorLocked;
        private CursorLockMode _savedCursorLockMode;
        private bool _savedCursorVisible;
        private bool _hasSavedCursorState;

        private Canvas _wheelCanvas;
        private RectTransform _wheelRoot;
        private readonly Image[] _sliceImages = new Image[TacticalPingInputMath.SliceCount];
        private readonly Image[] _sliceIcons = new Image[TacticalPingInputMath.SliceCount];
        private TextMeshProUGUI _centerSliceLabel;
        private bool _wheelUiBuilt;
        private int _lastHighlightedSlice = -1;

        public int LocalPlayerSlot
        {
            get => _localPlayerSlot;
            set => _localPlayerSlot = Mathf.Clamp(value, 0, TacticalPingRateLimiter.MaxPlayers - 1);
        }

        public bool IsWheelOpen => _isWheelOpen;
        public bool IsHoldingPingInput => _isHoldingInput;
        public float HoldElapsedSeconds => _holdElapsedSeconds;
        public bool HasHoveredSlice => _hasHoveredSlice;
        public TacticalPingType HoveredSlice => _hoveredSlice;
        public int LocalSubmitCount { get; private set; }
        public TacticalPingPacket LastSubmittedPacket { get; private set; }

        public void Configure(
            Camera raycastCamera,
            CoopPlayerController player = null,
            CoopPingNetworkBridge networkBridge = null,
            CoopWorldPingMarkerPool markerPool = null,
            int localPlayerSlot = 0)
        {
            if (raycastCamera != null)
                _raycastCamera = raycastCamera;
            if (player != null)
                _player = player;
            if (networkBridge != null)
                _networkBridge = networkBridge;
            if (markerPool != null)
                _markerPool = markerPool;
            LocalPlayerSlot = localPlayerSlot;
            EnsurePingLayerMask();
        }

        public void ExecuteContextPing()
        {
            EnsurePingLayerMask();
            if (!TryRaycastContext(out Vector3 worldPoint, out TacticalPingType pingType, out ushort targetEntityId))
                return;

            SubmitPingAtWorldPoint(pingType, worldPoint, targetEntityId);
        }

        public void SubmitRadialSelection(TacticalPingType type)
        {
            EnsurePingLayerMask();
            if (!TryRaycastContext(out Vector3 worldPoint, out _, out ushort targetEntityId))
            {
                Camera cam = ResolveRaycastCamera();
                if (cam != null)
                {
                    worldPoint = cam.transform.position + cam.transform.forward * 12f;
                }
                else
                {
                    worldPoint = transform.position + transform.forward * 12f;
                }
                targetEntityId = 0;
            }

            SubmitPingAtWorldPoint(type, worldPoint, targetEntityId);
        }

        public void BeginPingInput()
        {
            if (_isHoldingInput)
                return;

            _isHoldingInput = true;
            _holdElapsedSeconds = 0f;
            _virtualPointerOffset = Vector2.zero;
            _hasHoveredSlice = false;
            _hoveredSlice = TacticalPingType.GroupUp;
        }

        public void StepPingInput(float dt, Vector2 radialDelta)
        {
            if (!_isHoldingInput)
                return;

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            _holdElapsedSeconds += safeDt;

            if (!_isWheelOpen && TacticalPingInputMath.IsHoldGesture(_holdElapsedSeconds))
                OpenRadialWheel();

            if (!_isWheelOpen)
                return;

            _virtualPointerOffset = Vector2.ClampMagnitude(_virtualPointerOffset + radialDelta, 1.0f);
            UpdateRadialSelectionFromOffset(_virtualPointerOffset);
        }

        public void EndPingInput()
        {
            if (!_isHoldingInput)
                return;

            bool wasWheelOpen = _isWheelOpen;
            bool hasSelection = _hasHoveredSlice;
            TacticalPingType selected = _hoveredSlice;

            _isHoldingInput = false;
            _holdElapsedSeconds = 0f;
            _virtualPointerOffset = Vector2.zero;
            _hasHoveredSlice = false;

            if (wasWheelOpen)
            {
                CloseRadialWheel();
                if (hasSelection)
                    SubmitRadialSelection(selected);
            }
            else
            {
                ExecuteContextPing();
            }
        }

        public void CancelRadialWheel()
        {
            _isHoldingInput = false;
            _holdElapsedSeconds = 0f;
            _virtualPointerOffset = Vector2.zero;
            _hasHoveredSlice = false;
            if (_isWheelOpen)
                CloseRadialWheel();
        }

        private void Awake()
        {
            EnsurePingLayerMask();
            if (_player == null)
                _player = GetComponent<CoopPlayerController>();
            if (_networkBridge == null)
                _networkBridge = GetComponent<CoopPingNetworkBridge>();
        }

        private void OnDisable()
        {
            CancelRadialWheel();
        }

        private void OnDestroy()
        {
            CancelRadialWheel();
        }

        private void Update()
        {
            bool pressedThisFrame;
            bool isHeld;
            bool releasedThisFrame;
            SamplePingInputState(out pressedThisFrame, out isHeld, out releasedThisFrame);

            if (pressedThisFrame)
                BeginPingInput();

            if (_isHoldingInput && isHeld)
            {
                Vector2 delta = SampleRadialPointerDelta();
                StepPingInput(Time.unscaledDeltaTime, delta);
            }

            if (releasedThisFrame || (_isHoldingInput && !isHeld))
                EndPingInput();
        }

        private void SamplePingInputState(out bool pressedThisFrame, out bool isHeld, out bool releasedThisFrame)
        {
            if (_tacticalPingAction != null && _tacticalPingAction.action != null)
            {
                InputAction action = _tacticalPingAction.action;
                if (!action.enabled)
                    action.Enable();
                pressedThisFrame = action.WasPressedThisFrame();
                isHeld = action.IsPressed();
                releasedThisFrame = action.WasReleasedThisFrame();
                return;
            }

            Mouse mouse = Mouse.current;
            Gamepad gamepad = Gamepad.current;

            bool mousePressed = mouse != null && mouse.middleButton.wasPressedThisFrame;
            bool mouseHeld = mouse != null && mouse.middleButton.isPressed;
            bool mouseReleased = mouse != null && mouse.middleButton.wasReleasedThisFrame;

            bool padPressed = gamepad != null && gamepad.leftShoulder.wasPressedThisFrame;
            bool padHeld = gamepad != null && gamepad.leftShoulder.isPressed;
            bool padReleased = gamepad != null && gamepad.leftShoulder.wasReleasedThisFrame;

            pressedThisFrame = mousePressed || padPressed;
            isHeld = mouseHeld || padHeld;
            releasedThisFrame = mouseReleased || padReleased;
        }

        private static Vector2 SampleRadialPointerDelta()
        {
            Vector2 delta = Vector2.zero;
            Mouse mouse = Mouse.current;
            if (mouse != null)
                delta += mouse.delta.ReadValue() * VirtualPointerSensitivity;

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                Vector2 stick = gamepad.rightStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f)
                    delta += stick * 0.15f;
            }

            return delta;
        }

        private void OpenRadialWheel()
        {
            _isWheelOpen = true;
            _hasSavedCursorState = true;
            _savedCursorLocked = _player != null && _player.CursorLocked;
            _savedCursorLockMode = Cursor.lockState;
            _savedCursorVisible = Cursor.visible;

            if (_player != null && _savedCursorLocked)
                _player.SetCursorLock(false);

            EnsureWheelUiBuilt();
            if (_wheelRoot != null)
                _wheelRoot.gameObject.SetActive(true);

            UpdateRadialSelectionFromOffset(_virtualPointerOffset);
        }

        private void CloseRadialWheel()
        {
            _isWheelOpen = false;
            if (_wheelRoot != null)
                _wheelRoot.gameObject.SetActive(false);

            if (_hasSavedCursorState)
            {
                _hasSavedCursorState = false;
                if (_player != null)
                {
                    _player.SetCursorLock(_savedCursorLocked);
                }
                else
                {
                    Cursor.lockState = _savedCursorLockMode;
                    Cursor.visible = _savedCursorVisible;
                }
            }
        }

        private void UpdateRadialSelectionFromOffset(Vector2 offset)
        {
            bool selected = TacticalPingInputMath.TrySelectRadialSlice(offset.x, offset.y, out TacticalPingType slice);
            _hasHoveredSlice = selected;
            _hoveredSlice = slice;

            int activeIdx = selected ? (int)slice : -1;
            if (_wheelUiBuilt && activeIdx != _lastHighlightedSlice)
            {
                _lastHighlightedSlice = activeIdx;
                for (int i = 0; i < TacticalPingInputMath.SliceCount; i++)
                {
                    if (_sliceImages[i] == null)
                        continue;

                    Color tint = CoopWorldPingMarkerPool.GetTintColor((TacticalPingType)i);
                    _sliceImages[i].color = i == activeIdx
                        ? new Color(tint.r, tint.g, tint.b, 0.92f)
                        : new Color(0.10f, 0.13f, 0.17f, 0.78f);
                }

                if (_centerSliceLabel != null)
                {
                    _centerSliceLabel.text = activeIdx >= 0
                        ? TacticalPingInputMath.GetDisplayLabel(slice)
                        : string.Empty;
                }
            }
        }

        private void SubmitPingAtWorldPoint(TacticalPingType type, Vector3 worldPoint, ushort targetEntityId)
        {
            TacticalPingPacket packet = TacticalPingPacket.FromWorldPosition(
                (byte)_localPlayerSlot,
                type,
                worldPoint.x,
                worldPoint.y,
                worldPoint.z,
                targetEntityId);

            LastSubmittedPacket = packet;
            LocalSubmitCount++;

            CoopPingNetworkBridge bridge = ResolveNetworkBridge();
            if (bridge != null)
            {
                bridge.SubmitPing(in packet);
                return;
            }

            CoopWorldPingMarkerPool pool = _markerPool != null ? _markerPool : CoopWorldPingMarkerPool.ActiveInstance;
            pool?.AddOrUpdatePing(in packet, CoopWorldPingMarkerPool.DefaultLifetimeSeconds);
        }

        private CoopPingNetworkBridge ResolveNetworkBridge()
        {
            if (_networkBridge != null)
                return _networkBridge;
            _networkBridge = GetComponent<CoopPingNetworkBridge>();
            if (_networkBridge != null)
                return _networkBridge;
            _networkBridge = CoopPingNetworkBridge.ActiveBridge;
            return _networkBridge;
        }

        private bool TryRaycastContext(out Vector3 hitPoint, out TacticalPingType pingType, out ushort targetEntityId)
        {
            Camera cam = ResolveRaycastCamera();
            Vector3 origin;
            Vector3 direction;

            if (cam != null)
            {
                origin = cam.transform.position;
                direction = cam.transform.forward;
            }
            else if (_player != null && _player.EyeTransform != null)
            {
                origin = _player.EyeTransform.position;
                direction = _player.EyeTransform.forward;
            }
            else
            {
                origin = transform.position + Vector3.up * 1.5f;
                direction = transform.forward;
            }

            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                _raycastHits,
                _maxPingDistanceMeters,
                _pingLayerMask,
                QueryTriggerInteraction.Collide);

            int bestIdx = -1;
            float bestDist = float.MaxValue;
            Transform selfRoot = transform.root;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _raycastHits[i].collider;
                if (col == null)
                    continue;
                if (col.transform.root == selfRoot)
                    continue;
                if (_raycastHits[i].distance < bestDist)
                {
                    bestDist = _raycastHits[i].distance;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                hitPoint = origin + direction * 20f;
                pingType = TacticalPingType.GroupUp;
                targetEntityId = 0;
                return true;
            }

            RaycastHit bestHit = _raycastHits[bestIdx];
            hitPoint = bestHit.point;
            pingType = ClassifyCollider(bestHit.collider, out targetEntityId);
            return true;
        }

        public static TacticalPingType ClassifyCollider(Collider col, out ushort targetEntityId)
        {
            targetEntityId = 0;
            if (col == null)
                return TacticalPingType.GroupUp;

            CoopPingContextTag explicitTag = col.GetComponentInParent<CoopPingContextTag>();
            if (explicitTag != null)
            {
                targetEntityId = explicitTag.EntityId;
                return explicitTag.PingType;
            }

            CoopSignalHuskBossController boss = col.GetComponentInParent<CoopSignalHuskBossController>();
            if (boss != null)
            {
                CoopZombieAgent bossAgent = boss.GetComponent<CoopZombieAgent>();
                if (bossAgent != null && bossAgent.EntityId > 0)
                    targetEntityId = (ushort)Mathf.Min(ushort.MaxValue, bossAgent.EntityId);
                return TacticalPingType.HighThreat;
            }

            CoopZombieHitbox hitbox = col.GetComponentInParent<CoopZombieHitbox>();
            if (hitbox != null)
            {
                if (hitbox.Agent != null && hitbox.Agent.EntityId > 0)
                    targetEntityId = (ushort)Mathf.Min(ushort.MaxValue, hitbox.Agent.EntityId);
                return TacticalPingType.HighThreat;
            }

            CoopZombieAgent zombieAgent = col.GetComponentInParent<CoopZombieAgent>();
            if (zombieAgent != null)
            {
                if (zombieAgent.EntityId > 0)
                    targetEntityId = (ushort)Mathf.Min(ushort.MaxValue, zombieAgent.EntityId);
                return TacticalPingType.HighThreat;
            }

            CoopRemoteZombiePuppet remotePuppet = col.GetComponentInParent<CoopRemoteZombiePuppet>();
            if (remotePuppet != null)
            {
                if (remotePuppet.EntityId > 0)
                    targetEntityId = (ushort)Mathf.Min(ushort.MaxValue, remotePuppet.EntityId);
                return TacticalPingType.HighThreat;
            }

            CoopExfilRadio exfilRadio = col.GetComponentInParent<CoopExfilRadio>();
            if (exfilRadio != null)
            {
                targetEntityId = (ushort)(exfilRadio.StationId & 0xFFFF);
                return TacticalPingType.Exfil;
            }

            CoopDownedTeammateInteractable downed = col.GetComponentInParent<CoopDownedTeammateInteractable>();
            if (downed != null)
            {
                targetEntityId = (ushort)Mathf.Clamp(downed.TargetPlayerSlot, 0, 4);
                return TacticalPingType.NeedHelp;
            }

            CoopPowerGenerator generator = col.GetComponentInParent<CoopPowerGenerator>();
            if (generator != null)
            {
                targetEntityId = (ushort)(generator.StationId & 0xFFFF);
                return TacticalPingType.PowerRelay;
            }

            CoopRelayNodeInteractable relayNode = col.GetComponentInParent<CoopRelayNodeInteractable>();
            if (relayNode != null)
            {
                targetEntityId = (ushort)(relayNode.StationId & 0xFFFF);
                return TacticalPingType.PowerRelay;
            }

            CoopZoneDoor door = col.GetComponentInParent<CoopZoneDoor>();
            if (door != null)
            {
                targetEntityId = (ushort)(door.StationId & 0xFFFF);
                return TacticalPingType.PowerRelay;
            }

            CoopBarricadeWindow barricade = col.GetComponentInParent<CoopBarricadeWindow>();
            if (barricade != null)
            {
                targetEntityId = (ushort)(barricade.StationId & 0xFFFF);
                return TacticalPingType.PowerRelay;
            }

            CoopPerkMachine perk = col.GetComponentInParent<CoopPerkMachine>();
            if (perk != null)
            {
                targetEntityId = (ushort)(perk.StationId & 0xFFFF);
                return TacticalPingType.NeedAmmo;
            }

            CoopSupplyBoxInteractable supplyBox = col.GetComponentInParent<CoopSupplyBoxInteractable>();
            if (supplyBox != null)
            {
                targetEntityId = (ushort)(supplyBox.StationId & 0xFFFF);
                return TacticalPingType.NeedAmmo;
            }

            CoopWallBuy wallBuy = col.GetComponentInParent<CoopWallBuy>();
            if (wallBuy != null)
            {
                targetEntityId = (ushort)(wallBuy.StationId & 0xFFFF);
                return TacticalPingType.NeedAmmo;
            }

            CoopOverclockBench bench = col.GetComponentInParent<CoopOverclockBench>();
            if (bench != null)
            {
                targetEntityId = (ushort)(bench.StationId & 0xFFFF);
                return TacticalPingType.NeedAmmo;
            }

            CoopPowerUpPickup powerUp = col.GetComponentInParent<CoopPowerUpPickup>();
            if (powerUp != null)
            {
                targetEntityId = (ushort)(powerUp.StationId & 0xFFFF);
                return TacticalPingType.NeedAmmo;
            }

            CoopArmorPlatePickup armorPickup = col.GetComponentInParent<CoopArmorPlatePickup>();
            if (armorPickup != null)
                return TacticalPingType.NeedAmmo;

            string objName = col.name;
            if (!string.IsNullOrEmpty(objName))
            {
                if (ContainsIgnoreCase(objName, "Exfil") || ContainsIgnoreCase(objName, "Extract"))
                    return TacticalPingType.Exfil;
                if (ContainsIgnoreCase(objName, "Ammo") || ContainsIgnoreCase(objName, "Perk") || ContainsIgnoreCase(objName, "Supply"))
                    return TacticalPingType.NeedAmmo;
                if (ContainsIgnoreCase(objName, "Power") || ContainsIgnoreCase(objName, "Relay") || ContainsIgnoreCase(objName, "Door") || ContainsIgnoreCase(objName, "Debris"))
                    return TacticalPingType.PowerRelay;
                if (ContainsIgnoreCase(objName, "Boss") || ContainsIgnoreCase(objName, "Zombie") || ContainsIgnoreCase(objName, "Threat"))
                    return TacticalPingType.HighThreat;
            }

            return TacticalPingType.GroupUp;
        }

        private static bool ContainsIgnoreCase(string source, string token)
        {
            return source.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private Camera ResolveRaycastCamera()
        {
            if (_raycastCamera != null)
                return _raycastCamera;
            if (_player != null && _player.ViewCamera != null)
                _raycastCamera = _player.ViewCamera;
            else
                _raycastCamera = Camera.main;
            return _raycastCamera;
        }

        private void EnsurePingLayerMask()
        {
            if (_maskInitialized)
                return;

            int mask = 1 << 0; // Default
            int zombieLayer = LayerMask.NameToLayer("ZombieHitbox");
            if (zombieLayer >= 0) mask |= 1 << zombieLayer;
            int interactLayer = LayerMask.NameToLayer("Interactable");
            if (interactLayer >= 0) mask |= 1 << interactLayer;
            int envLayer = LayerMask.NameToLayer("Environment");
            if (envLayer >= 0) mask |= 1 << envLayer;

            mask &= ~(1 << 2);
            mask &= ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

            _pingLayerMask = mask;
            _maskInitialized = true;
        }

        private void EnsureWheelUiBuilt()
        {
            if (_wheelUiBuilt)
                return;

            var canvasGo = new GameObject("S035_PingWheelCanvas");
            canvasGo.transform.SetParent(transform, false);
            _wheelCanvas = canvasGo.AddComponent<Canvas>();
            _wheelCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _wheelCanvas.sortingOrder = 60;
            canvasGo.AddComponent<CanvasScaler>();

            var rootGo = new GameObject("PingWheelRoot");
            rootGo.transform.SetParent(canvasGo.transform, false);
            _wheelRoot = rootGo.AddComponent<RectTransform>();
            _wheelRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _wheelRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _wheelRoot.pivot = new Vector2(0.5f, 0.5f);
            _wheelRoot.sizeDelta = new Vector2(WheelRadiusPixels * 2.4f, WheelRadiusPixels * 2.4f);

            CoopWorldPingMarkerPool pool = _markerPool != null ? _markerPool : CoopWorldPingMarkerPool.ActiveInstance;
            for (int i = 0; i < TacticalPingInputMath.SliceCount; i++)
            {
                var type = (TacticalPingType)i;
                float angleDeg = TacticalPingInputMath.GetSliceCenterAngleDegrees(type);
                float angleRad = angleDeg * Mathf.Deg2Rad;
                Vector2 pos = new Vector2(Mathf.Sin(angleRad), Mathf.Cos(angleRad)) * (WheelRadiusPixels * 0.72f);

                var sliceGo = new GameObject("WheelSlice");
                sliceGo.transform.SetParent(_wheelRoot, false);
                var sliceRect = sliceGo.AddComponent<RectTransform>();
                sliceRect.sizeDelta = new Vector2(68f, 68f);
                sliceRect.anchoredPosition = pos;
                var sliceBg = sliceGo.AddComponent<Image>();
                sliceBg.raycastTarget = false;
                sliceBg.color = new Color(0.10f, 0.13f, 0.17f, 0.78f);
                _sliceImages[i] = sliceBg;

                var iconGo = new GameObject("SliceIcon");
                iconGo.transform.SetParent(sliceRect, false);
                var iconRect = iconGo.AddComponent<RectTransform>();
                iconRect.sizeDelta = new Vector2(32f, 32f);
                var iconImg = iconGo.AddComponent<Image>();
                iconImg.raycastTarget = false;
                iconImg.color = CoopWorldPingMarkerPool.GetTintColor(type);
                if (pool != null)
                    iconImg.sprite = pool.GetShapeSprite(type);
                _sliceIcons[i] = iconImg;
            }

            if (TMP_Settings.GetSettings() != null)
            {
                var centerGo = new GameObject("CenterSliceLabel");
                centerGo.transform.SetParent(_wheelRoot, false);
                var centerRect = centerGo.AddComponent<RectTransform>();
                centerRect.sizeDelta = new Vector2(180f, 32f);
                _centerSliceLabel = centerGo.AddComponent<TextMeshProUGUI>();
                _centerSliceLabel.raycastTarget = false;
                _centerSliceLabel.fontSize = 15f;
                _centerSliceLabel.alignment = TextAlignmentOptions.Center;
            }

            _wheelRoot.gameObject.SetActive(false);
            _wheelUiBuilt = true;
        }
    }
}
