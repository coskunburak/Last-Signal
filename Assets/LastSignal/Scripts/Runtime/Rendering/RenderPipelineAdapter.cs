using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LastSignal.Rendering
{
    public enum PipelineKind
    {
        None = 0,
        URP = 1,
        Unknown = 2
    }

    /// <summary>
    /// URP 17.5.0 camera, shader and material integration (ADR-002 / HDRP permanently retired).
    /// </summary>
    public static class RenderPipelineAdapter
    {
        public const string UrpLitShaderName = "Universal Render Pipeline/Lit";
        public const string UrpTerrainLitShaderName = "Universal Render Pipeline/Terrain/Lit";

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public static PipelineKind ActivePipeline
        {
            get
            {
                RenderPipelineAsset current = QualitySettings.renderPipeline ? QualitySettings.renderPipeline : GraphicsSettings.currentRenderPipeline;
                if (!current) return PipelineKind.None;
                return current is UniversalRenderPipelineAsset ? PipelineKind.URP : PipelineKind.Unknown;
            }
        }

        public static bool IsURP => ActivePipeline == PipelineKind.URP;
        public static bool IsUrpActive => IsURP;

        public static Shader FindStandardLitShader() => Shader.Find(UrpLitShaderName);
        public static Shader FindTerrainLitShader() => Shader.Find(UrpTerrainLitShaderName);

        public static bool IsPipelineFamilyShader(Shader shader) =>
            shader && shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal);

        public static bool IsSupportedPipelineMaterial(Material m) =>
            m && m.shader && (m.GetTag("RenderPipeline", false, "") == "UniversalPipeline" || IsPipelineFamilyShader(m.shader));

        public static Color GetMaterialBaseColor(Material m)
        {
            if (!m) return Color.white;
            if (m.HasProperty(BaseColorId)) return m.GetColor(BaseColorId);
            if (m.HasProperty(LegacyColorId)) return m.GetColor(LegacyColorId);
            return Color.white;
        }

        public static float GetMaterialSmoothness(Material m)
        {
            if (!m) return 0.5f;
            if (m.HasProperty(SmoothnessId)) return m.GetFloat(SmoothnessId);
            if (m.HasProperty(GlossinessId)) return m.GetFloat(GlossinessId);
            return 0.5f;
        }

        public static void ApplyFixtureEmission(Renderer renderer, MaterialPropertyBlock block, Color color)
        {
            if (!renderer || block == null) return;
            var mat = renderer.sharedMaterial;
            if (!mat || !mat.HasProperty(EmissionColorId)) return;
            renderer.GetPropertyBlock(block);
            block.SetColor(EmissionColorId, color);
            renderer.SetPropertyBlock(block);
        }

        public static void ConfigureScopeCamera(GameObject cameraObject, int rendererIndex)
        {
            if (!cameraObject) return;
            var data = cameraObject.GetComponent<UniversalAdditionalCameraData>();
            if (!data) data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            if (rendererIndex >= 0) data.SetRenderer(rendererIndex);
        }

        public static void ConfigureInspectionCamera(Camera inspectionCamera)
        {
            if (!inspectionCamera) return;
            var data = inspectionCamera.GetComponent<UniversalAdditionalCameraData>();
            if (!data) data = inspectionCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
        }
    }
}
