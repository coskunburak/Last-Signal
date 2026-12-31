# MASTER SPRINT PROMPT — P2-S03: Production URP 17.5 Soft-Depth, View-Aware Volumetric Flashlight Shader

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity URP Shader & Graphics Programmer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+ `m_RenderingMode: 2`, `m_RequireDepthTexture: 1`, macOS Metal & Windows D3D11/Vulkan).

Your mission in **Sprint P2-S03** is to rewrite `Assets/LastSignal/Shaders/LastSignal_FlashlightCone.shader` (`"LastSignal/FlashlightCone"`) and unify the FP/TP cone mesh & materials so the flashlight beam achieves **Volumetric Light Beam (Asset Store)-grade atmospheric quality at $0 cost**, completely eliminating:
1. The **milky white haze clouding the 1P crosshair** (caused by `_Intensity = 0.85` raw additive blending with zero axial view-angle attenuation on `FpViewModelLayer`),
2. The **hard-edged translucent plastic funnel silhouette in 3P/Scene View** (caused by low `_FresnelPower = 1.55`, double-sided additive overdraw doubling brightness, missing `SampleSceneDepth` soft intersection, and zero atmospheric noise),
3. The **FP/TP mesh inconsistency** (`CoopTacticalFlashlightController` builds `7.5m / farRadius 1.15m` with a legacy `-2.5°` yaw hack, while `CoopDualRigFlashlightRouter` builds `6.5m / farRadius 1.55m`).

### Critical Dual-Rig Architecture Constraint (Do NOT Break!)
- `CoopDualRigIsolationPlayModeTests` explicitly asserts:
  - `IsFpConeActive == true && IsTpConeActive == false` in `LocalFirstPerson` mode (`FpVolumetricCone` on `FpViewModelLayer`, rendered by the URP **Overlay Camera**),
  - `IsFpConeActive == false && IsTpConeActive == true` in `LocalThirdPersonDebug` / `RemoteThirdPerson` modes (`TpVolumetricCone` on `DefaultWorldLayer`, rendered by the **Base Camera**).
- **CRITICAL METAL / OVERLAY CAMERA PITFALL:** The URP Overlay Camera (`ViewModelCamera`) clears depth before rendering `FpViewModelLayer`, so sampling `_CameraDepthTexture` inside an Overlay pass can read stale or mismatched depth! Therefore, the shader MUST accept a per-renderer `MaterialPropertyBlock` float **`_IsFirstPerson`** (`1.0` for `FpVolumetricCone`, `0.0` for `TpVolumetricCone`):
  - When `_IsFirstPerson > 0.5`: bypass `SampleSceneDepth` soft intersection (`softDepth = 1.0`), aggressively fade out the beam center along the camera's forward look axis (`_AxialFadeStrength = 0.82`), and scale down intensity via `_FirstPersonIntensityScale = 0.14` so the 1P player sees only a whisper-subtle peripheral volumetric sheen—**ZERO milky veil over the crosshair!**
  - When `_IsFirstPerson < 0.5`: run full reversed-Z safe `SampleSceneDepth` soft intersection (`_SoftDepthRange = 0.85m`), crisp Fresnel edge feathering (`_FresnelPower = 2.85`), 2-octave scrolling world-space dust noise, and gentle head-on glare protection—producing a **cinematic 3P & Co-op volumetric light beam**!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 3 test files)
1. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S034D_Volumetric_Flashlight_PlayModeTests.cs`
2. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopDualRigIsolationPlayModeTests.cs`
3. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopLightFeelPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Shaders/LastSignal_FlashlightCone.shader` *(REWRITE — URP 17.5 / Metal / D3D11 SRP-Batcher safe HLSL)*
2. `Assets/LastSignal/Materials/M_FlashlightVolumetricBeam.mat` *(UPDATE via Editor authoring menu)*
3. `Assets/LastSignal/Materials/M_FlashlightVolumetricCone.mat` *(UPDATE via Editor authoring menu)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` *(MODIFY — unified analytic-normal cone mesh, calibrated `DefaultConeBaseIntensity = 0.26f`, MPB property IDs)*
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` *(MODIFY — reuse unified cone mesh, set `_IsFirstPerson = 1f` on FP cone and `0f` on TP cone via MPB)*
6. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs` *(MODIFY — update `CreateOrUpdateSingleConeMaterial` with all calibrated shader defaults)*
7. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P2_S03_VolumetricBeamShader_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT implement `Physics.SphereCastNonAlloc` beam clamping or dust particles yet (Sprint **P2-S04**; only expose `_BeamClampUvMax` in shader & MPB!).
- Do NOT modify `ArenaLightingDomain.cs`, `CoopLightingController.cs`, `PC_Renderer.asset`, or `CZ_Arena_AshCreek.unity`.

---

## 3. DETAILED HLSL & C# SPECIFICATIONS

### 3.1 `LastSignal/FlashlightCone` Complete Shader Specification
Rewrite `Assets/LastSignal/Shaders/LastSignal_FlashlightCone.shader` with:

```hlsl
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
```

Mandatory HLSL Pass Implementation Rules:
1. **Tags & Blend State:**
   - `"RenderPipeline" = "UniversalPipeline"`, `"RenderType" = "Transparent"`, `"Queue" = "Transparent+10"`, `"IgnoreProjector" = "True"`
   - Pass `Tags { "LightMode" = "UniversalForward" }`
   - `Blend One One`, `ZWrite Off`, `ZTest LEqual`, `Cull Off`
   - Multiply final additive RGB by **`0.5h`** two-sided normalization so front+back faces of `Cull Off` do not double-brighten the beam while still allowing smooth camera entry inside the cone without popping!
2. **SRP Batcher & URP 17.5 / Metal Compatibility:**
   - `#pragma target 3.5`
   - `#pragma multi_compile_fog`
   - `#pragma multi_compile_instancing`
   - `#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"`
   - `#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"`
   - Put ALL 15 properties inside `CBUFFER_START(UnityPerMaterial) ... CBUFFER_END` (zero SRP Batcher breaks!).
   - Support `UNITY_VERTEX_INPUT_INSTANCE_ID`, `UNITY_SETUP_INSTANCE_ID(input);`, `UNITY_VERTEX_OUTPUT_STEREO`.
   - Zero Metal compiler warnings (no implicit `float4 -> float3` truncations, explicit `half`/`float` casts).
3. **Vertex Stage (`Vert`):**
   - Compute `VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);`
   - Compute `output.positionCS = posInputs.positionCS;`
   - Compute `output.positionWS = posInputs.positionWS;`
   - Compute `output.normalWS = TransformObjectToWorldNormal(input.normalOS);`
   - Compute `float3 posVS = TransformWorldToView(posInputs.positionWS); output.eyeDepth = -posVS.z;` *(Metal & D3D11 reversed-Z safe linear eye depth!)*
   - Compute `output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);`
   - Extract world beam forward vector once in vertex shader: `output.beamForwardWS = normalize(TransformObjectToWorldDir(float3(0.0, 0.0, 1.0)));`
4. **Fragment Stage (`Frag`) — 6-Factor Attenuation:**
   - **A. Fresnel Edge Feathering:**
     ```hlsl
     float3 camPosWS = GetCameraPositionWS();
     float3 toCamWS = camPosWS - input.positionWS;
     float camDist = length(toCamWS);
     float3 viewDirWS = toCamWS / max(camDist, 1e-4);
     float3 normalWS = normalize(input.normalWS);
     float ndotv = saturate(abs(dot(normalWS, viewDirWS)));
     float edgeSoftness = pow(ndotv, _FresnelPower);
     ```
   - **B. Clamped Longitudinal Falloff:**
     ```hlsl
     float clampMax = max(_BeamClampUvMax, 0.05);
     float normV = saturate(input.uv.y / clampMax);
     float clampClip = 1.0 - smoothstep(clampMax * 0.94, clampMax, input.uv.y);
     float nearOriginFade = smoothstep(_OriginStartUv, max(_OriginFadeEndUv, _OriginStartUv + 0.01), input.uv.y);
     float farLengthFade = pow(saturate(1.0 - normV), _LengthFadePower);
     ```
   - **C. Reversed-Z Safe Scene Depth Soft Intersection (Bypassed on 1P Overlay):**
     ```hlsl
     float isFp = step(0.5, _IsFirstPerson);
     float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
     float rawDepth = SampleSceneDepth(screenUV);
     float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
     float depthDiff = max(0.0, sceneEyeDepth - input.eyeDepth);
     float softDepth = saturate(depthDiff / max(_SoftDepthRange, 0.05));
     softDepth = lerp(softDepth, 1.0, isFp);
     ```
   - **D. 1P Axial Crosshair Protection vs 3P Side-View Clarity:**
     ```hlsl
     float3 beamFwd = normalize(input.beamForwardWS);
     float3 camFwdWS = normalize(-UNITY_MATRIX_V[2].xyz);
     float lookAlongBeam = saturate(dot(camFwdWS, beamFwd));
     float fpScale = (1.0 - smoothstep(0.60, 0.95, lookAlongBeam) * _AxialFadeStrength) * _FirstPersonIntensityScale;
     float tpHeadOn = 1.0 - smoothstep(0.92, 0.995, abs(dot(viewDirWS, beamFwd))) * 0.45;
     float viewWeight = lerp(tpHeadOn, fpScale, isFp);
     ```
   - **E. Pure-ALU 2-Octave World-Space Scrolling Dust Noise (0 Extra Textures!):**
     Implement a clean 3D lattice value-noise function `ValueNoise3D(float3 p)` using dot-sin/frac hash (Metal precision safe: wrap coords with `fmod` / `frac` before hashing so large world coordinates never lose precision!), evaluate 2 octaves drifting slowly along `input.positionWS * _NoiseScale + float3(0.0, -_Time.y * _NoiseScrollSpeed, _Time.y * _NoiseScrollSpeed * 0.45)`:
     ```hlsl
     float n1 = ValueNoise3D(noisePos);
     float n2 = ValueNoise3D(noisePos * 2.13 + float3(11.7, 5.3, 19.1));
     float dustNoise = n1 * 0.65 + n2 * 0.35;
     float noiseMod = lerp(1.0, 0.62 + 0.76 * dustNoise, _NoiseStrength);
     ```
   - **F. Near-Lens Fade + Additive Fog Attenuation:**
     ```hlsl
     float camNearFade = smoothstep(0.08, max(_NearFadeDistance, 0.10), camDist);
     // For additive blending, attenuate brightness by fog factor instead of mixing grey fog color
     float fogAtten = saturate(input.fogFactor);
     float atten = edgeSoftness * nearOriginFade * farLengthFade * clampClip * softDepth * camNearFade * viewWeight * noiseMod * fogAtten;
     half3 rgb = (half3)(_Color.rgb * (_Intensity * atten * 0.5));
     return half4(rgb, 1.0h);
     ```
     *(Note on `fogFactor` in URP: verify whether `ComputeFogFactor` returns `1 = near, 0 = far` for `Linear`/`Exp2` in Unity 6000.5 URP 17.5 `ShaderVariablesFunctions.hlsl`! In URP `MixFogColor` uses `ComputeFogIntensity(fogFactor)`—use `ComputeFogIntensity(input.fogFactor)` directly so `1.0 = no fog, 0.0 = full fog` across ALL fog modes: Linear, Exp, and Exp2!)*

---

### 3.2 Unified Analytic-Normal Segmented Cone Mesh
1. In `CoopTacticalFlashlightController.cs`, update `BuildVolumetricConeMesh` into a clean `public static Mesh BuildVolumetricConeMesh(float length = 8.0f, float nearRadius = 0.028f, float farRadius = 1.45f, int radialSegments = 32, int lengthSegments = 6)`:
   - Creates `(lengthSegments + 1) * (radialSegments + 1)` vertices from `z = 0.02f` to `z = length`, interpolating radius smoothly.
   - Assigns **analytic smooth outward frustum normals** directly:
     ```csharp
     float slopeZ = -(farRadius - nearRadius) / Mathf.Max(0.01f, length - 0.02f);
     Vector3 n = new Vector3(cos, sin, slopeZ).normalized;
     ```
     This completely eliminates the ugly shading seam at `u = 0 / 1` and guarantees smooth Fresnel interpolation across the full 8m length!
   - Remove the legacy `coneGo.transform.localRotation = Quaternion.Euler(0f, -2.5f, 0f);` hack—set `Quaternion.identity` so the cone is coaxial with the `SpotLight`.
2. Update `CoopDualRigFlashlightRouter.ResolveOrCreateConeMesh()` to call `CoopTacticalFlashlightController.BuildVolumetricConeMesh()` directly so FP and TP cones share identical geometry.

### 3.3 MaterialPropertyBlock & Editor Material Authoring Sync
1. Update `CoopTacticalFlashlightController.DefaultConeBaseIntensity = 0.26f;`.
2. Cache `ConeIsFirstPersonId = Shader.PropertyToID("_IsFirstPerson")` and `ConeClampUvMaxId = Shader.PropertyToID("_BeamClampUvMax")` in both `CoopTacticalFlashlightController` and `CoopDualRigFlashlightRouter`.
3. In `CoopDualRigFlashlightRouter.TickRouterImmediate()`:
   - On `_fpVolumetricCone`: set `_Color`, `_Intensity`, `_IsFirstPerson = 1.0f`, `_BeamClampUvMax = 1.0f` (hooked to actual clamp in P2-S04).
   - On `_tpVolumetricCone`: set `_Color`, `_Intensity`, `_IsFirstPerson = 0.0f`, `_BeamClampUvMax = 1.0f`.
4. Update `CoopS033LightingAuthoringMenu.CreateOrUpdateSingleConeMaterial(...)` to write all 15 calibrated properties and run `CoopS033LightingAuthoringMenu.BuildOrUpdateFlashlightConeMaterial()` via Unity Editor so `M_FlashlightVolumetricBeam.mat` and `M_FlashlightVolumetricCone.mat` are updated on disk.

---

## 4. REQUIRED AUTOMATED TESTS (`P2_S03_VolumetricBeamShader_PlayModeTests.cs`)
1. `FlashlightConeShader_CompilesAndSupportsSRPBatcherProperties`: Finds `"LastSignal/FlashlightCone"`, asserts `isSupported == true`, loads `M_FlashlightVolumetricBeam.mat` and `M_FlashlightVolumetricCone.mat`, verifies all new properties (`_FirstPersonIntensityScale`, `_SoftDepthRange`, `_AxialFadeStrength`, `_NoiseScale`, `_IsFirstPerson`, `_BeamClampUvMax`) exist, `_Intensity <= 0.35f`, `_FresnelPower >= 2.2f`.
2. `DualRigRouter_SetsIsFirstPersonPropertyBlock_WithoutCloningSharedMaterial`: Verifies `LocalFirstPerson` writes `_IsFirstPerson == 1f` on FP cone and `LocalThirdPersonDebug` writes `_IsFirstPerson == 0f` on TP cone while `ReferenceEquals(renderer.sharedMaterial, originalMat)` stays true.
3. `UnifiedConeMesh_HasSmoothUnitAnalyticNormals_AndValidLength`: Verifies vertex count, unit normals (`magnitude ~ 1f`), `uv.y` in `[0..1]`, bounds length `~8.0m`.
4. `VolumetricConeMPBUpdates_AllocateZeroBytesPerFrame`: 60 ticks -> `0L` GC delta.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 3 read-only test files + target write files.
2. Rewrite `LastSignal_FlashlightCone.shader`, update the 2 runtime controllers + `CoopS033LightingAuthoringMenu.cs`, run material authoring to update both `.mat` files, and create `P2_S03_VolumetricBeamShader_PlayModeTests.cs`.
3. Verify **0 shader errors/warnings on Metal/URP** and **0 C# compiler errors**.
4. Run and pass 100%: `P2_S03`, `S034D_PlayMode`, `CoopDualRigIsolation`, `CoopUnifiedDualRig`, `CoopLightFeel`.
5. Report exact results and STOP before Sprint P2-S04.
