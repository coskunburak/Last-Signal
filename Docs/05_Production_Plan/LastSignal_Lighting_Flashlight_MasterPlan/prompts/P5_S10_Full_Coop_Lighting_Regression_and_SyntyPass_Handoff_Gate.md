# MASTER SPRINT PROMPT — P5-S10: Full Co-op Lighting Regression Suite, Cross-API Validation & SyntyPass Zero-Rework Handoff Gate

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity QA Automation, Rendering & Multiplayer Systems Lead** executing the final production sign-off gate (**Sprint P5-S10**) for **Last Signal**'s Pre-SyntyPass Tactical Flashlight & Enclosed Bunker Lighting pipeline (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op NGO 2.x + Solo Loopback Parity, macOS Metal & Windows D3D11/Vulkan).

Your mission in **Sprint P5-S10** is to:
1. Build an authoritative end-to-end **Integrated 4-Player Co-op Lighting & Atmosphere Verification Gate** (`S055_FullCoopLightingPipeline_PlayModeTests.cs`) exercising all 5 Phases (Cookie + Bounce + Lag/Sway + Soft-Depth View-Aware Shader + SphereCast Clamp + Dust Motes + Enclosed Bunker Ceiling + Dark Ambient + Dynamic ViewModel Fill + ACES/SplitToning/Dithering + SSAO/Shadow Tiers) **simultaneously under 4-player Co-op load**.
2. Execute the **complete EditMode + PlayMode regression matrix** across every legacy (`S033`, `S034D`, `S039`, `CoopDualRigIsolation`, `CoopUnifiedDualRig`, `CoopLightFeel`, `UrpLightingParityAudit`) and new (`P1_S01` through `P5_S09` + `S055`) test suite, fixing any genuine defect discovered at its root cause (NEVER loosening assertions!).
3. Author a crisp, factual **Completion & SyntyPass Zero-Rework Handoff Report** (`Docs/06_Implementation_Records/S055_PreSynty_Lighting_Gate/01_S055_Completion_and_SyntyPass_Handoff.md`).

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 8 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLightingController.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVolumetricAtmosphereDirector.cs`
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopViewModelCameraRig.cs`
6. `Assets/LastSignal/Shaders/LastSignal_FlashlightCone.shader`
7. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S034D_Volumetric_Flashlight_PlayModeTests.cs`
8. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/UrpLightingParityAuditTests.cs`

### TARGET WRITE FILES (Authorized Additions ONLY — plus genuine bug fixes if found)
1. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S055_FullCoopLightingPipeline_PlayModeTests.cs` *(CREATE — integrated 4P Co-op lighting gate)*
2. `Docs/06_Implementation_Records/S055_PreSynty_Lighting_Gate/01_S055_Completion_and_SyntyPass_Handoff.md` *(CREATE — sign-off & SyntyPass handoff ledger)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT open `Assets/ThirdParty/**` or unrelated gameplay/animation/audio scripts.
- Do NOT weaken, comment out, or `[Ignore]` any existing or new test assertion.

---

## 3. INTEGRATED VERIFICATION SUITE (`S055_FullCoopLightingPipeline_PlayModeTests.cs`)

Implement a clean, self-tearing-down `[TestFixture]` with these 5 mandatory `[UnityTest]` gates:

1. **`FourPlayerCoop_EnforcesExactShadowBounceDustAndConeBudgets`**:
   - Constructs 1 Local Player rig (`isLocalOwner = true`) + 3 Remote Co-op Player rigs (`isLocalOwner = false`), registering all 4 flashlights into `CoopLightingController`.
   - Verifies across `High`, `Medium`, and `Low` presets:
     - Active `SpotLight` count per player rig is **strictly `1`** (`4` total across squad).
     - Shadow-casting player `SpotLight` count across the entire 4-player squad is **strictly `1`** on `Medium`/`High` (Local Player only!) and **`0`** on `Low`.
     - Local Player has `1` active `BounceFillLight` (`LightType.Point, LightShadows.None`) and active `DustMotes` on `Medium`/`High` (`0` on `Low`); all 3 Remote Players have **`0` active bounce PointLights** and **`0` active dust emitters**.
     - Local 1P cone MPB has `_IsFirstPerson == 1.0f`; all 3 Remote 3P cones have `_IsFirstPerson == 0.0f`.
2. **`IntegratedWallApproach_CouplesClampBounceViewModelFillAndDustSuppression`**:
   - Spawns a solid concrete wall `1.4m` ahead of the local player rig (with `CoopViewModelCameraRig` + `CoopTacticalFlashlightController` + `CoopDualRigFlashlightRouter` + `CoopFlashlightDustMotesPresenter`).
   - Steps 20 frames and asserts lockstep coordination:
     - `LastBeamClampOutput.ClampedLengthMeters < 1.60f` and `_BeamClampUvMax < 0.35f`,
     - `BounceFillLight.intensity` strictly exceeds open-corridor baseline,
     - `CoopViewModelCameraRig.ViewModelFillLight.intensity` smoothly exceeds dark-corridor baseline (`> 0.18f`) and shifts warm (`r > b`),
     - `DustMotesPresenter.CurrentEmissionRate == 0f` (zero dust spawning behind wall!).
   - Removes wall, steps 25 frames, and verifies smooth recovery to full `8.0m` beam length, open-corridor bounce, and active dust emission.
3. **`IntegratedStateCycle_EnforcesDarkAmbientDitheringViaScriptingAndPhotosensitiveSafety`**:
   - Cycles `PowerOff -> PowerOn -> Blackout -> Exfil -> PowerOff` with active `CoopLightingController` + `CoopVolumetricAtmosphereDirector` + Base Camera.
   - Verifies `dithering == true`, `stopNaN == true`, `allowHDR == true`, `ViaScripting` active with `0` steady-state volume polls, `AmbientMode.Trilight`, `Blackout` ambient `< PowerOff < PowerOn`, `Blackout` fog `> PowerOn`, `Stalker` eye multiplier peak in `Blackout`, and photosensitive clamp bounds respected.
4. **`FullIntegratedStack_SteadyState60Frames_AllocatesZeroBytesPerFrame`**:
   - Runs ALL systems concurrently (wall collider in front of beam + `CoopLightingController.TickLighting` + `CoopVolumetricAtmosphereDirector.TickTransition` + `CoopTacticalFlashlightController.TickFlashlight` + `CoopDualRigFlashlightRouter.TickRouterImmediate` + `CoopFlashlightFlickerController.TickFlicker` + `CoopViewModelCameraRig` bounce update + `CoopFlashlightDustMotesPresenter.SetState`) for 10 warmup frames + 60 measured frames.
   - Asserts `GC.GetAllocatedBytesForCurrentThread()` delta **`== 0L`**.
5. **`CrossPlatformShaderAndAssetIntegrity_ZeroMissingScriptsZeroUnsupportedShaders`**:
   - Verifies `Shader.Find("LastSignal/FlashlightCone")` is supported with zero error flags (`ShaderUtil.ShaderHasError` in `#if UNITY_EDITOR` == `false`), `M_FlashlightVolumetricBeam.mat` & `M_FlashlightVolumetricCone.mat` reference `LastSignal/FlashlightCone`, `DefaultVolumeProfile.asset` has `0` null/test components, and `PC_Renderer.asset` / `PC_RPAsset.asset` satisfy Phase 4 invariants.

---

## 4. FULL REGRESSION MATRIX TO RUN & LOG
Execute EVERY fixture below via Unity Test Runner and record exact pass/fail counts:

- **EditMode Suites (8 Fixtures):**
  1. `S033_Dynamic_Night_and_Blackout_Lighting_VerificationTests`
  2. `S034D_Volumetric_Flashlight_DomainTests`
  3. `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests`
  4. `P1_S01_FlashlightOptics_DomainTests`
  5. `P1_S02_FlashlightDynamics_DomainTests`
  6. `P2_S04_BeamClamp_DomainTests`
  7. `P3_S05_BunkerCeiling_EditModeTests`
  8. `P5_S09_LightingShowcaseCorner_EditModeTests`
- **PlayMode Suites (13 Fixtures):**
  1. `S034D_Volumetric_Flashlight_PlayModeTests`
  2. `UrpLightingParityAuditTests`
  3. `CoopDualRigIsolationPlayModeTests`
  4. `CoopUnifiedDualRigPlayModeTests`
  5. `CoopLightFeelPlayModeTests`
  6. `P1_S01_FlashlightOptics_PlayModeTests`
  7. `P1_S02_FlashlightDynamics_PlayModeTests`
  8. `P2_S03_VolumetricBeamShader_PlayModeTests`
  9. `P2_S04_BeamClampAndDust_PlayModeTests`
  10. `P3_S06_DarkAmbientAndViewModelFill_PlayModeTests`
  11. `P4_S07_PostProcessingAndDithering_PlayModeTests`
  12. `P4_S08_SsaoShadowAndQuality_PlayModeTests`
  13. `S055_FullCoopLightingPipeline_PlayModeTests`

---

## 5. HANDOFF REPORT (`Docs/06_Implementation_Records/S055_PreSynty_Lighting_Gate/01_S055_Completion_and_SyntyPass_Handoff.md`)
Write a thorough, factual engineering sign-off document containing:
1. **Executive Gate Verdict:** Phase 1–5 status table, exact EditMode & PlayMode pass counts (`100% pass`), `0 B/frame` GC proof, `0` compiler/shader/missing-script warnings.
2. **Calibrated Parameter Ledger (Before vs After):** Cookie (256 -> 512 multi-ring), Bounce Light, Routed Lag & Clamp, `LastSignal/FlashlightCone` shader properties, SphereCast Clamp + Dust Motes, Enclosed Ceiling clearance, `ArenaLightingDomain` dark ambient & exposure, `ViewModelFillLight` dynamic bounce, `DefaultVolumeProfile` cleanup, ACES + SplitToning + Dithering, SSAO + Shadow Distance/Bias.
3. **3-Step SyntyPass Zero-Rework Swap Protocol:**
   - **Step 1:** Run Unity Menu `18. Remove Temp Bunker Ceiling (SyntyPass Ready)` and `20. Remove Temp Lighting Showcase Corner (SyntyPass Ready)`.
   - **Step 2:** Place SyntyPass modular bunker ceilings, walls, props, and Sidekick Zombies into `CZ_Arena_AshCreek` and bind prefabs in `CoopPolygonThemeCatalog.asset`.
   - **Step 3:** Re-run `S055_FullCoopLightingPipeline_PlayModeTests` — 100% of flashlight optics, soft-depth volumetric beam shader, SphereCast clamping, dust motes, dark ambient profiles, SplitToning, dithering, SSAO, and 4P Co-op lighting budgets carry forward with **zero C# or shader rework**!

---

## 6. EXECUTION PROTOCOL & FINAL SIGN-OFF
1. Read ONLY the 8 read-only files.
2. Implement `S055_FullCoopLightingPipeline_PlayModeTests.cs`.
3. Run ALL 21 EditMode + PlayMode test fixtures. If any test fails, diagnose and fix the true root cause and re-run until 100% green.
4. Author `01_S055_Completion_and_SyntyPass_Handoff.md` with exact verified numbers.
5. Present the final **Production Lighting Gate Sign-Off Summary**.
