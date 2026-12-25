using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Pooled Third-Person (3P) muzzle flash / tracer VFX and world weapon slot visual bridge.
    /// Pre-warms all 3P world weapon GameObjects and pooled muzzle flash visuals on Initialize()
    /// for 0 B/frame steady-state GC across 4P co-op fire &amp; slot-switch events.
    /// </summary>
    public sealed class CoopThirdPersonVfxBridge : MonoBehaviour
    {
        private const int DefaultWorldLayer = 0;
        private const int VfxLayer = 2; // Ignore Raycast
        private const float PooledMuzzleFlashDurationSeconds = 0.045f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color MuzzleFlashColor = new Color(1.0f, 0.78f, 0.34f, 1.0f);

        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;
        [SerializeField] private CoopThirdPersonRigController _rigController;
        [SerializeField] private CoopCharacterVisibilityController _visibilityController;
        [SerializeField] private CoopVfxPoolManager _vfxPoolManager;

        private readonly GameObject[] _cachedWeaponObjects = new GameObject[CoopWeaponIndexMap.WeaponCount];
        private readonly WeaponSocketAuthoring[] _cachedWeaponSockets = new WeaponSocketAuthoring[CoopWeaponIndexMap.WeaponCount];
        private readonly Renderer[][] _cachedWeaponRenderers = new Renderer[CoopWeaponIndexMap.WeaponCount][];

        private Transform _weaponPoolRoot;
        private GameObject _pooledMuzzleFlashGo;
        private Transform _pooledMuzzleFlashTransform;
        private Renderer _pooledMuzzleFlashRenderer;
        private Light _pooledMuzzleFlashLight;
        private Material _runtimeFlashMaterial;
        private MaterialPropertyBlock _flashMpb;

        private byte _activeWeaponSlot = byte.MaxValue;
        private WeaponSocketAuthoring _activeWorldWeaponSockets;
        private float _muzzleFlashRemaining;
        private int _lastTickFrame = -1;
        private uint _remoteShotSequence;
        private bool _isInitialized;

        public byte ActiveWeaponSlot => _activeWeaponSlot;
        public WeaponSocketAuthoring ActiveWorldWeaponSockets => _activeWorldWeaponSockets;
        public int MuzzleFlashPlayCount { get; private set; }
        public bool IsMuzzleFlashActive => _muzzleFlashRemaining > 0f;
        public Vector3 LastMuzzleWorldPosition { get; private set; }
        public int CachedWeaponSlotCount { get; private set; }

        private void Awake()
        {
            if (_rigController == null)
                _rigController = GetComponentInChildren<CoopThirdPersonRigController>(true);
            if (_visibilityController == null)
                _visibilityController = GetComponent<CoopCharacterVisibilityController>();
        }

        private void Update()
        {
            if (_muzzleFlashRemaining > 0f && _lastTickFrame != Time.frameCount)
                TickVfx(Time.deltaTime);
        }

        private void OnDisable()
        {
            ReleaseAllPooledVfx();
        }

        private void OnDestroy()
        {
            ReleaseAllPooledVfx();

            for (int i = 0; i < _cachedWeaponObjects.Length; i++)
            {
                if (_cachedWeaponObjects[i] != null)
                {
                    DestroyEditOrPlay(_cachedWeaponObjects[i]);
                    _cachedWeaponObjects[i] = null;
                    _cachedWeaponSockets[i] = null;
                }
            }

            if (_pooledMuzzleFlashGo != null)
            {
                DestroyEditOrPlay(_pooledMuzzleFlashGo);
                _pooledMuzzleFlashGo = null;
            }

            if (_weaponPoolRoot != null)
            {
                DestroyEditOrPlay(_weaponPoolRoot.gameObject);
                _weaponPoolRoot = null;
            }

            if (_runtimeFlashMaterial != null)
            {
                DestroyEditOrPlay(_runtimeFlashMaterial);
                _runtimeFlashMaterial = null;
            }
        }

        /// <summary>
        /// Pre-warms cached 3P world weapon visuals from CoopPolygonThemeCatalog and pooled muzzle flash burst.
        /// </summary>
        public void Initialize(
            CoopPolygonThemeCatalog themeCatalog,
            CoopThirdPersonRigController rigController,
            CoopCharacterVisibilityController visibilityController = null,
            CoopVfxPoolManager vfxPoolManager = null)
        {
            _themeCatalog = themeCatalog;
            _rigController = rigController != null ? rigController : _rigController;
            _visibilityController = visibilityController != null ? visibilityController : _visibilityController;
            _vfxPoolManager = vfxPoolManager != null ? vfxPoolManager : CoopVfxPoolManager.Instance;

            if (_weaponPoolRoot == null)
            {
                var poolGo = new GameObject("ThirdPersonWeaponPool");
                poolGo.transform.SetParent(transform, false);
                poolGo.SetActive(false);
                _weaponPoolRoot = poolGo.transform;
            }

            if (!_isInitialized)
            {
                _isInitialized = true;
                PrewarmWeaponPool();
                EnsurePooledMuzzleFlash();
            }
        }

        /// <summary>
        /// Swaps the active 3P world weapon visual and rebinds Left-Hand IK with 0 B/frame steady-state GC.
        /// </summary>
        public bool SetEquippedWeaponSlot(byte weaponSlot)
        {
            byte clampedSlot = weaponSlot < CoopWeaponIndexMap.WeaponCount ? weaponSlot : (byte)0;
            if (clampedSlot == _activeWeaponSlot && _activeWorldWeaponSockets != null)
                return false;

            if (!_isInitialized && _themeCatalog != null)
                Initialize(_themeCatalog, _rigController, _visibilityController, _vfxPoolManager);

            if (_activeWeaponSlot < _cachedWeaponObjects.Length && _cachedWeaponObjects[_activeWeaponSlot] != null)
            {
                GameObject prev = _cachedWeaponObjects[_activeWeaponSlot];
                prev.SetActive(false);
                if (_weaponPoolRoot != null && prev.transform.parent != _weaponPoolRoot)
                    prev.transform.SetParent(_weaponPoolRoot, false);
            }

            _activeWeaponSlot = clampedSlot;
            GameObject nextWeapon = _cachedWeaponObjects[clampedSlot];
            WeaponSocketAuthoring nextSockets = _cachedWeaponSockets[clampedSlot];

            if (nextWeapon == null)
            {
                _activeWorldWeaponSockets = null;
                _rigController?.DetachWorldWeapon();
                return false;
            }

            nextWeapon.SetActive(true);
            _activeWorldWeaponSockets = nextSockets;
            _rigController?.AttachWorldWeapon(nextSockets);
            _visibilityController?.RefreshThirdPersonWeaponRenderers(nextWeapon.transform, _cachedWeaponRenderers[clampedSlot]);
            return true;
        }

        /// <summary>
        /// Plays a pooled 3P muzzle flash (and tracer via CoopVfxPoolManager if active) at WeaponSocketAuthoring.Muzzle.
        /// </summary>
        public void PlayRemoteMuzzleFlash(byte weaponSlot, Vector3 aimForwardOverride = default)
        {
            if (!_isInitialized && _themeCatalog != null)
                Initialize(_themeCatalog, _rigController, _visibilityController, _vfxPoolManager);

            SetEquippedWeaponSlot(weaponSlot);
            EnsurePooledMuzzleFlash();

            Transform muzzle = (_activeWorldWeaponSockets != null && _activeWorldWeaponSockets.Muzzle != null)
                ? _activeWorldWeaponSockets.Muzzle
                : (_rigController != null && _rigController.RightHandWeaponMount != null
                    ? _rigController.RightHandWeaponMount
                    : transform);

            Vector3 muzzleOrigin = muzzle.position;
            Vector3 dir = aimForwardOverride.sqrMagnitude > 0.0001f
                ? aimForwardOverride.normalized
                : muzzle.forward;

            LastMuzzleWorldPosition = muzzleOrigin;
            MuzzleFlashPlayCount++;

            CoopVfxPoolManager poolMgr = _vfxPoolManager != null ? _vfxPoolManager : CoopVfxPoolManager.Instance;
            if (poolMgr != null)
            {
                WeaponId weaponId = CoopWeaponIndexMap.FromByte(_activeWeaponSlot < CoopWeaponIndexMap.WeaponCount ? _activeWeaponSlot : (byte)0);
                poolMgr.OnWeaponFired(
                    weaponId,
                    OverclockTier.Tier0,
                    muzzleOrigin,
                    dir,
                    muzzleOrigin + dir * 32f,
                    ejectionPort: null,
                    ++_remoteShotSequence);
            }

            if (_pooledMuzzleFlashGo != null)
            {
                _pooledMuzzleFlashTransform.SetPositionAndRotation(muzzleOrigin, Quaternion.LookRotation(dir));
                if (!_pooledMuzzleFlashGo.activeSelf)
                    _pooledMuzzleFlashGo.SetActive(true);
                if (_pooledMuzzleFlashLight != null)
                    _pooledMuzzleFlashLight.enabled = true;
                _muzzleFlashRemaining = PooledMuzzleFlashDurationSeconds;
            }
        }

        /// <summary>
        /// Steps pooled 3P muzzle flash decay cleanly with 0 B/frame GC.
        /// </summary>
        public void TickVfx(float dt)
        {
            _lastTickFrame = Time.frameCount;
            if (_muzzleFlashRemaining <= 0f)
                return;

            _muzzleFlashRemaining -= Mathf.Max(0f, dt);
            if (_muzzleFlashRemaining <= 0f)
                DisablePooledMuzzleFlashImmediate();
        }

        /// <summary>
        /// Disables active pooled 3P VFX and detaches world weapons cleanly on disconnect/despawn.
        /// </summary>
        public void ReleaseAllPooledVfx()
        {
            DisablePooledMuzzleFlashImmediate();

            if (_activeWeaponSlot < _cachedWeaponObjects.Length && _cachedWeaponObjects[_activeWeaponSlot] != null)
            {
                GameObject active = _cachedWeaponObjects[_activeWeaponSlot];
                active.SetActive(false);
                if (_weaponPoolRoot != null && active.transform.parent != _weaponPoolRoot)
                    active.transform.SetParent(_weaponPoolRoot, false);
            }

            _activeWorldWeaponSockets = null;
            _activeWeaponSlot = byte.MaxValue;
            _rigController?.DetachWorldWeapon();
        }

        private void PrewarmWeaponPool()
        {
            CachedWeaponSlotCount = 0;
            if (_themeCatalog == null)
                return;

            for (int i = 0; i < CoopWeaponIndexMap.WeaponCount; i++)
            {
                WeaponId id = CoopWeaponIndexMap.FromByte((byte)i);
                GameObject prefab = _themeCatalog.GetWeaponViewModel(id);
                if (prefab == null)
                    continue;

                GameObject instance = Instantiate(prefab, _weaponPoolRoot, false);
                instance.name = "TP_Pool_" + id.Value;
                instance.layer = DefaultWorldLayer;
                instance.SetActive(false);

                WeaponSocketAuthoring sockets = instance.GetComponent<WeaponSocketAuthoring>();
                _cachedWeaponObjects[i] = instance;
                _cachedWeaponSockets[i] = sockets;
                _cachedWeaponRenderers[i] = instance.GetComponentsInChildren<Renderer>(true);
                CachedWeaponSlotCount++;
            }
        }

        private void EnsurePooledMuzzleFlash()
        {
            if (_pooledMuzzleFlashGo != null)
                return;

            _pooledMuzzleFlashGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _pooledMuzzleFlashGo.name = "TP_PooledMuzzleFlash";
            _pooledMuzzleFlashGo.layer = VfxLayer;
            _pooledMuzzleFlashTransform = _pooledMuzzleFlashGo.transform;
            _pooledMuzzleFlashTransform.SetParent(transform, false);
            _pooledMuzzleFlashTransform.localScale = new Vector3(0.06f, 0.06f, 0.14f);

            Collider col = _pooledMuzzleFlashGo.GetComponent<Collider>();
            if (col != null)
                DestroyEditOrPlay(col);

            _pooledMuzzleFlashRenderer = _pooledMuzzleFlashGo.GetComponent<Renderer>();
            if (_pooledMuzzleFlashRenderer != null)
            {
                _pooledMuzzleFlashRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _pooledMuzzleFlashRenderer.receiveShadows = false;
                if (_themeCatalog != null)
                {
                    _runtimeFlashMaterial = _themeCatalog.CreateRuntimeUnlitMaterial(MuzzleFlashColor);
                    _pooledMuzzleFlashRenderer.sharedMaterial = _runtimeFlashMaterial;
                }
                else
                {
                    Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
                    if (unlit != null)
                    {
                        _runtimeFlashMaterial = new Material(unlit);
                        _runtimeFlashMaterial.SetColor(BaseColorId, MuzzleFlashColor);
                        _pooledMuzzleFlashRenderer.sharedMaterial = _runtimeFlashMaterial;
                    }
                }

                _flashMpb = new MaterialPropertyBlock();
                _flashMpb.SetColor(BaseColorId, MuzzleFlashColor);
                _pooledMuzzleFlashRenderer.SetPropertyBlock(_flashMpb);
            }

            _pooledMuzzleFlashLight = _pooledMuzzleFlashGo.AddComponent<Light>();
            _pooledMuzzleFlashLight.type = LightType.Point;
            _pooledMuzzleFlashLight.shadows = LightShadows.None;
            _pooledMuzzleFlashLight.color = MuzzleFlashColor;
            _pooledMuzzleFlashLight.range = 4.0f;
            _pooledMuzzleFlashLight.intensity = 2.5f;
            _pooledMuzzleFlashLight.enabled = false;

            _pooledMuzzleFlashGo.SetActive(false);
        }

        private void DisablePooledMuzzleFlashImmediate()
        {
            _muzzleFlashRemaining = 0f;
            if (_pooledMuzzleFlashLight != null)
                _pooledMuzzleFlashLight.enabled = false;
            if (_pooledMuzzleFlashGo != null && _pooledMuzzleFlashGo.activeSelf)
                _pooledMuzzleFlashGo.SetActive(false);
        }

        private static void DestroyEditOrPlay(Object obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
