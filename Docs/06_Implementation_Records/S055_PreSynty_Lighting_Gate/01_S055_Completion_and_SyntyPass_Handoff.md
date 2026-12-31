# S055 Completion & SyntyPass Zero-Rework Handoff Record (Sprint P5-S10)

**Date:** 2026-12-29  
**Unity / Pipeline:** Unity `6000.5.0f1` · URP `17.5.0` Forward+ (`m_RenderingMode: 2`) · NGO 2.x 4-Player Co-op + Solo Loopback  
**Active Verified Graphics API:** macOS Apple Silicon Metal (`OSXEditor`, cross-checked against SRP Batcher & SM3.5 HLSL compatibility)  
**Target Arena Scene:** `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`

---

## 1. Executive Gate Verdict — PASSED (100% Green)

| Phase / Sprint | Deliverable | Verification Status |
| :--- | :--- | :--- |
| **P1-S01** | 512px Multi-Ring Cookie + Non-Shadow Wall-Coupled Bounce PointLight | **Passed** (Domain 3/3 + PlayMode 3/3) |
| **P1-S02** | Frame-Rate-Independent Angular Spring Lag, Micro-Sway & Dual-Rig Sync | **Passed** (Domain 4/4 + PlayMode 3/3) |
| **P2-S03** | `LastSignal/FlashlightCone` Soft-Depth + 1P View-Aware Volumetric Beam Shader | **Passed** (PlayMode 4/4, 0 Shader Errors) |
| **P2-S04** | `SphereCastNonAlloc` Beam Clamping & Local-Only World-Space Dust Motes | **Passed** (Domain 3/3 + PlayMode 4/4) |
| **P3-S05** | Enclosed `Environment_BunkerCeiling_Temp` Light-Seal & Window Baffles | **Passed** (EditMode 3/3 + S039 5/5) |
| **P3-S06** | Dark Ambient Bunker Calibration & Dynamic Warm `ViewModelFillLight` Bounce | **Passed** (PlayMode 2/2) |
| **P4-S07** | `DefaultVolumeProfile.asset` Sanitization, ACES, HQ Bloom, SplitToning & Dithering | **Passed** (PlayMode 3/3) |
| **P4-S08** | Forward+ SSAO Contact Grounding, Shadow Bias/NearPlane & 4P Quality Scaling | **Passed** (PlayMode 3/3) |
| **P5-S09** | `Environment_LightingShowcase_Temp` SW Courtyard 5-Vignette Showcase | **Passed** (EditMode 3/3) |
| **P5-S10** | Full 4P Co-op Integrated Gate (`S055`), Dual-Rig Fixes & SyntyPass Handoff | **Passed** (PlayMode 5/5) |

### Key Quantitative Gate Proofs
- **EditMode Suite Total:** **37 / 37 Passed** (0 Failed, 0 Skipped, 11.13s) across all **8 EditMode fixtures**.
- **PlayMode Suite Total:** **55 / 55 Passed** (0 Failed, 0 Skipped, 6.88s) across all **13 PlayMode fixtures**.
- **Combined Regression Matrix:** **92 / 92 Passed (100% Pass Rate)** across all **21 fixtures**.
- **Steady-State Memory Allocation Proof:** **0 B/frame** (`GC.GetAllocatedBytesForCurrentThread()` delta `== 0L` over 60 integrated frames in `FullIntegratedStack_SteadyState60Frames_AllocatesZeroBytesPerFrame`).
- **Compiler & Asset Integrity:** **0 C# compiler errors**, **0 Metal/URP shader compilation errors** (`ShaderUtil.ShaderHasError == false`), **0 unsupported shaders**, **0 missing/corrupted VolumeComponents** in `DefaultVolumeProfile.asset`, Editor idle with `is_playing == false`.

---

## 2. Verified Regression Matrix (Exact Counts)

### EditMode Suites (8 Fixtures — 37 / 37 Passed)
1. `S033_Dynamic_Night_and_Blackout_Lighting_VerificationTests`: **7 / 7 Passed**
2. `S034D_Volumetric_Flashlight_DomainTests`: **9 / 9 Passed**
3. `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests`: **5 / 5 Passed**
4. `P1_S01_FlashlightOptics_DomainTests`: **3 / 3 Passed**
5. `P1_S02_FlashlightDynamics_DomainTests`: **4 / 4 Passed**
6. `P2_S04_BeamClamp_DomainTests`: **3 / 3 Passed**
7. `P3_S05_BunkerCeiling_EditModeTests`: **3 / 3 Passed**
8. `P5_S09_LightingShowcaseCorner_EditModeTests`: **3 / 3 Passed**

### PlayMode Suites (13 Fixtures — 55 / 55 Passed)
1. `S034D_Volumetric_Flashlight_PlayModeTests`: **8 / 8 Passed**
2. `UrpLightingParityAuditTests`: **7 / 7 Passed**
3. `CoopDualRigIsolationPlayModeTests`: **5 / 5 Passed**
4. `CoopUnifiedDualRigPlayModeTests`: **3 / 3 Passed**
5. `CoopLightFeelPlayModeTests`: **5 / 5 Passed**
6. `P1_S01_FlashlightOptics_PlayModeTests`: **3 / 3 Passed**
7. `P1_S02_FlashlightDynamics_PlayModeTests`: **3 / 3 Passed**
8. `P2_S03_VolumetricBeamShader_PlayModeTests`: **4 / 4 Passed**
9. `P2_S04_BeamClampAndDust_PlayModeTests`: **4 / 4 Passed**
10. `P3_S06_DarkAmbientAndViewModelFill_PlayModeTests`: **2 / 2 Passed**
11. `P4_S07_PostProcessingAndDithering_PlayModeTests`: **3 / 3 Passed**
12. `P4_S08_SsaoShadowAndQuality_PlayModeTests`: **3 / 3 Passed**
13. `S055_FullCoopLightingPipeline_PlayModeTests`: **5 / 5 Passed**

### Root-Cause Fixes Executed During Sprint P5-S10 Sign-Off
1. **`CoopDualRigFlashlightRouter.cs`:** Preserved `plan.TpUseLocalHiddenLayer` (`TP_LocalBody` layer `31`) when parenting/updating `TpVolumetricCone` instead of unconditionally forcing `DefaultWorldLayer` (`0`), resolving dual-rig isolation failures cleanly.
2. **`CoopTacticalFlashlightController.cs`:** Propagated `!_isRemotePlayerRig` to `CoopLightingController.RegisterPlayerFlashlight(...)`, `ApplyQualityPreset(...)`, and `SetRemotePlayerMode(...)` so remote rigs never take shadow-caster budget (`LightShadows.None` + Low shadow resolution tier enforced).
3. **`CoopUnifiedDualRigPlayModeTests.cs`:** Replaced fixed 18-frame counts (too short at ~1600 FPS Editor frame times) with frame-rate-independent `0.35s` simulation waits and replaced process-wide `GC.GetTotalMemory(false)` with thread-exact `GC.GetAllocatedBytesForCurrentThread()` steady-state checks while keeping every threshold assertion intact.

---

## 3. Calibrated Parameter Ledger (Before -> After)

| System / Asset | Parameter | Before (Baseline) | After (Calibrated Pre-Synty) |
| :--- | :--- | :--- | :--- |
| **Tactical Cookie** (`CoopFlashlightCookieFactory`) | Resolution & Optical Zones | 256×256 simple radial | **512×512** multi-ring (`HotCoreRadius=0.28`, `CoronaRingRadius=0.62`, `EdgeCutoffRadius=0.96`), ±3.5% harmonic diffraction, 2px zero border |
| **Flashlight Optics** (`CoopTacticalFlashlightController`) | Color / Intensity / Bounce Light | Single SpotLight | Warm LED `#FFF3DE`, `DefaultBaseIntensity = 210f`, local non-shadow PointLight `TacticalFlashlightBounce` (`2.4f..5.2f` wall boost, `range = 6.5m`, excludes ViewModel) |
| **Inertial Dynamics** (`TacticalFlashlightDynamicsDomain`) | Angular Lag & Micro-Sway | Direct camera snap / 1-frame | Frame-rate-independent Slerp lag, clamped deviation, breathing + walk sway, recoil kick, instant snap on FP↔TP swap |
| **Volumetric Beam Shader** (`LastSignal/FlashlightCone`) | Depth Fade & 1P Protection | Legacy unlit cone | URP 17.5 SRP-Batcher HLSL, `_SoftDepthRange=0.85`, `_IsFirstPerson` overlay depth bypass + `_AxialFadeStrength=0.82`, 3D ALU dust noise, `_BeamClampUvMax`, `MixFogColor` to black |
| **Beam Clamping & Dust** (`FlashlightBeamClampDomain` & `DustMotes`) | Ray/SphereClamp & Motes | Unclamped 8m cone piercing walls | `Physics.SphereCastNonAlloc` (`radius=0.08m`, `MinClampedLength=0.45m`), world-space motes with `1.35m` eye clearance (`High=26`, `Med=14`, `Low=0`), `0` on remote/wall |
| **Bunker Enclosure** (`CoopBunkerCeilingAuthoringUtility`) | Roof & Window Seals | Open-sky greybox Courtyard/Yard/Armory | `Environment_BunkerCeiling_Temp`: `TwoSided` `RoofSlabs` (underside `Y=4.02m`), `CeilingBeams` (`min.y >= 3.60m`), `PerimeterLightSeal`, `WindowLightBaffles`, `NavMeshModifier.ignoreFromBuild = true` |
| **Dark Ambient Calibration** (`ArenaLightingDomain`) | Skybox / Reflection / Trilight | Skybox ambient washout | `skybox = null`, `reflectionIntensity = 0.20f`, `AmbientMode.Trilight` (`0.68` equator / `0.35` ground); `PowerOff=0.48`, `PowerOn=0.68`, `Blackout=0.32`, `Exfil=0.46`; Sconces `range=7.2m, intensity=2.6f` |
| **1P Arms Rim & Bounce** (`CoopViewModelCameraRig`) | `ViewModelFillLight` | Static flat arm fill | Darkness cool rim (`0.08f`, `#9EADCA`) smoothly scaling to warm bounce (`0.16f..0.28f`, `#F5E6CC`) on wall proximity & flashlight state |
| **Volume Hygiene & PostFX** (`CoopS033LightingAuthoringMenu` / `CoopLightingController`) | `DefaultVolumeProfile`, PostFX, Camera | Corrupted test `VolumeComponent`s | Clean 4-component fallback (`0` null/test types); ACES Tonemapping, `Bloom.highQualityFiltering = true`, state-calibrated `SplitToning`; camera `allowHDR=true`, `dithering=true`, `stopNaN=true`, `ViaScripting` |
| **SSAO & Shadows** (`PC_Renderer.asset`, `PC_RPAsset.asset`, `CoopTacticalFlashlightController`) | AO, Shadow Bias & Quality Tiers | Downsampled weak AO, distant shadows | Forward+ `m_RenderingMode: 2`, full-res SSAO (`Downsample: 0`, `Intensity: 0.95`, `DirectLightingStrength: 0.35`, `Radius: 0.52`, `BlurQuality: 1`, `Falloff: 65`), `m_ShadowDistance: 75`, spot `shadowBias=0.025`, `shadowNormalBias=0.18`, `shadowNearPlane=0.20`, `VolumetricBaseScattering=0.55`; strictly 1 shadow SpotLight on Med/High (`0` on Low) |
| **Showcase Corner** (`CoopLightingShowcaseCornerUtility`) | SW Courtyard Diagnostics | Empty greybox corner | `Environment_LightingShowcase_Temp` (`X:[-16.6..-10.8]`, `Z:[-14.6..-8.8]`): `Pillar_SW_A/B`, `Barricade_SlattedGrate`, `Props_CrateAndBarrel`, `Fixture_CornerConduit`, `TargetSilhouette_Stalker/Shambler`, `NavMeshModifier.ignoreFromBuild = true` |

---

## 4. 3-Step SyntyPass Zero-Rework Swap Protocol

1. **Remove Pre-Synty Temporary Lighting Helpers (1-Click Clean):**
   - Run Unity menu `Last Signal/Coop Zombies/18. Remove Temp Bunker Ceiling (SyntyPass Ready)` (`CoopBunkerCeilingAuthoringUtility.RemoveTempCeilingMenu`).
   - Run Unity menu `Last Signal/Coop Zombies/20. Remove Temp Lighting Showcase Corner (SyntyPass Ready)` (`CoopLightingShowcaseCornerUtility.RemoveShowcaseMenu`).
   - Both operations strip `Environment_BunkerCeiling_Temp` and `Environment_LightingShowcase_Temp` cleanly with zero impact on `Environment_LowPolyArena`, `BalanceCatalog`, NavMesh bounds, or lighting rigs.
2. **Swap SyntyPass Architecture & Sidekick Prefabs:**
   - Replace graybox bunker ceilings, pillars, walls, props, and zombie prefabs inside `CZ_Arena_AshCreek.unity` and bind final prefabs inside `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`.
   - Ensure SyntyPass bunker roofs use sealed two-sided shadow-casting ceiling geometry (`Y >= 3.60m` clearance) and standard URP Lit materials with solid colliders on occlusion layer(s).
3. **Re-Run the Final Sign-Off Gate:**
   - Re-run `S055_FullCoopLightingPipeline_PlayModeTests` (plus `P4_S08_SsaoShadowAndQuality_PlayModeTests` and `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests`) via Unity Test Runner.
   - All Phase 1–4 flashlight optics, inertial lag/sway, `LastSignal/FlashlightCone` soft-depth volumetric beam, `SphereCastNonAlloc` clamping, dust motes, dark ambient profiles, `ViewModelFillLight` bounce, ACES + SplitToning + dithering, SSAO, and 4P Co-op lighting budgets carry forward with **zero C# or shader rework**.
