using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC cached asset loader for bullet impact DBuffer decals and cooling emissive material instances.
    /// </summary>
    public static class CoopBulletImpactAssetLibrary
    {
        public const string BulletImpactShaderName = "LastSignal/VFX/Ballistics/BulletImpactDBuffer";
        public const string FallbackDecalShaderName = "Shader Graphs/Decal";

        public const string ConcreteMaterialResourcePath = "VFX/Ballistics/M_LS_BulletImpact_Concrete";
        public const string MetalMaterialResourcePath = "VFX/Ballistics/M_LS_BulletImpact_Metal";
        public const string WoodMaterialResourcePath = "VFX/Ballistics/M_LS_BulletImpact_Wood";
        public const string SpecialBlastMaterialResourcePath = "VFX/Ballistics/M_LS_BulletImpact_SpecialBlast";
        public const string GlassMaterialResourcePath = "VFX/Ballistics/M_LS_BulletImpact_GlassCrack";

        public static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        public static readonly int NormalMapId = Shader.PropertyToID("_NormalMap");
        public static readonly int MaskMapId = Shader.PropertyToID("_MaskMap");
        public static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        public static readonly int NormalStrengthId = Shader.PropertyToID("_NormalStrength");
        public static readonly int SmoothnessMinId = Shader.PropertyToID("_SmoothnessMin");
        public static readonly int SmoothnessMaxId = Shader.PropertyToID("_SmoothnessMax");
        public static readonly int HeatGlowColorId = Shader.PropertyToID("_HeatGlowColor");
        public static readonly int HeatGlowIntensityId = Shader.PropertyToID("_HeatGlowIntensity");
        public static readonly int AlphaCutoffId = Shader.PropertyToID("_AlphaCutoff");
        public static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        public static readonly int DrawOrderId = Shader.PropertyToID("_DrawOrder");

        private static Shader _bulletImpactShader;
        private static Shader _fallbackDecalShader;
        private static Material _concreteTemplate;
        private static Material _metalTemplate;
        private static Material _woodTemplate;
        private static Material _specialBlastTemplate;
        private static Material _glassTemplate;

        private static bool _loadedShader;
        private static bool _loadedConcrete;
        private static bool _loadedMetal;
        private static bool _loadedWood;
        private static bool _loadedSpecial;
        private static bool _loadedGlass;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCaches()
        {
            _bulletImpactShader = null;
            _fallbackDecalShader = null;
            _concreteTemplate = null;
            _metalTemplate = null;
            _woodTemplate = null;
            _specialBlastTemplate = null;
            _glassTemplate = null;

            _loadedShader = false;
            _loadedConcrete = false;
            _loadedMetal = false;
            _loadedWood = false;
            _loadedSpecial = false;
            _loadedGlass = false;
        }

        public static Shader GetBulletImpactShader()
        {
            if (!_loadedShader)
            {
                _loadedShader = true;
                _bulletImpactShader = Shader.Find(BulletImpactShaderName);
                if (_bulletImpactShader == null)
                {
                    _fallbackDecalShader = Shader.Find(FallbackDecalShaderName);
                    _bulletImpactShader = _fallbackDecalShader;
                }
            }
            return _bulletImpactShader;
        }

        public static Material GetTemplateMaterial(BallisticSurfaceKind surface, bool isSpecialBlast = false)
        {
            if (isSpecialBlast)
            {
                if (!_loadedSpecial)
                {
                    _loadedSpecial = true;
                    _specialBlastTemplate = Resources.Load<Material>(SpecialBlastMaterialResourcePath);
                }
                if (_specialBlastTemplate != null)
                    return _specialBlastTemplate;
            }

            switch (surface)
            {
                case BallisticSurfaceKind.Metal:
                    if (!_loadedMetal)
                    {
                        _loadedMetal = true;
                        _metalTemplate = Resources.Load<Material>(MetalMaterialResourcePath);
                    }
                    return _metalTemplate;

                case BallisticSurfaceKind.Wood:
                    if (!_loadedWood)
                    {
                        _loadedWood = true;
                        _woodTemplate = Resources.Load<Material>(WoodMaterialResourcePath);
                    }
                    return _woodTemplate;

                case BallisticSurfaceKind.Glass:
                    if (!_loadedGlass)
                    {
                        _loadedGlass = true;
                        _glassTemplate = Resources.Load<Material>(GlassMaterialResourcePath);
                    }
                    return _glassTemplate;

                case BallisticSurfaceKind.Concrete:
                case BallisticSurfaceKind.Asphalt:
                case BallisticSurfaceKind.Plaster:
                case BallisticSurfaceKind.Dirt:
                default:
                    if (!_loadedConcrete)
                    {
                        _loadedConcrete = true;
                        _concreteTemplate = Resources.Load<Material>(ConcreteMaterialResourcePath);
                    }
                    return _concreteTemplate;
            }
        }

        public static Material CreateCoolingEmissiveMaterialInstance(
            string instanceName,
            BallisticSurfaceKind surface,
            bool isSpecialBlast = false)
        {
            Material template = GetTemplateMaterial(surface, isSpecialBlast);
            if (template != null)
            {
                var inst = new Material(template)
                {
                    name = instanceName,
                    hideFlags = HideFlags.DontSave
                };
                return inst;
            }

            Shader shader = GetBulletImpactShader();
            if (shader == null)
                return null;

            return new Material(shader)
            {
                name = instanceName,
                hideFlags = HideFlags.DontSave
            };
        }

        public static void PrewarmAll()
        {
            GetBulletImpactShader();
            GetTemplateMaterial(BallisticSurfaceKind.Concrete, isSpecialBlast: false);
            GetTemplateMaterial(BallisticSurfaceKind.Metal, isSpecialBlast: false);
            GetTemplateMaterial(BallisticSurfaceKind.Wood, isSpecialBlast: false);
            GetTemplateMaterial(BallisticSurfaceKind.Glass, isSpecialBlast: false);
            GetTemplateMaterial(BallisticSurfaceKind.Concrete, isSpecialBlast: true);
        }
    }
}
