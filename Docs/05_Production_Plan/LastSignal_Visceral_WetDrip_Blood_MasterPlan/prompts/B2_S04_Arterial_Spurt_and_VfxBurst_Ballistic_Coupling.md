# MASTER SPRINT PROMPT — B2-S04: Arterial Spurt, Shotgun/Rifle Hit Burst & Gore Orchestrator Ballistic Splatter Coupling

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
You are a **Principal Unity Combat VFX & Gameplay Systems Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op Zombie Survival FPS).

In **B2-S03**, we built the strictly `0 B/frame` GC **2-segment parabolic trajectory solver + 64-slot delayed landing queue** (`CoopExpandingBloodDecalPool.ScheduleBallisticBloodSpray(...)`) that routes airborne blood sprays cleanly onto vertical walls (spawning animated gravity wall drips!) and obliquely elongated floor splatters at exact flight arrival time—with **zero floating mid-air decals**.

Your mission in **Sprint B2-S04** is to wire **all live airborne blood emitters** into that ballistic impact bridge so shooting a zombie with the M9, M870 Pump, Assault Rifle, or dismembering a head/limb causes the visible airborne spray arc to physically stick to the walls, pillars, crates, and floors behind and beneath the zombie!

### Verified Live Callers to Connect (From Repository Audit)
1. **`CoopArterialSprayPool.cs` (`StepPool`, lines ~416–435):**
   - Currently emits rhythmic arterial blood fountains (`2.4 Hz` cardiac pulse over `1.25s`), and when `pressure > 0.18f` calls `decalPool.SpawnGroundBloodSplatterCluster(landOrigin, sprayFwd, 1, 0.45f)` — ignoring nearby walls and always dumping a generic dot on the ground!
   - **Upgrade:** On each high-pressure pulse tick (`pressure > 0.22f`), feed the exact stump emitter world position & jet velocity (`sprayFwd * Mathf.Lerp(2.4f, 6.2f, pressure) + Vector3.up * 1.1f`) into `decalPool.ScheduleBallisticBloodSpray(emitterPos, jetVel, rayCount: 1, severity01: pressure, seed: ...)`! Now a decapitated zombie standing beside a bunker wall visibly pumps pulsing arterial arcs straight onto the concrete wall and drips down!
2. **`CoopVfxPoolManager.cs` (`OnWeaponHitConfirmed`, `EmitHeadPopBurst`, `SpawnDismembermentBloodFountain`, lines ~650–778):**
   - Currently calls `SpawnBloodDecal` + `TrySpawnExitWoundDecal` (which places flat quads into `_bloodDecalPool` only).
   - **Upgrade:** Keep `_bloodDecalPool` intact (preserves every `ActiveBloodDecals`, `EvictedBloodDecals`, and `ExitWoundDecalCount` test assertion!), AND invoke `CoopExpandingBloodDecalPool.Instance?.ScheduleBallisticBloodSpray(...)` cleanly when `!CoopGoreSettings.ReducedGoreEnabled`:
     - Body hit (`HitFeedbackTier.Body`): `rayCount = 1`, exit speed `5.8 m/s`, `severity01 = 0.35f` (light directional wall/floor splash!).
     - Headshot / Critical (`HitFeedbackTier.Critical`): `rayCount = 2`, exit speed `8.0 m/s`, `severity01 = 0.72f` (high-velocity wall exit splatter + drip!).
     - Kill / Dismember / HeadPop (`HitFeedbackTier.KillOrDismember`): `rayCount = 4`, exit speed `9.6 m/s`, `severity01 = 1.0f` (dramatic multi-ray fan coating nearby walls, crates, and floor!).
   - Also darken `CoopVfxPoolManager.BloodDecalBaseColor` from `(0.62f, 0.48f, 0.48f, 0.88f)` -> **`(0.32f, 0.032f, 0.038f, 0.92f)`** and upgrade `GetOrCreateOwnedBloodDecalMaterial` smoothness to `0.86f` so fallback quad decals match our glossy dark burgundy DBuffer aesthetic!
3. **`CoopOrganicDismembermentController.cs` (`TriggerGore03Audiovisuals`, lines ~569–575):**
   - Currently calls `decalPool.ProjectWallExitSplatter(impactWorldPos, bulletDirWorld, isHeadPop ? 1.25f : 0.90f)` without `requireSolidSurface: true` (risking floating mid-air decals in open courtyards!).
   - **Upgrade:** Call `ProjectWallExitSplatter(..., requireSolidSurface: true)` AND call `decalPool.ScheduleBallisticBloodSpray(impactWorldPos, exitVel, rayCount: isHeadPop ? 4 : 2, severity01: isHeadPop ? 1.0f : 0.75f, ...)`!
4. **`CoopExplosiveGoreOrchestrator.cs` (`StepOrchestrator`, lines ~445–500):**
   - On `Wave1` (`GoreWaveKind.ArterialAndWallDecal`): pass `requireSolidSurface: true` to `ProjectWallExitSplatter` AND dispatch `ScheduleBallisticBloodSpray` with explosive/kill velocity (`rayCount: wave.IsCritical ? 4 : 2`) so explosive/head-pop kills coat surrounding concrete walls and pillars!
5. **`CoopVisceralGoreController.cs` (lines ~364–405):**
   - When triggering head-pop or limb-sever bursts (not ReducedGore), also schedule ballistic blood spray into `CoopExpandingBloodDecalPool.Instance` if present (never forcing a new GameObject creation in stripped tests if `CoopExpandingBloodDecalPool.Instance == null` unless desired—check `CoopVisceralGorePlayModeTests`!).

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 3 test files)
1. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopPersistentBloodSplatterPlayModeTests.cs`
2. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopGoreVfxAudioPlayModeTests.cs`
3. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopVisceralGorePlayModeTests.cs`

### TARGET WRITE FILES (Authorized Modifications / Creations ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopArterialSprayPool.cs` *(MODIFY — route pulsing arterial jets to `ScheduleBallisticBloodSpray`)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVfxPoolManager.cs` *(MODIFY — couple hit/head-pop/dismember bursts to `ScheduleBallisticBloodSpray` + calibrate dark glossy fallback decal material)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopOrganicDismembermentController.cs` *(MODIFY — `requireSolidSurface: true` + ballistic spray)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExplosiveGoreOrchestrator.cs` *(MODIFY — `requireSolidSurface: true` + ballistic spray)*
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVisceralGoreController.cs` *(MODIFY — ballistic spray hook when `CoopExpandingBloodDecalPool.Instance != null`)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/B2_S04_BallisticEmitterCoupling_PlayModeTests.cs` *(CREATE — end-to-end weapon hit + arterial fountain + orchestrator wall/floor sticking & 0-GC tests)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- Do NOT break `CoopGoreVfxAudioPlayModeTests.SteadyState_UpdateAndHeadPopExecution_AllocateZeroBytesPerFrame_AndPreserveTimeScale` (`0L` bytes GC across 60 frames!).
- Do NOT break `CoopPersistentBloodSplatterPlayModeTests.SteadyState_PersistentBloodDecalsArterialDripsAndLensSplatter_AllocateZeroBytesPerFrame` (`0L` bytes GC!).
- Do NOT break `CoopVfxPoolManager`'s existing `ActiveBloodDecals`, `EvictedBloodDecals`, `ExitWoundDecalCount`, or `HeadPopBloodBurstCount` counters.
- **CRITICAL GUARD FOR ISOLATED UNIT TESTS:** In `CoopVfxPoolManager` and `CoopVisceralGoreController`, use `CoopExpandingBloodDecalPool.Instance` (NOT `EnsureInstance()`) so lightweight isolated VFX tests that don't spawn `CoopExpandingBloodDecalPool` don't suddenly allocate a new `GameObject` during a GC-measured tick! Meanwhile, `CoopOrganicDismembermentController` and `CoopExplosiveGoreOrchestrator` already use `EnsureInstance()` and prewarm cleanly in setup!

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `CoopArterialSprayPool.cs` — Pulsing Arterial Wall & Floor Sticking
Inside `StepPool(float dt)` (around lines 416–435):
- Maintain a per-slot pulse emission accumulator (`slot.BallisticDropAccum`) so each active arterial fountain triggers **at most 1 ballistic ray every `0.18s`** while `pressure > 0.22f` (keeps raycast cost ultra-low: ~5–6 rays total per 1.25s fountain!).
- Compute exact jet velocity from `slot.EmitterTransform.forward` and cardiac pressure:
  ```csharp
  Vector3 sprayDir = slot.EmitterTransform.forward;
  float jetSpeed = Mathf.Lerp(2.4f, 6.4f, pressure);
  Vector3 jetVelocity = sprayDir * jetSpeed + Vector3.up * (0.85f * pressure);
  decalPool.ScheduleBallisticBloodSpray(
      slot.EmitterTransform.position,
      jetVelocity,
      rayCount: 1,
      severity01: Mathf.Clamp01(0.45f + pressure * 0.55f),
      seed: _ballisticSeed++);
  ```
- Keep the existing `SpawnGroundBloodSplatterCluster` fallback ONLY if `ScheduleBallisticBloodSpray` returned `0` AND a ground surface exists directly beneath—OR let `ScheduleBallisticBloodSpray`'s Segment 2 handle floor landing cleanly so zero duplicate dots stack on the exact same pixel! *(Verify `CoopPersistentBloodSplatterPlayModeTests` does not break: that test calls `SpawnGroundBloodSplatterCluster` directly and checks `0L` GC!)*

### 3.2 `CoopVfxPoolManager.cs` — Weapon Impact Ballistic Bridge & Dark Wet Calibration
1. Add deterministic `private uint _ballisticSeed = 0x7A31C5E9u;` (zero heap alloc!).
2. Helper method `private void TryScheduleBallisticSpray(Vector3 hitPoint, Vector3 exitDirection, int rayCount, float exitSpeedMps, float severity01)`:
   ```csharp
   CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.Instance;
   if (decalPool == null || CoopGoreSettings.ReducedGoreEnabled)
       return;

   Vector3 dir = exitDirection.sqrMagnitude > 0.0001f ? exitDirection.normalized : Vector3.forward;
   Vector3 velocity = dir * exitSpeedMps + Vector3.up * (0.45f + 0.65f * severity01);
   _ballisticSeed = BloodSplatterKinematicsDomain.MixSeed(_ballisticSeed, rayCount * 17 + 5);
   decalPool.ScheduleBallisticBloodSpray(hitPoint, velocity, rayCount, severity01, _ballisticSeed);
   ```
3. Invoke `TryScheduleBallisticSpray` cleanly from:
   - `OnWeaponHitConfirmed(...)` (non-armor flesh hit, `!ReducedGoreEnabled`):
     - `Body`: `rayCount = 1, exitSpeed = 5.8f, severity = 0.35f` (direction = `-normal`)
     - `Critical`: `rayCount = 2, exitSpeed = 8.0f, severity = 0.72f`
     - `KillOrDismember`: `rayCount = 4, exitSpeed = 9.5f, severity = 1.0f`
   - `SpawnDismembermentBloodFountain(worldPos, shotDirection, isHeadPop)`: `rayCount = isHeadPop ? 4 : 2, exitSpeed = isHeadPop ? 9.2f : 7.0f, severity = isHeadPop ? 1.0f : 0.78f`.
   - `EmitHeadPopBurst(headWorldPos, bulletDirectionWorld)`: `rayCount = 4, exitSpeed = 9.6f, severity = 1.0f`.
4. Calibrate `BloodDecalBaseColor = new Color(0.32f, 0.032f, 0.038f, 0.92f);` and set `_Smoothness = 0.86f` in `GetOrCreateOwnedBloodDecalMaterial(...)` so `CoopVfxPoolManager` floor quads look dark, rich, and wet under the flashlight!

### 3.3 `CoopOrganicDismembermentController.cs` & `CoopExplosiveGoreOrchestrator.cs`
- Update `ProjectWallExitSplatter` calls inside both controllers to pass **`requireSolidSurface: true`** (eliminates floating mid-air blood decals in open courtyards!).
- Immediately follow with `decalPool.ScheduleBallisticBloodSpray(...)` using the exact bullet exit direction (`exitSpeed = isHeadPop ? 9.5f : 7.2f`, `rayCount = isHeadPop ? 4 : 2`, `severity01 = isHeadPop ? 1.0f : 0.75f`) so high-energy kills paint surrounding bunker walls and floors dynamically!
- Verify `CoopGoreVfxAudioPlayModeTests.ReducedGore_SuppressesArterialGibsDecalsAndLensBlood_WhilePreservingMistAndCrunchAudio` stays 100% green (all ballistic calls strictly gated behind `!reducedGore`).

---

## 4. REQUIRED AUTOMATED TESTS (`B2_S04_BallisticEmitterCoupling_PlayModeTests.cs`)
1. `ArterialFountain_BesideVerticalWall_SticksPulsingWallDripsOntoWall`: Spawns wall `1.6m` in front of an arterial fountain emitter, steps `0.9s`, asserts `ActiveWallDripCount >= 1` and `TotalBallisticImpactsLanded >= 1`.
2. `WeaponHitConfirmed_OnZombieNearWallAndFloor_SchedulesAndLandsWallAndFloorSplatters`: Fires `Body`, `Critical`, and `KillOrDismember` hits via `CoopVfxPoolManager.OnWeaponHitConfirmed` with `CoopExpandingBloodDecalPool` active in a walled test room, steps `0.6s`, asserts both wall drips and floor splatters landed with `0` floating decals in empty directions.
3. `EndToEndBallisticCoupling_WithActiveRoomGeometry_AllocatesZeroBytesPerFrame`: Runs 10 warmup frames + 60 frames with `CoopArterialSprayPool.StepPool`, `CoopExplosiveGoreOrchestrator.StepOrchestrator`, `CoopVfxPoolManager.StepSimulation`, and `CoopExpandingBloodDecalPool.StepPools` active -> asserts `GC.GetAllocatedBytesForCurrentThread()` delta `== 0L`!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 3 read-only test files + target write files.
2. Apply updates across the 5 runtime scripts and create `B2_S04_BallisticEmitterCoupling_PlayModeTests.cs`.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and verify 100% pass rate on:
   - `B2_S04_BallisticEmitterCoupling_PlayModeTests`
   - `B2_S03_BallisticBloodTrajectory_DomainTests` & `B2_S03_BallisticSurfaceBridge_PlayModeTests`
   - `CoopGoreVfxAudioPlayModeTests`
   - `CoopPersistentBloodSplatterPlayModeTests`
   - `CoopVisceralGorePlayModeTests`
   - `CoopZombiePhysicsAndExplosiveGorePlayModeTests`
5. Report exact pass counts and Phase 2 completion status. STOP cleanly before Phase 3.
