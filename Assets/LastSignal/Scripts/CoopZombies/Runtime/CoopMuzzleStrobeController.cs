using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Pre-allocated non-shadow-casting URP Point Light muzzle strobe controller (S-FEEL-04).
    /// Illuminates dark blackout corridors and zombies for 60-80 ms per shot, anchors dynamically
    /// to WeaponSocketAuthoring.Muzzle, respects Reduced Camera Shake / Flash (45% cap),
    /// and disables Light.enabled = false immediately when idle with 0 B/frame steady-state GC.
    /// </summary>
    [DefaultExecutionOrder(70)]
    [DisallowMultipleComponent]
    public sealed class CoopMuzzleStrobeController : MonoBehaviour
    {
        public const float DefaultForwardOffsetMeters = 0.08f;
        public static readonly Color M9StrobeColor = new Color(1.000f, 0.761f, 0.471f, 1f);         // #FFC278
        public static readonly Color M870StrobeColor = new Color(1.000f, 0.659f, 0.322f, 1f);       // #FFA852
        public static readonly Color DefaultRifleStrobeColor = new Color(1.000f, 0.722f, 0.408f, 1f);

        [SerializeField] private Transform _muzzleAnchor;
        [SerializeField] private float _forwardOffsetMeters = DefaultForwardOffsetMeters;

        private MuzzleStrobeState _state;
        private Light _strobeLight;
        private Transform _strobeTransform;
        private CoopMetaProfileService _subscribedMetaService;
        private bool _reducedFlash;
        private int _lastLateUpdateFrame = -1;

        public Light StrobeLight => _strobeLight;
        public Transform MuzzleAnchor => _muzzleAnchor;
        public bool IsLightActive => _state.IsLightActive;
        public float CurrentIntensity => _state.CurrentIntensity;
        public bool ReducedFlash => _reducedFlash;

        private void Awake()
        {
            EnsureStrobeLight();
            _state.Reset();
            ApplyLightState();
        }

        private void OnEnable()
        {
            EnsureStrobeLight();
            SubscribeMetaProfileService();
        }

        private void OnDisable()
        {
            UnsubscribeMetaProfileService();
            ResetStrobe();
        }

        private void OnDestroy()
        {
            UnsubscribeMetaProfileService();
            ResetStrobe();
        }

        private void LateUpdate()
        {
            if (_lastLateUpdateFrame == Time.frameCount)
                return;
            _lastLateUpdateFrame = Time.frameCount;

            TickStrobe(Time.deltaTime);
        }

        public void SetMuzzleAnchor(Transform muzzleTransform)
        {
            _muzzleAnchor = muzzleTransform;
        }

        public void SetReducedFlash(bool reduced)
        {
            _reducedFlash = reduced;
        }

        public void TriggerMuzzleStrobe(WeaponId weaponId)
        {
            string id = weaponId.Value;
            if (string.Equals(id, "wpn_crowbar_melee", System.StringComparison.Ordinal))
                return;

            MuzzleStrobeConfig config = MuzzleStrobeConfig.ForWeaponId(id);
            Color color = ResolveColorForWeapon(id);
            TriggerMuzzleStrobe(in config, color);
        }

        public void TriggerMuzzleStrobe(in MuzzleStrobeConfig config, Color strobeColor)
        {
            EnsureStrobeLight();
            _state.Trigger(in config, _reducedFlash);
            if (!_state.IsLightActive || _strobeLight == null)
                return;

            _strobeLight.color = strobeColor;
            _strobeLight.range = _state.CurrentRange;
            UpdateStrobeWorldPosition();
            _strobeLight.intensity = _state.CurrentIntensity;
            _strobeLight.enabled = true;
        }

        public void TickStrobe(float dt)
        {
            if (_strobeLight == null)
                return;

            if (!_state.IsLightActive)
            {
                if (_strobeLight.enabled)
                {
                    _strobeLight.intensity = 0f;
                    _strobeLight.enabled = false;
                }
                return;
            }

            _state.Step(dt);
            if (!_state.IsLightActive)
            {
                _strobeLight.intensity = 0f;
                _strobeLight.enabled = false;
                return;
            }

            UpdateStrobeWorldPosition();
            _strobeLight.intensity = _state.CurrentIntensity;
            if (!_strobeLight.enabled)
                _strobeLight.enabled = true;
        }

        public void ResetStrobe()
        {
            _state.Reset();
            ApplyLightState();
        }

        private void ApplyLightState()
        {
            if (_strobeLight == null)
                return;

            _strobeLight.intensity = _state.IsLightActive ? _state.CurrentIntensity : 0f;
            _strobeLight.enabled = _state.IsLightActive;
        }

        private void UpdateStrobeWorldPosition()
        {
            if (_strobeTransform == null)
                return;

            Transform anchor = _muzzleAnchor != null ? _muzzleAnchor : transform;
            _strobeTransform.position = anchor.position + anchor.forward * _forwardOffsetMeters;
        }

        private void EnsureStrobeLight()
        {
            if (_strobeLight != null)
                return;

            var lightGo = new GameObject("SFeel04_MuzzleStrobeLight");
            lightGo.transform.SetParent(transform, false);
            _strobeTransform = lightGo.transform;

            _strobeLight = lightGo.AddComponent<Light>();
            _strobeLight.type = LightType.Point;
            _strobeLight.shadows = LightShadows.None;
            _strobeLight.renderMode = LightRenderMode.Auto;
            _strobeLight.cullingMask &= ~(1 << CoopViewModelCameraSetup.ResolveViewModelLayer());
            _strobeLight.color = M9StrobeColor;
            _strobeLight.range = MuzzleStrobeConfig.M9Tact9mm.RangeMeters;
            _strobeLight.intensity = 0f;
            _strobeLight.enabled = false;
        }

        private static Color ResolveColorForWeapon(string weaponId)
        {
            if (string.Equals(weaponId, "wpn_m870_pump", System.StringComparison.Ordinal))
                return M870StrobeColor;
            if (string.Equals(weaponId, "wpn_m9_9mm", System.StringComparison.Ordinal) ||
                string.Equals(weaponId, "wpn_compact_45", System.StringComparison.Ordinal) ||
                string.Equals(weaponId, "wpn_357_revolver", System.StringComparison.Ordinal))
            {
                return M9StrobeColor;
            }
            return DefaultRifleStrobeColor;
        }

        private void SubscribeMetaProfileService()
        {
            CoopMetaProfileService service = CoopMetaProfileService.Instance;
            if (service == null)
                return;

            if (!ReferenceEquals(_subscribedMetaService, service))
            {
                UnsubscribeMetaProfileService();
                _subscribedMetaService = service;
                _subscribedMetaService.AccessibilityChanged += HandleAccessibilityChanged;
            }

            SetReducedFlash(_subscribedMetaService.CurrentProfile.Accessibility.ReducedCameraShake);
        }

        private void UnsubscribeMetaProfileService()
        {
            if (_subscribedMetaService != null)
            {
                _subscribedMetaService.AccessibilityChanged -= HandleAccessibilityChanged;
                _subscribedMetaService = null;
            }
        }

        private void HandleAccessibilityChanged(AccessibilityProfileSettings settings)
        {
            SetReducedFlash(settings.ReducedCameraShake);
        }
    }
}
