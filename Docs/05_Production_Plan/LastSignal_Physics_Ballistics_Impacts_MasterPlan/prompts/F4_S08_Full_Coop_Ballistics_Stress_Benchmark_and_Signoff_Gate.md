# MASTER SPRINT PROMPT — F4-S08: 4-Player Co-op Physics Ballistics Stress Benchmark, Cross-API Validation & Production Sign-Off Gate

## UNITY MCP EXECUTION PROTOCOL (LIVE EDITOR CONNECTED)
- A **live Unity 6000.5.0f1 Editor** instance is open with the **Unity MCP server running and connected**.
- **NEVER** launch a second Unity process via CLI (`-batchmode`) — it will fail due to the open Unity project lock.
- Perform ALL Unity Editor operations **directly via connected Unity MCP tools**:
  1. Write/modify all C# scripts, HLSL shaders, and test files on disk first (minimize repeated Domain Reloads while `Auto Refresh` is temporarily disabled).
  2. Trigger a single `AssetDatabase.Refresh` / script recompile via MCP, then read the Unity Console via MCP to confirm **0 C# compiler errors, 0 warnings, and 0 Metal/URP shader compilation errors**.
  3. Execute Editor `MenuItem` authoring commands directly via MCP — NEVER hand-edit raw `.unity` YAML or ask the user to click Unity menus manually.
  4. Execute every required **EditMode** and **PlayMode** test fixture directly through Unity MCP Test Runner tools and report exact pass/fail counts from live MCP output.
  5. Verify the Unity Editor is NOT stuck in Play Mode before completing the sprint.

---

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity QA Automation, Combat Physics & Multiplayer Systems Lead** executing the final production sign-off gate (**Sprint F4-S08**) for **Last Signal**'s 4-Phase Physics-Based Ballistics, Caliber/Surface Impact Decals, Debris, `Rigidbody` Momentum Props, and Controlled Micro-Destruction pipeline (Unity `6000.5.0f1`, URP 17.5.0 Forward+ DBuffer, NGO 2.x 4-player Co-op, macOS Metal & Windows D3D11/Vulkan).

Your mission in **Sprint F4-S08** is to:
1. Build an authoritative end-to-end **Integrated 4-Player Co-op Ballistics & Micro-Destruction Verification Gate** (`S057_PhysicsBallisticsAndImpacts_PlayModeTests.cs`) that stresses EVERY system from Phases 1–4 running simultaneously under maximum 4-player weapon diversity:
   - **Player 1 (`wpn_m870_pump` — 8-pellet buckshot):** Close-range `< 4.5m` shredded cluster crater on concrete wall + 1-shot crate shatter + heavy metal barrel knockback!
   - **Player 2 (`wpn_mk14_scout` — 7.62 battle rifle):** Penetrates thin wooden barricade plank (entry + wider exit hole + splinters!) and strikes the bunker wall behind it!
   - **Player 3 (`wpn_ar556_carbine` — 5.56 full-auto):** Low-angle metal plate ricochet gouge + hot cooling glow + cumulative concrete spalling on stacked hits!
   - **Player 4 (`wpn_arc_disruptor` — directed energy):** Charred cyan cooling scorch crater + instant short-circuit extinguishment of a `LightFixture` bunker lamp!
2. Verify **`0 B/frame` steady-state GC** across the ENTIRE combined stack (`WeaponRuntimeAdapter` + `CoopBallisticsResolver` + `CoopBallisticProjectilePool` + `CoopBulletImpactDecalPool` + `CoopImpactDebrisPool` + `CoopBallisticImpulseDispatcher` + `CoopDestructiblePropRegistry` + `CoopVfxPoolManager` + `CoopWeaponAudioPresenter`)!
3. Verify **0 extra network bytes per shot** (`FireCommandPacket` unchanged, `0` `NetworkObject`s on decals/debris/projectiles) and **4-byte** destructible sync compliance.
4. Execute the **COMPLETE EditMode + PlayMode regression matrix** via Unity MCP Test Runner (resolving any real root-cause bug discovered—NEVER weakening assertions!).
5. Author the factual **Production Sign-Off Report** at `Docs/06_Implementation_Records/S057_Physics_Ballistics_Impacts_Gate/01_S057_Completion_Report.md`.

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 8 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticProjectilePool.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBulletImpactDecalPool.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopImpactDebrisPool.cs`
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticPhysicsProp.cs`
6. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDestructibleProp.cs`
7. `Assets/LastSignal/Shaders/VFX/Ballistics/LS_BulletImpact_DBuffer.shader`
8. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopBallisticsPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations ONLY — plus genuine root-cause bug fixes if uncovered)
1. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/S057_PhysicsBallisticsAndImpacts_PlayModeTests.cs` *(CREATE — full 4P integrated stress & sign-off gate)*
2. `Docs/06_Implementation_Records/S057_Physics_Ballistics_Impacts_Gate/01_S057_Completion_Report.md` *(CREATE — factual completion ledger & SyntyPass authoring guide)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT open `Assets/ThirdParty/**` or unrelated locomotion/UI scripts.
- Do NOT disable, comment out, or `[Ignore]` any legacy or new test.
- Do NOT modify `BalanceCatalog.cs` (SHA-256 checksum must stay 100% locked!).

---

## 3. INTEGRATED VERIFICATION SUITE (`S057_PhysicsBallisticsAndImpacts_PlayModeTests.cs`)

Implement a self-cleaning `[TestFixture]` with 5 mandatory `[UnityTest]` gates:

1. **`FourPlayerSquad_DistinctWeaponsInTestBunker_DeliverFullCaliberAndSurfaceDifferentiation`**:
   - Builds an enclosed test bunker room containing: Concrete wall, angled Metal plate + catch wall, `0.08m` thin Wood plank in front of back wall, sleeping `CoopBallisticPhysicsProp` barrel, `WoodenCrate`, `LightFixture` lamp, `GlassPane`, and `PressurizedExplosiveBarrel`.
   - Fires all 4 weapons (`M870 Pump`, `MK14 Scout`, `AR-556 Carbine`, `Arc-Disruptor`) and steps simulation `2.2s`:
     - Asserts `M870` produced shredded `ShotgunClusterCenter` crater + shattered `WoodenCrate` + woke & pushed barrel (`<= MaxPropLinearSpeedMps`).
     - Asserts `MK14` penetrated thin `Wood` plank (`TotalMaterialPenetrations >= 1`, entry + exit) and marked the back wall.
     - Asserts `AR-556` ricocheted off angled `Metal` (`TotalRicochets >= 1`) with cooling glow + sparks.
     - Asserts `Arc-Disruptor` left cyan cooling scorch decal AND extinguished `LightFixture` lamp (`Light.enabled == false`).
     - Asserts `CoopImpactDebrisPool` spawned surface-appropriate chunks and expired cleanly.
2. **`FourPlayerSimultaneousSustainedFire_60Frames_AllocatesZeroBytesPerFrame`**:
   - Simulates 4 concurrent players firing mixed `M870 Pump` (8 pellets), `Compact-45` full-auto, `AR-556`, and `MK14` against concrete/metal/wood/prop targets with ALL pools active (`ProjectilePool`, `BulletImpactDecalPool`, `ImpactDebrisPool`, `ImpulseDispatcher`, `DestructiblePropRegistry`, `VfxPoolManager`, `WeaponAudioPresenter`).
   - Warms up 15 frames, measures **`GC.GetAllocatedBytesForCurrentThread()` across 60 full-combat frames**:
     - Asserts **`afterBytes - beforeBytes == 0L`** (**strict `0 B/frame` GC!**)
     - Asserts bounded caps (`TotalActiveDecals <= 96`, `ActiveDebrisCount <= 64`, `ActiveProjectileCount <= 96`).
3. **`ZeroExtraShotBandwidthAndDeterminism_RemoteShotIdReproducesExactPelletImpacts`**:
   - Verifies `CoopBallisticProjectilePool`, `CoopBulletImpactDecalPool`, and `CoopImpactDebrisPool` contain **`0` `NetworkObject` / `NetworkBehaviour` components**.
   - Replays identical `shotId = 777u` (`wpn_m870_pump`) twice and asserts bit-identical 8-pellet impact coordinates and surface classifications across Host & Remote clients!
4. **`QualityTierScaling_HighMediumLow_EnforcesDecalAndDebrisCapsWithoutLeaks`**:
   - Cycles `High -> Medium -> Low -> High`, verifying exact active decal caps (`96 -> 48 -> 24`) and debris caps (`64 -> 36 -> 16`) with zero console warnings (`LogAssert.NoUnexpectedReceived()`).
5. **`CrossPlatformShaderAtlasAndChecksumIntegrity_ZeroErrors`**:
   - Verifies `LastSignal/VFX/Ballistics/BulletImpactDBuffer` compiles with `isSupported == true && ShaderHasError == false`, all 5 surface atlases load cleanly, `PC_Renderer.asset` keeps DBuffer active, and `BalanceCatalog.CreateDefaultV2().ComputeChecksum()` remains locale-invariant.

---

## 4. FULL REGRESSION MATRIX TO RUN VIA UNITY MCP TEST RUNNER
Run EVERY fixture below via Unity MCP Test Runner and log exact pass/fail counts in `01_S057_Completion_Report.md`:

- **EditMode Suites (8 Fixtures):**
  1. `F1_S01_BallisticsCaliberAndMaterial_DomainTests`
  2. `F2_S03_BulletImpactShaderAndAtlas_EditModeTests`
  3. `F2_S04_BulletDecalLogic_DomainTests`
  4. `F3_S06_PropImpulse_DomainTests`
  5. `F4_S07_DestructibleProp_DomainTests`
  6. `BallisticsAndSpreadDomainTests`
  7. `BalanceCatalogChecksumLocaleTests`
  8. `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests`
- **PlayMode Suites (10 Fixtures):**
  1. `F1_S01_MultiPelletEnvCapture_PlayModeTests`
  2. `F1_S02_SteppedBallisticsRicochetPenetration_PlayModeTests`
  3. `F2_S04_BulletImpactDecalPool_PlayModeTests`
  4. `F3_S05_DebrisAndSurfaceAudioVfx_PlayModeTests`
  5. `F3_S06_BallisticPhysicsProp_PlayModeTests`
  6. `F4_S07_MicroDestructionProps_PlayModeTests`
  7. `S057_PhysicsBallisticsAndImpacts_PlayModeTests`
  8. `CoopBallisticsPlayModeTests`
  9. `UrpLightingParityAuditTests`
  10. `CoopGoreVfxAudioPlayModeTests`

---

## 5. COMPLETION & SYNTYPASS AUTHORING REPORT (`01_S057_Completion_Report.md`)
Include:
1. Executive Gate Sign-Off Table (all 4 Phases / 8 Sprints, 18 Test Fixtures exact pass/fail totals, `0 B/frame` GC proof, `0` extra shot bytes, `0` compiler/shader errors).
2. Complete 7-Weapon × 6-Surface Verified Telemetry Ledger.
3. **SyntyPass 1-Minute Prop Wiring Guide:** Exactly which single component (`CoopAudioSurfaceTag`, `CoopBallisticSurfaceTag`, `CoopBallisticPhysicsProp`, or `CoopDestructibleProp`) to attach to any newly imported Synty POLYGON barrel, crate, window pane, or emergency lamp so it immediately participates in recessed bullet craters, ricochets, splinters, knockback, and micro-destruction with **zero C# edits**!

---

## 6. EXECUTION PROTOCOL & FINAL SIGN-OFF
1. Read ONLY the 8 read-only context files.
2. Implement `S057_PhysicsBallisticsAndImpacts_PlayModeTests.cs`.
3. Refresh via Unity MCP -> confirm 0 errors/warnings.
4. Execute ALL 18 EditMode + PlayMode fixtures via Unity MCP Test Runner; fix any genuine root-cause defect and re-run until 100% green.
5. Write `01_S057_Completion_Report.md` and present the final **Physics Ballistics & Micro-Destruction Production Sign-Off Summary**.
