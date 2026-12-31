# MASTER SPRINT PROMPT — B1-S02: Pre-Warmed 24-Slot Gravity Wall-Drip Sub-Pool, Real-Time Coagulation Drying & Wall-Base Drip Puddles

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
You are a **Principal Unity Rendering & Gameplay VFX Systems Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+ DBuffer Decals, 4-player Co-op Zombie Survival FPS).

In **B1-S01**, we created the custom URP DBuffer shader `LastSignal/VFX/Blood/WetDripDecal` and the linear 512x512 2-channel `T_LS_BloodWallDrip_Atlas2x2.png` atlas. Your mission in **Sprint B1-S02** is to bring gravity-dripping wall blood and real-time wet-to-coagulated drying to life inside **`CoopExpandingBloodDecalPool.cs`** with **strictly `0 B/frame` steady-state GC** and **100% preservation of all existing `S-GORE-03` test contracts**.

### Critical Unity URP `DecalProjector` Engineering Rule
- **WARNING:** Unity URP's `DecalProjector` renders via `DecalEntityManager` and does **NOT** have `SetPropertyBlock`! Calling `proj.SetPropertyBlock(...)` will fail to compile!
- **Production Zero-GC Architecture:** Pre-warm **1 lightweight runtime `Material` instance per slot** inside `EnsurePrewarmed()` for:
  - the 24 primary `_decals` slots (independent real-time `_DryProgress` coagulation curve per blood pool!), AND
  - the 24 new `_wallDrips` slots (independent real-time `_DripProgress` gravity slide + `_DryProgress` coagulation curve per wall splatter!).
  - Destroy every pre-warmed slot material deterministically inside `CleanupAssets()`.
  - Keep the 36 `_dripDecals` splatter droplets sharing a single glossy wet-blood material (`_dripDecalMaterial`) for optimal URP DBuffer batching.
  - Only call `slot.SlotMaterial.SetFloat(...)` when the delta exceeds `0.008f` (zero wasted native shader state writes, strictly **`0 B/frame` GC**!).

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 6 files)
1. `Assets/LastSignal/Shaders/VFX/Blood/LS_BloodDecal_WetDrip.shader` *(created in B1-S01)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBloodAssetLibrary.cs` *(updated in B1-S01)*
3. `Assets/LastSignal/Scripts/CoopZombies/Domain/VisceralBloodPersistenceDomain.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Domain/GoreAudioVfxDomain.cs`
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopGoreVfxAudioPlayModeTests.cs`
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopPersistentBloodSplatterPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BloodDripAndCoagulationDomain.cs` *(CREATE — pure C# zero-UnityEngine solver)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs` *(MODIFY — wet DBuffer slot materials, `_wallDrips[24]` sub-pool, gravity orientation, `_DripProgress`/`_DryProgress` stepping, wall-base puddle trigger, optional `requireSolidSurface` guard)*
3. `Assets/LastSignal/Scripts/Tests/CoopZombies/B1_S02_BloodDripCoagulation_DomainTests.cs` *(CREATE)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/B1_S02_WallDripSubPool_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- **NEVER** change `CoopExpandingBloodDecalPool.DecalPoolCapacity` (`24`) or `DripDecalPoolCapacity` (`36`)!
- **NEVER** break `CoopGoreVfxAudioPlayModeTests.ExpandingBloodDecalPool_25ConsecutiveDecals_RecyclesSlot0ViaFifo_AndExpandsFloorPool`: `ProjectWallExitSplatter(pos, dir, 1.0f)` with default `requireSolidSurface = false` MUST still place 25 decals cycling `slot = i % 24` in an empty scene!
- **NEVER** change `GoreAudioVfxDomain.DefaultBloodPoolMinRadiusM` (`0.25f`), `MaxRadiusM` (`1.35f`), or `DurationSec` (`2.5f`).
- **NEVER** instantiate `Material`s inside `Update()` / `StepPools()` / spawn methods.

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `BloodDripAndCoagulationDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/BloodDripAndCoagulationDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

1. **Constants:**
   - `public const float MaxVerticalWallNormalAbsY = 0.42f;` *(~65°–90° slope counts as a vertical wall eligible for gravity drips; shallower slopes count as floor/ceiling)*
   - `public const float DefaultWallDripDurationSec = 2.40f;`
   - `public const float MinWallDripDurationSec = 1.40f;`
   - `public const float MaxWallDripDurationSec = 3.60f;`
   - `public const float DefaultWetHoldBeforeDryingSec = 12.0f;`
   - `public const float DefaultCoagulationDurationSec = 22.0f;`
   - `public const float WallBasePuddleMaxHeightMeters = 1.85f;`
   - `public const float WallBasePuddleTriggerProgress = 0.85f;`
   - `public const float MinWallDripAspect = 1.55f;`
   - `public const float MaxWallDripAspect = 2.15f;`

2. **Deterministic Functions:**
   - `public static bool IsVerticalWallSurface(float normalY)` -> `IsFinite(normalY) && MathF.Abs(normalY) <= MaxVerticalWallNormalAbsY`.
   - `public static float EvaluateGravityDripProgress01(float ageSec, float dripDurationSec = DefaultWallDripDurationSec)`:
     - Guards NaN/Inf/`<= 0` -> `0f`; `ageSec >= duration` -> `1f`.
     - Viscous gravity deceleration curve: `float u = Clamp01(ageSec / safeDur); return 1f - MathF.Pow(1f - u, 2.25f);` — fast initial slide slowing visibly as viscosity arrests the streak tips!
   - `public static float EvaluateCoagulationDryProgress01(float ageSec, float wetHoldSec = DefaultWetHoldBeforeDryingSec, float dryDurationSec = DefaultCoagulationDurationSec)`:
     - Guards NaN/Inf/`<= 0` -> `0f`.
     - Returns `0f` while `ageSec <= safeWetHold` (fresh glossy wet crimson under the tactical flashlight!).
     - Smoothsteps (`u * u * (3f - 2f * u)`) from `0f -> 1f` across `[safeWetHold .. safeWetHold + safeDryDur]`.
   - `public static float ResolveWallDripDurationSec(float severity01, uint seed)`:
     - Deterministic mix returning `[MinWallDripDurationSec .. MaxWallDripDurationSec]`; higher severity runs slightly faster and longer down the concrete wall.
   - `public static float ResolveWallDripAspectRatio(float severity01)`:
     - Maps `Clamp01(severity01)` smoothly across `[MinWallDripAspect .. MaxWallDripAspect]`.
   - `public static bool ShouldSpawnWallBasePuddle(float wallHitHeightAboveFloorM, float currentDripProgress01, bool alreadySpawned)`:
     - Returns `!alreadySpawned && currentDripProgress01 >= WallBasePuddleTriggerProgress && IsFinite(wallHitHeightAboveFloorM) && wallHitHeightAboveFloorM > 0.08f && wallHitHeightAboveFloorM <= WallBasePuddleMaxHeightMeters`.

---

### 3.2 `CoopExpandingBloodDecalPool.cs` — Wet DBuffer Slot Materials & 24-Slot Wall-Drip Sub-Pool
Extend `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs`:

1. **Cached Shader Property IDs:**
   - `private static readonly int DryProgressId = Shader.PropertyToID("_DryProgress");`
   - `private static readonly int DripProgressId = Shader.PropertyToID("_DripProgress");`
   - `private static readonly int EnableWallDripId = Shader.PropertyToID("_EnableWallDrip");`

2. **Pre-Warmed Sub-Pools in `EnsurePrewarmed()`:**
   - Update `BuildDecalMaterials()` to use `CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial("SGore03_ExpandingWetBloodDecal", isWallDrip: false, fallbackTex: _decalTex)` and `CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial("Visceral_GroundBloodDripDecal", isWallDrip: false, fallbackTex: _dripDecalTex)`.
   - For each of the 24 `_decals` slots: pre-warm `slot.SlotMaterial = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial("BloodDecalSlotMat_" + i, isWallDrip: false, fallbackTex: _decalTex);` and bind `proj.material = slot.SlotMaterial;`.
   - Add **`public const int WallDripDecalPoolCapacity = 24;`** and `private readonly WallDripSlot[] _wallDrips = new WallDripSlot[WallDripDecalPoolCapacity];`.
   - For each of the 24 `_wallDrips` slots:
     - Child GameObject `"BloodWallDripSlot_" + i` under `_poolRoot`, `DecalProjector` with `drawDistance = 55f`, `enabled = false`, `go.SetActive(false)`.
     - Pre-warm `slot.SlotMaterial = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial("BloodWallDripSlotMat_" + i, isWallDrip: true, fallbackTex: _decalTex);` and bind `proj.material = slot.SlotMaterial;`.
   - Expose read-only telemetry & test inspection APIs:
     - `public int ActiveWallDripCount { get; private set; }`
     - `public int LastWallDripSlotIndex { get; private set; } = -1;`
     - `public int TotalWallDripsPlaced { get; private set; }`
     - `public int TotalWallBasePuddlesSpawned { get; private set; }`
     - `public DecalProjector GetWallDripProjector(int slotIndex)`
     - `public float GetWallDripProgress(int slotIndex)`
     - `public float GetSlotDryProgress(int slotIndex, bool isWallDrip)`

3. **Gravity-Locked Animated Wall-Drip Spawner (`SpawnAnimatedWallDrip`):**
   ```csharp
   public int SpawnAnimatedWallDrip(
       Vector3 hitWorldPos,
       Vector3 hitWorldNormal,
       float widthMeters = 0.85f,
       float severity01 = 0.65f,
       float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
       float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec)
   ```
   - Guards: returns `-1` if `CoopGoreSettings.ReducedGoreEnabled` OR `!BloodDripAndCoagulationDomain.IsVerticalWallSurface(hitWorldNormal.y)`.
   - **Gravity-Locked Orientation (Works on Walls at ANY Yaw/Tilt Angle!):**
     ```csharp
     Vector3 n = hitWorldNormal.sqrMagnitude > 0.0001f ? hitWorldNormal.normalized : Vector3.back;
     Vector3 wallUp = Vector3.ProjectOnPlane(Vector3.up, n);
     if (wallUp.sqrMagnitude < 0.0001f) wallUp = Vector3.up; else wallUp.Normalize();
     Quaternion wallRot = Quaternion.LookRotation(-n, wallUp);
     ```
   - Size & Impact Alignment:
     - `float safeWidth = Mathf.Clamp(widthMeters, 0.32f, 2.20f);`
     - `float aspect = BloodDripAndCoagulationDomain.ResolveWallDripAspectRatio(severity01);`
     - `float heightMeters = safeWidth * aspect;`
     - Offset projector center downward along `-wallUp * (heightMeters * 0.24f)` from `hitWorldPos + n * 0.035f` so the upper impact splat (`v ~ 0.74`) aligns right over `hitWorldPos` while the drip streaks extend downward below the bullet impact!
   - **One-Time Spawn Floor Probe (Zero Per-Frame Raycasts!):**
     - Probes downward once via `TryFindNonZombieSurface(hitWorldPos + n * 0.12f, Vector3.down, BloodDripAndCoagulationDomain.WallBasePuddleMaxHeightMeters + 0.10f, out Vector3 floorHit, out Vector3 floorNorm)`:
     - Caches `slot.HasFloorBelow`, `slot.FloorPuddlePos = floorHit`, `slot.FloorPuddleNormal = floorNorm`, `slot.HeightAboveFloorM = hitWorldPos.y - floorHit.y`, `slot.WallBasePuddleSpawned = false`.
   - Initializes `slot.SlotMaterial`: `_EnableWallDrip = 1f`, `_DripProgress = 0f`, `_DryProgress = 0f`; resets `LastAppliedDrip = 0f`, `LastAppliedDry = 0f`; picks 2x2 tile via `CoopBloodAssetLibrary.ComputeTileST(tileIdx, 2, 2)`.

4. **Safe Enhancement to `ProjectWallExitSplatter`:**
   - Update signature with optional default parameter (100% source & binary-test compatible!):
     ```csharp
     public int ProjectWallExitSplatter(
         Vector3 impactWorldPos,
         Vector3 bulletDirWorld,
         float sizeScale = 1.0f,
         float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
         float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec,
         bool requireSolidSurface = false)
     ```
   - If `TryFindNonZombieSurface` hits a real surface:
     - If `BloodDripAndCoagulationDomain.IsVerticalWallSurface(hitNormal.y)`, also call `SpawnAnimatedWallDrip(hitPos, hitNormal, widthMeters: 0.90f * safeScale, severity01: Mathf.Clamp01(safeScale * 0.70f), holdDurationSec, fadeDurationSec);`!
   - If `TryFindNonZombieSurface` misses AND `requireSolidSurface == true`: return `-1` immediately (eliminates floating mid-air blood decals!).
   - If `TryFindNonZombieSurface` misses AND `requireSolidSurface == false`: retain legacy fallback so `CoopGoreVfxAudioPlayModeTests` 25-decal FIFO test remains 100% green!

5. **Zero-GC Stepping in `StepPools(float dt)`:**
   - Early-out only when `ActiveDecalCount <= 0 && ActiveDripDecalCount <= 0 && ActiveWallDripCount <= 0`.
   - Step `_decals[i]`: compute `dry = EvaluateCoagulationDryProgress01(slot.AgeSec, slot.WetHoldSec, slot.DryDurationSec)`. If `Mathf.Abs(dry - slot.LastAppliedDry) > 0.008f`, write `slot.SlotMaterial.SetFloat(DryProgressId, dry)`.
   - Step `_wallDrips[i]`:
     - Advance `AgeSec`, compute `alpha01` -> deactivate when `<= 0.0001f`.
     - Compute `drip = EvaluateGravityDripProgress01(slot.AgeSec, slot.DripDurationSec)` -> update `DripProgressId` on `> 0.008f` delta.
     - Compute `dry = EvaluateCoagulationDryProgress01(slot.AgeSec, slot.WetHoldSec, slot.DryDurationSec)` -> update `DryProgressId` on `> 0.008f` delta.
     - Check `if (slot.HasFloorBelow && BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(slot.HeightAboveFloorM, drip, slot.WallBasePuddleSpawned))`:
       - Mark `slot.WallBasePuddleSpawned = true; TotalWallBasePuddlesSpawned++;`
       - Place glossy floor puddle via `AcquireNextDripFifoSlot` at `slot.FloorPuddlePos + slot.FloorPuddleNormal * 0.025f`, size `0.42..0.60m`, same hold/fade durations!
   - Update `ClearAll()` and `CleanupAssets()` to reset all `_wallDrips` and destroy all 48 pre-warmed `SlotMaterial` instances cleanly!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`B1_S02_BloodDripCoagulation_DomainTests.cs`)
1. `IsVerticalWallSurface_DistinguishesWallsFromFloorsAndCeilings`
2. `EvaluateGravityDripProgress01_StartsZero_DeceleratesMonotonically_ReachesOne_GuardsNaN`
3. `EvaluateCoagulationDryProgress01_HoldsWetThenDriesSmoothly`
4. `ShouldSpawnWallBasePuddle_RespectsHeightProgressAndSingleShotGuards`

### 4.2 PlayMode Tests (`B1_S02_WallDripSubPool_PlayModeTests.cs`)
1. `WallDripSubPool_AlignsWithGravity_AnimatesDripAndDry_AndSpawnsWallBasePuddle`:
   - Spawns vertical wall (`z = 2m`) + floor (`y = 0m`), calls `SpawnAnimatedWallDrip` at `(0, 1.2f, 1.95f)` normal `(0, 0, -1)`.
   - Verifies `Vector3.Dot(proj.transform.up, Vector3.up) > 0.99f`, `_DripProgress` progresses `0 -> (0.4..0.95) -> >= 0.95`, `TotalWallBasePuddlesSpawned == 1`, and `_DryProgress > 0.25f` after stepping past `WetHoldSec`.
2. `ProjectWallExitSplatter_RequireSolidSurfaceTrue_NeverSpawnsFloatingAirDecals`: Calls in empty space with `requireSolidSurface: true` -> asserts `-1` and `ActiveDecalCount == 0`.
3. `WallDripAndDryingStepPools_AllocatesZeroBytesPerFrame`: 8 active floor pools + 8 active animated wall drips, 5 warmup frames, 60 `StepPools(1f / 60f)` frames -> asserts `GC.GetAllocatedBytesForCurrentThread()` delta `== 0L`.
4. `ReducedGoreToggle_ClearsWallDripsImmediatelyAndBlocksNewSpawns`.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 6 read-only context files + target write files.
2. Implement `BloodDripAndCoagulationDomain.cs`, update `CoopExpandingBloodDecalPool.cs`, and create both test suites.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and verify 100% green across:
   - `B1_S01_WetDripBloodShader_EditModeTests`
   - `B1_S02_BloodDripCoagulation_DomainTests`
   - `B1_S02_WallDripSubPool_PlayModeTests`
   - `CoopGoreVfxAudioPlayModeTests`
   - `CoopPersistentBloodSplatterPlayModeTests`
   - `VisceralBloodPersistenceDomainTests`
   - `GoreAudioVfxDomainTests`
5. Report exact pass counts and Phase 1 completion status. STOP cleanly before Phase 2.
