using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Pooled squad-wide Power-Up orb pickup (Tier 2 Priority, 30.0s lifetime, final 6.0s blink, 1.35m auto-collect).
    /// Root collider resides on Layer 0 so CoopInteractionSensor detects it, while visual children use Layer 2.
    /// </summary>
    public sealed class CoopPowerUpPickup : CoopInteractable
    {
        private static readonly int BaseColorShaderId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorShaderId = Shader.PropertyToID("_EmissionColor");

        private static readonly string[] CachedPowerUpLabels =
        {
            "MAX AMMO",
            "DOUBLE SIGNAL (2X SP)",
            "INSTA-DISMEMBER",
            "CARPENTER",
            "POWER SURGE"
        };

        private CoopPowerUpManager _manager;
        private CoopPolygonThemeCatalog _catalog;
        private SphereCollider _triggerCollider;
        private Transform _visualRoot;
        private Light _pointLight;
        private MaterialPropertyBlock _propBlock;
        private Material _orbMaterial;
        private Material _pillarMaterial;
        private Mesh _ownedCoreMesh;
        private Mesh _ownedRingMesh;
        private Mesh _ownedBeamMesh;

        private readonly Renderer[] _renderers = new Renderer[16];
        private int _rendererCount;

        private PowerUpType _powerUpType;
        private float _remainingSeconds;
        private float _spawnTime;
        private float _baseY;
        private bool _isConsumed = true;
        private bool _hasVisualBuilt;
        private bool _builtWithCustomPrefab;
        private PowerUpType _builtPrefabType;
        private Shader _fallbackUrpLitShader;

        public PowerUpType PowerUpType => _powerUpType;
        public float RemainingSeconds => _remainingSeconds;
        public bool IsConsumed => _isConsumed;
        public bool IsActiveInPool => gameObject.activeSelf && !_isConsumed;
        public override InteractPriority Priority => InteractPriority.PowerUpOrb;
        public override float MaxRangeMeters => BalanceCatalog.PowerUpPickupRadiusMeters;

        private void Awake()
        {
            gameObject.layer = 0;
            EnsureTriggerCollider();
            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();
        }

        private void OnDestroy()
        {
            DestroyRuntimeMaterial(ref _orbMaterial);
            DestroyRuntimeMaterial(ref _pillarMaterial);
            DestroyRuntimeObject(ref _ownedCoreMesh);
            DestroyRuntimeObject(ref _ownedRingMesh);
            DestroyRuntimeObject(ref _ownedBeamMesh);
        }

        public void Spawn(PowerUpType type, Vector3 worldPos, CoopPowerUpManager manager, CoopPolygonThemeCatalog catalog)
        {
            gameObject.layer = 0;
            EnsureTriggerCollider();
            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            _powerUpType = type;
            _manager = manager;
            _catalog = catalog;
            _remainingSeconds = BalanceCatalog.PowerUpOrbLifetimeSeconds;
            _spawnTime = Time.time;
            _baseY = worldPos.y;
            _isConsumed = false;

            transform.position = worldPos;
            transform.rotation = Quaternion.identity;

            EnsureVisuals(type, catalog);
            ApplyPowerUpTint(type);
            SetVisualsVisible(true);

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        public void ForceRecycle()
        {
            _isConsumed = true;
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (_isConsumed || !gameObject.activeSelf || match == null || player == null)
                return false;

            PlayerMatchLedger ledger = match.GetLocalLedger();
            return ledger == null || (!ledger.IsDowned && !ledger.IsDead);
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (_isConsumed || !gameObject.activeSelf)
                return string.Empty;

            int idx = (int)_powerUpType;
            return (uint)idx < (uint)CachedPowerUpLabels.Length ? CachedPowerUpLabels[idx] : CachedPowerUpLabels[0];
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return TryClaim(match, player);
        }

        private void Update()
        {
            if (_isConsumed)
                return;

            float dt = Time.deltaTime;
            _remainingSeconds -= dt;
            if (_remainingSeconds <= 0f)
            {
                ForceRecycle();
                return;
            }

            if (_visualRoot != null)
                _visualRoot.Rotate(0f, 110f * dt, 0f, Space.Self);

            Vector3 pos = transform.position;
            pos.y = _baseY + Mathf.Sin((Time.time - _spawnTime) * 2.8f) * 0.10f;
            transform.position = pos;

            bool blinkVisible = _remainingSeconds > BalanceCatalog.PowerUpOrbBlinkFinalSeconds
                || Mathf.Repeat(_remainingSeconds * 6.0f, 1f) > 0.35f;
            SetVisualsVisible(blinkVisible);

            CoopZombieMatchController match = _manager != null && _manager.Match != null
                ? _manager.Match
                : CoopZombieMatchController.Instance;
            CoopPlayerController player = match != null ? match.LocalPlayer : null;
            if (player == null)
                return;

            PlayerMatchLedger ledger = match.GetLocalLedger();
            if (ledger != null && (ledger.IsDowned || ledger.IsDead))
                return;

            Vector3 playerRef = player.transform.position + Vector3.up * 0.65f;
            Vector3 delta = playerRef - transform.position;
            float maxDist = BalanceCatalog.PowerUpPickupRadiusMeters;
            if (delta.sqrMagnitude <= maxDist * maxDist)
                TryClaim(match, player);
        }

        private bool TryClaim(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (_isConsumed || !gameObject.activeSelf)
                return false;

            if (match != null)
            {
                PlayerMatchLedger ledger = match.GetLocalLedger();
                if (ledger != null && (ledger.IsDowned || ledger.IsDead))
                    return false;
            }

            _isConsumed = true;

            if (_manager != null)
                _manager.ActivatePowerUp(_powerUpType);
            else if (match != null && match.PowerUpManager != null)
                match.PowerUpManager.ActivatePowerUp(_powerUpType);

            ForceRecycle();
            return true;
        }

        private void EnsureTriggerCollider()
        {
            if (_triggerCollider == null)
                _triggerCollider = GetComponent<SphereCollider>();
            if (_triggerCollider == null)
                _triggerCollider = gameObject.AddComponent<SphereCollider>();

            _triggerCollider.radius = 0.55f;
            _triggerCollider.center = Vector3.zero;
            _triggerCollider.isTrigger = true;
            _triggerCollider.enabled = true;
        }

        private void EnsureVisuals(PowerUpType type, CoopPolygonThemeCatalog catalog)
        {
            GameObject customPrefab = catalog != null ? catalog.GetPowerUpPrefab(type) : null;
            if (_hasVisualBuilt)
            {
                bool customChanged = customPrefab != null && (!_builtWithCustomPrefab || _builtPrefabType != type);
                bool revertedToProcedural = customPrefab == null && _builtWithCustomPrefab;
                if (!customChanged && !revertedToProcedural)
                    return;

                ClearVisualRoot();
            }

            if (_visualRoot == null)
            {
                var rootGo = new GameObject("PowerUpVisual");
                rootGo.layer = 2;
                rootGo.transform.SetParent(transform, false);
                _visualRoot = rootGo.transform;
            }

            _rendererCount = 0;

            if (customPrefab != null)
            {
                GameObject inst = Instantiate(customPrefab, _visualRoot, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                StripCollidersAndSetLayerRecursive(inst, 2);
                CacheRenderersInChildren(inst);
                _pointLight = inst.GetComponentInChildren<Light>(true);
                if (_pointLight == null)
                    _pointLight = CreateAccentLight(_visualRoot);
                _builtWithCustomPrefab = true;
                _builtPrefabType = type;
                _hasVisualBuilt = true;
                return;
            }

            EnsureProceduralMaterials(catalog);

            if (_ownedCoreMesh == null) _ownedCoreMesh = CoopProductionMeshFactory.BuildPowerUpCoreMesh();
            if (_ownedRingMesh == null) _ownedRingMesh = CoopProductionMeshFactory.BuildPowerUpRingMesh();
            if (_ownedBeamMesh == null) _ownedBeamMesh = CoopProductionMeshFactory.BuildPowerUpBeamMesh();

            // Sculpted faceted octahedral energy core
            var orb = new GameObject("OrbCore");
            orb.layer = 2;
            orb.transform.SetParent(_visualRoot, false);
            orb.transform.localPosition = Vector3.zero;
            orb.transform.localScale = Vector3.one;
            orb.AddComponent<MeshFilter>().sharedMesh = _ownedCoreMesh;
            MeshRenderer orbRenderer = orb.AddComponent<MeshRenderer>();
            orbRenderer.shadowCastingMode = ShadowCastingMode.Off;
            if (_orbMaterial != null)
                orbRenderer.sharedMaterial = _orbMaterial;
            AddCachedRenderer(orbRenderer);

            // Sculpted octagonal orbital containment ring
            var diamond = new GameObject("OrbDiamond");
            diamond.layer = 2;
            diamond.transform.SetParent(_visualRoot, false);
            diamond.transform.localPosition = Vector3.zero;
            diamond.transform.localRotation = Quaternion.Euler(22f, 0f, 18f);
            diamond.transform.localScale = Vector3.one;
            diamond.AddComponent<MeshFilter>().sharedMesh = _ownedRingMesh;
            MeshRenderer diamondRenderer = diamond.AddComponent<MeshRenderer>();
            diamondRenderer.shadowCastingMode = ShadowCastingMode.Off;
            if (_orbMaterial != null)
                diamondRenderer.sharedMaterial = _orbMaterial;
            AddCachedRenderer(diamondRenderer);

            // 1.8m sleek translucent vertical light beam
            var pillar = new GameObject("LightPillar");
            pillar.layer = 2;
            pillar.transform.SetParent(_visualRoot, false);
            pillar.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            pillar.transform.localScale = new Vector3(0.075f, 0.90f, 0.075f);
            pillar.AddComponent<MeshFilter>().sharedMesh = _ownedBeamMesh;
            MeshRenderer pillarRenderer = pillar.AddComponent<MeshRenderer>();
            pillarRenderer.shadowCastingMode = ShadowCastingMode.Off;
            if (_pillarMaterial != null)
                pillarRenderer.sharedMaterial = _pillarMaterial;
            AddCachedRenderer(pillarRenderer);

            _pointLight = CreateAccentLight(_visualRoot);
            _builtWithCustomPrefab = false;
            _builtPrefabType = type;
            _hasVisualBuilt = true;
        }

        private void ClearVisualRoot()
        {
            if (_visualRoot != null)
            {
                for (int i = _visualRoot.childCount - 1; i >= 0; i--)
                {
                    Transform child = _visualRoot.GetChild(i);
                    if (Application.isPlaying)
                        Destroy(child.gameObject);
                    else
                        DestroyImmediate(child.gameObject);
                }
            }

            for (int i = 0; i < _renderers.Length; i++)
                _renderers[i] = null;
            _rendererCount = 0;
            _pointLight = null;
            _hasVisualBuilt = false;
        }

        private void EnsureProceduralMaterials(CoopPolygonThemeCatalog catalog)
        {
            if (_orbMaterial == null)
            {
                _orbMaterial = catalog != null
                    ? catalog.CreateRuntimeLitMaterial(Color.white, 0.65f, Color.white)
                    : CreateFallbackUrpLitMaterial(Color.white, 0.65f, Color.white);
            }

            if (_pillarMaterial == null)
            {
                Color pillarBase = new Color(1f, 1f, 1f, 0.22f);
                _pillarMaterial = catalog != null
                    ? catalog.CreateRuntimeLitMaterial(pillarBase, 0.2f, Color.white * 0.65f)
                    : CreateFallbackUrpLitMaterial(pillarBase, 0.2f, Color.white * 0.65f);
                if (_pillarMaterial != null)
                {
                    _pillarMaterial.SetFloat("_Surface", 1f);
                    _pillarMaterial.SetFloat("_Blend", 0f);
                    _pillarMaterial.SetFloat("_ZWrite", 0f);
                    _pillarMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    _pillarMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    _pillarMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    _pillarMaterial.SetOverrideTag("RenderType", "Transparent");
                    _pillarMaterial.renderQueue = (int)RenderQueue.Transparent;
                }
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

        private void ApplyPowerUpTint(PowerUpType type)
        {
            Color color = CoopPolygonThemeCatalog.GetPowerUpColor(type);
            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            Color beamBase = new Color(color.r, color.g, color.b, 0.22f);
            Color beamEmissive = color * 0.65f;
            Color orbEmissive = color * 1.55f;

            for (int i = 0; i < _rendererCount; i++)
            {
                Renderer r = _renderers[i];
                if (r == null)
                    continue;

                bool isBeam = string.Equals(r.gameObject.name, "LightPillar", System.StringComparison.Ordinal);
                _propBlock.SetColor(BaseColorShaderId, isBeam ? beamBase : color);
                _propBlock.SetColor(EmissionColorShaderId, isBeam ? beamEmissive : orbEmissive);
                r.SetPropertyBlock(_propBlock);
            }

            if (_pointLight != null)
            {
                _pointLight.color = color;
                _pointLight.intensity = 2.0f;
            }
        }

        private void SetVisualsVisible(bool visible)
        {
            for (int i = 0; i < _rendererCount; i++)
            {
                Renderer r = _renderers[i];
                if (r != null && r.enabled != visible)
                    r.enabled = visible;
            }

            if (_pointLight != null && _pointLight.enabled != visible)
                _pointLight.enabled = visible;
        }

        private Light CreateAccentLight(Transform parent)
        {
            var lightGo = new GameObject("OrbPointLight");
            lightGo.layer = 2;
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = Vector3.zero;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 4.5f;
            light.intensity = 2.0f;
            return light;
        }

        private void AddCachedRenderer(Renderer r)
        {
            if (r != null && _rendererCount < _renderers.Length)
                _renderers[_rendererCount++] = r;
        }

        private void CacheRenderersInChildren(GameObject root)
        {
            Renderer[] found = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < found.Length && _rendererCount < _renderers.Length; i++)
            {
                if (found[i] != null)
                    _renderers[_rendererCount++] = found[i];
            }
        }

        private static void StripCollidersAndSetLayerRecursive(GameObject root, int layer)
        {
            Transform[] allTransforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTransforms.Length; i++)
                allTransforms[i].gameObject.layer = layer;

            Collider[] cols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(cols[i]);
                else
                    DestroyImmediate(cols[i]);
            }
        }

        private static void DestroyRuntimeMaterial(ref Material mat)
        {
            DestroyRuntimeObject(ref mat);
        }

        private static void DestroyRuntimeObject<T>(ref T obj) where T : UnityEngine.Object
        {
            if (obj != null)
            {
                if (Application.isPlaying)
                    Destroy(obj);
                else
                    DestroyImmediate(obj);
                obj = null;
            }
        }
    }
}
