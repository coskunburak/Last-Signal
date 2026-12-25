using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Single-source Dual-Rig Flashlight &amp; Volumetric Cone Router (S-CHAR-06.1):
    /// - Maintains strictly ONE active URP SpotLight per player
    /// - Switches the active emitter cleanly between FpFlashlightSocket (FP_ViewModel layer)
    ///   and TpFlashlightSocket (3D Synty weapon muzzle on Default layer)
    /// - Guarantees FpVolumetricCone and TpVolumetricCone are NEVER enabled simultaneously
    /// - Preserves S-FEEL-04 flicker intensity modulation with 0 B/frame steady-state GC.
    /// </summary>
    [DefaultExecutionOrder(76)]
    [DisallowMultipleComponent]
    public sealed class CoopDualRigFlashlightRouter : MonoBehaviour
    {
        private static readonly int ConeColorId = Shader.PropertyToID("_Color");
        private static readonly int ConeIntensityId = Shader.PropertyToID("_Intensity");
        private static readonly Color DefaultBeamColor = new Color(1.0f, 0.949f, 0.863f, 1.0f);

        [SerializeField] private CoopTacticalFlashlightController _tacticalFlashlight;
        [SerializeField] private Light _spotLight;
        [SerializeField] private Transform _fpFlashlightSocket;
        [SerializeField] private Transform _tpFlashlightSocket;
        [SerializeField] private MeshRenderer _fpVolumetricCone;
        [SerializeField] private MeshRenderer _tpVolumetricCone;
        [SerializeField, Range(0f, 1.5f)] private float _baseConeIntensity = 0.85f;

        private static Mesh _sharedProceduralConeMesh;

        private Material _runtimeConeMaterial;
        private MaterialPropertyBlock _coneMpb;
        private DualRigVisibilityPlan _activePlan;
        private bool _isFlashlightEnabled;
        private float _manualFlickerMultiplier = 1f;
        private float _baseSpotIntensity = 210f;
        private int _lastTickFrame = -1;

        public static Mesh SharedProceduralConeMesh => _sharedProceduralConeMesh;
        public Light ActiveSpotLight => _spotLight;
        public FlashlightSocketSource ActiveSocketSource => _activePlan.ActiveFlashlightSource;
        public Transform FpFlashlightSocket => _fpFlashlightSocket;
        public Transform TpFlashlightSocket => _tpFlashlightSocket;
        public MeshRenderer FpVolumetricCone => _fpVolumetricCone;
        public MeshRenderer TpVolumetricCone => _tpVolumetricCone;
        public bool IsFpConeActive => _fpVolumetricCone != null && _fpVolumetricCone.enabled && _fpVolumetricCone.gameObject.activeInHierarchy;
        public bool IsTpConeActive => _tpVolumetricCone != null && _tpVolumetricCone.enabled && _tpVolumetricCone.gameObject.activeInHierarchy;
        public int ActiveSpotLightCount => (_spotLight != null && _spotLight.enabled) ? 1 : 0;

        private void Awake()
        {
            if (_coneMpb == null)
                _coneMpb = new MaterialPropertyBlock();
            if (_spotLight != null)
                _baseSpotIntensity = Mathf.Max(0f, _spotLight.intensity);
        }

        private void LateUpdate()
        {
            if (_lastTickFrame != Time.frameCount)
                TickRouterImmediate();
        }

        private void OnDisable()
        {
            _tacticalFlashlight?.ClearExternalSocketRouter();
            if (_fpVolumetricCone != null)
                _fpVolumetricCone.enabled = false;
            if (_tpVolumetricCone != null)
                _tpVolumetricCone.enabled = false;
        }

        private void OnDestroy()
        {
            _tacticalFlashlight?.ClearExternalSocketRouter();
            DestroyEditOrPlay(_runtimeConeMaterial);
            _runtimeConeMaterial = null;
        }

        /// <summary>
        /// Binds the single SpotLight and dual socket anchors once (outside tick loops).
        /// </summary>
        public void Configure(
            CoopTacticalFlashlightController tacticalFlashlight,
            Light singleSpotLight,
            Transform fpSocket,
            Transform tpSocket,
            MeshRenderer fpConeOverride = null,
            MeshRenderer tpConeOverride = null)
        {
            _tacticalFlashlight = tacticalFlashlight;
            if (singleSpotLight != null)
                _spotLight = singleSpotLight;
            else if (_tacticalFlashlight != null && _tacticalFlashlight.SpotLight != null)
                _spotLight = _tacticalFlashlight.SpotLight;
            if (_spotLight != null)
                _baseSpotIntensity = Mathf.Max(1f, _spotLight.intensity);

            if (fpConeOverride != null)
                _fpVolumetricCone = fpConeOverride;
            if (tpConeOverride != null)
                _tpVolumetricCone = tpConeOverride;

            if (_coneMpb == null)
                _coneMpb = new MaterialPropertyBlock();

            UpdateWeaponSockets(fpSocket, tpSocket);
        }

        /// <summary>
        /// Re-parents FP/TP volumetric cones onto newly equipped weapon muzzles with zero steady-state allocations.
        /// </summary>
        public void UpdateWeaponSockets(Transform fpSocket, Transform tpSocket)
        {
            CoopDualRigLayers.EnsureInitialized();
            if (fpSocket != null)
                _fpFlashlightSocket = fpSocket;
            if (tpSocket != null)
                _tpFlashlightSocket = tpSocket;

            if (_fpFlashlightSocket != null)
            {
                int fpLayer = CoopDualRigLayers.FpViewModelLayer >= 0
                    ? CoopDualRigLayers.FpViewModelLayer
                    : CoopDualRigLayers.DefaultWorldLayer;
                _fpVolumetricCone = EnsureConeMeshRenderer(
                    _fpVolumetricCone,
                    "FpVolumetricCone",
                    _fpFlashlightSocket,
                    fpLayer);
            }

            if (_tpFlashlightSocket != null)
            {
                _tpVolumetricCone = EnsureConeMeshRenderer(
                    _tpVolumetricCone,
                    "TpVolumetricCone",
                    _tpFlashlightSocket,
                    CoopDualRigLayers.DefaultWorldLayer);
            }

            ApplyVisibilityPlan(in _activePlan, _isFlashlightEnabled);
        }

        /// <summary>
        /// Applies the resolved DualRigVisibilityPlan so strictly one socket &amp; one cone can ever be active.
        /// </summary>
        public void ApplyVisibilityPlan(in DualRigVisibilityPlan plan, bool isFlashlightEnabled)
        {
            _activePlan = plan;
            _isFlashlightEnabled = isFlashlightEnabled;

            Transform activeSocket = ResolveActiveSocketTransform(plan.ActiveFlashlightSource);
            bool hasActiveEmitter = isFlashlightEnabled && activeSocket != null && plan.ActiveFlashlightSource != FlashlightSocketSource.None;

            if (_tacticalFlashlight != null)
            {
                if (hasActiveEmitter)
                    _tacticalFlashlight.SetExternalSocketRouter(activeSocket, routerOwnsVolumetricCones: true, forceLightOff: false);
                else
                    _tacticalFlashlight.SetExternalSocketRouter(null, routerOwnsVolumetricCones: true, forceLightOff: true);
            }

            if (_spotLight != null)
            {
                _spotLight.enabled = hasActiveEmitter;
                if (hasActiveEmitter)
                    _spotLight.transform.SetPositionAndRotation(activeSocket.position, activeSocket.rotation);
            }

            bool fpConeOn = hasActiveEmitter && plan.FpConeMeshActive && !plan.TpConeMeshActive && _fpVolumetricCone != null;
            bool tpConeOn = hasActiveEmitter && plan.TpConeMeshActive && !plan.FpConeMeshActive && _tpVolumetricCone != null;

            if (_fpVolumetricCone != null)
            {
                _fpVolumetricCone.enabled = fpConeOn;
                _fpVolumetricCone.shadowCastingMode = ShadowCastingMode.Off;
                _fpVolumetricCone.receiveShadows = false;
                if (CoopDualRigLayers.FpViewModelLayer >= 0)
                    _fpVolumetricCone.gameObject.layer = CoopDualRigLayers.FpViewModelLayer;
            }

            if (_tpVolumetricCone != null)
            {
                _tpVolumetricCone.enabled = tpConeOn;
                _tpVolumetricCone.shadowCastingMode = ShadowCastingMode.Off;
                _tpVolumetricCone.receiveShadows = false;
                _tpVolumetricCone.gameObject.layer = CoopDualRigLayers.DefaultWorldLayer;
            }

            TickRouterImmediate();
        }

        public void SetFlickerMultiplier(float multiplier01)
        {
            _manualFlickerMultiplier = Mathf.Clamp01(
                float.IsNaN(multiplier01) || float.IsInfinity(multiplier01) ? 1f : multiplier01);
        }

        /// <summary>
        /// Updates SpotLight socket tracking and volumetric cone flicker intensity with 0 B/frame GC.
        /// </summary>
        public void TickRouterImmediate()
        {
            _lastTickFrame = Time.frameCount;

            Transform activeSocket = ResolveActiveSocketTransform(_activePlan.ActiveFlashlightSource);
            bool hasActiveEmitter = _isFlashlightEnabled && activeSocket != null && _activePlan.ActiveFlashlightSource != FlashlightSocketSource.None;

            if (_spotLight != null)
            {
                if (_spotLight.enabled != hasActiveEmitter)
                    _spotLight.enabled = hasActiveEmitter;
                if (hasActiveEmitter)
                    _spotLight.transform.SetPositionAndRotation(activeSocket.position, activeSocket.rotation);
            }

            float mult = _tacticalFlashlight != null
                ? _tacticalFlashlight.CurrentEffectiveIntensityMultiplier
                : (_isFlashlightEnabled ? _manualFlickerMultiplier : 0f);

            if (_tacticalFlashlight == null && _spotLight != null && hasActiveEmitter)
                _spotLight.intensity = _baseSpotIntensity * mult;

            Color beamColor = _tacticalFlashlight != null ? _tacticalFlashlight.BeamColor : DefaultBeamColor;
            float baseIntensity = _tacticalFlashlight != null ? _tacticalFlashlight.VolumetricConeIntensity : _baseConeIntensity;
            float coneIntensity = hasActiveEmitter ? baseIntensity * mult : 0f;

            if (_fpVolumetricCone != null && _fpVolumetricCone.enabled && _coneMpb != null)
            {
                _coneMpb.SetColor(ConeColorId, beamColor);
                _coneMpb.SetFloat(ConeIntensityId, coneIntensity);
                _fpVolumetricCone.SetPropertyBlock(_coneMpb);
            }

            if (_tpVolumetricCone != null && _tpVolumetricCone.enabled && _coneMpb != null)
            {
                _coneMpb.SetColor(ConeColorId, beamColor);
                _coneMpb.SetFloat(ConeIntensityId, coneIntensity);
                _tpVolumetricCone.SetPropertyBlock(_coneMpb);
            }
        }

        private Transform ResolveActiveSocketTransform(FlashlightSocketSource source)
        {
            switch (source)
            {
                case FlashlightSocketSource.FirstPersonMuzzle:
                    return _fpFlashlightSocket;
                case FlashlightSocketSource.ThirdPersonWeaponMuzzle:
                    return _tpFlashlightSocket;
                default:
                    return null;
            }
        }

        private MeshRenderer EnsureConeMeshRenderer(
            MeshRenderer existing,
            string childName,
            Transform parentSocket,
            int layer)
        {
            if (parentSocket == null)
                return existing;

            MeshRenderer renderer = existing;
            GameObject coneGo;
            if (renderer == null)
            {
                Transform child = parentSocket.Find(childName);
                coneGo = child != null ? child.gameObject : new GameObject(childName);
                if (child == null)
                    coneGo.transform.SetParent(parentSocket, false);

                if (!coneGo.TryGetComponent<MeshRenderer>(out renderer))
                    renderer = coneGo.AddComponent<MeshRenderer>();
            }
            else
            {
                coneGo = renderer.gameObject;
                if (renderer.transform.parent != parentSocket)
                    renderer.transform.SetParent(parentSocket, false);
            }

            if (!coneGo.TryGetComponent<MeshFilter>(out MeshFilter mf))
                mf = coneGo.AddComponent<MeshFilter>();
            if (mf.sharedMesh == null)
                mf.sharedMesh = ResolveOrCreateConeMesh();

            if (renderer.sharedMaterial == null)
                renderer.sharedMaterial = ResolveOrCreateConeMaterial();

            renderer.transform.localPosition = Vector3.zero;
            renderer.transform.localRotation = Quaternion.identity;
            renderer.transform.localScale = Vector3.one;
            renderer.gameObject.layer = layer;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private Mesh ResolveOrCreateConeMesh()
        {
            if (_tacticalFlashlight != null && _tacticalFlashlight.ConeSharedMesh != null)
                return _tacticalFlashlight.ConeSharedMesh;

            if (_sharedProceduralConeMesh == null)
            {
                _sharedProceduralConeMesh = BuildConeMesh(length: 6.5f, nearRadius: 0.045f, farRadius: 1.55f, segments: 20);
                _sharedProceduralConeMesh.hideFlags = HideFlags.DontSave;
            }

            return _sharedProceduralConeMesh;
        }

        private Material ResolveOrCreateConeMaterial()
        {
            if (_tacticalFlashlight != null && _tacticalFlashlight.ConeSharedMaterial != null)
                return _tacticalFlashlight.ConeSharedMaterial;

            if (_runtimeConeMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader != null)
                {
                    _runtimeConeMaterial = new Material(shader) { name = "M_DualRig_VolumetricCone" };
                    _runtimeConeMaterial.SetFloat("_Surface", 1f);
                    _runtimeConeMaterial.SetFloat("_Blend", 2f);
                    _runtimeConeMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    _runtimeConeMaterial.SetInt("_DstBlend", (int)BlendMode.One);
                    _runtimeConeMaterial.SetInt("_ZWrite", 0);
                    _runtimeConeMaterial.renderQueue = (int)RenderQueue.Transparent;
                    _runtimeConeMaterial.SetColor("_BaseColor", new Color(1.0f, 0.949f, 0.863f, 0.08f));
                }
            }

            return _runtimeConeMaterial;
        }

        private static Mesh BuildConeMesh(float length, float nearRadius, float farRadius, int segments)
        {
            int vertCount = segments * 2;
            var vertices = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var triangles = new int[segments * 6];

            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                int idxNear = i * 2;
                int idxFar = idxNear + 1;
                vertices[idxNear] = new Vector3(cos * nearRadius, sin * nearRadius, 0.02f);
                vertices[idxFar] = new Vector3(cos * farRadius, sin * farRadius, length);
                uvs[idxNear] = new Vector2(i / (float)segments, 0f);
                uvs[idxFar] = new Vector2(i / (float)segments, 1f);

                int nextNear = ((i + 1) % segments) * 2;
                int nextFar = nextNear + 1;
                int t = i * 6;
                triangles[t + 0] = idxNear;
                triangles[t + 1] = nextNear;
                triangles[t + 2] = idxFar;
                triangles[t + 3] = nextNear;
                triangles[t + 4] = nextFar;
                triangles[t + 5] = idxFar;
            }

            var mesh = new Mesh { name = "DualRigVolumetricConeMesh" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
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
