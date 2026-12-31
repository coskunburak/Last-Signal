# MASTER SPRINT PROMPT — P4-S08: URP Forward+ SSAO Contact Grounding, Flashlight Shadow Bias Tuning & Cross-Quality Audit

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity URP Rendering & Performance Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+ `m_RenderingMode: 2`, macOS Metal & Windows D3D11/Vulkan).

Your mission in **Sprint P4-S08** is to tune `PC_Renderer.asset`, `PC_RPAsset.asset`, the tactical flashlight shadow precision, `VolumetricAdditionalLight` scattering harmony, and the unified `Low` / `Medium` / `High` quality tier matrix so low-poly Synty architectural corners, barricade slats, pillars, crates, and zombies look **razor-sharp and physically grounded**—while guaranteeing rock-solid 4-player Co-op performance.

### Verified Repository Audit Findings
1. **Weak SSAO Contact Grounding (`PC_Renderer.asset`):**
   - `ScreenSpaceAmbientOcclusion` is currently `Downsample: 1`, `Intensity: 0.5`, `DirectLightingStrength: 0.25`, `Radius: 0.35`, `BlurQuality: 0`. On flat-shaded Synty POLYGON meshes, low-intensity downsampled AO fails to darken wall-floor seams, pillar plinths, and crate undersides, leaving props looking slightly "pasted" onto the ground.
2. **Shadow Bias Peter-Panning & Over-Long Shadow Distance (`PC_RPAsset.asset` & `CoopTacticalFlashlightController.cs`):**
   - `PC_RPAsset.asset` sets `m_ShadowDistance: 130` for an enclosed `92m` arena (wasting shadow-map texel density far beyond playable walls!). Tightening `m_ShadowDistance` to `75` dramatically sharpens every shadow edge at lower GPU cost.
   - `CoopTacticalFlashlightController.cs` uses `shadowBias = 0.05f`, `shadowNormalBias = 0.40f`, `shadowNearPlane = 0.35f`. A `0.40f` normal bias causes thin wooden barricade planks (`LP_PlankWood`) and close crates to peter-pan (detached shadow gaps) under the flashlight!
3. **Volumetric Double-Hazing Balance:**
   - `CoopTacticalFlashlightController.DefaultVolumetricBaseScattering = 1.15f` drives `VolumetricAdditionalLight` (`com.cqf.urpvolumetricfog.runtime`) **simultaneously** with our custom `LastSignal/FlashlightCone` shader (P2-S03). Calibrating `DefaultVolumetricBaseScattering` to **`0.55f`** harmonizes both layers—giving genuine 3D world-space volumetric fog scatter in distant corridors without re-introducing milky haze near the 1P gun!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 3 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/ArenaLightingDomain.cs`
2. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/UrpLightingParityAuditTests.cs`
3. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S034D_Volumetric_Flashlight_PlayModeTests.cs`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Settings/Rendering/PC_Renderer.asset` *(MODIFY — Synty-calibrated SSAO settings)*
2. `Assets/LastSignal/Settings/Rendering/PC_RPAsset.asset` *(MODIFY — `m_ShadowDistance: 75`, verify depth/cookie/soft-shadow settings)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` *(MODIFY — calibrated shadow bias `0.025f`, normalBias `0.18f`, nearPlane `0.20f`, balanced `DefaultVolumetricBaseScattering = 0.55f`, shadow resolution tier sync on quality preset)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLightingController.cs` *(MODIFY — ensure `ApplyQualityPreset` sets local player shadow resolution tier `High (1024px)` on High, `Medium (512px)` on Medium, `None` on Low, and keeps remote players `Shadows.None`!)*
5. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs` *(MODIFY — mirror exact calibrated shadow bias/near-plane onto scene flashlight in `ConfigureScenePlayerViewModelAndFlashlight`)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P4_S08_SsaoShadowAndQuality_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT disable `DecalRendererFeature` or `VolumetricFogRendererFeature` on `PC_Renderer.asset`.
- Do NOT switch `m_RenderingMode` away from Forward+ (`2`).
- Do NOT change `TacticalFlashlightDomain.GetFogProfile(...)` constants (verified by `S034D_Volumetric_Flashlight_DomainTests`).
- Do NOT modify `Mobile_Renderer.asset` SSAO `Downsample` away from `1` (keep mobile lean).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `PC_Renderer.asset` — Synty-Calibrated SSAO Settings
Update the `ScreenSpaceAmbientOcclusion` feature (`m_Settings`) on `Assets/LastSignal/Settings/Rendering/PC_Renderer.asset`:
- `m_Active: 1`
- `AOMethod: 0` (Interleaved Gradient)
- `Downsample: 0` *(full-res crisp low-poly architectural creases on PC!)*
- `AfterOpaque: 0` *(applies into ambient lighting pass cleanly)*
- `Source: 1` (`DepthNormals` — reads sharp Synty faceted normals accurately!)
- `NormalSamples: 1` (`Medium`)
- `Intensity: 0.95` *(strong, grounded dark contact creases at pillar bases, crate stacks, and floor-wall junctions)*
- `DirectLightingStrength: 0.35` *(retains subtle crevice darkening even under direct flashlight beams)*
- `Radius: 0.52` *(wide enough to ground architectural corners without muddy halos)*
- `Samples: 1` (`Medium`)
- `BlurQuality: 1` (`Medium` bilateral blur — clean flat-shaded surfaces with zero noise speckle)
- `Falloff: 65` *(focuses precision inside playable bunker range)*

### 3.2 `PC_RPAsset.asset` — Shadow Texel Density & URP Invariants
Update & verify on `Assets/LastSignal/Settings/Rendering/PC_RPAsset.asset`:
- `m_ShadowDistance: 75` *(tightened from `130` for ~73% higher shadow texel density inside the enclosed bunker!)*
- Verify untouched invariants: `m_RequireDepthTexture: 1`, `m_RequireOpaqueTexture: 1`, `m_SupportsHDR: 1`, `m_SupportsLightCookies: 1`, `m_AdditionalLightsRenderingMode: 1`, `m_AdditionalLightShadowsSupported: 1`, `m_AdditionalLightsShadowmapResolution: 2048`, `m_AdditionalLightsShadowResolutionTierHigh: 1024`, `m_AdditionalLightsShadowResolutionTierMedium: 512`, `m_AdditionalLightsShadowResolutionTierLow: 256`, `m_SoftShadowsSupported: 1`, `m_SoftShadowQuality: 3`.

### 3.3 Flashlight Shadow Precision & Harmonized Volumetric Scattering
Update `CoopTacticalFlashlightController.cs` (and mirror in `CoopS033LightingAuthoringMenu.ConfigureScenePlayerViewModelAndFlashlight`):
- Add named constants:
  - `public const float DefaultShadowBias = 0.025f;`
  - `public const float DefaultShadowNormalBias = 0.18f;`
  - `public const float DefaultShadowNearPlane = 0.20f;`
- Update `public const float DefaultVolumetricBaseScattering = 0.55f;` *(harmonized with P2-S03 soft-depth volumetric beam shader—zero 1P double-haze!)*.
- Apply `DefaultShadowBias`, `DefaultShadowNormalBias`, and `DefaultShadowNearPlane` in `EnsureLightRigAndCookie()`.
- Inside `ApplyQualityPreset(LightingQualityPreset preset)`:
  - Store `_activeQualityPreset = preset;`
  - Set `_spotLight.shadows = spec.ShadowsEnabled ? LightShadows.Soft : LightShadows.None;`
  - Set `_urpLightData.additionalLightsShadowResolutionTier`:
    - `High` -> `UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh` (`1024px`)
    - `Medium` -> `UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium` (`512px`)
    - `Low` -> `UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow` (`256px`, shadows disabled)
  - Update `_bounceAllowedByQuality = preset != LightingQualityPreset.Low;`
  - Update `_volumetricLight.enabled = spec.VolumetricFogEnabled;`
  - Forward `_activeQualityPreset` cleanly to `_dustMotesPresenter`.

### 3.4 `CoopLightingController.cs` — 4-Player Shadow Budget Enforcement
Verify/update `CoopLightingController.ApplyQualityPreset(LightingQualityPreset preset)`:
- Iterates `_registeredFlashlights` (`0..3`):
  - Local player (`isLocal == true`): `Medium` -> `Soft` + `TierMedium`; `High` -> `Soft` + `TierHigh`; `Low` -> `None`.
  - Remote players (`isLocal == false`): ALWAYS `LightShadows.None` (strictly **1 shadow-casting player flashlight** across the entire 4-player Co-op squad, keeping GPU additional-light shadow cost constant at 1x regardless of player count!), while `spot.enabled == true` and `spot.intensity > 0f` remain guaranteed across all presets!
- Re-run `CoopS033LightingAuthoringMenu.BuildAndValidateS033Lighting()` and save `CZ_Arena_AshCreek.unity`.

---

## 4. REQUIRED AUTOMATED TESTS (`P4_S08_SsaoShadowAndQuality_PlayModeTests.cs`)
1. `UrpAssets_ConfigureSyntyCalibratedSsaoAndTightShadowDistance`: Inspects `PC_Renderer.asset` (via `SerializedObject` in `#if UNITY_EDITOR`) verifying SSAO active, `Intensity >= 0.85f`, `Radius >= 0.45f`, `Downsample == 0`; inspects `PC_RPAsset.asset` verifying `shadowDistance <= 80f`, `supportsCameraDepthTexture == true`, `supportsLightCookies == true`.
2. `FlashlightShadowCalibration_UsesTightBiasNormalBiasAndNearPlane`: Instantiates `CoopTacticalFlashlightController`, asserts `shadowBias <= 0.03f`, `shadowNormalBias <= 0.22f`, `shadowNearPlane <= 0.25f`, and `DefaultVolumetricBaseScattering <= 0.65f`.
3. `QualityTierMatrix_ScalesShadowTiersBounceDustAndVolumetricFog_WithZeroGc`: Cycles `Low -> Medium -> High -> Low` across `CoopLightingController` + `CoopTacticalFlashlightController` + `CoopVolumetricAtmosphereDirector`, verifying every tier rule and asserting `0L` GC bytes across 60 steady-state ticks.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 3 read-only files + target write files.
2. Apply `PC_Renderer.asset`, `PC_RPAsset.asset`, runtime, and authoring menu updates; re-run `BuildAndValidateS033Lighting()`.
3. Create and run `P4_S08_SsaoShadowAndQuality_PlayModeTests` + `UrpLightingParityAuditTests` + `S034D` + `S033` + `P4_S07` -> **100% green, 0 console errors**.
4. Deliver a concise **Sprint P4-S08 & Phase 4 Completion Report** and STOP before Phase 5.
