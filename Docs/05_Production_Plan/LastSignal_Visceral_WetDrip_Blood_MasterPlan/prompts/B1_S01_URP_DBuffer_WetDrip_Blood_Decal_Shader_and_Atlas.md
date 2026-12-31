# MASTER SPRINT PROMPT — B1-S01: URP 17.5 DBuffer Wet & Gravity-Dripping Blood Decal Shader, Procedural 2-Channel Atlas & Matte-Sticker Fix

## UNITY MCP EXECUTION PROTOCOL (LIVE EDITOR CONNECTED)
- A **live Unity 6000.5.0f1 Editor** instance is open with the **Unity MCP server running and connected**.
- **NEVER** launch a second Unity process via CLI (`-batchmode`) — it will fail due to the open Unity project lock.
- Perform ALL Unity Editor actions **directly via connected Unity MCP tools**:
  1. Write/modify all C# scripts, HLSL shaders, and test files on disk first (minimize repeated Domain Reloads while Auto Refresh is paused).
  2. Trigger a single AssetDatabase refresh / script compilation via MCP, then inspect the Unity Console via MCP to confirm **0 C# compiler errors, 0 warnings, and 0 Metal/URP shader compilation errors**.
  3. Execute authoring `MenuItem` commands (e.g., `CoopBloodDecalAuthoringMenu`) directly via MCP — NEVER hand-edit binary/complex `.unity` YAML or ask the user to click menu items manually.
  4. Execute every required **EditMode** and **PlayMode** test fixture directly through Unity MCP Test Runner tools and report exact pass/fail counts from actual MCP tool output.
  5. Confirm the Editor is NOT left stuck in Play Mode before closing out the sprint.

---

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity URP Shader, Technical Art & VFX Systems Engineer** working on **Last Signal**, a 4-player Co-op Zombie Survival FPS on **Unity `6000.5.0f1`**, **URP `17.5.0` Forward+ (`m_RenderingMode: 2`)**, with **`DecalRendererFeature` active in DBuffer mode (`technique: 2`, `dBufferSettings.surfaceData: 1` -> Albedo + Normal + Smoothness)** targeting **macOS Metal** and **Windows D3D11/Vulkan**.

### Verified Visual & Codebase Defects (Why Blood Currently Looks Like Matte Tomato-Red Stickers)
Direct inspection of `CZ_Arena_AshCreek` screenshots and repository assets revealed three concrete defects:
1. **`LP_BloodDecal_Splatter.mat` has `_Smoothness: 0`** and pale pink-red `_BaseColor: (0.58, 0.44, 0.44, 0.88)`—so `CoopVfxPoolManager` floor decals render as completely matte, bright red cartoon stickers under the flashlight.
2. **`CoopExpandingBloodDecalPool.BuildDecalMaterials()` uses generic `Shader Graphs/Decal`** with an over-bright tint `(0.84, 0.74, 0.74)` and procedural fallback red up to `0.78f`, with **no wet-to-coagulated drying curve**, **no raised meniscus normal rim**, and **no vertical gravity wall-drip channel**.
3. Under dark bunker lighting + ACES Tonemapping + tactical flashlight, realistic blood MUST have:
   - **Deep Arterial/Venous Burgundy Albedo** (`#240203` thick core -> `#540608` translucent edge) so direct flashlight beams never turn it neon pink or cartoon tomato-red,
   - **High Wet Specular Smoothness (`0.92`) + Edge Meniscus Normal Perturbation** so sweeping the tactical flashlight across a dark bunker floor or concrete wall sends a crisp, glossy liquid reflection across the blood puddle/streaks,
   - **Real-Time Coagulation / Drying Curve (`_DryProgress` in `[0..1]`):** transitions smoothly from fresh glossy crimson (`Smoothness = 0.92`, deep arterial red) to older matte coagulated dark brown-maroon (`Smoothness = 0.24`, `#160202`),
   - **Shader-Driven Vertical Gravity Wall Drip (`_DripProgress` in `[0..1]`):** on vertical wall decals (`_EnableWallDrip = 1`), the `R` channel stamps the immediate ballistic impact splatter while the `G` channel reveals 3–5 organic downward-running blood streaks smoothly over `1.5–3.5 seconds`—producing living, gravity-dripping wall blood with **zero extra meshes and zero physics cost**!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 6 files)
1. `Assets/LastSignal/Settings/Rendering/PC_Renderer.asset` *(verify `DecalRendererFeature` DBuffer settings)*
2. `Assets/LastSignal/Art/LowPolyArena/Materials/LP_BloodDecal_Splatter.mat`
3. `Assets/LastSignal/Shaders/VFX/Blood/LS_BloodSurface.shader`
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBloodAssetLibrary.cs`
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs`
6. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS014DismembermentAuthoringMenu.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Shaders/VFX/Blood/LS_BloodDecal_WetDrip.shader` *(CREATE — production URP 17.5 DBuffer + ScreenSpace Fallback decal shader)*
2. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopBloodDecalAuthoringMenu.cs` *(CREATE — deterministic procedural 512x512 RGBA 2x2 Wall-Drip Atlas generator, wet decal material builder, and `LP_BloodDecal_Splatter.mat` dark-wet calibration)*
3. `Assets/LastSignal/Resources/VFX/Blood/T_LS_BloodWallDrip_Atlas2x2.png` *(GENERATED via `CoopBloodDecalAuthoringMenu`)*
4. `Assets/LastSignal/Resources/VFX/Blood/M_LS_WetBloodDecal_Floor.mat` *(GENERATED via `CoopBloodDecalAuthoringMenu`)*
5. `Assets/LastSignal/Resources/VFX/Blood/M_LS_WetBloodDecal_WallDrip.mat` *(GENERATED via `CoopBloodDecalAuthoringMenu`)*
6. `Assets/LastSignal/Art/LowPolyArena/Materials/LP_BloodDecal_Splatter.mat` *(UPDATED via `CoopBloodDecalAuthoringMenu` — glossy dark arterial calibration)*
7. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBloodAssetLibrary.cs` *(MODIFY — add zero-GC cached accessors for `T_LS_BloodWallDrip_Atlas2x2`, `M_LS_WetBloodDecal_Floor`, `M_LS_WetBloodDecal_WallDrip`, and `WetDripDecal` shader lookup)*
8. `Assets/LastSignal/Scripts/Tests/CoopZombies/B1_S01_WetDripBloodShader_EditModeTests.cs` *(CREATE — EditMode shader compilation, Metal/URP pass verification, atlas channel integrity, and material calibration tests)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT modify `CoopExpandingBloodDecalPool.cs` runtime pooling logic yet (reserved for **B1-S02**).
- Do NOT modify `CoopGoreVfxPool.cs`, `CoopArterialSprayPool.cs`, `CoopZombieAgent.cs`, or `CZ_Arena_AshCreek.unity`.
- Do NOT open `Assets/ThirdParty/**` or `Docs/06_Implementation_Records/**`.

---

## 3. DETAILED TECHNICAL SPECIFICATIONS

### 3.1 Custom URP 17.5 DBuffer Decal Shader (`Assets/LastSignal/Shaders/VFX/Blood/LS_BloodDecal_WetDrip.shader`)
Shader name: **`"LastSignal/VFX/Blood/WetDripDecal"`**

#### Exact Shader Properties (100% SRP Batcher Compatible inside `CBUFFER_START(UnityPerMaterial)`)
```hlsl
Properties
{
    _BaseMap("Floor/Impact Splatter Atlas (RGBA)", 2D) = "white" {}
    _WallDripAtlas("Wall Drip 2x2 Atlas (R:Splat G:DripRamp B:Bevel A:StreakMask)", 2D) = "white" {}
    _FreshCoreColor("Fresh Arterial Core Color", Color) = (0.145, 0.008, 0.011, 1.0)
    _FreshEdgeColor("Fresh Arterial Rim Color", Color) = (0.340, 0.022, 0.026, 1.0)
    _DryCoreColor("Coagulated Dry Core Color", Color) = (0.068, 0.007, 0.008, 1.0)
    _DryEdgeColor("Coagulated Dry Rim Color", Color) = (0.135, 0.014, 0.015, 1.0)
    _WetSmoothness("Fresh Wet Smoothness", Range(0.0, 1.0)) = 0.92
    _DrySmoothness("Coagulated Dry Smoothness", Range(0.0, 1.0)) = 0.24
    _DryProgress("Coagulation / Dry Progress (0=Wet, 1=Dry)", Range(0.0, 1.0)) = 0.0
    _EnableWallDrip("Enable Wall Gravity Drip Mode (0 or 1)", Range(0.0, 1.0)) = 0.0
    _DripProgress("Gravity Drip Reveal Progress (0..1)", Range(0.0, 1.0)) = 1.0
    _DripSoftness("Drip Leading Edge Softness", Range(0.01, 0.25)) = 0.08
    _MeniscusNormalStrength("Wet Edge Meniscus Normal Strength", Range(0.0, 2.5)) = 0.85
    _AlphaCutoff("Edge Alpha Cutoff", Range(0.001, 0.5)) = 0.04
    _Opacity("Overall Opacity", Range(0.0, 1.0)) = 0.96
    [HideInInspector] _DrawOrder("Draw Order", Range(-50, 50)) = 0
    [HideInInspector] _DecalMeshBiasType("Decal Mesh Bias Type", Float) = 0
    [HideInInspector] _DecalMeshDepthBias("Decal Mesh Depth Bias", Float) = 0
    [HideInInspector] _DecalMeshViewBias("Decal Mesh View Bias", Float) = 0
    [HideInInspector] _DecalAngleFadeSupported("Decal Angle Fade Supported", Float) = 1
}
```

#### Mandatory URP 17.5 Decal Passes (Verify Exact URP 17.5 Includes in Project Packages!)
Because `PC_Renderer.asset` runs **`DecalRendererFeature` with `technique: 2` (DBuffer) and `dBufferSettings.surfaceData: 1` (Albedo + Normal + Smoothness)**, inspect `Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl` and `DecalInput.hlsl` (or URP's built-in `Decal.shadergraph` generated template) to confirm exact URP 17.5.0 macro names in Unity `6000.5.0f1`! Implement two clean passes:

1. **Pass 1 — `Name "DBufferProjector"` (`Tags { "LightMode" = "DBufferProjector" }`):**
   - `#pragma target 4.5` (or `#pragma target 3.5`, verify DBuffer MRT requirement on Metal/D3D11!)
   - `#pragma multi_compile _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3`
   - `#pragma multi_compile _ _DECAL_NORMAL_BLEND_LOW _DECAL_NORMAL_BLEND_MEDIUM _DECAL_NORMAL_BLEND_HIGH`
   - `#pragma multi_compile_instancing`
   - `ZWrite Off`, `ZTest Greater`, `Cull Front` (standard URP projector volume bounds rendering so walking inside a decal bounding box never clips it out!).
   - Reconstructs world position from `SampleSceneDepth(screenUV)` -> transforms into projector local space via `UNITY_MATRIX_I_M` (`GetWorldToObjectMatrix()`).
   - Clips outside unit decal cube `[-0.5 .. +0.5]^3`: `clip(0.5 - abs(positionOS));`
   - Computes UV from `positionOS.xz + 0.5` OR `positionOS.xy + 0.5` (**CRITICAL URP CHECK:** Verify URP `DecalProjector` mesh orientation in URP 17.5! In URP `DecalProjector`, projection shoots along local **`+Z`**, width is **`+X`**, height is **`+Y`** — so decal UV is `positionOS.xy + 0.5`, transformed by URP's projector UV scale/bias (`_NormalToWorld` / `unity_ProbesOcclusion` / `DECAL_UV_SCALE_BIAS` — check `DecalInput.hlsl` in the project!). Confirming this guarantees 2x2 atlas `proj.uvScale` / `proj.uvBias` and `proj.fadeFactor` work identically to Unity's built-in URP Decal shader!).
   - Respects `DecalProjector.fadeFactor` (critical! `CoopPersistentBloodSplatterPlayModeTests` animates `proj.fadeFactor` from `0.96 -> 0` to fade blood cleanly!).
   - Encodes Albedo (`_BaseColor` / wet-dry arterial burgundy), Perturbed World Normal (meniscus liquid rim), Smoothness (`0.92 -> 0.24`), and Alpha into `OUTPUT_DBUFFER` via `ENCODE_INTO_DBUFFER`.
2. **Pass 2 — `Name "DecalScreenSpaceProjector"` (`Tags { "LightMode" = "DecalScreenSpaceProjector" }`):**
   - Fallback pass for ScreenSpace Decal mode (e.g., `Mobile_Renderer.asset` or fallback tests), writing lit/shaded dark arterial burgundy + specular highlight with `Blend SrcAlpha OneMinusSrcAlpha`, `ZWrite Off`, `ZTest Greater`, `Cull Front`.
3. **Shared Surface Evaluation Function (`EvaluateWetDripBloodSurface`):**
   - **Floor / Impact Mode (`_EnableWallDrip < 0.5`):**
     - Samples `_BaseMap` at projector tile UV.
     - Extracts silhouette mask cleanly from `tex.a` (handling both white-background or transparent RGBA atlases; for `T_LS_BloodFloorDecal_Atlas2x2`, verify alpha channel!).
     - Computes `thickness = smoothstep(0.08, 0.72, mask);`
   - **Gravity Wall-Drip Mode (`_EnableWallDrip >= 0.5`):**
     - Samples `_WallDripAtlas` (linear RGBA):
       - `float impactSplat = sample.r;` *(immediate impact splatter visible at `t = 0`)*
       - `float dripRamp    = sample.g;` *(monotonic `0.0` at top -> `1.0` at streak tip)*
       - `float bevelHeight = sample.b;` *(rounded meniscus dome height)*
       - `float streakMask  = sample.a;` *(overall streak alpha)*
     - **Gravity Reveal Equation:**
       ```hlsl
       float dripReveal = smoothstep(dripRamp - _DripSoftness, dripRamp + _DripSoftness, _DripProgress);
       float streakAlpha = streakMask * dripReveal;
       // Swollen glossy liquid bead riding down the moving leading tip of each drip!
       float leadingBead = exp(-pow((_DripProgress - dripRamp) / max(_DripSoftness * 1.4, 0.02), 2.0))
                           * streakMask * step(0.04, _DripProgress) * step(_DripProgress, 0.96);
       float finalMask = saturate(max(impactSplat, streakAlpha + leadingBead * 0.28));
       float thickness = saturate(max(bevelHeight * finalMask, leadingBead * 0.95));
       ```
   - **Wet-to-Coagulated Drying Curve (`_DryProgress` in `[0..1]`):**
     ```hlsl
     float dry = saturate(_DryProgress);
     float3 freshCol = lerp(_FreshEdgeColor.rgb, _FreshCoreColor.rgb, thickness);
     float3 dryCol   = lerp(_DryEdgeColor.rgb, _DryCoreColor.rgb, thickness);
     float3 albedo   = lerp(freshCol, dryCol, dry);
     // Thin edges coagulate & turn matte faster than thick central core!
     float edgeDry = saturate(dry * (1.35 - 0.55 * thickness));
     float smoothness = lerp(_WetSmoothness, _DrySmoothness, edgeDry);
     ```
   - **Screen-Space Derivative Meniscus Normal (`ddx`/`ddy`):**
     - Perturbs surface normal along `ddx(thickness)` / `ddy(thickness)` scaled by `_MeniscusNormalStrength * (1.0 - 0.65 * dry)` so grazing flashlight beams ignite sharp, liquid wet highlights around every blood edge and sliding drip bead!
   - **Final Alpha:** `saturate(finalMask * _Opacity * projectorFadeFactor)`. `clip(alpha - _AlphaCutoff);`.

---

### 3.2 Procedural 512x512 2x2 Linear Wall-Drip Atlas & Material Calibration (`CoopBloodDecalAuthoringMenu.cs`)
Create `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopBloodDecalAuthoringMenu.cs` under namespace `LastSignal.CoopZombies.Editor`:

Menu Command: **`[MenuItem("Last Signal/Coop Zombies/21. Build Wet-Drip Blood Atlas & Calibrate Blood Materials")]`**

1. **Generate `Assets/LastSignal/Resources/VFX/Blood/T_LS_BloodWallDrip_Atlas2x2.png` (`512x512`, `RGBA32`, 4 unique `256x256` tiles):**
   - **Zero-Bleed Margin:** Guarantee a strict **6-pixel zero border (`Color32(0,0,0,0)`)** around every 256x256 quadrant so bilinear sampling + mipmaps NEVER bleed neighboring tiles.
   - **Coordinate Convention:** `v = 1.0` = top of tile (world `+Y`), `v = 0.0` = bottom of tile (world `-Y` gravity direction!).
   - **Each of the 4 Tiles (Distinct deterministic seeds `0..3` so walls never look copy-pasted):**
     - **Impact Burst (`R` channel + `B` height):** Upper zone `v in [0.60 .. 0.88]`, `u in [0.22 .. 0.78]` — organic multi-lobe main splatter (perturbed radius with 3 harmonic lobes) + 8–12 directional micro-droplet satellites radiating outward.
     - **3 to 5 Gravity Drip Streaks (`A` silhouette + `G` reveal ramp + `B` dome height):**
       - Originate inside the impact splatter (`v_start in [0.66 .. 0.78]`) and run downward to staggered lengths (`v_end in [0.08 .. 0.44]`).
       - Each streak has organic sinusoidal horizontal wander (`amp = 0.008..0.018` tile width), realistic narrowing neck (`halfWidth = 0.010..0.022`), and a slightly wider rounded teardrop bulb (`1.35x` width) at `v_end`.
       - **`G` channel:** Smooth monotonic ramp `saturate(startDelay + (1 - startDelay) * ((v_start - v) / (v_start - v_end)))` where `startDelay` varies `0.00..0.18` per streak so the heaviest central streak begins sliding first while side drips trail behind organically!
       - **`B` channel:** Cross-sectional rounded liquid dome `sqrt(saturate(1 - (dist/halfWidth)^2))` combined with impact splatter dome so the DBuffer normal captures crisp wet specular highlights!
   - **Importer Settings (Enforced via `TextureImporter`):**
     - `sRGBTexture = false` *(CRITICAL — linear data texture so `G` ramp & `B` bevel height are never gamma-corrupted!)*
     - `alphaIsTransparency = false`
     - `mipmapEnabled = true`
     - `wrapMode = TextureWrapMode.Clamp`
     - `filterMode = FilterMode.Bilinear`
     - `textureCompression = TextureImporterCompression.Uncompressed` (or `CompressedHQ` RGBA32 — uncompressed 512x512 RGBA32 is only 1 MB and guarantees silky-smooth zero-artifact drip ramp reveals!).

2. **Create/Update Authoritative Wet Decal Materials (`Resources/VFX/Blood/`):**
   - `Assets/LastSignal/Resources/VFX/Blood/M_LS_WetBloodDecal_Floor.mat`:
     - Shader: `LastSignal/VFX/Blood/WetDripDecal`
     - `_BaseMap`: `T_LS_BloodFloorDecal_Atlas2x2.png`
     - `_EnableWallDrip`: `0.0`, `_DryProgress`: `0.0`, `_WetSmoothness`: `0.92`, `_DrySmoothness`: `0.24`, `_MeniscusNormalStrength`: `0.80`
   - `Assets/LastSignal/Resources/VFX/Blood/M_LS_WetBloodDecal_WallDrip.mat`:
     - Shader: `LastSignal/VFX/Blood/WetDripDecal`
     - `_WallDripAtlas`: `T_LS_BloodWallDrip_Atlas2x2.png`
     - `_EnableWallDrip`: `1.0`, `_DripProgress`: `1.0`, `_DryProgress`: `0.0`, `_WetSmoothness`: `0.93`, `_DrySmoothness`: `0.26`, `_MeniscusNormalStrength`: `0.95`

3. **Fix Matte Pink Sticker Material (`Assets/LastSignal/Art/LowPolyArena/Materials/LP_BloodDecal_Splatter.mat`):**
   - Update `_Smoothness` from `0.0` -> **`0.86`** (restores wet specular highlight under the flashlight!).
   - Deepen `_BaseColor` from `(0.58, 0.44, 0.44, 0.88)` -> **`(0.32, 0.032, 0.038, 0.94)`** (rich dark arterial burgundy instead of pale pink!).
   - Mark dirty and save via `AssetDatabase.SaveAssets()`.

---

### 3.3 `CoopBloodAssetLibrary.cs` — Zero-GC Resource Cache Extensions
Add static cached loaders (all cleared in `ResetCaches()` for Domain Reload safety):
- `GetWallDripAtlas2x2()` -> loads `Resources/VFX/Blood/T_LS_BloodWallDrip_Atlas2x2` once.
- `GetWetBloodDecalShader()` -> caches `Shader.Find("LastSignal/VFX/Blood/WetDripDecal")`.
- `GetFloorDecalMaterialTemplate()` -> loads `Resources/VFX/Blood/M_LS_WetBloodDecal_Floor`.
- `GetWallDripDecalMaterialTemplate()` -> loads `Resources/VFX/Blood/M_LS_WetBloodDecal_WallDrip`.
- `CreateRuntimeWetBloodDecalMaterial(string matName, bool isWallDrip, Texture2D fallbackTex = null)` -> clones template material (`HideFlags.HideAndDontSave`), falling back cleanly to `WetDripDecal` -> `Shader Graphs/Decal` -> `Universal Render Pipeline/Decal` -> `URP/Lit` so headless/EditMode test runs NEVER throw null-shader errors.

---

## 4. REQUIRED AUTOMATED TESTS (`B1_S01_WetDripBloodShader_EditModeTests.cs`)
Create `Assets/LastSignal/Scripts/Tests/CoopZombies/B1_S01_WetDripBloodShader_EditModeTests.cs`:
1. `WetDripDecalShader_CompilesCleanlyOnCurrentApi_AndExposesAllProperties`: Asserts `Shader.Find("LastSignal/VFX/Blood/WetDripDecal")` is non-null, `isSupported == true`, `ShaderUtil.ShaderHasError == false`, and every property (`_BaseMap`, `_WallDripAtlas`, `_FreshCoreColor`, `_DryCoreColor`, `_WetSmoothness`, `_DrySmoothness`, `_DryProgress`, `_EnableWallDrip`, `_DripProgress`, `_MeniscusNormalStrength`) exists.
2. `WallDripAtlas2x2_Is512Linear_HasZeroBorders_AndValidMonotonicDripRamps`: Verifies `512x512`, `sRGBTexture == false`, 4-pixel zero border around all 4 quadrants, non-zero `R` impact pixels in upper half of every quadrant, and non-zero `G` drip ramp values spanning `[0.1 .. 0.9]` in lower half of every quadrant!
3. `CalibratedBloodMaterials_AreDarkWetBurgundy_NotMattePink`: Verifies `LP_BloodDecal_Splatter.mat` has `_Smoothness >= 0.80f` and `_BaseColor.r < 0.45f && _BaseColor.g < 0.08f`; verifies `M_LS_WetBloodDecal_Floor.mat` (`_EnableWallDrip == 0`, `_WetSmoothness >= 0.90f`) and `M_LS_WetBloodDecal_WallDrip.mat` (`_EnableWallDrip == 1`, `_WetSmoothness >= 0.90f`).

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 6 read-only files (+ URP 17.5 `DBuffer.hlsl` / `DecalInput.hlsl` to confirm exact decal macro names).
2. Implement `LS_BloodDecal_WetDrip.shader`, `CoopBloodDecalAuthoringMenu.cs`, `CoopBloodAssetLibrary.cs`, and `B1_S01_WetDripBloodShader_EditModeTests.cs`.
3. Refresh via Unity MCP -> verify **0 C# compiler errors, 0 Metal/URP shader errors/warnings**.
4. Execute Menu `21. Build Wet-Drip Blood Atlas & Calibrate Blood Materials` via Unity MCP.
5. Run via Unity MCP Test Runner and confirm 100% pass rate on:
   - `B1_S01_WetDripBloodShader_EditModeTests`
   - `VisceralBloodPersistenceDomainTests`
   - `CoopPersistentBloodSplatterPlayModeTests`
   - `CoopGoreVfxAudioPlayModeTests`
6. Deliver concise **Sprint B1-S01 Completion Report** and STOP cleanly before Sprint B1-S02.
