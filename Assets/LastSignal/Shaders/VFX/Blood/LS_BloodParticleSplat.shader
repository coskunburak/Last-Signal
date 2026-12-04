Shader "LastSignal/VFX/Blood/ParticleSplat"
{
    Properties
    {
        _FlatColor("Flat Color", Range(0, 1)) = 0
        _Metallic("Metallic", Float) = 0
        _Smoothness("Smoothness", Float) = 1
        _EmissionMultiply("Emission Multiply", Float) = 0
        _OpacityMultiply("Opacity Multiply", Float) = 1
        _DepthFade("Depth Fade", Float) = 0
        [Header(LUT)] _LUT("LUT", 2D) = "white" {}
        _LUTAmplitude("LUT Amplitude", Float) = 1
        _LUTOffset("LUT Offset", Float) = 0
        _LUTSpeed("LUT Speed", Float) = 0
        _LUTHueShift("LUT Hue Shift", Float) = 0
        _LUTHueShiftSpeed("LUT Hue Shift Speed", Float) = 0
        _LUTDesaturate("LUT Desaturate", Range(0, 1)) = 0
        _LUTValueIntensity("LUT Value Intensity", Float) = 1
        [ToggleUI] _LUTErodes("LUT Erodes", Float) = 0
        [ToggleUI] _LUTErodesMasks("LUT Erodes Masks", Float) = 0
        [ToggleUI] _LUTInvert("LUT Invert", Float) = 0
        [Header(Normal)] _NormalTexture("Normal Texture", 2D) = "white" {}
        _NormalIntensity("Normal Intensity", Float) = 1
        [Header(Distortion)] _DistortionTexture("Distortion Texture", 2D) = "white" {}
        _NoiseDistortionUVS("Noise Distortion UV S", Vector) = (1, 1, 0, 0)
        _NoiseDistortionUVPan("Noise Distortion UV Pan", Vector) = (0, 0, 0, 0)
        _DistortionIntensity("Distortion Intensity", Float) = 0.1
        [Header(Erosion)] _ErosionTexture("Erosion Texture", 2D) = "white" {}
        _ErosionUVS("Erosion UV S", Vector) = (1, 1, 0, 0)
        _ErosionUVPan("Erosion UV Pan", Vector) = (0, 0, 0, 0)
        _ErosionIntensity("Erosion Intensity", Float) = 0
        _ErosionSmoothness("Erosion Smoothness", Float) = 1
        [Header(Opacity Mask)] _OpacityMask("Opacity Mask", 2D) = "white" {}
        _OpacityMaskErosion("Opacity Mask Erosion", Float) = 0
        _OpacityMaskErosionSmoothness("Opacity Mask Erosion Smoothness", Float) = 1
        [Header(Render State)] _Cull("Cull", Float) = 2
        _Src("Src", Float) = 5
        _Dst("Dst", Float) = 10
        _ZWrite("ZWrite", Float) = 0
        _ZTest("ZTest", Float) = 4
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst], One OneMinusSrcAlpha
            ZWrite [_ZWrite]
            ZTest [_ZTest]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex UrpVert
            #pragma fragment UrpFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/LastSignal/Shaders/VFX/Blood/LS_BloodParticleSplatCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 uv : TEXCOORD2;
                float fogCoord : TEXCOORD3;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings UrpVert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                o.color = v.color;
                return o;
            }

            half4 UrpFrag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                float depthFade01 = 1.0;
                if (_DepthFade > 0.0)
                {
                    float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    float rawDepth = SampleSceneDepth(screenUV);
                    float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                    depthFade01 = saturate((sceneEyeDepth - i.positionCS.w) / _DepthFade);
                }

                LS_BloodSplatSample splat = LS_EvaluateBloodSplat(i.uv, i.color, depthFade01, _Time.y);
                clip(splat.alpha - 0.002);

                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 geometricNormal = SafeNormalize(i.normalWS);
                geometricNormal = dot(geometricNormal, viewDirWS) < 0.0 ? -geometricNormal : geometricNormal;
                float3 perturbedNormal = LS_BloodSplatPerturbNormal(geometricNormal, i.positionWS, i.uv.xy, splat.normalTS);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = perturbedNormal;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = i.fogCoord;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.bakedGI = SampleSH(perturbedNormal);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = splat.baseColor;
                surfaceData.metallic = saturate(_Metallic);
                surfaceData.smoothness = saturate(_Smoothness);
                surfaceData.normalTS = float3(0, 0, 1);
                surfaceData.emission = splat.baseColor * _EmissionMultiply;
                surfaceData.occlusion = 1.0;
                surfaceData.alpha = splat.alpha;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = splat.alpha;
                return color;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
