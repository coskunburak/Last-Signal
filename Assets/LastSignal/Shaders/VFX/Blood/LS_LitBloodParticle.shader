Shader "LastSignal/VFX/Blood/LitParticle"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.84, 0.065, 0.072, 0.98)
        _DarkCoreColor("Dark Core Color", Color) = (0.14, 0.01, 0.014, 1.0)
        _Smoothness("Wet Smoothness", Range(0.0, 1.0)) = 0.86
        _AmbientFloor("Ambient Floor", Range(0.0, 0.5)) = 0.36
        _SoftParticlesFarFadeDistance("Depth Fade Distance", Float) = 0.025
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.01
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _DarkCoreColor;
                half _Smoothness;
                half _AmbientFloor;
                half _SoftParticlesFarFadeDistance;
                half _Cutoff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                half fogCoord : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                output.color = input.color;
                output.fogCoord = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half3 EvaluateBloodLight(Light light, half3 albedo, half3 n, half3 viewDirWS, half specExp, half smoothness)
            {
                half ndotl = saturate(dot(n, light.direction) * 0.5h + 0.5h);
                half3 halfVec = SafeNormalize(light.direction + viewDirWS);
                half ndoth = saturate(dot(n, halfVec));
                half spec = pow(ndoth, specExp) * 0.16h * smoothness;
                half3 rawLightCol = light.color * (light.distanceAttenuation * light.shadowAttenuation);
                half3 compressedLight = rawLightCol / (1.0h + rawLightCol * 1.15h);
                half3 crimsonSpec = half3(0.95h, 0.32h, 0.35h) * spec;
                return (albedo * ndotl + crimsonSpec) * compressedLight;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);

                // Organic alpha erosion as particle vertex alpha fades out over lifetime
                half lifeAlpha = saturate(input.color.a);
                half erodeThreshold = (1.0h - lifeAlpha) * 0.78h;
                half erodedAlpha = smoothstep(erodeThreshold, erodeThreshold + 0.28h, tex.a);
                half outAlpha = saturate(erodedAlpha * _BaseColor.a * saturate(lifeAlpha * 1.35h));

                // Soft scene depth fade so cards never slice sharply through walls/floors
                if (_SoftParticlesFarFadeDistance > 0.001h)
                {
                    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    float rawDepth = SampleSceneDepth(screenUV);
                    float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                    float partEyeDepth = input.positionCS.w;
                    half depthFade = saturate((sceneEyeDepth - partEyeDepth) / _SoftParticlesFarFadeDistance);
                    outAlpha *= depthFade;
                }

                clip(outAlpha - _Cutoff);

                half3 rawBlood = tex.rgb * _BaseColor.rgb * input.color.rgb;
                // Chromatic arterial guard so bright atlas highlights never turn white or pastel pink under strong flashlights.
                rawBlood.g = min(rawBlood.g, rawBlood.r * 0.14h);
                rawBlood.b = min(rawBlood.b, rawBlood.r * 0.16h);
                half coreWeight = saturate(tex.a * 1.15h - 0.35h);
                half3 albedo = lerp(rawBlood, min(rawBlood, _DarkCoreColor.rgb * 1.65h), coreWeight * 0.42h);

                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 n = SafeNormalize(input.normalWS);
                if (dot(n, viewDirWS) < 0.0h)
                    n = -n;

                // Perturb normal via local dome curvature instead of snapping flatly toward the flashlight beam.
                half2 localDome = (half2)frac(input.uv * 4.0) * 2.0h - 1.0h;
                n = SafeNormalize(lerp(n, viewDirWS, 0.12h) + half3(localDome.x, localDome.y, 0.0h) * 0.35h);

                half smoothness = saturate(_Smoothness);
                half specExp = lerp(36.0h, 96.0h, smoothness);

                // Clamped ambient light keeps blood dark burgundy in unlit rooms instead of neon red
                half3 sh = max(SampleSH(n), _AmbientFloor.xxx);
                half3 ambientFloorColor = albedo * _AmbientFloor;
                half3 litColor = albedo * min(sh, half3(0.45h, 0.45h, 0.45h));

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                litColor += EvaluateBloodLight(mainLight, albedo, n, viewDirWS, specExp, smoothness);

                #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightsCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                #if USE_CLUSTER_LIGHT_LOOP
                for (uint lightIdx = 0u; lightIdx < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIdx++)
                {
                    Light addLight = GetAdditionalLight(lightIdx, input.positionWS);
                    litColor += EvaluateBloodLight(addLight, albedo, n, viewDirWS, specExp, smoothness);
                }
                #endif

                LIGHT_LOOP_BEGIN(additionalLightsCount)
                    Light addLight = GetAdditionalLight(lightIndex, input.positionWS);
                    litColor += EvaluateBloodLight(addLight, albedo, n, viewDirWS, specExp, smoothness);
                LIGHT_LOOP_END
                #endif

                // Glossy wet arterial Fresnel rim highlight so airborne streams gleam dark wet crimson in dim rooms
                half fresnel = pow(1.0h - saturate(dot(n, viewDirWS)), 2.4h) * smoothness * 0.24h;
                litColor += half3(0.72h, 0.065h, 0.075h) * fresnel;

                // Bloom-safe arterial ceiling: preserve wet dark arterial crimson at point-blank flashlight range.
                litColor = max(litColor, ambientFloorColor);
                litColor = min(litColor, half3(0.76h, 0.095h, 0.105h));

                litColor = MixFog(litColor, input.fogCoord);
                return half4(litColor, outAlpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
