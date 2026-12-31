# MASTER SPRINT PROMPT — P4-S07: URP 17.5 VolumeProfile Hygiene, Filmic Split-Toning, Selective HDR Bloom & Banding-Free Dithering

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity URP Post-Processing & Color Pipeline Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, HDR Enabled, Blue Noise dithering textures pre-bound in `PC_RPAsset.asset`, targeting macOS Metal and Windows D3D11/Vulkan).

During our repository audit of `Assets/LastSignal/Settings/Rendering/`, we discovered three production-impacting defects in the color/volume pipeline:
1. **Corrupted Test Artifacts in `DefaultVolumeProfile.asset`:** Contains orphaned Unity internal test components (`CopyPasteTestComponent2`, `CopyPasteTestComponent3`, `VolumeComponentSupportedEverywhere` with `m_Script: {fileID: 0}` missing script GUIDs, plus `TestAnimationCurveVolumeComponent`, `OasisFogVolumeComponent`, `OutlineVolumeComponent`). These throw missing-script warnings during builds and pollute the global URP Volume fallback stack.
2. **Dark-Scene 8-Bit Color Banding:** In our newly darkened enclosed bunker (`#06080B` fog + soft radial flashlight gradients), subtle staircase rings (color banding) appear unless **`UniversalAdditionalCameraData.dithering = true`** (using URP's built-in 64x64 Blue Noise texture) and **`stopNaN = true`** are explicitly enforced on the Base Camera!
3. **Missing Synty-Friendly Filmic Color Separation (`SplitToning` + High-Quality Selective Bloom):** Synty POLYGON flat-shaded concrete and metal look dramatically richer when shadows lean slightly cool slate while warm tactical highlights (`#FFEED6`) pop cleanly under ACES Tonemapping, and `Bloom.highQualityFiltering = true` ensures crisp haloing strictly around HDR emissives (`threshold >= 1.05`) without glowing matte walls.

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 3 files)
1. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/UrpLightingParityAuditTests.cs`
2. `Assets/LastSignal/Settings/Rendering/LightingProfiles/V_AshCreek_Production.asset`
3. `Assets/LastSignal/Settings/Rendering/LightingProfiles/VP_S033_PowerOff.asset`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset` *(SANITIZE via Editor authoring utility — remove all missing/test sub-assets)*
2. `Assets/LastSignal/Scripts/Runtime/Rendering/RenderPipelineAdapter.cs` *(MODIFY — enforce `dithering = true`, `stopNaN = true`, `allowHDR = true` on Base Camera)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLightingController.cs` *(MODIFY — enforce `dithering = true`, `stopNaN = true` inside `BindCameraForViaScripting`)*
4. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs` *(MODIFY — add `SanitizeDefaultVolumeProfile()`, add `SplitToning` + `highQualityFiltering` Bloom to `CreateOrUpdateProfile`)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/P4_S07_PostProcessingAndDithering_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT modify `PC_Renderer.asset` or `PC_RPAsset.asset` yet (Sprint **P4-S08**).
- Do NOT enable `MotionBlur` or heavy `FilmGrain` (keep tactical FPS sightlines razor-sharp; `FilmGrain` remains off / `0`).
- Do NOT break `UrpLightingParityAuditTests` (`ViaScripting` 0 steady-state polls, ACES Tonemapping, Bloom > 0.1f, Vignette active, `0 B/frame` GC).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `DefaultVolumeProfile.asset` Sanitization (`CoopS033LightingAuthoringMenu.SanitizeDefaultVolumeProfile()`)
Add `public static void SanitizeDefaultVolumeProfile()` to `CoopS033LightingAuthoringMenu` and invoke it automatically inside `BuildAndValidateS033Lighting()`:
1. Load `Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset`.
2. Inspect `profile.components` and all sub-assets returned by `AssetDatabase.LoadAllAssetsAtPath(DefaultVolumeProfilePath)`:
   - Remove every `null` reference in `profile.components`.
   - Remove every component whose type is null, whose namespace contains `Tests`, or whose name matches `CopyPasteTestComponent*`, `TestAnimationCurveVolumeComponent`, `VolumeComponentSupportedEverywhere`, `OasisFogVolumeComponent`, or `OutlineVolumeComponent`.
   - Destroy orphaned sub-assets cleanly via `Object.DestroyImmediate(subAsset, allowDestroyingAssets: true)` so ZERO ghost sub-assets remain inside the YAML file!
3. Guarantee a spotless neutral URP fallback baseline inside `DefaultVolumeProfile.asset`:
   - `Tonemapping`: `active = true`, `mode = TonemappingMode.ACES`.
   - `ColorAdjustments`: `active = true`, `postExposure = 0`, `contrast = 0`, `saturation = 0`, `colorFilter = Color.white`.
   - `Bloom`: `active = true`, `threshold = 1.10f`, `intensity = 0f` (neutral fallback until scene state Volume activates).
   - `Vignette`: `active = true`, `intensity = 0f`.
4. Mark dirty and call `AssetDatabase.SaveAssets()`.

### 3.2 Filmic `SplitToning` & Selective High-Quality HDR Bloom (`CoopS033LightingAuthoringMenu.CreateOrUpdateProfile`)
Extend `CreateOrUpdateProfile(string assetPath, ArenaLightingState state)`:
1. **Tonemapping:** `active = true`, `mode.overrideState = true`, `mode.value = TonemappingMode.ACES`.
2. **Bloom (Selective HDR Only):**
   - Pull `threshold`, `intensity`, `scatter` directly from `ArenaLightingDomain.GetProfileSpec(state)`.
   - Enable `bloom.highQualityFiltering.overrideState = true; bloom.highQualityFiltering.value = true;` (eliminates blocky firefly shimmer on distant red exit signs and Stalker eyes on PC!).
   - Set `bloom.clamp.overrideState = true; bloom.clamp.value = 65472f;`.
3. **SplitToning (Synty-Ready Contrast Separation):**
   - Add via `GetOrAddComponent<SplitToning>(profile)` (`active = true`, all 3 overrides enabled):
     - **`PowerOff`:** `shadows = new Color(0.11f, 0.15f, 0.21f, 1f)` (`#1C2636` cool bunker shadows), `highlights = new Color(1.00f, 0.93f, 0.84f, 1f)` (`#FFEED6` warm flashlight/amber highlights), `balance = -12f`.
     - **`PowerOn`:** `shadows = new Color(0.13f, 0.18f, 0.24f, 1f)`, `highlights = new Color(0.94f, 0.98f, 1.00f, 1f)`, `balance = 0f`.
     - **`Blackout`:** `shadows = new Color(0.09f, 0.12f, 0.19f, 1f)`, `highlights = new Color(0.98f, 0.92f, 0.82f, 1f)`, `balance = -16f`.
     - **`Exfil`:** `shadows = new Color(0.09f, 0.16f, 0.14f, 1f)`, `highlights = new Color(0.85f, 1.00f, 0.90f, 1f)`, `balance = -5f`.
4. **ColorAdjustments & Vignette:** Sync 100% from `ArenaLightingDomain.GetProfileSpec(state)` so Domain and serialized profiles stay single-source-of-truth.

### 3.3 Banding-Free Blue-Noise Dithering & NaN Guard (`RenderPipelineAdapter.cs` & `CoopLightingController.cs`)
1. In `RenderPipelineAdapter.ConfigureCameraVolumeViaScripting(Camera camera, Transform volumeTrigger)`:
   - Enforce `camera.allowHDR = true;`
   - Enforce `cameraData.renderPostProcessing = true;`
   - Enforce **`cameraData.dithering = true;`** *(eliminates dark-corridor 8-bit gradient banding using URP's Blue Noise matrix!)*
   - Enforce **`cameraData.stopNaN = true;`** *(prevents black-square NaN blooms from HDR emissives + additive beams on Metal/Vulkan!)*
2. Apply the exact same flags in `CoopLightingController.BindCameraForViaScripting(...)` so both Editor-authored and dynamically spawned cameras receive dithering and NaN protection automatically.
3. Run `CoopS033LightingAuthoringMenu.BuildAndValidateS033Lighting()` via Unity Editor to sanitize `DefaultVolumeProfile.asset`, regenerate all 5 lighting profiles, and save `CZ_Arena_AshCreek.unity`.

---

## 4. REQUIRED AUTOMATED TESTS (`P4_S07_PostProcessingAndDithering_PlayModeTests.cs`)
1. `DefaultVolumeProfile_HasZeroNullOrCorruptedTestComponents`: Loads `DefaultVolumeProfile.asset` and all its sub-assets via `AssetDatabase.LoadAllAssetsAtPath`, asserting zero `null` elements, zero missing scripts, zero `CopyPasteTestComponent*` / `TestAnimationCurve*` entries, and active `ACES Tonemapping`.
2. `AllLightingVolumeProfiles_ConfigureAcesHighQualityBloomAndSplitToning`: Loads `V_AshCreek_Production.asset` + all 4 `VP_S033_*.asset` profiles, asserts active `Tonemapping (ACES)`, active `Bloom` with `highQualityFiltering == true` and `threshold >= 0.85f`, active `SplitToning` with overrides enabled, and exact `ColorAdjustments.postExposure` parity with `ArenaLightingDomain.GetProfileSpec(...)`.
3. `CameraBinding_EnforcesDitheringStopNaNAndViaScriptingZeroGc`: Calls `RenderPipelineAdapter.ConfigureCameraVolumeViaScripting` and `CoopLightingController.BindCameraForViaScripting`, asserts `dithering == true`, `stopNaN == true`, `allowHDR == true`, `renderPostProcessing == true`, `0` steady-state volume polls, and `0L` GC delta across 60 frames.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 3 read-only files + target write files.
2. Implement sanitization + SplitToning + high-quality Bloom + dithering/stopNaN, run `BuildAndValidateS033Lighting()` in Unity Editor, and create `P4_S07_PostProcessingAndDithering_PlayModeTests.cs`.
3. Verify **0 missing-script warnings**, **0 C# compiler errors**.
4. Run and pass 100%: `P4_S07`, `UrpLightingParityAuditTests`, `S033`, `P3_S06`, `S034D`.
5. Report exact pass counts and STOP before Sprint P4-S08.
