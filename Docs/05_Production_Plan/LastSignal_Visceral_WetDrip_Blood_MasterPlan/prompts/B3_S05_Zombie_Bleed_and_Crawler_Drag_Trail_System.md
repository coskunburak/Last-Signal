# MASTER SPRINT PROMPT — B3-S05: Wounded Zombie Continuous Bleed Trails, Crawler Drag Smears & Expanding Corpse Pools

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
You are a **Principal Unity Gameplay AI, VFX & Co-op Systems Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op NGO 2.x + Solo Loopback Parity, up to 40 active zombies).

Right now, when you wound a zombie below 60% HP or blow off its legs turning it into a crawler, it walks or drags itself across the bunker floor leaving **no blood trail behind it**. Your mission in **Sprint B3-S05** is to build a **distance-stepped, strictly `0 B/frame` GC, zero-network-bandwidth Wounded Bleed & Crawler Drag Trail System** that works identically for both **Host-simulated zombies** AND **Remote Co-op client zombies** (driven automatically from existing `CoopZombieAgent.ApplyRemoteSnapshot` health/crawler/dismemberment fields—requiring **0 extra network bytes**!).

### Production Design
1. **Pure C# Distance-Stepped Solver (`ZombieBleedTrailDomain.cs`):**
   - Determines bleeding eligibility cleanly from zombie state:
     - **Healthy (`HP > 60%`, `DismemberMask == 0`, `!IsCrawler`):** NO bleeding (zero wasted decals/raycasts!).
     - **Wounded (`HP <= 60%` or arm dismembered, `!IsCrawler`):** Drops compact wet blood droplets (`size 0.22..0.34m`) every **`0.65m`** of horizontal travel (tightening to **`0.45m`** when `HP <= 25%` or limb severed!).
     - **Crawler (`IsCrawler == true`, `!IsDead`):** Leaves continuous **movement-aligned elongated drag smears** (`width 0.30..0.42m`, `length 0.65..0.95m`) every **`0.35m`** of horizontal crawl travel!
     - **Dead / Pooled / ReducedGore:** Immediately stops bleeding (`ShouldEmit == false`) and resets travel accumulator cleanly on `ResetForPool()`!
   - Guards teleport/spawn jumps (`stepDist > 2.5m` ignored so zombie pool teleporting from off-map to spawn never paints a blood streak across the sky!).
2. **Pre-Warmed 36-Slot `BleedTrailDecal` Sub-Pool inside `CoopExpandingBloodDecalPool.cs`:**
   - Constant `public const int BleedTrailDecalPoolCapacity = 36;` (shares the fast glossy wet DBuffer decal material `_dripDecalMaterial` for optimal URP DBuffer batching!).
   - New API `SpawnBleedTrailMark(Vector3 worldPos, Vector3 moveDirWorld, bool isCrawlerDrag, float severity01, float holdDurationSec = ..., float fadeDurationSec = ...)`:
     - Probes straight down (`origin + up * 0.45f`, `Vector3.down`, `2.2m`) via `TryFindNonZombieSurface`. If no solid floor exists -> returns `-1` (zero floating trail marks!).
     - For **Crawler Drag (`isCrawlerDrag == true`)**: orients projector along movement direction (`Quaternion.LookRotation(-hitNormal, flatMoveDir)`) and stretches `size = (width, length, DecalProjectionDepthMeters)` (`length ~ 2.1x width`) for an unmistakable visceral floor drag smear!
     - For **Wounded Drip (`isCrawlerDrag == false`)**: drops compact circular/slightly-ovoid wet droplets (`0.22..0.34m`) with slight lateral stagger (`+/- 0.14m`) simulating dripping from wound/arm height!
3. **Lightweight Zero-GC Component (`CoopZombieBleedTrailEmitter.cs`) on `CoopZombieAgent`:**
   - Wired cleanly inside `CoopZombieAgent` (both Host ticks and Remote `ApplyRemoteSnapshot` updates + `ResetForPool()` + lethal death transition triggering a smooth expanding glossy corpse blood pool via `SpawnExpandingFloorPool`!).
   - Uses a time-sliced check or cheap `sqrMagnitude` distance accumulator (`0` allocations, `0` raycasts until the `0.35m / 0.65m` distance threshold is actually crossed—meaning across 40 active zombies, average raycast cost is **< 2 raycasts/frame total**!).

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 6 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs` *(updated in B2-S03)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs` *(inspect ONLY lines 1–120, 1460–2480 — health, `IsCrawler`, `ApplyRemoteSnapshot`, `ResetForPool`, death path)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopGoreSettings.cs`
4. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopPersistentBloodSplatterPlayModeTests.cs`
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopDismembermentCrawlerPlayModeTests.cs`
6. `Assets/LastSignal/Scripts/Tests/CoopZombies/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync_VerificationTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/ZombieBleedTrailDomain.cs` *(CREATE — pure C# distance-stepped bleed & crawler drag solver)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs` *(MODIFY — add 36-slot `BleedTrailDecal` sub-pool + `SpawnBleedTrailMark(...)`)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieBleedTrailEmitter.cs` *(CREATE — lightweight zero-GC emitter component)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs` *(MODIFY — minimal hooks: attach/tick emitter on movement & `ApplyRemoteSnapshot`, reset on `ResetForPool()` / `Initialize()`, trigger corpse blood pool on non-dismembered lethal death if not already triggered)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombies/B3_S05_ZombieBleedTrail_DomainTests.cs` *(CREATE)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/B3_S05_ZombieBleedAndCrawlerTrail_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- **NEVER** add any new `NetworkVariable` or `ClientRpc` for bleed trails! Remote clients drive `CoopZombieBleedTrailEmitter` strictly from existing replicated `position`, `healthRatio`, `isCrawler`, and `dismemberMask` inside `ApplyRemoteSnapshot(...)` (`0` extra network bytes!).
- **NEVER** break `CoopZombieAgent` pooling (`ResetForPool` / `Initialize` MUST call `_bleedTrailEmitter?.ResetTrail(transform.position)` so recycled zombies never paint a teleport streak!).
- Do NOT break `S025` 40-zombie snapshot size (`531B`) or `2.5ms` CPU budget!
- Do NOT call `CoopExpandingBloodDecalPool.EnsureInstance()` inside `CoopZombieBleedTrailEmitter.StepTrail` — use `CoopExpandingBloodDecalPool.Instance` so stripped unit tests without a decal pool allocate `0` objects!

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `ZombieBleedTrailDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/ZombieBleedTrailDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

1. **Constants:**
   - `public const float WoundedHealthRatioThreshold = 0.60f;`
   - `public const float CriticalHealthRatioThreshold = 0.25f;`
   - `public const float WoundedDropSpacingMeters = 0.65f;`
   - `public const float CriticalDropSpacingMeters = 0.45f;`
   - `public const float CrawlerDragSpacingMeters = 0.35f;`
   - `public const float MaxValidStepDistanceMeters = 2.50f;` *(teleport/respawn jump guard!)*
   - `public const float MinEmitCooldownSeconds = 0.14f;` *(caps extreme runner bursts)*

2. **Readonly Struct `BleedTrailStepDecision`:**
   - `public readonly bool ShouldEmit;`
   - `public readonly bool IsCrawlerDrag;`
   - `public readonly float Severity01;`
   - `public readonly float LateralJitterSign;` *(alternates `-1 / +1` for natural left/right stagger)*

3. **Struct `ZombieBleedTrailState`:**
   - Tracks `_accumulatedDistanceM`, `_cooldownSec`, `_stepCounter`, `_initialized`.
   - `public void Reset()` — zeroes accumulator, cooldown, step counter.
   - `public static bool IsEligibleToBleed(float healthRatio01, bool isDead, bool isCrawler, byte dismemberMask, bool reducedGore)`:
     - Returns `false` if `isDead || reducedGore`.
     - Returns `true` if `isCrawler || dismemberMask != 0 || (IsFinite(healthRatio01) && healthRatio01 <= WoundedHealthRatioThreshold && healthRatio01 > 0f)`.
   - `public static float ResolveSpacingMeters(float healthRatio01, bool isCrawler, byte dismemberMask)`:
     - `isCrawler` -> `CrawlerDragSpacingMeters` (`0.35f`)
     - `dismemberMask != 0 || healthRatio01 <= CriticalHealthRatioThreshold` -> `CriticalDropSpacingMeters` (`0.45f`)
     - else -> `WoundedDropSpacingMeters` (`0.65f`).
   - `public BleedTrailStepDecision Step(float horizontalDistanceMovedM, float dt, float healthRatio01, bool isDead, bool isCrawler, byte dismemberMask, bool reducedGore)`:
     - Sanitizes NaN/Inf.
     - Decrements `_cooldownSec`.
     - If `!IsEligibleToBleed(...)`: zeroes `_accumulatedDistanceM` and returns `ShouldEmit = false`.
     - If `horizontalDistanceMovedM > MaxValidStepDistanceMeters` (teleport guard!): resets `_accumulatedDistanceM = 0f` and returns `ShouldEmit = false`.
     - Adds `horizontalDistanceMovedM` to `_accumulatedDistanceM`.
     - If `_accumulatedDistanceM >= spacing && _cooldownSec <= 0f`:
       - `_accumulatedDistanceM = 0f; _cooldownSec = MinEmitCooldownSeconds; _stepCounter++;`
       - Computes `severity01`: `isCrawler ? 0.90f : (dismemberMask != 0 ? 0.80f : Clamp01(1f - healthRatio01))`.
       - Returns `ShouldEmit = true`, `IsCrawlerDrag = isCrawler`, `Severity01`, `LateralJitterSign = (_stepCounter & 1) == 0 ? 1f : -1f`.

---

### 3.2 `CoopExpandingBloodDecalPool.cs` — 36-Slot `BleedTrailDecal` Sub-Pool
Extend `CoopExpandingBloodDecalPool.cs`:
1. Add `public const int BleedTrailDecalPoolCapacity = 36;` and `private readonly DecalSlot[] _bleedTrails = new DecalSlot[BleedTrailDecalPoolCapacity];`.
2. Pre-warm all 36 `"BloodBleedTrailSlot_" + i` projectors in `EnsurePrewarmed()` sharing `_dripDecalMaterial` (`drawDistance = 45f`, `enabled = false`).
3. Expose read-only properties: `ActiveBleedTrailCount`, `LastBleedTrailSlotIndex`, `TotalBleedTrailsPlaced`, and `GetBleedTrailProjector(int slotIndex)`.
4. Implement `SpawnBleedTrailMark(...)`:
   ```csharp
   public int SpawnBleedTrailMark(
       Vector3 zombieWorldPos,
       Vector3 moveDirWorld,
       bool isCrawlerDrag,
       float severity01,
       float lateralJitterSign = 0f,
       float holdDurationSec = VisceralBloodPersistenceDomain.DripSplatterHoldSec,
       float fadeDurationSec = VisceralBloodPersistenceDomain.DripSplatterFadeSec)
   ```
   - Guards `ReducedGoreEnabled` -> `-1`.
   - Computes flat horizontal `moveDir` (`y = 0`, normalized, fallback `Vector3.forward`).
   - Adds tiny lateral offset for wounded walking droplets (`Vector3.Cross(Vector3.up, moveDir) * (lateralJitterSign * 0.13f)`), zero lateral offset for centered crawler torso drag!
   - Probes floor via `TryFindNonZombieSurface(probePos + Vector3.up * 0.45f, Vector3.down, 2.2f, out hitPos, out hitNormal)`. If miss -> returns `-1` (zero floating trail marks!).
   - Orientation & size:
     - **Crawler Drag (`isCrawlerDrag == true`):**
       - `Vector3 projectedMove = Vector3.ProjectOnPlane(moveDir, hitNormal);` (normalized)
       - `Quaternion rot = Quaternion.LookRotation(-hitNormal, projectedMove);`
       - `float width = Mathf.Lerp(0.32f, 0.44f, severity01);`
       - `float length = width * Mathf.Lerp(1.85f, 2.35f, severity01);` *(continuous torso drag smear!)*
     - **Wounded Droplet (`isCrawlerDrag == false`):**
       - Random yaw spin via `_dripRngSeed`, `float size = Mathf.Lerp(0.20f, 0.34f, severity01);`
       - `width = size; length = size * 1.15f;`
   - Writes into `_bleedTrails` FIFO ring (`AcquireNextBleedTrailFifoSlot`), updates `ActiveBleedTrailCount` / `TotalBleedTrailsPlaced`, stepped and faded in `StepPools(float dt)` at **`0 B/frame` GC**, and cleared in `ClearAll()` / `HandleReducedGoreChanged(true)`!

---

### 3.3 `CoopZombieBleedTrailEmitter.cs` & Minimal `CoopZombieAgent.cs` Integration
Create `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieBleedTrailEmitter.cs`:
- Fields: `private ZombieBleedTrailState _state; private Vector3 _lastPosition; private bool _hasLastPosition; private bool _deathPoolSpawned;`
- `public void ResetTrail(Vector3 currentPosition)` -> resets `_state.Reset()`, `_lastPosition = currentPosition`, `_hasLastPosition = true`, `_deathPoolSpawned = false`.
- `public bool StepTrail(Vector3 currentPosition, float dt, float healthRatio01, bool isDead, bool isCrawler, byte dismemberMask)`:
  - Computes `Vector3 delta = currentPosition - _lastPosition; delta.y = 0f; float dist = delta.magnitude; _lastPosition = currentPosition;`
  - Evaluates `_state.Step(dist, dt, healthRatio01, isDead, isCrawler, dismemberMask, CoopGoreSettings.ReducedGoreEnabled)`.
  - If `decision.ShouldEmit`: calls `CoopExpandingBloodDecalPool.Instance?.SpawnBleedTrailMark(currentPosition, moveDir, decision.IsCrawlerDrag, decision.Severity01, decision.LateralJitterSign);`
  - Returns `true` if a mark was emitted.
- `public void NotifyCorpseCollapsed(Vector3 corpseWorldPos)`:
  - Guarded by `!_deathPoolSpawned && !CoopGoreSettings.ReducedGoreEnabled` -> sets `_deathPoolSpawned = true;` and triggers `CoopExpandingBloodDecalPool.Instance?.SpawnExpandingFloorPool(corpseWorldPos, minRadiusM: 0.22f, maxRadiusM: 0.85f, expandDurationSec: 3.2f);` so standard non-dismembered zombie deaths ALSO grow a glossy dark blood pool beneath the corpse!

Minimal hooks inside `CoopZombieAgent.cs` (zero bloat!):
- Cache `private CoopZombieBleedTrailEmitter _bleedTrailEmitter;` lazily/once (or `struct`/component attached cleanly during `Awake`/`Initialize`).
- Call `_bleedTrailEmitter?.ResetTrail(transform.position)` in `Initialize(...)`, `InitializeSpawn(...)`, and `ResetForPool()`.
- Call `_bleedTrailEmitter?.StepTrail(transform.position, dt, healthRatio, IsDead, IsCrawler, (byte)DismemberMask)` once per movement tick (both Host simulation AND inside `ApplyRemoteSnapshot(...)` using `Time.deltaTime`!).
- Call `_bleedTrailEmitter?.NotifyCorpseCollapsed(transform.position)` on lethal death collapse!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`B3_S05_ZombieBleedTrail_DomainTests.cs`)
1. `IsEligibleToBleed_IgnoresHealthyDeadAndReducedGore_TriggersOnWoundedDismemberedOrCrawler`
2. `Step_EmitsAt065mForWounded_045mForCritical_And035mForCrawler`
3. `Step_IgnoresTeleportJumpsAbove250m_AndGuardsNaN`

### 4.2 PlayMode Tests (`B3_S05_ZombieBleedAndCrawlerTrail_PlayModeTests.cs`)
1. `WoundedAndCrawlerMovement_DepositsFloorBleedAndElongatedCrawlerDragMarks`:
   - Spawns floor collider + `CoopExpandingBloodDecalPool` + `CoopZombieBleedTrailEmitter`.
   - Moves healthy (`1.0 HP`) 3m -> asserts `ActiveBleedTrailCount == 0`.
   - Drops HP to `0.45f`, moves 2.0m in 0.2m increments -> asserts `ActiveBleedTrailCount >= 2` compact marks.
   - Switches to `isCrawler = true`, moves 1.5m along `+Z` -> asserts elongated crawler drag decals (`size.y > size.x * 1.5f`) aligned with `+Z`!
2. `TeleportReset_NeverPaintsStreakAcrossMap`: Calls `ResetTrail` before moving 20m -> asserts `0` marks emitted.
3. `CorpseCollapse_SpawnsSingleExpandingFloorPool`: Calls `NotifyCorpseCollapsed` twice -> asserts `TotalDecalsPlaced == 1` (idempotent single corpse pool!).
4. `FortyWoundedAndCrawlerZombies_SteadyStateBleedTick_AllocatesZeroBytesPerFrame`: Steps 40 emitters + `CoopExpandingBloodDecalPool.StepPools(1f / 60f)` for 60 frames -> asserts `GC.GetAllocatedBytesForCurrentThread()` delta `== 0L`!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 6 read-only context files + target write files.
2. Implement `ZombieBleedTrailDomain.cs`, `CoopZombieBleedTrailEmitter.cs`, update `CoopExpandingBloodDecalPool.cs` and `CoopZombieAgent.cs`, and create both test suites.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and confirm 100% pass rate on `B3_S05` (EditMode & PlayMode), `CoopDismembermentCrawlerPlayModeTests`, `S025_Remote_Zombie_40_Interpolation_and_Gore_Sync_VerificationTests`, `CoopGoreVfxAudioPlayModeTests`, and `CoopPersistentBloodSplatterPlayModeTests`.
5. Report exact pass counts and Phase 3 completion status. STOP cleanly before Phase 4.
