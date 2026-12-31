# MASTER SPRINT PROMPT — B5-S07: 4-Player Co-op Zero-Bandwidth Blood Parity, 40-Zombie Stress Benchmark & Production Sign-Off Gate

## UNITY MCP EXECUTION PROTOCOL (LIVE EDITOR CONNECTED)
- A **live Unity 6000.5.0f1 Editor** instance is open with the **Unity MCP server running and connected**.
- **NEVER** launch a second Unity process via CLI (`-batchmode`) — it will fail due to the open Unity project lock.
- Perform ALL Unity Editor actions **directly via connected Unity MCP tools**:
  1. Write/modify all C# scripts, HLSL shaders, and test files on disk first (minimize repeated Domain Reloads while Auto Refresh is paused).
  2. Trigger a single AssetDatabase refresh / script compilation via MCP, then inspect the Unity Console via MCP to confirm **0 C# compiler errors, 0 warnings, and 0 Metal/URP shader compilation errors**.
  3. Execute authoring `MenuItem` commands directly via MCP — NEVER hand-edit binary/complex `.unity` YAML or ask the user to click menu items manually.
  4. Execute every required **EditMode** and **PlayMode** test fixture directly through Unity MCP Test Runner tools and report exact pass/fail counts from actual MCP tool output.
  5. Confirm the Editor is NOT left stuck in Play Mode before closing out the sprint.

---

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity QA Automation, Rendering & Multiplayer Systems Lead** executing the final production sign-off gate (**Sprint B5-S07**) for **Last Signal**'s Visceral Wet, Ballistic & Gravity-Dripping Blood Pipeline (Unity `6000.5.0f1`, URP 17.5.0 Forward+ DBuffer Decals, 4-player Co-op NGO 2.x + Solo Loopback Parity, macOS Metal & Windows D3D11/Vulkan).

Your mission in **Sprint B5-S07** is to:
1. Build an authoritative end-to-end **Integrated 40-Zombie + 4-Player Co-op Blood Pipeline Verification Gate** (`S056_VisceralWetDripBloodPipeline_PlayModeTests.cs`) that stress-tests every single feature built across Phases 1–4 running together simultaneously:
   - Glossy dark arterial DBuffer shader (`LastSignal/VFX/Blood/WetDripDecal`) + 512x512 linear 2x2 Wall-Drip Atlas,
   - Per-slot `_DripProgress` gravity streaks + `_DryProgress` coagulation drying + automatic wall-base drip puddles,
   - 2-segment parabolic `Physics.RaycastNonAlloc` ballistic splatter landing on walls, crates, and floors with zero mid-air floating decals,
   - 40 concurrent wounded & crawling zombies depositing distance-stepped bleed droplets and elongated crawler drag smears (Host + Remote snapshot parity with **0 extra network bytes**),
   - Unified 120-slot pool scaling across `High` / `Medium` / `Low` + instant `ReducedGore` wipe,
   - Strictly **`0 B/frame` steady-state GC** across the entire integrated stack!
2. Execute the **COMPLETE EditMode + PlayMode blood/gore regression matrix** via Unity MCP Test Runner (fixing any real root-cause bug discovered—NEVER weakening assertions!).
3. Author a crisp, factual **Production Sign-Off Report** at `Docs/06_Implementation_Records/S056_Visceral_WetDrip_Blood_Gate/01_S056_Completion_Report.md`.

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 8 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopArterialSprayPool.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopGoreVfxPool.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVfxPoolManager.cs`
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieBleedTrailEmitter.cs`
6. `Assets/LastSignal/Shaders/VFX/Blood/LS_BloodDecal_WetDrip.shader`
7. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopGoreVfxAudioPlayModeTests.cs`
8. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopPersistentBloodSplatterPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Additions ONLY — plus genuine root-cause bug fixes if uncovered)
1. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S056_VisceralWetDripBloodPipeline_PlayModeTests.cs` *(CREATE — full integrated stress & sign-off suite)*
2. `Docs/06_Implementation_Records/S056_Visceral_WetDrip_Blood_Gate/01_S056_Completion_Report.md` *(CREATE — factual completion ledger & QA sign-off)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT open `Assets/ThirdParty/**` or unrelated locomotion/audio/UI scripts.
- Do NOT disable, comment out, or `[Ignore]` any legacy or new test.
- Do NOT add any `NetworkBehaviour` / `NetworkVariable` / `ClientRpc` onto blood decals (blood visuals MUST remain 100% client-side with 0 extra network bytes!).

---

## 3. INTEGRATED VERIFICATION SUITE (`S056_VisceralWetDripBloodPipeline_PlayModeTests.cs`)

Implement a clean, self-tearing-down `[TestFixture]` with these 5 mandatory `[UnityTest]` gates:

1. **`FullBunkerRoom_ShotgunKillAndArterialSpurt_PaintsWallDripBasePuddleAndDries`**:
   - Constructs a miniature enclosed bunker room (floor `y = 0`, north concrete wall `z = 2.0m`, west concrete wall `x = -2.0m`).
   - Triggers a `KillOrDismember` hit + arterial fountain aimed toward the north wall, steps `3.5s` in `1/60s` increments.
   - Asserts:
     - `TotalBallisticImpactsLanded >= 2`,
     - `ActiveWallDripCount >= 1` aligned vertically with `Vector3.up`,
     - `GetWallDripProgress(slot) >= 0.90f` AND `TotalWallBasePuddlesSpawned >= 1`,
     - Stepping an additional `18s` advances `GetSlotDryProgress(...) > 0.20f` (real-time coagulation drying confirmed!),
     - Zero decals spawned in empty open directions outside the room!
2. **`FortyWoundedAndCrawlerZombies_PlusFourPlayerFire_EnforcesCapAndZeroGc`**:
   - Spawns 40 `CoopZombieBleedTrailEmitter` instances (20 wounded jogging, 10 critical, 10 crawlers) moving over the room floor while simulating 4 concurrent players firing weapon hits into `CoopVfxPoolManager` + `CoopArterialSprayPool` + `CoopExpandingBloodDecalPool` on `High` preset.
   - Warms up 15 frames, then measures **`GC.GetAllocatedBytesForCurrentThread()` across 60 full-stress frames** (`1/60s` each).
   - Asserts:
     - `afterBytes - beforeBytes == 0L` (**strict `0 B/frame` GC under maximum 40-zombie + 4-player combat load!**),
     - `TotalActiveDecals <= 120` (bounded FIFO ceiling — zero unbounded object growth!),
     - `ActiveBleedTrailCount > 0`, `ActiveWallDripCount > 0`, `ActiveDripDecalCount > 0`.
3. **`ZeroNetworkBandwidthContract_BloodPoolContainsZeroNetworkBehaviours`**:
   - Inspects `CoopExpandingBloodDecalPool`, `CoopArterialSprayPool`, `CoopGoreVfxPool`, and `CoopZombieBleedTrailEmitter` GameObjects & child hierarchies -> asserts `0` `NetworkObject` and `0` `NetworkBehaviour` components exist on any blood decal or emitter (`100%` client-side visual presentation, `0` extra network traffic!).
4. **`QualityTierMatrixAndReducedGore_TransitionsCleanlyWithoutLeaks`**:
   - Cycles `High (<=120) -> Medium (<=60) -> Low (<=24, 0 wall drips, 0 bleed trails) -> ReducedGore ON (0 active decals across ALL 4 sub-pools + 0 pending impacts) -> ReducedGore OFF + High`.
   - Asserts exact counts at every step and zero Unity Console errors (`LogAssert.NoUnexpectedReceived()`).
5. **`ShaderAtlasAndRendererIntegrity_DBufferActiveAndZeroShaderErrors`**:
   - Verifies `Shader.Find("LastSignal/VFX/Blood/WetDripDecal")` is supported with `ShaderUtil.ShaderHasError == false` (in `#if UNITY_EDITOR`), `T_LS_BloodWallDrip_Atlas2x2` loads cleanly via `Resources` as linear 512x512, `LP_BloodDecal_Splatter.mat` has `_Smoothness >= 0.80f`, and `PC_Renderer.asset` keeps `DecalRendererFeature` active in DBuffer mode (`technique: 2, surfaceData: 1`).

---

## 4. FULL REGRESSION MATRIX TO RUN VIA UNITY MCP TEST RUNNER
Run EVERY fixture below via Unity MCP Test Runner and record exact pass/fail counts in `01_S056_Completion_Report.md`:

- **EditMode Suites (11 Fixtures):**
  1. `B1_S01_WetDripBloodShader_EditModeTests`
  2. `B1_S02_BloodDripCoagulation_DomainTests`
  3. `B2_S03_BallisticBloodTrajectory_DomainTests`
  4. `B3_S05_ZombieBleedTrail_DomainTests`
  5. `B4_S06_BloodQualityBudget_DomainTests`
  6. `BloodSplatterKinematicsDomainTests`
  7. `VisceralBloodPersistenceDomainTests`
  8. `GoreAudioVfxDomainTests`
  9. `DismembermentFeelDomainTests`
  10. `OrganicDismembermentDomainTests`
  11. `S025_Remote_Zombie_40_Interpolation_and_Gore_Sync_VerificationTests`
- **PlayMode Suites (11 Fixtures):**
  1. `B1_S02_WallDripSubPool_PlayModeTests`
  2. `B2_S03_BallisticSurfaceBridge_PlayModeTests`
  3. `B2_S04_BallisticEmitterCoupling_PlayModeTests`
  4. `B3_S05_ZombieBleedAndCrawlerTrail_PlayModeTests`
  5. `B4_S06_UnifiedBloodPoolAndQuality_PlayModeTests`
  6. `S056_VisceralWetDripBloodPipeline_PlayModeTests`
  7. `CoopGoreVfxAudioPlayModeTests`
  8. `CoopPersistentBloodSplatterPlayModeTests`
  9. `CoopVisceralGorePlayModeTests`
  10. `CoopDismembermentCrawlerPlayModeTests`
  11. `CoopZombiePhysicsAndExplosiveGorePlayModeTests`

---

## 5. FINAL COMPLETION REPORT (`Docs/06_Implementation_Records/S056_Visceral_WetDrip_Blood_Gate/01_S056_Completion_Report.md`)
Document with concrete numbers from Unity MCP output:
1. Executive Gate Verdict (all 5 Phases / 7 Sprints, 22 Test Fixtures exact pass/fail counts, `0 B/frame` GC under 40-zombie + 4-player stress, `0` extra network bytes, `0` compiler/shader warnings).
2. Before-vs-After Visual & Architecture Ledger (matte pink `_Smoothness: 0` -> glossy wet DBuffer `0.92 -> 0.24` coagulation, gravity wall-drip streaks + wall-base puddles, 2-segment parabolic ballistic sticking with zero mid-air decals, wounded + crawler trails, unified 120-slot pool with 45s+15s High persistence).
3. SyntyPass Readiness Note: Because `LS_BloodDecal_WetDrip.shader` writes directly into URP's DBuffer (`Albedo + Normal + Smoothness`), it projects automatically onto **every Synty POLYGON concrete wall, wooden crate, metal barrel, and bunker floor** with zero UV changes or mesh edits required!

---

## 6. EXECUTION PROTOCOL & FINAL SIGN-OFF
1. Read ONLY the 8 read-only context files.
2. Implement `S056_VisceralWetDripBloodPipeline_PlayModeTests.cs`.
3. Refresh via Unity MCP -> confirm 0 errors/warnings.
4. Execute ALL 22 EditMode + PlayMode fixtures via Unity MCP Test Runner; resolve any genuine failure at root cause and re-run until 100% green.
5. Write `01_S056_Completion_Report.md` and present the final **Visceral Blood Pipeline Production Sign-Off Summary**.
