Shader "LastSignal/FlashlightCone"
{
    Properties
    {
        [HDR] _Color("Beam Color", Color) = (1.0, 0.968, 0.915, 1.0)
        _Intensity("Intensity", Range(0.0, 2.0)) = 0.42
        _FresnelPower("Fresnel Edge Power", Range(0.5, 6.0)) = 1.55
        _LengthFadePower("Length Fade Power", Range(0.5, 4.0)) = 1.35
        _NearFadeDistance("Near Camera Fade (m)", Range(0.05, 1.5)) = 0.14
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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _FresnelPower;
                float _LengthFadePower;
                float _NearFadeDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 viewDirWS = normalize(GetCameraPositionWS() - input.positionWS);
                float3 normalWS = normalize(input.normalWS);

                // Soft Fresnel rolloff toward grazing edges of the beam cylinder/cone
                float ndotv = saturate(abs(dot(normalWS, viewDirWS)));
                float edgeSoftness = pow(ndotv, _FresnelPower);

                // Smooth near-muzzle onset and gradual longitudinal fade down the corridor
                float nearOriginFade = smoothstep(0.0, 0.06, input.uv.y);
                float farLengthFade = pow(saturate(1.0 - input.uv.y), _LengthFadePower);

                // Protect against clipping or harsh alpha right next to camera lens
                float camDist = length(GetCameraPositionWS() - input.positionWS);
                float camNearFade = smoothstep(0.05, max(_NearFadeDistance, 0.06), camDist);

                float attenuation = edgeSoftness * nearOriginFade * farLengthFade * camNearFade;
                half3 rgb = _Color.rgb * (_Intensity * attenuation);
                return half4(rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
