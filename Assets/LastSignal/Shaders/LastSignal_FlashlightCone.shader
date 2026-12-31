Shader "LastSignal/FlashlightCone"
{
    Properties
    {
        [HDR] _Color("Beam Color", Color) = (1.0, 0.953, 0.871, 1.0)
        _Intensity("Base Intensity (3P Reference)", Range(0.0, 2.0)) = 0.26
        _FirstPersonIntensityScale("1P Intensity Scale", Range(0.0, 1.0)) = 0.14
        _FresnelPower("Fresnel Edge Power", Range(0.5, 8.0)) = 2.85
        _LengthFadePower("Length Fade Power", Range(0.5, 5.0)) = 1.85
        _OriginStartUv("Muzzle Onset Start UV", Range(0.0, 0.25)) = 0.015
        _OriginFadeEndUv("Muzzle Onset End UV", Range(0.02, 0.40)) = 0.11
        _NearFadeDistance("Near Camera Fade (m)", Range(0.05, 2.5)) = 0.42
        _SoftDepthRange("Depth Soft Intersection (m)", Range(0.05, 3.0)) = 0.85
        _AxialFadeStrength("1P Axial Crosshair Fade", Range(0.0, 1.0)) = 0.82
        _NoiseScale("Atmospheric Dust Noise Scale", Range(0.1, 4.0)) = 0.85
        _NoiseStrength("Atmospheric Dust Noise Strength", Range(0.0, 0.75)) = 0.26
        _NoiseScrollSpeed("Atmospheric Dust Scroll Speed", Range(0.0, 1.5)) = 0.18
        _IsFirstPerson("Is First-Person Overlay Cone (0 or 1)", Range(0.0, 1.0)) = 0.0
        _BeamClampUvMax("Dynamic Clamped UV Max", Range(0.05, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "FlashlightVolumetricCone"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _FirstPersonIntensityScale;
                float _FresnelPower;
                float _LengthFadePower;
                float _OriginStartUv;
                float _OriginFadeEndUv;
                float _NearFadeDistance;
                float _SoftDepthRange;
                float _AxialFadeStrength;
                float _NoiseScale;
                float _NoiseStrength;
                float _NoiseScrollSpeed;
                float _IsFirstPerson;
                float _BeamClampUvMax;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 beamForwardWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float eyeDepth : TEXCOORD4;
                float fogFactor : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash31(float3 p3)
            {
                p3 = frac(p3 * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float ValueNoise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                float3 u = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0.0, 0.0, 0.0));
                float n100 = Hash31(i + float3(1.0, 0.0, 0.0));
                float n010 = Hash31(i + float3(0.0, 1.0, 0.0));
                float n110 = Hash31(i + float3(1.0, 1.0, 0.0));
                float n001 = Hash31(i + float3(0.0, 0.0, 1.0));
                float n101 = Hash31(i + float3(1.0, 0.0, 1.0));
                float n011 = Hash31(i + float3(0.0, 1.0, 1.0));
                float n111 = Hash31(i + float3(1.0, 1.0, 1.0));

                float nx00 = lerp(n000, n100, u.x);
                float nx10 = lerp(n010, n110, u.x);
                float nx01 = lerp(n001, n101, u.x);
                float nx11 = lerp(n011, n111, u.x);

                float nxy0 = lerp(nx00, nx10, u.y);
                float nxy1 = lerp(nx01, nx11, u.y);

                return lerp(nxy0, nxy1, u.z);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.beamForwardWS = normalize(TransformObjectToWorldDir(float3(0.0, 0.0, 1.0)));
                output.uv = input.uv;

                float3 posVS = TransformWorldToView(posInputs.positionWS);
                output.eyeDepth = -posVS.z;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 camPosWS = GetCameraPositionWS();
                float3 toCamWS = camPosWS - input.positionWS;
                float camDist = length(toCamWS);
                float3 viewDirWS = toCamWS / max(camDist, 1e-4);
                float3 normalWS = normalize(input.normalWS);

                // A. Fresnel edge feathering
                float ndotv = saturate(abs(dot(normalWS, viewDirWS)));
                float edgeSoftness = pow(ndotv, _FresnelPower);

                // B. Clamped longitudinal falloff
                float clampMax = max(_BeamClampUvMax, 0.05);
                float normV = saturate(input.uv.y / clampMax);
                float clampClip = 1.0 - smoothstep(clampMax * 0.94, clampMax, input.uv.y);
                float nearOriginFade = smoothstep(_OriginStartUv, max(_OriginFadeEndUv, _OriginStartUv + 0.01), input.uv.y);
                float farLengthFade = pow(saturate(1.0 - normV), _LengthFadePower);

                // C. Reversed-Z safe scene depth soft intersection (bypassed on 1P Overlay)
                float isFp = step(0.5, _IsFirstPerson);
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float depthDiff = max(0.0, sceneEyeDepth - input.eyeDepth);
                float softDepth = saturate(depthDiff / max(_SoftDepthRange, 0.05));
                softDepth = lerp(softDepth, 1.0, isFp);

                // D. 1P axial crosshair protection vs 3P side-view clarity
                float3 beamFwd = normalize(input.beamForwardWS);
                float3 camFwdWS = normalize(-UNITY_MATRIX_V[2].xyz);
                float lookAlongBeam = saturate(dot(camFwdWS, beamFwd));
                float fpScale = (1.0 - smoothstep(0.60, 0.95, lookAlongBeam) * _AxialFadeStrength) * _FirstPersonIntensityScale;
                float tpHeadOn = 1.0 - smoothstep(0.92, 0.995, abs(dot(viewDirWS, beamFwd))) * 0.45;
                float viewWeight = lerp(tpHeadOn, fpScale, isFp);

                // E. Pure-ALU 2-octave world-space scrolling dust noise (wrapped for Metal precision)
                float3 wrappedWS = fmod(input.positionWS, 128.0);
                float3 noisePos = wrappedWS * _NoiseScale + float3(0.0, -_Time.y * _NoiseScrollSpeed, _Time.y * _NoiseScrollSpeed * 0.45);
                float n1 = ValueNoise3D(noisePos);
                float n2 = ValueNoise3D(noisePos * 2.13 + float3(11.7, 5.3, 19.1));
                float dustNoise = n1 * 0.65 + n2 * 0.35;
                float noiseMod = lerp(1.0, 0.62 + 0.76 * dustNoise, _NoiseStrength);

                // F. Near-lens fade + two-sided additive normalization + fog attenuation
                float camNearFade = smoothstep(0.08, max(_NearFadeDistance, 0.10), camDist);
                float atten = edgeSoftness * nearOriginFade * farLengthFade * clampClip * softDepth * camNearFade * viewWeight * noiseMod;
                half3 rgb = (half3)(_Color.rgb * (_Intensity * atten * 0.5));
                rgb = MixFogColor(rgb, half3(0.0h, 0.0h, 0.0h), (half)input.fogFactor);
                return half4(rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
