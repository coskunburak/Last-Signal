using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Lightweight local-player-only world-space dust motes presenter inside the tactical flashlight beam.
    /// Enforces >= 1.35m eye clearance, wall-clamp suppression, quality tier gating, and 0 B/frame GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopFlashlightDustMotesPresenter : MonoBehaviour
    {
        private const string ChildObjectName = "FlashlightDustMotes";
        private const float EyeClearanceMeters = 1.35f;
        private const float MaxShapeLengthMeters = 5.2f;
        private const float MinBeamLengthForMotes = 1.8f;

        private ParticleSystem _particleSystem;
        private ParticleSystemRenderer _particleRenderer;
        private Material _runtimeDustMaterial;
        private Texture2D _runtimeDustTexture;
        private bool _isLocalPlayer = true;
        private float _cachedEmissionRate = -1f;
        private int _cachedMaxParticles = -1;
        private float _cachedShapeLength = -1f;

        public bool IsEmitting => _particleSystem != null && _cachedEmissionRate > 0.001f;
        public float CurrentEmissionRate => _cachedEmissionRate > 0f ? _cachedEmissionRate : 0f;
        public int CurrentMaxParticles => _cachedMaxParticles > 0 ? _cachedMaxParticles : 0;
        public bool IsLocalPlayer => _isLocalPlayer;
        public ParticleSystem DustParticleSystem => _particleSystem;

        private void OnDestroy()
        {
            DestroyEditOrPlay(_runtimeDustMaterial);
            _runtimeDustMaterial = null;

            DestroyEditOrPlay(_runtimeDustTexture);
            _runtimeDustTexture = null;
        }

        public void Configure(Transform beamTransform, bool isLocalPlayer, Texture2D optionalSoftDustTexture = null)
        {
            _isLocalPlayer = isLocalPlayer;
            if (beamTransform == null)
                return;

            Transform existing = beamTransform.Find(ChildObjectName);
            GameObject motesGo = existing != null ? existing.gameObject : new GameObject(ChildObjectName);
            if (existing == null)
                motesGo.transform.SetParent(beamTransform, false);

            motesGo.layer = CoopDualRigLayers.DefaultWorldLayer;
            motesGo.transform.localPosition = Vector3.zero;
            motesGo.transform.localRotation = Quaternion.identity;
            motesGo.transform.localScale = Vector3.one;

            if (!motesGo.TryGetComponent<ParticleSystem>(out _particleSystem))
                _particleSystem = motesGo.AddComponent<ParticleSystem>();

            _particleRenderer = motesGo.GetComponent<ParticleSystemRenderer>();
            if (_particleRenderer == null)
                _particleRenderer = motesGo.AddComponent<ParticleSystemRenderer>();

            var main = _particleSystem.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.04f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.024f);
            main.startColor = new Color(1.0f, 0.953f, 0.871f, 0.16f);
            main.maxParticles = 26;

            var shape = _particleSystem.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 20f;
            shape.radius = 0.25f;
            shape.length = MaxShapeLengthMeters;
            shape.position = new Vector3(0f, 0f, EyeClearanceMeters);

            var colorOverLifetime = _particleSystem.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.20f),
                    new GradientAlphaKey(1f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var noise = _particleSystem.noise;
            noise.enabled = true;
            noise.strength = 0.08f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.08f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var emission = _particleSystem.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            _particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _particleRenderer.receiveShadows = false;
            _particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            _particleRenderer.sharedMaterial = ResolveOrCreateMaterial(optionalSoftDustTexture);

            _cachedEmissionRate = 0f;
            _cachedMaxParticles = 26;
            _cachedShapeLength = MaxShapeLengthMeters;
        }

        public void SetLocalPlayer(bool isLocalPlayer)
        {
            _isLocalPlayer = isLocalPlayer;
            if (!_isLocalPlayer && _particleSystem != null)
            {
                if (_cachedEmissionRate > 0.001f)
                {
                    var emission = _particleSystem.emission;
                    emission.rateOverTime = 0f;
                    _cachedEmissionRate = 0f;
                }
                _cachedMaxParticles = 0;
                if (_particleSystem.isPlaying)
                    _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        public void SetState(
            bool beamActive,
            float intensityMultiplier,
            float clampedLengthMeters,
            LightingQualityPreset qualityPreset)
        {
            if (_particleSystem == null)
                return;

            if (!_isLocalPlayer || !beamActive || qualityPreset == LightingQualityPreset.Low || clampedLengthMeters < MinBeamLengthForMotes)
            {
                if (_cachedEmissionRate > 0.001f)
                {
                    var emission = _particleSystem.emission;
                    emission.rateOverTime = 0f;
                    _cachedEmissionRate = 0f;
                }

                if (!_isLocalPlayer || qualityPreset == LightingQualityPreset.Low)
                {
                    if (_cachedMaxParticles != 0)
                        _cachedMaxParticles = 0;
                    if (_particleSystem.isPlaying)
                        _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
                return;
            }

            int targetMax = qualityPreset == LightingQualityPreset.High ? 26 : 14;
            float baseRate = qualityPreset == LightingQualityPreset.High ? 7.5f : 4.2f;

            float lenFactor = Mathf.Clamp01((clampedLengthMeters - MinBeamLengthForMotes) / 3.0f);
            float safeMult = (float.IsNaN(intensityMultiplier) || float.IsInfinity(intensityMultiplier))
                ? 0f
                : Mathf.Clamp01(intensityMultiplier);
            float targetRate = baseRate * lenFactor * safeMult;

            if (targetMax != _cachedMaxParticles)
            {
                var main = _particleSystem.main;
                main.maxParticles = targetMax;
                _cachedMaxParticles = targetMax;
            }

            bool zeroCrossing = (targetRate <= 0.001f && _cachedEmissionRate > 0.001f)
                || (targetRate > 0.001f && _cachedEmissionRate <= 0.001f);
            if (zeroCrossing || Mathf.Abs(targetRate - _cachedEmissionRate) > 0.05f)
            {
                var emission = _particleSystem.emission;
                emission.rateOverTime = targetRate;
                _cachedEmissionRate = targetRate;
            }

            float targetShapeLength = Mathf.Clamp(clampedLengthMeters - EyeClearanceMeters, 0.45f, MaxShapeLengthMeters);
            if (Mathf.Abs(targetShapeLength - _cachedShapeLength) > 0.05f)
            {
                var shape = _particleSystem.shape;
                shape.length = targetShapeLength;
                _cachedShapeLength = targetShapeLength;
            }

            if (targetRate > 0.001f && !_particleSystem.isPlaying)
                _particleSystem.Play(false);
        }

        private Material ResolveOrCreateMaterial(Texture2D optionalSoftDustTexture)
        {
            if (_runtimeDustMaterial != null)
            {
                if (optionalSoftDustTexture != null)
                    _runtimeDustMaterial.SetTexture("_BaseMap", optionalSoftDustTexture);
                return _runtimeDustMaterial;
            }

            Shader shader = Shader.Find("LastSignal/VFX/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return null;

            Texture2D tex = optionalSoftDustTexture != null ? optionalSoftDustTexture : EnsureSoftDustTexture();

            _runtimeDustMaterial = new Material(shader) { name = "M_FlashlightDustMotes_Runtime" };
            _runtimeDustMaterial.SetTexture("_BaseMap", tex);
            _runtimeDustMaterial.SetColor("_BaseColor", Color.white);
            _runtimeDustMaterial.SetFloat("_Surface", 1f);
            _runtimeDustMaterial.SetFloat("_Blend", 2f);
            _runtimeDustMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _runtimeDustMaterial.SetFloat("_DstBlend", (float)BlendMode.One);
            _runtimeDustMaterial.SetFloat("_ZWrite", 0f);
            _runtimeDustMaterial.SetFloat("_Cull", 0f);
            _runtimeDustMaterial.renderQueue = (int)RenderQueue.Transparent;
            return _runtimeDustMaterial;
        }

        private Texture2D EnsureSoftDustTexture()
        {
            if (_runtimeDustTexture != null)
                return _runtimeDustTexture;

            const int res = 32;
            _runtimeDustTexture = new Texture2D(res, res, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "T_FlashlightDustMoteSoftDot",
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[res * res];
            float invHalf = 2f / (res - 1);
            for (int y = 0; y < res; y++)
            {
                float ny = y * invHalf - 1f;
                int row = y * res;
                for (int x = 0; x < res; x++)
                {
                    float nx = x * invHalf - 1f;
                    float r = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny));
                    float falloff = Mathf.Pow(1f - r, 2.2f);
                    byte a = (byte)Mathf.RoundToInt(falloff * 255f);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            _runtimeDustTexture.SetPixels32(pixels);
            _runtimeDustTexture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return _runtimeDustTexture;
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
