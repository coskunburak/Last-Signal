# Last Signal — Tactical Flashlight, Enclosed Bunker Lighting & URP Atmosphere Master Plan (Pre-SyntyPass Production Pipeline)

**Repository:** `coskunburak/last-signal`  
**Engine & Render Pipeline:** Unity `6000.5.0f1` (URP 17.5.0, Forward+ `m_RenderingMode: 2`, HDR Enabled, Depth/Opaque Texture Enabled)  
**Primary Test Scene:** `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`  
**Target Execution Environment:** Antigravity IDE / Coding Agent + Unity Editor (macOS Metal & Windows D3D11/Vulkan parity)  
**Architectural Objective:** Elevate the tactical flashlight, volumetric beam shader, enclosed bunker darkness, 1P ViewModel lighting balance, and URP post-processing/shadow pipeline to **production quality before purchasing SyntyPass**, while preserving 100% of existing automated test invariants (`S033`, `S034D`, `S039`, `CoopDualRigIsolation`, `CoopUnifiedDualRig`, `CoopLightFeel`, `UrpLightingParityAudit`) and guaranteeing a zero-rework migration path into Synty POLYGON assets.

---

## 1. Executive Summary & Root-Cause Codebase Audit

A direct line-by-line audit of `coskunburak/last-signal` (825 C# scripts, 34 shaders, URP renderer configs, `CZ_Arena_AshCreek` authoring scripts, and PlayMode/EditMode test suites) combined with visual inspection of `CZ_Arena_AshCreek` in Unity `6000.5.0f1` identified **six concrete engineering root causes** behind the current washed-out, milky, and flat flashlight/lighting appearance. None of these require buying the Unity Asset Store *Volumetric Light Beam* package—every root cause lives inside existing project code, shaders, scene geometry, and URP assets.

| # | Visual Defect Observed | Verified Codebase Root Cause | Exact File(s) Responsible | Target Phase / Sprint |
|---|---|---|---|---|
| **1** | **Milky white haze over 1P crosshair; solid plastic cone in 3P** | `LastSignal/FlashlightCone` uses raw additive `Blend One One` with `_Intensity = 0.85` (extremely high for additive), low `_FresnelPower = 1.55`, **no `SampleSceneDepth` soft intersection**, **no 1P axial view-angle fade**, and **no procedural atmospheric noise**. Additionally, `FpVolumetricCone` renders on `FpViewModelLayer` via the Overlay Camera without world depth clipping. | `Assets/LastSignal/Shaders/LastSignal_FlashlightCone.shader`<br>`Assets/LastSignal/Materials/M_FlashlightVolumetricBeam.mat`<br>`Assets/LastSignal/Materials/M_FlashlightVolumetricCone.mat`<br>`Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` | **Phase 2** (`P2-S03`, `P2-S04`) |
| **2** | **Beam punches through walls; cone length mismatches across FP/TP** | No `Physics.SphereCastNonAlloc` beam-length clamping exists. Cone geometry is hardcoded to `7.5m` (`farRadius: 1.15m`) in `CoopTacticalFlashlightController` and `6.5m` (`farRadius: 1.55m`) in `CoopDualRigFlashlightRouter`, causing hard wall-penetration and inconsistent silhouette widths. | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs`<br>`Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` | **Phase 2** (`P2-S04`) |
| **3** | **Flat white default-spotlight circle on floor; lacks optical depth & spill** | `CoopFlashlightCookieFactory` outputs a 256x256 smooth cosine blob with an almost invisible corona (`0.03f`), and there is no close-range indirect wall-bounce fill. Meanwhile, `CoopUnifiedDualRigPlayModeTests` enforces `CountActiveSpotLights(root) <= 1`, so any naive second SpotLight would break tests. | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFlashlightCookieFactory.cs`<br>`Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs` | **Phase 1** (`P1-S01`) |
| **4** | **Flashlight feels robotically welded to crosshair** | `CoopTacticalFlashlightController.UpdateRigPose()` implements exponential `Quaternion.Slerp` lag, **but completely bypasses it** (`SetPositionAndRotation`) whenever `_externalSocketTransform != null`—which is ALWAYS true whenever `CoopDualRigFlashlightRouter` is active! | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalFlashlightController.cs`<br>`Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` | **Phase 1** (`P1-S02`) |
| **5** | **Flat blue ambient washout across arena; glowing blue 1P arms; open sky leaks** | (a) `CZ_Arena_AshCreek.unity` has **no ceiling/roof** above its 4m walls (`Slab_Courtyard`, `Slab_NorthSignalYard`, `Slab_EastArmory`), letting default blue skybox & moonlight flood the floor.<br>(b) `ArenaLightingDomain.PowerOffSpec` sets `ambientIntensity = 1.10f`, `ambientColor = #18202B`, `moonlightIntensity = 0.52f`, `postExposure = 0.28f`—far too bright and blue.<br>(c) `CoopViewModelCameraRig._viewModelFillLight` blasts cool blue-white `(0.86, 0.88, 0.92)` at `intensity = 0.42f` onto the blue starter gloves regardless of surrounding darkness. | `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs`<br>`Assets/LastSignal/Scripts/CoopZombies/Domain/ArenaLightingDomain.cs`<br>`Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs`<br>`Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopViewModelCameraRig.cs` | **Phase 3** (`P3-S05`, `P3-S06`) |
| **6** | **Broken test components in DefaultVolumeProfile; banding & weak contact grounding** | `DefaultVolumeProfile.asset` contains orphaned Unity internal test components (`CopyPasteTestComponent2`, `CopyPasteTestComponent3`, `VolumeComponentSupportedEverywhere` with missing script GUIDs). Camera `dithering` is not explicitly enforced on `UniversalAdditionalCameraData`, causing dark-scene gradient banding; SSAO is downsampled at low intensity (`0.5`, radius `0.35`); and the greybox floor lacks architectural shadow casters to validate long tactical shadows. | `Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset`<br>`Assets/LastSignal/Settings/Rendering/PC_Renderer.asset`<br>`Assets/LastSignal/Settings/Rendering/PC_RPAsset.asset`<br>`Assets/LastSignal/Settings/Rendering/LightingProfiles/*.asset` | **Phase 4** (`P4-S07`, `P4-S08`) & **Phase 5** (`P5-S09`, `P5-S10`) |

---

## 2. Non-Negotiable Production Invariants & Test Contracts

Every sprint prompt in this program MUST preserve the following repository contracts. Breaking any of these will fail existing EditMode or PlayMode verification gates:

1. **Single Primary SpotLight Per Player (`S-CHAR-06.1`):**
   - `CoopDualRigFlashlightRouter.ActiveSpotLightCount` MUST equal `1` when active and `0` when dead/disabled.
   - `CoopUnifiedDualRigPlayModeTests.CountActiveSpotLights(root)` MUST remain `<= 1`.
   - **Design Solution:** Achieve rich hotspot + wide spill + wall-bounce illumination using **1 primary shadow-casting SpotLight** (with an upgraded multi-zone optical cookie) + **1 lightweight local-only non-shadow `LightType.Point` close-range bounce/fill light** (which is NOT a `SpotLight` and adds zero shadow maps!).
2. **Exclusive Dual-Rig Cone Invariant (`CoopDualRigIsolationPlayModeTests`):**
   - `FpVolumetricCone` (on `CoopDualRigLayers.FpViewModelLayer`) and `TpVolumetricCone` (on `DefaultWorldLayer`) MUST NEVER be enabled simultaneously (`IsFpConeActive != IsTpConeActive` when flashlight is ON).
   - `CoopDualRigIsolationPlayModeTests` explicitly asserts `IsFpConeActive == true` in `LocalFirstPerson` mode and `IsTpConeActive == true` in `LocalThirdPersonDebug` / `RemoteThirdPerson` modes.
   - **Design Solution:** Keep both renderers wired to their exact layers and enable states, and differentiate 1P vs 3P visual weight strictly inside the shader via `MaterialPropertyBlock` (`_IsFirstPerson`, `_AxialFadeStrength`, `_Intensity`), preventing 1P crosshair washout without breaking layer or enable-state assertions!
3. **Zero Steady-State GC Allocations (`0 B/frame`):**
   - `S034D_Volumetric_Flashlight_PlayModeTests`, `UrpLightingParityAuditTests`, `CoopDualRigIsolationPlayModeTests`, `CoopUnifiedDualRigPlayModeTests`, and `CoopLightFeelPlayModeTests` all assert `GC.GetTotalMemory(false)` or `GC.GetAllocatedBytesForCurrentThread()` delta `== 0L` across 60 steady-state ticks.
   - All `Physics.SphereCastNonAlloc`, `MaterialPropertyBlock`, `ParticleSystem`, and lighting update paths MUST pre-allocate buffers once in `Awake()`/`Configure()` and allocate **0 bytes** in `Update()`/`LateUpdate()`.
4. **S034D Flashlight Beam & Cookie Bounds:**
   - `TacticalFlashlightDomain.HipSpotAngleDegrees` (60f), `AdsSpotAngleDegrees` (42f), `HipRangeMeters` (30f), `AdsRangeMeters` (36f), and `GetFogProfile(...)` exact constants are verified in `S034D_Volumetric_Flashlight_DomainTests`.
   - `S034D_Volumetric_Flashlight_PlayModeTests` verifies `spot.cookie.width == CoopFlashlightCookieFactory.CookieResolution`, `spot.range` in `[28..32]`, `spot.spotAngle` in `[58..65]`, `spot.innerSpotAngle` in `[22..26]`, and ViewModel layer exclusion from `spot.cullingMask`.
   - Keep `HipSpotAngleDegrees = 60f`, `innerSpotAngle = spotAngle * 0.40f` (`24°`), and `CookieResolution` consistent with the factory constant (updating `CookieResolution = 512` cleanly since the test checks `== CoopFlashlightCookieFactory.CookieResolution`, not a hardcoded `256`!).
5. **S033 Lighting State & URP ViaScripting Contract (`UrpLightingParityAuditTests`):**
   - `CoopLightingController` MUST keep `VolumeFrameworkUpdateMode.ViaScripting` with zero volume stack polls during steady-state frames.
   - `RenderSettings.ambientMode` MUST remain `AmbientMode.Trilight`.
   - `Blackout` fog density MUST remain strictly greater than `PowerOn` fog density; `Stalker` eye emissive multiplier in `Blackout` MUST remain strictly greater than `PowerOff` and `PowerOn`.
   - `V_AshCreek_Production.asset`, `VP_S033_PowerOff.asset`, and `VP_S033_Blackout.asset` MUST have active `Tonemapping` (`ACES`), active `Bloom` (`intensity > 0.1f`), and active `Vignette`.
   - Photosensitive clamps (`PhotosensitiveBlackoutMinScale`, `PhotosensitiveExfilMinPulse`, `AccessibilityMinIntensityMultiplier = 0.85f`) MUST remain untouched.
6. **S039 Ash Creek Topology & NavMesh Contract:**
   - The enclosed ceiling (`Environment_BunkerCeiling_Temp`) and tactical lighting showcase corner (`Environment_LightingShowcase_Temp`) MUST NEVER reduce corridor widths below `4.5m`, block the `14.0m` kiting ring, obstruct any of the 22 window vault openings, alter `BalanceCatalog` checksums, or break NavMesh reachability across zones.

---

## 3. Master 5-Phase / 10-Sprint Breakdown

| Phase | Phase Goal | Sprint ID | Prompt File | Primary Scope & Deliverable | Est. Context Load |
|---|---|---|---|---|---|
| **Phase 1**<br>*Dual-Layer Tactical Flashlight Optics & Dynamics* | Transform flat single-spot beam into a crisp, layered, physically weighted tactical weapon light. | **P1-S01** | `prompts/P1_S01_Tactical_Cookie_and_DualZone_Bounce_Light.md` | 512x512 multi-ring tactical reflector cookie + proximity-scaled non-shadow `PointLight` bounce/spill fill (preserving `ActiveSpotLightCount == 1`). | 5 files |
| | | **P1-S02** | `prompts/P1_S02_Tactical_Angular_Lag_and_DualRig_Routing_Polish.md` | Re-enable frame-rate-independent `Quaternion.Slerp` rotational lag + clamped deviation under `CoopDualRigFlashlightRouter`, subtle walk/sprint micro-sway, ADS tightening, and remote smoothness. | 5 files |
| **Phase 2**<br>*View-Aware URP Volumetric Beam Shader & Dust Motes* | Eliminate 1P milky fog veil & 3P plastic cone; achieve soft-depth cinematic volumetric beams at $0 cost. | **P2-S03** | `prompts/P2_S03_URP_SoftDepth_ViewAware_Volumetric_Beam_Shader.md` | Rewrite `LastSignal_FlashlightCone.shader` (URP 17.5/Metal/D3D11 safe): `SampleSceneDepth` soft intersection, sharp Fresnel falloff, 1P axial view-angle fade (`_IsFirstPerson`), dual-layer scrolling atmospheric noise, unified FP/TP cone mesh. | 6 files |
| | | **P2-S04** | `prompts/P2_S04_Dynamic_SphereCast_Beam_Clamping_and_Dust_Motes.md` | Zero-GC `Physics.SphereCastNonAlloc` beam length clamping (no wall bleed), bounce light proximity coupling, and lightweight GPU-friendly volumetric dust-mote particle system (`CoopFlashlightDustMotesPresenter`). | 6 files |
| **Phase 3**<br>*Enclosed Bunker Ceiling, Sky-Leak Seal & Dark Ambient* | Seal open skybox light leaks on `CZ_Arena_AshCreek` and establish true horror darkness + grounded 1P arms. | **P3-S05** | `prompts/P3_S05_AshCreek_Enclosed_Bunker_Ceiling_and_LightSeal.md` | Deterministic `CoopBunkerCeilingAuthoringUtility` creating `Environment_BunkerCeiling_Temp` over Courtyard, North Signal Yard & East Armory (shadow-casting slabs, structural ribs, perimeter light-seal fascia, recessed light bays, 1-click SyntyPass swap). | 4 files |
| | | **P3-S06** | `prompts/P3_S06_Dark_Ambient_Calibration_and_ViewModel_Fill_Balance.md` | Recalibrate `ArenaLightingDomain` dark floor (`#080B10`), eliminate flat blue washout, balance `EmergencySconces` & `ExitSigns` HDR contrast, and replace bright blue `ViewModelFillLight` (`0.42f`) with subtle flashlight-coupled bounce fill (`0.10–0.18f`). | 7 files |
| **Phase 4**<br>*URP 17.5 Post-Processing, SSAO, Dithering & Shadows* | Lock in Synty-ready filmic contrast, banding-free dark gradients, grounded contact shadows, and clean quality tiers. | **P4-S07** | `prompts/P4_S07_URP_Volume_Profiles_Hygiene_ACES_Bloom_and_Dithering.md` | Strip corrupted test components from `DefaultVolumeProfile.asset`, calibrate ACES + selective HDR Bloom + SplitToning/ColorAdjustments across `V_AshCreek_Production` & `VP_S033_*`, and enforce `dithering = true` on `UniversalAdditionalCameraData`. | 7 files |
| | | **P4-S08** | `prompts/P4_S08_SSAO_Shadow_Bias_and_ForwardPlus_Quality_Tiers.md` | Calibrate `PC_Renderer.asset` SSAO for crisp low-poly contact grounding, tune `PC_RPAsset.asset` & flashlight shadow bias/normal-bias/near-plane, and verify Low/Medium/High quality tiers + `CoopVolumetricAtmosphereDirector` harmony. | 7 files |
| **Phase 5**<br>*Pre-Synty Showcase Corner, Co-op Parity & Final Gate* | Validate lighting on realistic architectural silhouettes and lock in regression + SyntyPass handoff readiness. | **P5-S09** | `prompts/P5_S09_PreSynty_Bunker_Lighting_Showcase_Corner.md` | Deterministic `CoopLightingShowcaseCornerUtility` adding a removable architectural lighting proof vignette (`Environment_LightingShowcase_Temp`: pillars, slatted barricade, crates, reflective metal barrel, bulkhead sconce, zombie silhouettes) inside Courtyard without violating S039 NavMesh/corridor bounds. | 5 files |
| | | **P5-S10** | `prompts/P5_S10_Full_Coop_Lighting_Regression_and_SyntyPass_Handoff_Gate.md` | Full automated EditMode + PlayMode test suite (`S055`), 4-player Co-op lighting budget/shadow audit, cross-API shader validation (Metal/D3D11), 0 B/frame GC audit, and SyntyPass Zero-Rework Handoff Report. | 8 files |

---

## 4. Token-Efficient Antigravity Execution Architecture

`Last Signal` contains **825 C# scripts** and **4,381 archive entries**. If an AI agent recursively greps the whole repo or reads unrelated systems (`Animation`, `Audio`, `Netcode RPCs`, `WaveDirector`, `SupplyBox`, `Weapons`), context balloons past 100K+ tokens, degrading output precision and wasting budget.

Every sprint prompt in `prompts/` enforces a **Three-Tier Context Isolation Protocol**:

1. **Tier 1 — `READ-ONLY CONTEXT` (Strictly 2–5 files):** Only the upstream domain specs, interfaces, or test files whose contracts must be honored.
2. **Tier 2 — `TARGET WRITE FILES` (Strictly 1–4 files):** The exact scripts, shaders, materials, or assets that this sprint creates or modifies.
3. **Tier 3 — `FORBIDDEN / DO-NOT-LOAD` Scope:** Explicitly instructs Antigravity NOT to open `Assets/ThirdParty/`, `Docs/06_Implementation_Records/`, unrelated `CoopPlayerController` locomotion/animation files, audio catalogs, or full `.unity` YAML dumps (scene changes are always executed deterministically via Unity Editor C# Authoring Menus!).

### Why Deterministic Editor Authoring Scripts Are Mandatory
- Never let an AI agent hand-edit raw `.unity` or `.asset` YAML files unless explicitly fixing small URP settings (`DefaultVolumeProfile.asset`, `PC_Renderer.asset`, `PC_RPAsset.asset`).
- Scene geometry (`Environment_BunkerCeiling_Temp`, `Environment_LightingShowcase_Temp`), materials (`M_FlashlightVolumetricBeam.mat`), and VolumeProfiles (`VP_S033_*.asset`) are authored through idempotent C# Editor Menu commands under `Last Signal/Coop Zombies/...`, matching the project's existing `CoopS033LightingAuthoringMenu` and `CoopZombiesArenaAuthoringMenu` pattern.

---

## 5. SyntyPass Zero-Rework Migration Guarantee

When you purchase **SyntyPass** (`POLYGON - Apocalypse`, `Military`, `City Zombies`, `Sidekick Zombies`, `INTERFACE - Apocalypse HUD`), **100% of Phases 1–4 stay intact** without rewriting a single line of flashlight or lighting code:
- **Phase 1 & 2 (Flashlight Optics, Cookie, Lag, Soft-Depth Volumetric Shader, SphereCast Clamping, Dust Motes):** Completely geometry-agnostic; automatically casts crisp shadows across Synty props, chain-link fences, and zombies.
- **Phase 3 (`Environment_BunkerCeiling_Temp` & Dark Ambient):** Delete or disable the single root object `Environment_BunkerCeiling_Temp` once Synty modular bunker ceilings/skybox are placed, and keep the exact calibrated `ArenaLightingDomain` dark floor + `ViewModelFillLight` bounce curve.
- **Phase 4 (ACES, Selective HDR Bloom, SplitToning, Dithering, SSAO):** Tuned explicitly for Synty's flat-shaded low-poly geometry (SSAO grounds Synty edges, ACES prevents plastic highlight clipping, selective Bloom isolates HDR emissives).
- **Phase 5 (`Environment_LightingShowcase_Temp`):** Delete or swap the single root object once real Synty Courtyard dressing begins; keep the `S055` automated test suite permanently as a CI regression guard.
