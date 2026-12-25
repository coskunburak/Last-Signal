using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Shared zero-allocation asset cache for Nano Banana organic blood atlases
    /// and URP 17.5.0 Lit Wet-Blood Particle materials. Loads via Resources once
    /// during pool prewarm and caches cleanly across the match.
    /// </summary>
    internal static class CoopBloodAssetLibrary
    {
        private const string SplatterAtlasResourcePath = "VFX/Blood/T_LS_BloodSplatter_Atlas4x4";
        private const string FloorDecalAtlasResourcePath = "VFX/Blood/T_LS_BloodFloorDecal_Atlas2x2";
        private const string LensAtlasResourcePath = "VFX/Blood/T_LS_BloodLens_Atlas2x2";
        private const string BlackOpsLensMaterialResourcePath = "VFX/Blood/M_LS_BlackOpsLensBlood";

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int DarkCoreColorId = Shader.PropertyToID("_DarkCoreColor");
        private static readonly int AmbientFloorId = Shader.PropertyToID("_AmbientFloor");

        private static Texture2D _splatterAtlas4x4;
        private static Texture2D _floorDecalAtlas2x2;
        private static Texture2D _lensAtlas2x2;
        private static bool _loadedSplatter;
        private static bool _loadedFloorDecal;
        private static bool _loadedLens;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCaches()
        {
            _splatterAtlas4x4 = null;
            _floorDecalAtlas2x2 = null;
            _lensAtlas2x2 = null;
            _loadedSplatter = false;
            _loadedFloorDecal = false;
            _loadedLens = false;
        }

        public static Texture2D GetSplatterAtlas4x4()
        {
            if (!_loadedSplatter)
            {
                _loadedSplatter = true;
                _splatterAtlas4x4 = Resources.Load<Texture2D>(SplatterAtlasResourcePath);
            }
            return _splatterAtlas4x4;
        }

        public static Texture2D GetFloorDecalAtlas2x2()
        {
            if (!_loadedFloorDecal)
            {
                _loadedFloorDecal = true;
                _floorDecalAtlas2x2 = Resources.Load<Texture2D>(FloorDecalAtlasResourcePath);
            }
            return _floorDecalAtlas2x2;
        }

        public static Texture2D GetLensAtlas2x2()
        {
            if (!_loadedLens)
            {
                _loadedLens = true;
                _lensAtlas2x2 = Resources.Load<Texture2D>(LensAtlasResourcePath);
            }
            return _lensAtlas2x2;
        }

        public static Material CreateBlackOpsLensBloodMaterial(string matName)
        {
            Material templateMat = Resources.Load<Material>(BlackOpsLensMaterialResourcePath);
            if (templateMat != null && templateMat.shader != null && templateMat.shader.isSupported)
            {
                var mat = new Material(templateMat)
                {
                    name = matName,
                    hideFlags = HideFlags.HideAndDontSave
                };
                return mat;
            }

            Shader shader = Shader.Find("LastSignal/UI/BlackOpsLensBlood");
            if (shader != null && shader.isSupported)
            {
                var mat = new Material(shader)
                {
                    name = matName,
                    hideFlags = HideFlags.HideAndDontSave
                };
                return mat;
            }

            return null;
        }

        public static Material CreateLitBloodParticleMaterial(
            string matName,
            Texture2D tex,
            float smoothness = 0.86f,
            float ambientFloor = 0.18f)
        {
            Shader shader = Shader.Find("LastSignal/VFX/Blood/LitParticle")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");

            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };

            // Warm dark arterial multiplier: Lit shader + SH + Flashlight spec produce rich wet crimson without neon glow.
            Color baseTint = new Color(0.84f, 0.78f, 0.78f, 0.96f);
            mat.mainTexture = tex;
            mat.color = baseTint;
            if (mat.HasProperty(BaseMapId))
                mat.SetTexture(BaseMapId, tex);
            if (mat.HasProperty(BaseColorId))
                mat.SetColor(BaseColorId, baseTint);
            if (mat.HasProperty(ColorId))
                mat.SetColor(ColorId, baseTint);
            if (mat.HasProperty(SmoothnessId))
                mat.SetFloat(SmoothnessId, smoothness);
            if (mat.HasProperty(DarkCoreColorId))
                mat.SetColor(DarkCoreColorId, new Color(0.12f, 0.008f, 0.012f, 1.0f));
            if (mat.HasProperty(AmbientFloorId))
                mat.SetFloat(AmbientFloorId, ambientFloor);

            ConfigureTransparentRenderState(mat);
            return mat;
        }

        public static void ConfigureTransparentRenderState(Material mat)
        {
            if (mat == null)
                return;

            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f);
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha"))
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha"))
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0.0f);
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", (float)CullMode.Off);
            if (mat.HasProperty("_AlphaClip"))
                mat.SetFloat("_AlphaClip", 0.0f);

            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        public static void ConfigureTextureSheet4x4(ParticleSystem ps)
        {
            if (ps == null)
                return;

            var texAnim = ps.textureSheetAnimation;
            texAnim.enabled = true;
            texAnim.mode = ParticleSystemAnimationMode.Grid;
            texAnim.numTilesX = 4;
            texAnim.numTilesY = 4;
            texAnim.animation = ParticleSystemAnimationType.WholeSheet;
            texAnim.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            texAnim.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            texAnim.startFrame = new ParticleSystem.MinMaxCurve(0f, 15.99f / 16.0f);
            texAnim.cycleCount = 1;
        }

        public static void ApplyOrganicSizeOverLifetime(ParticleSystem ps, float endScale = 0.65f)
        {
            if (ps == null)
                return;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0.0f, 0.72f, 0f, 3.2f),
                new Keyframe(0.14f, 1.00f, 0.3f, -0.2f),
                new Keyframe(1.0f, endScale, -0.5f, 0f)));
        }

        public static void ApplyAirDrag(ParticleSystem ps, float limitSpeed = 2.6f, float dampen = 0.16f)
        {
            if (ps == null)
                return;

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.limit = limitSpeed;
            lim.dampen = dampen;
        }

        public static Color EvaluateArterialColor(float tone01, float alpha)
        {
            // Since atlas textures already contain rich dark arterial color (#2B0204..#6E070B),
            // vertex color tints naturally from deep venous maroon (0.58) to fresh arterial red (1.0) without double-blackening.
            float t = Mathf.Clamp01(tone01);
            float r = Mathf.Lerp(0.62f, 1.00f, t);
            float g = Mathf.Lerp(0.52f, 0.96f, t);
            float b = Mathf.Lerp(0.54f, 0.96f, t);
            return new Color(r, g, b, Mathf.Clamp01(alpha));
        }

        public static Vector4 ComputeTileST(int tileIndex, int cols = 2, int rows = 2)
        {
            int total = cols * rows;
            int idx = tileIndex < 0 ? 0 : (tileIndex % total);
            int col = idx % cols;
            int rowTop = idx / cols;
            // Unity texture V=0 is bottom, so top row maps to V = (rows - 1 - rowTop) / rows
            float sx = 1.0f / cols;
            float sy = 1.0f / rows;
            float ox = col * sx;
            float oy = (rows - 1 - rowTop) * sy;
            return new Vector4(sx, sy, ox, oy);
        }

        public static Texture2D BuildFallbackSplatterAtlas()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Fallback_BloodSplatterTex",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            float cell = size / 4.0f;
            float half = (cell - 1f) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ly = (y % cell) - half;
                for (int x = 0; x < size; x++)
                {
                    float lx = (x % cell) - half;
                    float nx = lx / half;
                    float ny = ly / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float ang = Mathf.Atan2(ny, nx);
                    float edge = 0.58f + 0.16f * Mathf.Sin(ang * 5f + (x / 32) * 1.1f) + 0.10f * Mathf.Cos(ang * 7f + (y / 32) * 1.7f);
                    float a = r < edge ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - (r / edge))) : 0f;
                    tex.SetPixel(x, y, new Color(0.45f, 0.025f, 0.028f, a));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
