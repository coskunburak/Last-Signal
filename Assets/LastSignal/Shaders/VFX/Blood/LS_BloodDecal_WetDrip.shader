Shader "LastSignal/VFX/Blood/WetDripDecal"
{
    Properties
    {
        _BaseMap("Floor/Impact Splatter Atlas (RGBA)", 2D) = "white" {}
        _WallDripAtlas("Wall Drip 2x2 Atlas (R:Splat G:DripRamp B:Bevel A:StreakMask)", 2D) = "white" {}
        _FreshCoreColor("Fresh Arterial Core Color", Color) = (0.260, 0.012, 0.014, 1.0)
        _FreshEdgeColor("Fresh Arterial Rim Color", Color) = (0.500, 0.024, 0.028, 1.0)
        _DryCoreColor("Coagulated Dry Core Color", Color) = (0.105, 0.010, 0.010, 1.0)
        _DryEdgeColor("Coagulated Dry Rim Color", Color) = (0.200, 0.018, 0.016, 1.0)
        _WetSmoothness("Fresh Wet Smoothness", Range(0.0, 1.0)) = 0.92
        _DrySmoothness("Coagulated Dry Smoothness", Range(0.0, 1.0)) = 0.24
        _DryProgress("Coagulation / Dry Progress (0=Wet, 1=Dry)", Range(0.0, 1.0)) = 0.0
        _EnableWallDrip("Enable Wall Gravity Drip Mode (0 or 1)", Range(0.0, 1.0)) = 0.0
        _DripProgress("Gravity Drip Reveal Progress (0..1)", Range(0.0, 1.0)) = 1.0
        _DripSoftness("Drip Leading Edge Softness", Range(0.01, 0.25)) = 0.08
        _MeniscusNormalStrength("Wet Edge Meniscus Normal Strength", Range(0.0, 2.5)) = 0.85
        _AlphaCutoff("Edge Alpha Cutoff", Range(0.001, 0.5)) = 0.04
        _Opacity("Overall Opacity", Range(0.0, 1.0)) = 0.96
        _AtlasGridSize("Atlas Grid Size (4 = 4x4)", Float) = 4.0
        _WarpStrength("World-Space UV Organic Warp", Range(0.0, 0.08)) = 0.026
        _WarpScale("World-Space Warp Frequency", Range(0.5, 12.0)) = 3.4
        _EdgeBreakupStrength("Micro-Spatter Edge Breakup", Range(0.0, 1.0)) = 0.42
        _DripMaxReach("Physics Surface-Tension Drip Reach (0=NoDrip, 1=Full)", Range(0.0, 1.0)) = 1.0
        _VelocitySkew("Horizontal Impact Velocity Skew (-0.6..+0.6)", Range(-0.6, 0.6)) = 0.0
        _OrganicSeedOffset("Per-Slot World Chaos Phase", Float) = 0.0
        [HideInInspector] _DrawOrder("Draw Order", Range(-50, 50)) = 0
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
    TEXTURE2D(_WallDripAtlas);
    SAMPLER(sampler_WallDripAtlas);

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        float4 _WallDripAtlas_ST;
        half4 _FreshCoreColor;
        half4 _FreshEdgeColor;
        half4 _DryCoreColor;
        half4 _DryEdgeColor;
        half _WetSmoothness;
        half _DrySmoothness;
        half _DryProgress;
        half _EnableWallDrip;
        half _DripProgress;
        half _DripSoftness;
        half _MeniscusNormalStrength;
        half _AlphaCutoff;
        half _Opacity;
        float _AtlasGridSize;
        float _WarpStrength;
        float _WarpScale;
        float _EdgeBreakupStrength;
        float _DripMaxReach;
        float _VelocitySkew;
        float _OrganicSeedOffset;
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

    struct WetDripSurfaceResult
    {
        half3 albedo;
        half3 normalTS;
        half smoothness;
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

    half3 ComputeMeniscusNormalTS(float2 uv, half thickness, half dry)
    {
        // Evaluate screen-space derivatives prior to alpha clip so 2x2 quad neighbors remain valid.
        float2 duvdx = ddx(uv);
        float2 duvdy = ddy(uv);
        float dhx = ddx((float)thickness);
        float dhy = ddy((float)thickness);

        float det = duvdx.x * duvdy.y - duvdx.y * duvdy.x;
        float2 gradUV = float2(0.0, 0.0);
        if (abs(det) > 1e-7)
        {
            float invDet = 1.0 / det;
            gradUV.x = (dhx * duvdy.y - dhy * duvdx.y) * invDet;
            gradUV.y = (dhy * duvdx.x - dhx * duvdy.x) * invDet;
        }

        gradUV = clamp(gradUV * 0.035, -1.5, 1.5);
        float strength = (float)_MeniscusNormalStrength * (1.0 - 0.65 * (float)dry);
        return normalize(half3((half)(-gradUV.x * strength), (half)(-gradUV.y * strength), 1.0h));
    }

    float LS_Hash31(float3 p)
    {
        p = frac(p * 0.1031);
        p += dot(p, p.yzx + 33.33);
        return frac((p.x + p.y) * p.z);
    }

    float LS_ValueNoise3D(float3 p)
    {
        float3 i = floor(p);
        float3 f = frac(p);
        f = f * f * (3.0 - 2.0 * f);

        float n000 = LS_Hash31(i + float3(0.0, 0.0, 0.0));
        float n100 = LS_Hash31(i + float3(1.0, 0.0, 0.0));
        float n010 = LS_Hash31(i + float3(0.0, 1.0, 0.0));
        float n110 = LS_Hash31(i + float3(1.0, 1.0, 0.0));
        float n001 = LS_Hash31(i + float3(0.0, 0.0, 1.0));
        float n101 = LS_Hash31(i + float3(1.0, 0.0, 1.0));
        float n011 = LS_Hash31(i + float3(0.0, 1.0, 1.0));
        float n111 = LS_Hash31(i + float3(1.0, 1.0, 1.0));

        float nx00 = lerp(n000, n100, f.x);
        float nx10 = lerp(n010, n110, f.x);
        float nx01 = lerp(n001, n101, f.x);
        float nx11 = lerp(n011, n111, f.x);
        float nxy0 = lerp(nx00, nx10, f.y);
        float nxy1 = lerp(nx01, nx11, f.y);
        return lerp(nxy0, nxy1, f.z);
    }

    WetDripSurfaceResult EvaluateWetDripBloodSurface(
        float2 localUV,
        float2 uvScale,
        float2 uvBias,
        float3 positionWS,
        half projectorFadeFactor)
    {
        WetDripSurfaceResult result;
        half finalMask;
        half thickness;

        float3 seedVec = float3(_OrganicSeedOffset * 1.37, _OrganicSeedOffset * 0.73, _OrganicSeedOffset * 1.91);
        float nWarp1 = LS_ValueNoise3D(positionWS * _WarpScale + seedVec);
        float nWarp2 = LS_ValueNoise3D(positionWS * (_WarpScale * 1.93) + seedVec + float3(17.3, 9.1, 23.7));
        float nMicro = LS_ValueNoise3D(positionWS * 18.5 + seedVec + float3(5.2, 13.8, 7.4));

        float isWall = step(0.5, (float)_EnableWallDrip);
        float upperZoneMask = smoothstep(0.35, 0.85, localUV.y);
        float2 skewedLocalUV = localUV;
        skewedLocalUV.x -= _VelocitySkew * upperZoneMask * (localUV.y - 0.42) * isWall;

        float2 warpDelta = (float2(nWarp1, nWarp2) - 0.5) * _WarpStrength;
        warpDelta.x *= lerp(1.0, 1.15, isWall);
        warpDelta.y *= lerp(1.0, 0.55, isWall);

        float2 warpedLocalUV = clamp(skewedLocalUV + warpDelta, 0.015, 0.985);
        float2 atlasUV = warpedLocalUV * uvScale + uvBias;

        if (_EnableWallDrip < 0.5h)
        {
            float2 floorUV = atlasUV * _BaseMap_ST.xy + _BaseMap_ST.zw;
            half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, floorUV);
            half rawMask = baseSample.a;
            half edgeBand = smoothstep(0.02h, 0.22h, rawMask) * (1.0h - smoothstep(0.38h, 0.68h, rawMask));
            finalMask = saturate(rawMask + (half)((nMicro - 0.44) * _EdgeBreakupStrength) * edgeBand);

            half packedHeight = max(baseSample.g, baseSample.b);
            half fallbackThick = smoothstep(0.08h, 0.72h, finalMask);
            thickness = saturate(
                lerp(fallbackThick, max(fallbackThick * 0.55h, packedHeight), step(0.15h, packedHeight))
                * (half)lerp(0.80, 1.18, nWarp2));
        }
        else
        {
            float2 wallUV = atlasUV * _WallDripAtlas_ST.xy + _WallDripAtlas_ST.zw;
            half4 dripSample = SAMPLE_TEXTURE2D(_WallDripAtlas, sampler_WallDripAtlas, wallUV);
            half impactSplat = dripSample.r;
            half dripRamp = dripSample.g;
            half bevelHeight = dripSample.b;
            half streakMask = dripSample.a;

            float columnReachJitter = lerp(0.55, 1.18, LS_ValueNoise3D(float3(positionWS.x * 2.8, positionWS.z * 2.8, _OrganicSeedOffset)));
            half effectiveDrip = (half)min((float)_DripProgress, saturate(_DripMaxReach * columnReachJitter));

            half softness = max(_DripSoftness, 0.01h);
            half dripReveal = smoothstep(dripRamp - softness, dripRamp + softness, effectiveDrip)
                            * smoothstep(0.0h, 0.03h, effectiveDrip)
                            * step(0.005h, effectiveDrip);
            half streakAlpha = streakMask * dripReveal;

            half beadWidth = max(softness * 1.4h, 0.02h);
            half beadDelta = (effectiveDrip - dripRamp) / beadWidth;
            half leadingBead = exp(-(beadDelta * beadDelta))
                             * streakMask
                             * step(0.04h, effectiveDrip)
                             * step(effectiveDrip, 0.96h)
                             * step(0.05h, (half)_DripMaxReach);

            half rawMask = saturate(max(impactSplat, streakAlpha + leadingBead * 0.28h));
            half edgeBand = smoothstep(0.02h, 0.22h, rawMask) * (1.0h - smoothstep(0.38h, 0.68h, rawMask));
            finalMask = saturate(rawMask + (half)((nMicro - 0.44) * _EdgeBreakupStrength) * edgeBand);
            thickness = saturate(max(bevelHeight * finalMask, leadingBead * 0.95h) * (half)lerp(0.80, 1.18, nWarp2));
        }

        half dry = saturate(_DryProgress);
        half3 freshCol = lerp(_FreshEdgeColor.rgb, _FreshCoreColor.rgb, thickness);
        half3 dryCol = lerp(_DryEdgeColor.rgb, _DryCoreColor.rgb, thickness);
        result.albedo = lerp(freshCol, dryCol, dry);

        half edgeDry = saturate(dry * (1.35h - 0.55h * thickness));
        result.smoothness = lerp(_WetSmoothness, _DrySmoothness, edgeDry);
        result.normalTS = ComputeMeniscusNormalTS(localUV, thickness, dry);
        result.alpha = saturate(finalMask * _Opacity * projectorFadeFactor);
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
                float2 localUV = positionDS.xz + float2(0.5, 0.5);

                WetDripSurfaceResult surf = EvaluateWetDripBloodSurface(localUV, uvScale, uvBias, positionWS, fadeFactor);
                clip(surf.alpha - _AlphaCutoff);

                DecalSurfaceData surfaceData;
                ZERO_INITIALIZE(DecalSurfaceData, surfaceData);
                surfaceData.baseColor = half4(surf.albedo, surf.alpha);
                surfaceData.normalWS = half4(normalize(mul((half3x3)normalToWorld, surf.normalTS)), surf.alpha);
                surfaceData.metallic = 0.0h;
                surfaceData.occlusion = 1.0h;
                surfaceData.smoothness = surf.smoothness;
                surfaceData.MAOSAlpha = surf.alpha;

                ENCODE_INTO_DBUFFER(surfaceData, outDBuffer);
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

            half3 EvaluateWetBloodLight(
                Light light,
                half3 albedo,
                half3 normalWS,
                half3 viewDirWS,
                half alpha2,
                half wetSpecScale)
            {
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                if (atten <= 0.0005h)
                    return half3(0.0h, 0.0h, 0.0h);

                half NdotL = saturate(dot(normalWS, light.direction));
                half3 rawLightCol = light.color * atten;
                // Preserve red saturation under cool floodlights so deep blood never shifts blue.
                half lightLuma = dot(rawLightCol, half3(0.299h, 0.587h, 0.114h));
                half3 balancedLight = lerp(lightLuma.xxx, rawLightCol, 0.55h);
                half3 compressedLight = balancedLight / (1.0h + balancedLight * 0.45h);

                half3 halfVec = SafeNormalize(light.direction + viewDirWS);
                half NdotH = saturate(dot(normalWS, halfVec));
                half VdotH = saturate(dot(viewDirWS, halfVec));

                float d = (float)NdotH * (float)NdotH * ((float)alpha2 - 1.0) + 1.0001;
                float specD = (float)alpha2 / (3.14159265 * d * d);
                half fresnel = 0.028h + 0.18h * pow(1.0h - VdotH, 4.0h);
                half specStrength = (half)clamp(specD * (float)fresnel * 0.085, 0.0, 2.2) * wetSpecScale * NdotL;

                half3 specTint = lerp(half3(1.0h, 0.90h, 0.88h), half3(0.95h, 0.25h, 0.26h), 0.35h);
                half3 diffuse = albedo * NdotL * 1.15h * compressedLight;
                half3 specular = min(specTint * compressedLight * specStrength, half3(1.65h, 0.95h, 0.95h));
                return diffuse + specular;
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
                float2 localUV = positionDS.xz + float2(0.5, 0.5);

                WetDripSurfaceResult surf = EvaluateWetDripBloodSurface(localUV, uvScale, uvBias, positionWS, fadeFactor);
                clip(surf.alpha - _AlphaCutoff);

                half3 decalNormalWS = normalize(mul((half3x3)normalToWorld, surf.normalTS));
                half3 finalNormalWS = SafeNormalize(lerp(sceneNormalWS, decalNormalWS, surf.alpha));
                half3 viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);

                half dry = saturate(_DryProgress);
                half roughness = max(0.08h, (1.0h - surf.smoothness) * (1.0h - surf.smoothness));
                half alpha2 = roughness * roughness;
                half wetSpecScale = lerp(1.0h, 0.14h, dry);

                // Desaturate skybox SH bias so unlit bunker floors never tint blood puddles navy blue.
                half3 rawSH = SampleSH(finalNormalWS);
                half shLuma = dot(rawSH, half3(0.299h, 0.587h, 0.114h));
                half3 bunkerSH = clamp(lerp(shLuma.xxx, rawSH, 0.22h), half3(0.06h, 0.06h, 0.06h), half3(0.38h, 0.38h, 0.38h));
                half3 litColor = surf.albedo * max(bunkerSH, half3(0.06h, 0.06h, 0.06h));

                float4 shadowCoord = float4(0.0, 0.0, 0.0, 0.0);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                shadowCoord = TransformWorldToShadowCoord(positionWS);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                litColor += EvaluateWetBloodLight(mainLight, surf.albedo, finalNormalWS, viewDirectionWS, alpha2, wetSpecScale);

                #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightsCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                #if defined(USE_CLUSTER_LIGHT_LOOP) || defined(_CLUSTER_LIGHT_LOOP)
                for (uint lightIdx = 0u; lightIdx < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIdx++)
                {
                    Light addLight = GetAdditionalLight(lightIdx, positionWS);
                    litColor += EvaluateWetBloodLight(addLight, surf.albedo, finalNormalWS, viewDirectionWS, alpha2, wetSpecScale);
                }
                #endif

                LIGHT_LOOP_BEGIN(additionalLightsCount)
                    Light addLight = GetAdditionalLight(lightIndex, positionWS);
                    litColor += EvaluateWetBloodLight(addLight, surf.albedo, finalNormalWS, viewDirectionWS, alpha2, wetSpecScale);
                LIGHT_LOOP_END
                #endif

                // Warm-clamp arterial specular against sky/floodlight overdrive while keeping natural wet gleam.
                litColor = max(litColor, surf.albedo * 0.055h);
                half fogCoord = InitializeInputDataFog(float4(positionWS, 1.0), 0.0);
                litColor = MixFog(litColor, fogCoord);
                return half4(litColor, surf.alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
