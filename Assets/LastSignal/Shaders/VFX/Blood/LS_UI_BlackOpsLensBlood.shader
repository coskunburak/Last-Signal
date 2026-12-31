Shader "LastSignal/UI/BlackOpsLensBlood"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _RimColor ("Meniscus Rim Color", Color) = (0.09, 0.003, 0.008, 1.0)
        _CoreColor ("Arterial Core Color", Color) = (0.42, 0.016, 0.022, 1.0)
        _LensGlintDir ("Lens Glint Direction", Vector) = (-0.55, 0.72, 0.42, 0.0)
        _MaxBlurTexels ("Optical Defocus Texels", Range(0.0, 18.0)) = 12.0
        _GlintStrength ("Wet Glint Strength", Range(0.0, 1.0)) = 0.12

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
            "RenderPipeline"="UniversalPipeline"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "BlackOpsLensBlood"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;
            float4 _ClipRect;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _RimColor;
                half4 _CoreColor;
                half4 _LensGlintDir;
                half _MaxBlurTexels;
                half _GlintStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 worldPositionXY : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            half ComputeUiClipAlpha(float2 worldPosXY, float4 clipRect, float2 maskSoftness)
            {
                float2 inside = step(clipRect.xy, worldPosXY) * step(worldPosXY, clipRect.zw);
                if (maskSoftness.x > 0.0 || maskSoftness.y > 0.0)
                {
                    float2 dist = min(worldPosXY - clipRect.xy, clipRect.zw - worldPosXY);
                    float2 factor = saturate(dist / max(maskSoftness, float2(1e-4, 1e-4)));
                    return (half)(factor.x * factor.y);
                }
                return (half)(inside.x * inside.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.worldPositionXY = input.positionOS.xy;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Per-slot channels packed via Image.color:
                // r = dryDissolve (0 fresh -> 1 evaporated), g = glintIntensity, b = defocus, a = masterAlpha
                half dryDissolve = saturate(input.color.r);
                half glintIntensity = saturate(input.color.g);
                half defocus = saturate(input.color.b);
                half masterAlpha = saturate(input.color.a);

                float2 quadOrigin = floor(input.uv * 2.0) * 0.5;
                float2 pad = _MainTex_TexelSize.xy * 2.0;
                float2 qMin = quadOrigin + pad;
                float2 qMax = quadOrigin + 0.5 - pad;
                float2 stepUV = _MainTex_TexelSize.xy * (3.5 + (float)defocus * (float)_MaxBlurTexels);
                float2 diagUV = stepUV * 0.70710678;

                half4 cCenter = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv, qMin, qMax));
                half4 cRight  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv + float2(stepUV.x, 0.0), qMin, qMax));
                half4 cLeft   = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv - float2(stepUV.x, 0.0), qMin, qMax));
                half4 cUp     = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv + float2(0.0, stepUV.y), qMin, qMax));
                half4 cDown   = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv - float2(0.0, stepUV.y), qMin, qMax));
                half4 cRU     = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv + diagUV, qMin, qMax));
                half4 cLU     = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv + float2(-diagUV.x, diagUV.y), qMin, qMax));
                half4 cRD     = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv + float2(diagUV.x, -diagUV.y), qMin, qMax));
                half4 cLD     = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(input.uv - diagUV, qMin, qMax));

                half3 softRgb = cCenter.rgb * 0.20h
                    + (cRight.rgb + cLeft.rgb + cUp.rgb + cDown.rgb) * 0.12h
                    + (cRU.rgb + cLU.rgb + cRD.rgb + cLD.rgb) * 0.08h;
                // Chromatic guard: keep wet lens blood strictly deep dark arterial crimson, never pink/white.
                softRgb.g = min(softRgb.g, softRgb.r * 0.14h);
                softRgb.b = min(softRgb.b, softRgb.r * 0.16h);

                half softAlpha = cCenter.a * 0.20h
                    + (cRight.a + cLeft.a + cUp.a + cDown.a) * 0.12h
                    + (cRU.a + cLU.a + cRD.a + cLD.a) * 0.08h;

                // Radial vignette falloff inside active 2x2 quadrant so edges feather seamlessly to zero (no sticker borders).
                float2 localUV = frac(input.uv * 2.0) * 2.0 - 1.0;
                half radialFeather = 1.0h - smoothstep(0.32h, 0.96h, (half)length(localUV));
                softAlpha *= radialFeather;

                // Organic Black Ops edge-inward evaporation: thin outer films vanish first, thick beads shrink cleanly.
                half dissolveCut = dryDissolve * 0.88h;
                half dissolvedAlpha = smoothstep(dissolveCut, dissolveCut + 0.24h, softAlpha);

                // Wet droplet surface normal from cross-tap alpha gradient for camera-coupled specular catchlights.
                half2 grad = half2(cRight.a - cLeft.a, cUp.a - cDown.a) * 3.5h;
                half3 dropNormal = normalize(half3(-grad.x, -grad.y, 1.0h));
                half3 glintDir = normalize(_LensGlintDir.xyz + half3(0.0h, 0.0h, 0.001h));
                half3 halfVec = normalize(glintDir + half3(0.0h, 0.0h, 1.0h));
                half spec = pow(saturate(dot(dropNormal, halfVec)), 36.0h);
                half specMask = glintIntensity * _GlintStrength * (1.0h - dryDissolve * 0.85h) * smoothstep(0.18h, 0.65h, softAlpha);
                half wetSpec = spec * specMask;

                half edgeFactor = smoothstep(0.08h, 0.52h, softAlpha);
                half3 arterialBody = max(softRgb * _CoreColor.rgb * 1.45h, softRgb * half3(0.88h, 0.68h, 0.70h));
                half3 finalRgb = lerp(_RimColor.rgb, arterialBody, edgeFactor) + half3(wetSpec * 0.85h, wetSpec * 0.18h, wetSpec * 0.20h);
                finalRgb *= _Color.rgb;

                half finalAlpha = saturate(dissolvedAlpha * masterAlpha * _Color.a + wetSpec * 0.25h * masterAlpha);

                #ifdef UNITY_UI_CLIP_RECT
                    finalAlpha *= ComputeUiClipAlpha(input.worldPositionXY, _ClipRect, float2(_UIMaskSoftnessX, _UIMaskSoftnessY));
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                    clip(finalAlpha - 0.001h);
                #endif

                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }

    Fallback "UI/Default"
}
