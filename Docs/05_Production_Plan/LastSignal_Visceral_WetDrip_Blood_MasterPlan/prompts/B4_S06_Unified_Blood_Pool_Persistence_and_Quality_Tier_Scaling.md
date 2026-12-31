# MASTER SPRINT PROMPT — B4-S06: Unified 120-Slot Blood Pool Consolidation, Battlefield Persistence & Low/Medium/High Quality Scaling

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
You are a **Principal Unity Rendering Performance & Systems Consolidation Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op Zombie Survival FPS).

### Verified Codebase Fragmentation & Persistence Bottlenecks
1. **Fragmented Competing Decal Pools:** `CoopGoreVfxPool.cs` currently pre-warms its OWN separate 24-slot `DecalProjector` ring (`_decals`) using legacy `Shader Graphs/Decal`, running in parallel beside `CoopExpandingBloodDecalPool` (which now owns our upgraded DBuffer `WetDripDecal` floor pools, gravity wall drips, splatter clusters, and zombie bleed trails!). That duplicates 24 redundant URP DecalProjectors and produces inconsistent bright/matte blood visuals whenever `CoopVisceralGoreController` or `CoopRemoteZombiePuppet` calls `CoopGoreVfxPool.ProjectBloodDecal(...)`.
2. **Overly Short Battlefield Persistence:** `VisceralBloodPersistenceDomain` currently holds blood for only **`5.5s` + `3.0s` fade** (`DripSplatterHoldSec = 4.5s`). During an intense 60–90 second zombie wave, the floor and walls wipe clean mid-fight instead of telling the visceral story of the battle!
3. **Missing Blood Quality Tier Scaling:** `CoopExpandingBloodDecalPool` currently runs at fixed capacity regardless of `LightingQualityPreset` (`Low`, `Medium`, `High`). Low-end Co-op teammates need a lean 24-decal budget, while High PC players should enjoy up to **96–120 persistent wet/coagulating blood decals across `45s hold + 15s fade`**!

### Production Consolidation Design (100% Legacy Test Safe!)
1. **Pure C# Quality Budget Resolver (`BloodQualityBudgetDomain.cs`):**
   - Maps `LightingQualityPreset` (`Low`, `Medium`, `High`) to active cap limits, default hold/fade persistence, and wall-drip enablement:
     - **`High`:** `PrimaryCap = 24`, `DripCap = 36`, `WallDripCap = 24`, `BleedTrailCap = 36` (**120 total max**), `DefaultHold = 45.0s`, `DefaultFade = 15.0s` (60s battlefield memory!), `WallDripsEnabled = true`, `BleedTrailsEnabled = true`.
     - **`Medium`:** `PrimaryCap = 16`, `DripCap = 20`, `WallDripCap = 12`, `BleedTrailCap = 12` (**60 total max**), `DefaultHold = 30.0s`, `DefaultFade = 10.0s`, `WallDripsEnabled = true`, `BleedTrailsEnabled = true`.
     - **`Low`:** `PrimaryCap = 12`, `DripCap = 12`, `WallDripCap = 0`, `BleedTrailCap = 0` (**24 total max**), `DefaultHold = 15.0s`, `DefaultFade = 5.0s`, `WallDripsEnabled = false`, `BleedTrailsEnabled = false`.
   - **CRITICAL BACKWARD-COMPATIBILITY RULE FOR LEGACY TESTS:**
     - `CoopPersistentBloodSplatterPlayModeTests` passes explicit `holdDurationSec: 2.0f, fadeDurationSec: 1.0f` -> explicit positive parameters MUST ALWAYS take precedence over quality-tier defaults!
     - `CoopGoreVfxAudioPlayModeTests` expects default `High` capacity (`24` primary slots cycling `i % 24`) -> `CoopExpandingBloodDecalPool` defaults to `LightingQualityPreset.High` on `Awake()` so `PrimaryCap == 24` by default!
     - `VisceralBloodPersistenceDomain` existing constants (`DefaultFloorHoldSec = 5.5f`, etc.) and `EvaluateFloorPersistence` ordering MUST stay untouched so `VisceralBloodPersistenceDomainTests` stays 100% green—use `BloodQualityBudgetDomain` as the runtime persistence multiplier/profile on `CoopExpandingBloodDecalPool`!
2. **Delegate `CoopGoreVfxPool.ProjectBloodDecal` Cleanly into `CoopExpandingBloodDecalPool`:**
   - When `CoopExpandingBloodDecalPool.Instance != null` (live gameplay!), `CoopGoreVfxPool.ProjectBloodDecal(origin, exitDirection, sizeScale)` delegates directly into `CoopExpandingBloodDecalPool.Instance` (`ProjectWallExitSplatter(..., requireSolidSurface: true)` + `ScheduleBallisticBloodSpray(...)` + floor fallback) while updating `CoopGoreVfxPool.TotalDecalsPlaced` so all telemetry counters stay consistent!
   - When `CoopExpandingBloodDecalPool.Instance == null` (isolated `CoopVisceralGorePlayModeTests` that spawn ONLY `CoopGoreVfxPool`), `CoopGoreVfxPool` keeps its internal fallback ring (upgraded to use `CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial` so even isolated tests look glossy dark burgundy!), guaranteeing **zero broken legacy tests**!
3. **Wire Quality Preset Sync from `CoopLightingController`:**
   - When `CoopLightingController.ApplyQualityPreset(LightingQualityPreset preset)` runs, also forward cleanly to `CoopExpandingBloodDecalPool.Instance?.ApplyQualityPreset(preset)` (0 B/frame GC!).

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 5 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/ArenaLightingDomain.cs` *(for `LightingQualityPreset` enum)*
2. `Assets/LastSignal/Scripts/CoopZombies/Domain/VisceralBloodPersistenceDomain.cs`
3. `Assets/LastSignal/Scripts/Tests/CoopZombies/VisceralBloodPersistenceDomainTests.cs`
4. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopGoreVfxAudioPlayModeTests.cs`
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopPersistentBloodSplatterPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BloodQualityBudgetDomain.cs` *(CREATE — pure C# quality-tier cap & persistence resolver)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs` *(MODIFY — `ApplyQualityPreset(LightingQualityPreset)`, dynamic active cap enforcement, quality-default persistence when caller omits explicit override, unified `TotalActiveDecals` property)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopGoreVfxPool.cs` *(MODIFY — delegate `ProjectBloodDecal` to `CoopExpandingBloodDecalPool.Instance` when present + upgrade fallback material to wet DBuffer blood)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVfxPoolManager.cs` *(MODIFY — match `BloodDecalDurationSeconds` scaling to `SetLowQualityPreset` cleanly without breaking existing counters)*
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLightingController.cs` *(MODIFY — 1-line forward `CoopExpandingBloodDecalPool.Instance?.ApplyQualityPreset(preset);` inside `ApplyQualityPreset`)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombies/B4_S06_BloodQualityBudget_DomainTests.cs` *(CREATE)*
7. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/B4_S06_UnifiedBloodPoolAndQuality_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- Do NOT break `CoopVisceralGorePlayModeTests` (test it explicitly via MCP!).
- Do NOT break `CoopGoreVfxAudioPlayModeTests` (`ActiveDecalCount == 24`, `LastDecalSlotIndex == 0`, `TotalDecalsPlaced == 25`).
- Do NOT break `UrpLightingParityAuditTests` (`0 B/frame` GC in `CoopLightingController`).
- Do NOT change `VisceralBloodPersistenceDomain` public constant values checked by `VisceralBloodPersistenceDomainTests`.

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `BloodQualityBudgetDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/BloodQualityBudgetDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

```csharp
public readonly struct BloodQualityBudgetSpec
{
    public readonly LightingQualityPreset Preset;
    public readonly int MaxPrimaryDecals;
    public readonly int MaxDripDecals;
    public readonly int MaxWallDripDecals;
    public readonly int MaxBleedTrailDecals;
    public readonly float DefaultHoldDurationSec;
    public readonly float DefaultFadeDurationSec;
    public readonly bool WallDripsEnabled;
    public readonly bool BleedTrailsEnabled;
    public readonly bool BallisticSplatterEnabled;

    public int TotalMaxActiveDecals => MaxPrimaryDecals + MaxDripDecals + MaxWallDripDecals + MaxBleedTrailDecals;
}
```
- `High`: `(24, 36, 24, 36)` = `120` max, `Hold = 45.0f`, `Fade = 15.0f`, all features enabled.
- `Medium`: `(16, 20, 12, 12)` = `60` max, `Hold = 30.0f`, `Fade = 10.0f`, all features enabled.
- `Low`: `(12, 12, 0, 0)` = `24` max, `Hold = 15.0f`, `Fade = 5.0f`, `WallDripsEnabled = false`, `BleedTrailsEnabled = false`, `BallisticSplatterEnabled = true` (capped at 1 floor ray!).

### 3.2 `CoopExpandingBloodDecalPool.cs` — Dynamic Active Cap & Persistence Resolution
1. Add `[SerializeField] private LightingQualityPreset _qualityPreset = LightingQualityPreset.High;` and `private BloodQualityBudgetSpec _activeBudget = BloodQualityBudgetDomain.GetBudget(LightingQualityPreset.High);`.
2. Expose:
   - `public LightingQualityPreset CurrentQualityPreset => _qualityPreset;`
   - `public BloodQualityBudgetSpec ActiveBudget => _activeBudget;`
   - `public int TotalActiveDecals => ActiveDecalCount + ActiveDripDecalCount + ActiveWallDripCount + ActiveBleedTrailCount;`
3. Implement `public void ApplyQualityPreset(LightingQualityPreset preset)`:
   - Updates `_qualityPreset = preset; _activeBudget = BloodQualityBudgetDomain.GetBudget(preset);`.
   - Immediately deactivates excess slots above the new cap (`i >= _activeBudget.MaxPrimaryDecals`, `i >= _activeBudget.MaxDripDecals`, `i >= _activeBudget.MaxWallDripDecals`, `i >= _activeBudget.MaxBleedTrailDecals`) so switching `High -> Low` mid-wave immediately reclaims GPU decal cost with `0 B/frame` GC!
   - Ring-buffer index wraps modulo `activeCap` (`_nextSlotIndex = (_nextSlotIndex + 1) % activeCap`), so on `High` (`24`), `slot == i % 24` is 100% preserved!
4. **Clean Persistence Resolution (Without Breaking Legacy Explicit Overrides!):**
   - For `SpawnExpandingFloorPool`, `ProjectWallExitSplatter`, `SpawnGroundBloodSplatterCluster`, `SpawnAnimatedWallDrip`, `ScheduleBallisticBloodSpray`, and `SpawnBleedTrailMark`:
     - Add a sentinel overload or helper `ResolveHoldDuration(float requestedHoldSec)` where if a caller passes `< 0f` (meaning "use quality-tier battlefield persistence"), it uses `_activeBudget.DefaultHoldDurationSec` (`45s` High / `30s` Med / `15s` Low); and if a caller passes an explicit `>= 0f` value (like `CoopPersistentBloodSplatterPlayModeTests`'s `holdDurationSec: 2.0f`!), it honors that exact value!
     - Update live gameplay callers (`CoopExplosiveGoreOrchestrator`, `CoopOrganicDismembermentController`, `CoopArterialSprayPool`, `CoopZombieBleedTrailEmitter`, `CoopVfxPoolManager`) to pass `-1f` (use quality-tier persistence) so real matches retain rich 45–60s battle scars on High while unit tests passing explicit short durations stay fast and deterministic!

### 3.3 `CoopGoreVfxPool.cs` — Single-Source Delegation
- In `CoopGoreVfxPool.ProjectBloodDecal(Vector3 origin, Vector3 exitDirection, float sizeScale = 1.0f)`:
  - If `CoopGoreSettings.ReducedGoreEnabled` -> return `-1`.
  - If `CoopExpandingBloodDecalPool.Instance != null`:
    - Forward cleanly into `CoopExpandingBloodDecalPool.Instance.ProjectWallExitSplatter(origin, exitDirection, sizeScale, holdDurationSec: -1f, fadeDurationSec: -1f, requireSolidSurface: true)` AND `ScheduleBallisticBloodSpray(origin, exitDirection.normalized * 7.5f, rayCount: 2, severity01: Mathf.Clamp01(sizeScale * 0.75f), seed: _rngSeed++, holdDurationSec: -1f, fadeDurationSec: -1f)`.
    - Increment `TotalDecalsPlaced++` and return the delegated slot index!
  - Else (isolated test without `CoopExpandingBloodDecalPool`): run existing internal ring using `CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial(...)`!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`B4_S06_BloodQualityBudget_DomainTests.cs`)
1. `GetBudget_EnforcesMonotonicCapsAndPersistenceAcrossLowMediumHigh`: Asserts `Low (24, 15s) < Medium (60, 30s) < High (120, 45s)` and `Low` disables wall drips & bleed trails.

### 4.2 PlayMode Tests (`B4_S06_UnifiedBloodPoolAndQuality_PlayModeTests.cs`)
1. `ApplyQualityPreset_EnforcesExactSlotCapsAndImmediateDowngradeCleanup`: Fills `High` (spawns wall drips + bleed trails + primary decals), downgrades to `Medium` -> asserts `TotalActiveDecals <= 60`, downgrades to `Low` -> asserts `ActiveWallDripCount == 0`, `ActiveBleedTrailCount == 0`, `TotalActiveDecals <= 24`, then restores `High` cleanly.
2. `CoopGoreVfxPool_DelegatesToExpandingPoolWhenPresent_EliminatingDuplicateProjectors`: Spawns both pools + wall collider, calls `CoopGoreVfxPool.ProjectBloodDecal`, verifies `CoopExpandingBloodDecalPool` receives the wall drip/ballistic splatter while `CoopGoreVfxPool`'s internal redundant projector stays inactive (`0` duplicate projectors!).
3. `QualityTierSwitchingAndStepping_AllocatesZeroBytesPerFrame`: Cycles `High -> Medium -> Low -> High` + 60 `StepPools` frames -> asserts `0L` bytes allocated.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 5 read-only context files + target write files.
2. Implement `BloodQualityBudgetDomain.cs`, update `CoopExpandingBloodDecalPool.cs`, `CoopGoreVfxPool.cs`, `CoopVfxPoolManager.cs`, and `CoopLightingController.cs`, and create both test files.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and verify 100% pass rate on `B4_S06` (EditMode & PlayMode), `CoopGoreVfxAudioPlayModeTests`, `CoopPersistentBloodSplatterPlayModeTests`, `CoopVisceralGorePlayModeTests`, `VisceralBloodPersistenceDomainTests`, `UrpLightingParityAuditTests`.
5. Report exact pass counts and Phase 4 completion status. STOP cleanly before Phase 5.
