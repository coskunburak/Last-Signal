Shader "LastSignal/VFX/Ballistics/BulletImpactDBuffer"
{
    Properties
    {
        _BaseMap("Impact Albedo + Alpha (2x2 Atlas)", 2D) = "white" {}
        _NormalMap("Carved Crater Normal Map (2x2 Atlas)", 2D) = "bump" {}
        _MaskMap("R:Smoothness G:EmissiveCoreMask B:CavityAO A:Unused", 2D) = "white" {}
        _BaseColor("Surface Tint", Color) = (1.0, 1.0, 1.0, 1.0)
        _NormalStrength("Carved Depth Normal Strength", Range(0.0, 3.0)) = 1.85
        _SmoothnessMin("Pit/Dust Smoothness", Range(0.0, 1.0)) = 0.12
        _SmoothnessMax("Rim/Sheared Metal Smoothness", Range(0.0, 1.0)) = 0.85
        [HDR] _HeatGlowColor("Hot Ember / Arc Glow Color", Color) = (2.8, 0.95, 0.25, 1.0)
        _HeatGlowIntensity("Active Cooling Glow (0..1)", Range(0.0, 2.0)) = 0.0
        _AlphaCutoff("Edge Alpha Cutoff", Range(0.001, 0.5)) = 0.03
        _Opacity("Overall Opacity", Range(0.0, 1.0)) = 0.98
        [HideInInspector] _DrawOrder("Draw Order", Range(-50, 50)) = 10
        [HideInInspector] _DecalMeshBiasType("Decal Mesh Bias Type", Float) = 0
        [HideInInspector] _DecalMeshDepthBias("Decal Mesh Depth Bias", Float) = 0
        [HideInInspector] _DecalMeshViewBias("Decal Mesh View Bias", Float) = 0
        [HideInInspector] _DecalAngleFadeSupported("Decal Angle Fade Supported", Float) = 1
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRendering.hlsl"

    TEXTURE2D(_BaseMap);
    SAMPLER(sampler_BaseMap);
    TEXTURE2D(_NormalMap);
    SAMPLER(sampler_NormalMap);
    TEXTURE2D(_MaskMap);
    SAMPLER(sampler_MaskMap);

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        float4 _NormalMap_ST;
        float4 _MaskMap_ST;
        half4 _BaseColor;
        half _NormalStrength;
        half _SmoothnessMin;
        half _SmoothnessMax;
        half4 _HeatGlowColor;
        half _HeatGlowIntensity;
        half _AlphaCutoff;
        half _Opacity;
        float _DrawOrder;
        float _DecalMeshBiasType;
        float _DecalMeshDepthBias;
        float _DecalMeshViewBias;
        float _DecalAngleFadeSupported;
    CBUFFER_END

    UNITY_INSTANCING_BUFFER_START(Decal)
        UNITY_DEFINE_INSTANCED_PROP(half4x4, _NormalToWorld)
        UNITY_DEFINE_INSTANCED_PROP(float, _DecalLayerMaskFromDecal)
    UNITY_INSTANCING_BUFFER_END(Decal)

    struct Attributes
    {
        float4 positionOS : POSITION;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        UNITY_VERTEX_INPUT_INSTANCE_ID
        UNITY_VERTEX_OUTPUT_STEREO
    };

    struct BulletImpactSurfaceResult
    {
        half3 albedo;
        half3 normalTS;
        half smoothness;
        half emissiveMask;
        half cavityAO;
        half alpha;
    };

    Varyings Vert(Attributes input)
    {
        Varyings output = (Varyings)0;
        UNITY_SETUP_INSTANCE_ID(input);
        UNITY_TRANSFER_INSTANCE_ID(input, output);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
        output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
        return output;
    }

    BulletImpactSurfaceResult EvaluateBulletImpactSurface(float2 uv, half projectorFadeFactor)
    {
        BulletImpactSurfaceResult result;

        float2 baseUV = uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
        float2 normUV = uv * _NormalMap_ST.xy + _NormalMap_ST.zw;
        float2 maskUV = uv * _MaskMap_ST.xy + _MaskMap_ST.zw;

        half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV);
        half4 normalSample = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normUV);
        half4 maskSample = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, maskUV);

        half cavityAO = saturate(maskSample.b);
        half3 tintedAlbedo = baseSample.rgb * _BaseColor.rgb * lerp(0.14h, 1.0h, cavityAO);

        result.albedo = tintedAlbedo;
        result.normalTS = UnpackNormalScale(normalSample, _NormalStrength);
        result.smoothness = lerp(_SmoothnessMin, _SmoothnessMax, saturate(maskSample.r));
        result.emissiveMask = saturate(maskSample.g);
        result.cavityAO = cavityAO;
        result.alpha = saturate(baseSample.a * _BaseColor.a * _Opacity * projectorFadeFactor);
        return result;
    }
    ENDHLSL

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "PreviewType" = "Plane"
            "DisableBatching" = "False"
        }

        Pass
        {
            Name "DBufferProjector"
            Tags
            {
                "LightMode" = "DBufferProjector"
            }

            Blend 0 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            ColorMask RGBA
            ColorMask RGBA 1
            ColorMask RGBA 2
            Cull Front
            ZTest Greater
            ZWrite Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma exclude_renderers gles3 glcore
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment FragDBuffer
            #pragma multi_compile_instancing
            #pragma multi_compile _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            void FragDBuffer(Varyings input, OUTPUT_DBUFFER(outDBuffer))
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 positionCS = input.positionCS.xy;
                float rawDepth = LoadSceneDepth((uint2)positionCS);
                #if !UNITY_REVERSED_Z
                rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif

                float2 positionSS = FoveatedRemapNonUniformToLinearCS(input.positionCS.xy) * _ScreenSize.zw;
                float3 positionWS = ComputeWorldSpacePosition(positionSS, rawDepth, UNITY_MATRIX_I_VP);

                float3 positionDS = TransformWorldToObject(positionWS) * float3(1.0, -1.0, 1.0);
                float clipValue = 0.5 - Max3(abs(positionDS.x), abs(positionDS.y), abs(positionDS.z));
                clip(clipValue);

                half4x4 normalToWorld = UNITY_ACCESS_INSTANCED_PROP(Decal, _NormalToWorld);
                half angleFadeFactor = 1.0h;
                half2 angleFade = half2(normalToWorld[1][3], normalToWorld[2][3]);
                if (angleFade.y < 0.0h)
                {
                    half3 sceneNormalWS = normalize((half3)LoadSceneNormals((uint2)positionCS));
                    half3 decalNormalWS = half3(normalToWorld[0].z, normalToWorld[1].z, normalToWorld[2].z);
                    half dotAngle = dot(sceneNormalWS, decalNormalWS);
                    angleFadeFactor = saturate(angleFade.x + angleFade.y * (dotAngle * (dotAngle - 2.0h)));
                }

                half fadeFactor = saturate(normalToWorld[0][3]) * angleFadeFactor;
                float2 uvScale = float2(normalToWorld[3][0], normalToWorld[3][1]);
                float2 uvBias = float2(normalToWorld[3][2], normalToWorld[3][3]);
                float2 uv = (positionDS.xz + float2(0.5, 0.5)) * uvScale + uvBias;

                BulletImpactSurfaceResult surf = EvaluateBulletImpactSurface(uv, fadeFactor);
                clip(surf.alpha - _AlphaCutoff);

                DecalSurfaceData surfaceData;
                ZERO_INITIALIZE(DecalSurfaceData, surfaceData);
                surfaceData.baseColor = half4(surf.albedo, surf.alpha);
                surfaceData.normalWS = half4(normalize(mul((half3x3)normalToWorld, surf.normalTS)), surf.alpha);
                surfaceData.metallic = 0.0h;
                surfaceData.occlusion = surf.cavityAO;
                surfaceData.smoothness = surf.smoothness;
                surfaceData.MAOSAlpha = surf.alpha;

                ENCODE_INTO_DBUFFER(surfaceData, outDBuffer);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DecalProjectorForwardEmissive"
            Tags
            {
                "LightMode" = "DecalProjectorForwardEmissive"
            }

            Blend One One
            Cull Front
            ZTest Greater
            ZWrite Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma exclude_renderers gles3 glcore
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment FragForwardEmissive
            #pragma multi_compile_instancing
            #pragma multi_compile _ _DECAL_LAYERS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            half4 FragForwardEmissive(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                clip(_HeatGlowIntensity - 0.001h);

                float2 positionCS = input.positionCS.xy;
                float rawDepth = LoadSceneDepth((uint2)positionCS);
                #if !UNITY_REVERSED_Z
                rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif

                float2 positionSS = FoveatedRemapNonUniformToLinearCS(input.positionCS.xy) * _ScreenSize.zw;
                float3 positionWS = ComputeWorldSpacePosition(positionSS, rawDepth, UNITY_MATRIX_I_VP);

                float3 positionDS = TransformWorldToObject(positionWS) * float3(1.0, -1.0, 1.0);
                float clipValue = 0.5 - Max3(abs(positionDS.x), abs(positionDS.y), abs(positionDS.z));
                clip(clipValue);

                half4x4 normalToWorld = UNITY_ACCESS_INSTANCED_PROP(Decal, _NormalToWorld);
                half angleFadeFactor = 1.0h;
                half2 angleFade = half2(normalToWorld[1][3], normalToWorld[2][3]);
                if (angleFade.y < 0.0h)
                {
                    half3 sceneNormalWS = normalize((half3)LoadSceneNormals((uint2)positionCS));
                    half3 decalNormalWS = half3(normalToWorld[0].z, normalToWorld[1].z, normalToWorld[2].z);
                    half dotAngle = dot(sceneNormalWS, decalNormalWS);
                    angleFadeFactor = saturate(angleFade.x + angleFade.y * (dotAngle * (dotAngle - 2.0h)));
                }

                half fadeFactor = saturate(normalToWorld[0][3]) * angleFadeFactor;
                float2 uvScale = float2(normalToWorld[3][0], normalToWorld[3][1]);
                float2 uvBias = float2(normalToWorld[3][2], normalToWorld[3][3]);
                float2 uv = (positionDS.xz + float2(0.5, 0.5)) * uvScale + uvBias;

                BulletImpactSurfaceResult surf = EvaluateBulletImpactSurface(uv, fadeFactor);
                clip(surf.alpha - _AlphaCutoff);

                half3 emissive = _HeatGlowColor.rgb * (surf.emissiveMask * _HeatGlowIntensity * fadeFactor);
                return half4(emissive, 0.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DecalScreenSpaceProjector"
            Tags
            {
                "LightMode" = "DecalScreenSpaceProjector"
            }

            Blend SrcAlpha OneMinusSrcAlpha
            Cull Front
            ZTest Greater
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment FragScreenSpace
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/NormalReconstruction.hlsl"

            half3 EvaluateImpactLight(
                Light light,
                half3 albedo,
                half3 normalWS,
                half3 viewDirWS,
                half alpha2,
                half specStrengthScale)
            {
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                if (atten <= 0.0005h)
                    return half3(0.0h, 0.0h, 0.0h);

                half NdotL = saturate(dot(normalWS, light.direction));
                half3 lightCol = light.color * atten;

                half3 halfVec = SafeNormalize(light.direction + viewDirWS);
                half NdotH = saturate(dot(normalWS, halfVec));
                half VdotH = saturate(dot(viewDirWS, halfVec));

                float d = (float)NdotH * (float)NdotH * ((float)alpha2 - 1.0) + 1.0001;
                float specD = (float)alpha2 / (3.14159265 * d * d);
                half fresnel = 0.04h + 0.25h * pow(1.0h - VdotH, 4.0h);
                half spec = (half)clamp(specD * (float)fresnel * 0.08, 0.0, 2.5) * specStrengthScale * NdotL;

                return albedo * NdotL * lightCol + lightCol * spec;
            }

            half4 FragScreenSpace(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 positionCS = input.positionCS.xy;
                TransformScreenUV(positionCS, _ScreenSize.y);

                float rawDepth = LoadSceneDepth((uint2)positionCS);
                #if !UNITY_REVERSED_Z
                rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif

                half3 sceneNormalWS = half3(ReconstructNormalTap5(positionCS));

                float2 positionSS = FoveatedRemapNonUniformToLinearCS(input.positionCS.xy) * _ScreenSize.zw;
                float3 positionWS = ComputeWorldSpacePosition(positionSS, rawDepth, UNITY_MATRIX_I_VP);

                float3 positionDS = TransformWorldToObject(positionWS) * float3(1.0, -1.0, 1.0);
                float clipValue = 0.5 - Max3(abs(positionDS.x), abs(positionDS.y), abs(positionDS.z));
                clip(clipValue);

                half4x4 normalToWorld = UNITY_ACCESS_INSTANCED_PROP(Decal, _NormalToWorld);
                half angleFadeFactor = 1.0h;
                half2 angleFade = half2(normalToWorld[1][3], normalToWorld[2][3]);
                if (angleFade.y < 0.0h)
                {
                    half3 decalProjNormalWS = half3(normalToWorld[0].z, normalToWorld[1].z, normalToWorld[2].z);
                    half dotAngle = dot(sceneNormalWS, decalProjNormalWS);
                    angleFadeFactor = saturate(angleFade.x + angleFade.y * (dotAngle * (dotAngle - 2.0h)));
                }

                half fadeFactor = saturate(normalToWorld[0][3]) * angleFadeFactor;
                float2 uvScale = float2(normalToWorld[3][0], normalToWorld[3][1]);
                float2 uvBias = float2(normalToWorld[3][2], normalToWorld[3][3]);
                float2 uv = (positionDS.xz + float2(0.5, 0.5)) * uvScale + uvBias;

                BulletImpactSurfaceResult surf = EvaluateBulletImpactSurface(uv, fadeFactor);
                clip(surf.alpha - _AlphaCutoff);

                half3 decalNormalWS = normalize(mul((half3x3)normalToWorld, surf.normalTS));
                half3 finalNormalWS = SafeNormalize(lerp(sceneNormalWS, decalNormalWS, surf.alpha));
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);

                half roughness = max(0.06h, (1.0h - surf.smoothness) * (1.0h - surf.smoothness));
                half alpha2 = roughness * roughness;
                half specScale = lerp(0.15h, 1.25h, surf.smoothness);

                half3 sh = SampleSH(finalNormalWS) * surf.cavityAO;
                half3 litColor = surf.albedo * max(sh, half3(0.03h, 0.03h, 0.03h));

                float4 shadowCoord = float4(0.0, 0.0, 0.0, 0.0);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                shadowCoord = TransformWorldToShadowCoord(positionWS);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                litColor += EvaluateImpactLight(mainLight, surf.albedo, finalNormalWS, viewDirWS, alpha2, specScale);

                #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightsCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                #if defined(USE_CLUSTER_LIGHT_LOOP) || defined(_CLUSTER_LIGHT_LOOP)
                for (uint lightIdx = 0u; lightIdx < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIdx++)
                {
                    Light addLight = GetAdditionalLight(lightIdx, positionWS);
                    litColor += EvaluateImpactLight(addLight, surf.albedo, finalNormalWS, viewDirWS, alpha2, specScale);
                }
                #endif

                LIGHT_LOOP_BEGIN(additionalLightsCount)
                    Light addLight = GetAdditionalLight(lightIndex, positionWS);
                    litColor += EvaluateImpactLight(addLight, surf.albedo, finalNormalWS, viewDirWS, alpha2, specScale);
                LIGHT_LOOP_END
                #endif

                litColor += _HeatGlowColor.rgb * (surf.emissiveMask * _HeatGlowIntensity * fadeFactor);
                half fogCoord = InitializeInputDataFog(float4(positionWS, 1.0), 0.0);
                litColor = MixFog(litColor, fogCoord);
                return half4(litColor, surf.alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
