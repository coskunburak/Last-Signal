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
    public static class CoopBloodAssetLibrary
    {
        public const int AtlasColumns = 4;
        public const int AtlasRows = 4;
        public const int TotalTilesPerAtlas = AtlasColumns * AtlasRows;

        private const string SplatterAtlasResourcePath = "VFX/Blood/T_LS_BloodSplatter_Atlas4x4";
        private const string FloorDecalAtlas4x4ResourcePath = "VFX/Blood/T_LS_BloodFloorDecal_Atlas4x4";
        private const string WallDripAtlas4x4ResourcePath = "VFX/Blood/T_LS_BloodWallDrip_Atlas4x4";
        private const string FloorDecalAtlasResourcePath = "VFX/Blood/T_LS_BloodFloorDecal_Atlas2x2";
        private const string WallDripAtlasResourcePath = "VFX/Blood/T_LS_BloodWallDrip_Atlas2x2";
        private const string LensAtlasResourcePath = "VFX/Blood/T_LS_BloodLens_Atlas2x2";
        private const string BlackOpsLensMaterialResourcePath = "VFX/Blood/M_LS_BlackOpsLensBlood";
        private const string FloorDecalMaterialResourcePath = "VFX/Blood/M_LS_WetBloodDecal_Floor";
        private const string WallDripDecalMaterialResourcePath = "VFX/Blood/M_LS_WetBloodDecal_WallDrip";
        private const string BloodShaderVariantsResourcePath = "VFX/Blood/SVC_LS_BloodPipeline";
        public const string WetDripDecalShaderName = "LastSignal/VFX/Blood/WetDripDecal";
        public const string LitBloodParticleShaderName = "LastSignal/VFX/Blood/LitParticle";

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int DarkCoreColorId = Shader.PropertyToID("_DarkCoreColor");
        private static readonly int AmbientFloorId = Shader.PropertyToID("_AmbientFloor");
        private static readonly int WallDripAtlasId = Shader.PropertyToID("_WallDripAtlas");
        private static readonly int EnableWallDripId = Shader.PropertyToID("_EnableWallDrip");
        private static readonly int DripProgressId = Shader.PropertyToID("_DripProgress");
        private static readonly int DryProgressId = Shader.PropertyToID("_DryProgress");
        private static readonly int WetSmoothnessId = Shader.PropertyToID("_WetSmoothness");
        private static readonly int DrySmoothnessId = Shader.PropertyToID("_DrySmoothness");
        private static readonly int MeniscusNormalStrengthId = Shader.PropertyToID("_MeniscusNormalStrength");
        private static readonly int AtlasGridSizeId = Shader.PropertyToID("_AtlasGridSize");
        private static readonly int WarpStrengthId = Shader.PropertyToID("_WarpStrength");
        private static readonly int EdgeBreakupStrengthId = Shader.PropertyToID("_EdgeBreakupStrength");
        private static readonly int DripMaxReachId = Shader.PropertyToID("_DripMaxReach");
        private static readonly int VelocitySkewId = Shader.PropertyToID("_VelocitySkew");
        private static readonly int OrganicSeedOffsetId = Shader.PropertyToID("_OrganicSeedOffset");

        private static Texture2D _splatterAtlas4x4;
        private static Texture2D _floorDecalAtlas4x4;
        private static Texture2D _wallDripAtlas4x4;
        private static Texture2D _floorDecalAtlas2x2;
        private static Texture2D _wallDripAtlas2x2;
        private static Texture2D _lensAtlas2x2;
        private static Shader _wetBloodDecalShader;
        private static ShaderVariantCollection _bloodShaderVariants;
        private static Material _floorDecalMaterialTemplate;
        private static Material _wallDripDecalMaterialTemplate;
        private static bool _loadedSplatter;
        private static bool _loadedFloorDecal4x4;
        private static bool _loadedWallDrip4x4;
        private static bool _loadedFloorDecal;
        private static bool _loadedWallDrip;
        private static bool _loadedLens;
        private static bool _loadedWetDecalShader;
        private static bool _loadedFloorDecalMaterial;
        private static bool _loadedWallDripDecalMaterial;
        private static bool _warmedUpShaders;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCaches()
        {
            _splatterAtlas4x4 = null;
            _floorDecalAtlas4x4 = null;
            _wallDripAtlas4x4 = null;
            _floorDecalAtlas2x2 = null;
            _wallDripAtlas2x2 = null;
            _lensAtlas2x2 = null;
            _wetBloodDecalShader = null;
            _bloodShaderVariants = null;
            _floorDecalMaterialTemplate = null;
            _wallDripDecalMaterialTemplate = null;
            _loadedSplatter = false;
            _loadedFloorDecal4x4 = false;
            _loadedWallDrip4x4 = false;
            _loadedFloorDecal = false;
            _loadedWallDrip = false;
            _loadedLens = false;
            _loadedWetDecalShader = false;
            _loadedFloorDecalMaterial = false;
            _loadedWallDripDecalMaterial = false;
            _warmedUpShaders = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void WarmupBloodShaders()
        {
            if (_warmedUpShaders)
                return;

            _warmedUpShaders = true;
            if (_bloodShaderVariants == null)
                _bloodShaderVariants = Resources.Load<ShaderVariantCollection>(BloodShaderVariantsResourcePath);

            if (_bloodShaderVariants != null && !_bloodShaderVariants.isWarmedUp)
                _bloodShaderVariants.WarmUp();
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

        public static Texture2D GetFloorDecalAtlas4x4()
        {
            if (!_loadedFloorDecal4x4)
            {
                _loadedFloorDecal4x4 = true;
                _floorDecalAtlas4x4 = Resources.Load<Texture2D>(FloorDecalAtlas4x4ResourcePath)
                    ?? GetFloorDecalAtlas2x2();
            }
            return _floorDecalAtlas4x4;
        }

        public static Texture2D GetWallDripAtlas4x4()
        {
            if (!_loadedWallDrip4x4)
            {
                _loadedWallDrip4x4 = true;
                _wallDripAtlas4x4 = Resources.Load<Texture2D>(WallDripAtlas4x4ResourcePath)
                    ?? GetWallDripAtlas2x2();
            }
            return _wallDripAtlas4x4;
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

        public static Texture2D GetWallDripAtlas2x2()
        {
            if (!_loadedWallDrip)
            {
                _loadedWallDrip = true;
                _wallDripAtlas2x2 = Resources.Load<Texture2D>(WallDripAtlasResourcePath);
            }
            return _wallDripAtlas2x2;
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

        public static Shader GetWetBloodDecalShader()
        {
            if (!_loadedWetDecalShader)
            {
                _loadedWetDecalShader = true;
                _wetBloodDecalShader = Shader.Find(WetDripDecalShaderName);
            }
            return _wetBloodDecalShader;
        }

        public static Material GetFloorDecalMaterialTemplate()
        {
            if (!_loadedFloorDecalMaterial)
            {
                _loadedFloorDecalMaterial = true;
                _floorDecalMaterialTemplate = Resources.Load<Material>(FloorDecalMaterialResourcePath);
            }
            return _floorDecalMaterialTemplate;
        }

        public static Material GetWallDripDecalMaterialTemplate()
        {
            if (!_loadedWallDripDecalMaterial)
            {
                _loadedWallDripDecalMaterial = true;
                _wallDripDecalMaterialTemplate = Resources.Load<Material>(WallDripDecalMaterialResourcePath);
            }
            return _wallDripDecalMaterialTemplate;
        }

        public static Material CreateRuntimeWetBloodDecalMaterial(
            string matName,
            bool isWallDrip,
            Texture2D fallbackTex = null)
        {
            WarmupBloodShaders();

            Material templateMat = isWallDrip
                ? GetWallDripDecalMaterialTemplate()
                : GetFloorDecalMaterialTemplate();

            if (templateMat != null && templateMat.shader != null && templateMat.shader.isSupported)
            {
                var mat = new Material(templateMat)
                {
                    name = matName,
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (fallbackTex != null)
                {
                    if (!isWallDrip && mat.HasProperty(BaseMapId) && mat.GetTexture(BaseMapId) == null)
                        mat.SetTexture(BaseMapId, fallbackTex);
                    else if (isWallDrip && mat.HasProperty(WallDripAtlasId) && mat.GetTexture(WallDripAtlasId) == null)
                        mat.SetTexture(WallDripAtlasId, fallbackTex);
                }
                return mat;
            }

            Shader shader = GetWetBloodDecalShader();
            if (shader == null || !shader.isSupported)
            {
                shader = Shader.Find("Shader Graphs/Decal")
                    ?? Shader.Find("Universal Render Pipeline/Decal")
                    ?? Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Standard");
            }

            var runtimeMat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };

            Texture2D floorTex = GetFloorDecalAtlas4x4() ?? fallbackTex;
            Texture2D wallTex = GetWallDripAtlas4x4() ?? fallbackTex ?? floorTex;

            if (runtimeMat.HasProperty(BaseMapId) && floorTex != null)
                runtimeMat.SetTexture(BaseMapId, floorTex);
            if (runtimeMat.HasProperty(WallDripAtlasId) && wallTex != null)
                runtimeMat.SetTexture(WallDripAtlasId, wallTex);
            if (runtimeMat.HasProperty(EnableWallDripId))
                runtimeMat.SetFloat(EnableWallDripId, isWallDrip ? 1.0f : 0.0f);
            if (runtimeMat.HasProperty(DripProgressId))
                runtimeMat.SetFloat(DripProgressId, 1.0f);
            if (runtimeMat.HasProperty(DryProgressId))
                runtimeMat.SetFloat(DryProgressId, 0.0f);
            if (runtimeMat.HasProperty(WetSmoothnessId))
                runtimeMat.SetFloat(WetSmoothnessId, isWallDrip ? 0.93f : 0.92f);
            if (runtimeMat.HasProperty(DrySmoothnessId))
                runtimeMat.SetFloat(DrySmoothnessId, isWallDrip ? 0.26f : 0.24f);
            if (runtimeMat.HasProperty(MeniscusNormalStrengthId))
                runtimeMat.SetFloat(MeniscusNormalStrengthId, isWallDrip ? 0.95f : 0.80f);
            if (runtimeMat.HasProperty(AtlasGridSizeId))
                runtimeMat.SetFloat(AtlasGridSizeId, 4.0f);
            if (runtimeMat.HasProperty(WarpStrengthId))
                runtimeMat.SetFloat(WarpStrengthId, isWallDrip ? 0.026f : 0.028f);
            if (runtimeMat.HasProperty(EdgeBreakupStrengthId))
                runtimeMat.SetFloat(EdgeBreakupStrengthId, isWallDrip ? 0.42f : 0.46f);
            if (runtimeMat.HasProperty(DripMaxReachId))
                runtimeMat.SetFloat(DripMaxReachId, 1.0f);
            if (runtimeMat.HasProperty(VelocitySkewId))
                runtimeMat.SetFloat(VelocitySkewId, 0.0f);
            if (runtimeMat.HasProperty(OrganicSeedOffsetId))
                runtimeMat.SetFloat(OrganicSeedOffsetId, 0.0f);

            if (runtimeMat.HasProperty(BaseColorId))
                runtimeMat.SetColor(BaseColorId, new Color(0.32f, 0.032f, 0.038f, 0.94f));
            if (runtimeMat.HasProperty(SmoothnessId))
                runtimeMat.SetFloat(SmoothnessId, 0.92f);
            if (runtimeMat.HasProperty("_FreshCoreColor"))
                runtimeMat.SetColor("_FreshCoreColor", new Color(0.260f, 0.012f, 0.014f, 1.0f));
            if (runtimeMat.HasProperty("_FreshEdgeColor"))
                runtimeMat.SetColor("_FreshEdgeColor", new Color(0.500f, 0.024f, 0.028f, 1.0f));
            if (runtimeMat.HasProperty("_DryCoreColor"))
                runtimeMat.SetColor("_DryCoreColor", new Color(0.105f, 0.010f, 0.010f, 1.0f));
            if (runtimeMat.HasProperty("_DryEdgeColor"))
                runtimeMat.SetColor("_DryEdgeColor", new Color(0.200f, 0.018f, 0.016f, 1.0f));

            return runtimeMat;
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
            float ambientFloor = 0.36f)
        {
            WarmupBloodShaders();

            Shader shader = Shader.Find(LitBloodParticleShaderName)
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");

            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };

            // Warm dark arterial multiplier: Lit shader + SH + Flashlight spec produce rich wet crimson without neon glow.
            Color baseTint = new Color(0.94f, 0.84f, 0.84f, 0.98f);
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

        public static void ApplyOrganicSizeOverLifetime(ParticleSystem ps, float endScale = 0.78f)
        {
            if (ps == null)
                return;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0.0f, 0.82f, 0f, 2.4f),
                new Keyframe(0.14f, 1.00f, 0.2f, -0.15f),
                new Keyframe(1.0f, endScale, -0.35f, 0f)));
        }

        public static void ApplyAirDrag(ParticleSystem ps, float limitSpeed = 2.6f, float dampen = 0.16f)
        {
            if (ps == null)
                return;

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.separateAxes = true;
            lim.limitX = limitSpeed;
            lim.limitZ = limitSpeed;
            lim.limitY = 20.0f;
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
            return ComputeTileST(tileIndex, cols, rows, mirrorHorizontal: false);
        }

        public static Vector4 ComputeTileST(int tileIndex, int cols, int rows, bool mirrorHorizontal)
        {
            int safeCols = cols > 0 ? cols : 1;
            int safeRows = rows > 0 ? rows : 1;
            int total = safeCols * safeRows;
            int clamped = ((tileIndex % total) + total) % total;
            int col = clamped % safeCols;
            int rowTop = clamped / safeCols;
            float cellW = 1.0f / safeCols;
            float cellH = 1.0f / safeRows;
            float scaleX = mirrorHorizontal ? -cellW : cellW;
            float biasX = mirrorHorizontal ? (col + 1) * cellW : col * cellW;
            // Unity texture V=0 is bottom, so Row 0 (top row of PNG) maps to V = (rows - 1 - rowTop) * cellH.
            float biasY = (safeRows - 1 - rowTop) * cellH;
            return new Vector4(scaleX, cellH, biasX, biasY);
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
