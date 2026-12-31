# MASTER SPRINT PROMPT — B2-S03: Zero-GC 2-Segment Ballistic Blood Trajectory Domain & Delayed Surface Impact Queue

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
You are a **Principal Unity Gameplay Physics & VFX Systems Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op Zombie Survival FPS).

### Why Particle Collisions Are Forbidden & How AAA Games Solve Airborne Blood Sticking
In Unity, enabling `ParticleSystem.collision` + `OnParticleCollision` callbacks across 40 zombies and 4 players causes unpredictable CPU spikes and managed allocations (`ZombieBloodVfxPool.cs` line 346 explicitly notes *"Never particle collision callbacks"*). Yet without a ballistic landing bridge, airborne arterial blood jets simply disappear in mid-air while random unrelated dots appear under the zombie's feet!

Your mission in **Sprint B2-S03** is to engineer a **pure deterministic, strictly `0 B/frame` GC Ballistic Blood Trajectory & Delayed Surface Impact Bridge** inside `LastSignal.CoopZombies`:
1. **Pure C# Solver (`BallisticBloodSplatterDomain.cs`):**
   - Given a wound origin (`p0`), initial spray velocity (`v0`), gravity (`g = -9.81 m/s²`), and deterministic seed, generates **2 to 4 representative main droplet trajectories** matching the exact parabolic flight path of the visible blood spray particles!
   - Evaluates **2-segment piecewise parabolic arc points**:
     - **Segment 1 (`t = 0.00s -> 0.22s`, high-velocity ballistic exit):** Probes straight/slightly-curved exit corridor up to `5.5m` toward walls, concrete pillars, crates, and barricades.
     - **Segment 2 (`t = 0.22s -> 0.68s`, gravity drop arc):** If Segment 1 finds no wall, probes downward along the curved ballistic arc to find the exact floor/crate landing point!
   - Computes **exact flight arrival time (`t_impact` in `0.02s .. 0.65s`)** so the decal appears on the wall or floor **at the exact millisecond the visible airborne blood particles physically strike that surface** (not prematurely before the spray arrives!).
   - Computes **oblique impact shear elongation** (`aspectRatio` `1.0 .. 2.35` and surface-projected velocity direction) so a grazing blood jet hitting a wall or floor stretches realistically along the direction of travel instead of stamping a symmetrical circle!
2. **Pre-Allocated 64-Slot Delayed Impact Ring Queue inside `CoopExpandingBloodDecalPool.cs`:**
   - Exposes `ScheduleBallisticBloodSpray(Vector3 originWorldPos, Vector3 primarySprayVelocity, int rayCount, float severity01, uint seed, float holdDurationSec = ..., float fadeDurationSec = ...)`.
   - Executes `Physics.RaycastNonAlloc` (using the existing pre-allocated `_rayHits[4]` buffer, ignoring zombies, triggers, IgnoreRaycast, and ViewModel layers) across the 2 parabolic segments:
     - **Hits solid vertical wall (`|normal.y| <= 0.42`):** Enqueues a delayed **`WallDrip`** impact (spawning our B1-S02 animated gravity-dripping wall streak at `t_impact`!).
     - **Hits solid floor/crate/top surface (`normal.y > 0.42`):** Enqueues a delayed **directionally elongated wet floor splatter** at `t_impact`!
     - **Hits ceiling (`normal.y < -0.42`):** Enqueues a dark wet ceiling stain AND drops a delayed downward drip splatter onto the floor below!
     - **Hits nothing solid:** Enqueues **NOTHING** — guaranteeing **ZERO mid-air floating decals**!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 6 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BloodSplatterKinematicsDomain.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Domain/BloodDripAndCoagulationDomain.cs` *(created in B1-S02)*
3. `Assets/LastSignal/Scripts/CoopZombies/Domain/VisceralBloodPersistenceDomain.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs` *(updated in B1-S02)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopGoreVfxAudioPlayModeTests.cs`
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopPersistentBloodSplatterPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BallisticBloodSplatterDomain.cs` *(CREATE — pure C# parabolic arc, arrival time, shear elongation & surface classification solver)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs` *(MODIFY — add 64-slot pre-allocated `PendingBallisticImpact` queue + `ScheduleBallisticBloodSpray` + `StepPendingImpacts(dt)` inside `StepPools`)*
3. `Assets/LastSignal/Scripts/Tests/CoopZombies/B2_S03_BallisticBloodTrajectory_DomainTests.cs` *(CREATE)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/B2_S03_BallisticSurfaceBridge_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT wire `CoopArterialSprayPool`, `CoopVfxPoolManager`, or `CoopExplosiveGoreOrchestrator` yet (reserved cleanly for Sprint **B2-S04**!).
- **NEVER** use `ParticleSystem.collision` / `OnParticleCollision` or `Physics.RaycastAll` (managed allocations!).
- Do NOT break any existing `CoopGoreVfxAudioPlayModeTests` or `CoopPersistentBloodSplatterPlayModeTests` assertions.

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `BallisticBloodSplatterDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/BallisticBloodSplatterDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

1. **Enums & Readonly Structs:**
   - `public enum BloodSurfaceKind : byte { Floor = 0, VerticalWall = 1, Ceiling = 2 }`
   - `public readonly struct BallisticArcSegment(Float3 startPos, Float3 endPos, float startTimeSec, float endTimeSec, Float3 segmentVelocity)`
   - `public readonly struct BallisticObliqueStretch(float widthMeters, float lengthMeters, float aspectRatio)`

2. **Constants:**
   - `public const float GravityMps2 = 9.81f;`
   - `public const float Segment1DurationSec = 0.22f;`
   - `public const float Segment2EndDurationSec = 0.68f;`
   - `public const float MaxBallisticWallRangeMeters = 5.50f;`
   - `public const float MaxArrivalDelaySec = 0.65f;`
   - `public const float MinArrivalDelaySec = 0.02f;`
   - `public const float MaxObliqueElongationAspect = 2.35f;`
   - `public const int MaxRaysPerSprayEvent = 4;`

3. **Deterministic Functions:**
   - `public static Float3 EvaluateParabolicPosition(Float3 p0, Float3 v0, float tSec)`:
     - `x = p0.X + v0.X * t`, `y = p0.Y + v0.Y * t - 0.5f * GravityMps2 * t * t`, `z = p0.Z + v0.Z * t`.
   - `public static Float3 EvaluateParabolicVelocity(Float3 v0, float tSec)`:
     - `(v0.X, v0.Y - GravityMps2 * t, v0.Z)`.
   - `public static void BuildTwoSegmentArc(Float3 origin, Float3 velocity, out BallisticArcSegment seg1, out BallisticArcSegment seg2)`:
     - Computes `pMid = EvaluateParabolicPosition(origin, velocity, Segment1DurationSec)` and `pEnd = EvaluateParabolicPosition(origin, velocity, Segment2EndDurationSec)`.
     - Sanitizes NaN/Inf velocities to a safe forward impulse `(0, 0.8f, 4.0f)`.
   - `public static Float3 PerturbSprayVelocity(Float3 baseVelocity, int rayIndex, int totalRays, float coneSpreadRad, uint seed)`:
     - Deterministically spreads rays across a realistic asymmetric fan (ray 0 = center core jet, rays 1..3 = flanking high/low/lateral jets with +/- 18% speed variance so splatters scatter organically across walls & floors!).
   - `public static float ComputeImpactArrivalDelaySec(float segStartSec, float segEndSec, float hitFraction01)`:
     - Linearly interpolates `[segStartSec .. segEndSec]` by `Clamp01(hitFraction01)` and clamps `[MinArrivalDelaySec .. MaxArrivalDelaySec]`.
   - `public static BloodSurfaceKind ClassifySurface(float normalY)`:
     - `if (normalY < -BloodDripAndCoagulationDomain.MaxVerticalWallNormalAbsY) return BloodSurfaceKind.Ceiling;`
     - `if (BloodDripAndCoagulationDomain.IsVerticalWallSurface(normalY)) return BloodSurfaceKind.VerticalWall;`
     - `return BloodSurfaceKind.Floor;`
   - `public static BallisticObliqueStretch ComputeObliqueStretch(Float3 impactVelocityDir, Float3 surfaceNormal, float baseSizeMeters)`:
     - Let `float cosIncidence = MathF.Abs(Dot(Normalize(impactVelocityDir), Normalize(surfaceNormal)));`
     - Grazing angle (`cosIncidence -> 0`) stretches decal length up to `MaxObliqueElongationAspect` (`2.35x`) while slightly narrowing width (`0.82x`); perpendicular hit (`cosIncidence -> 1`) stays near `1.05x` circular!

---

### 3.2 `CoopExpandingBloodDecalPool.cs` — Pre-Allocated 64-Slot Pending Ballistic Impact Queue
Extend `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopExpandingBloodDecalPool.cs`:

1. **Pre-Allocated Ring Buffer (`PendingImpactQueueCapacity = 64`):**
   ```csharp
   public const int PendingImpactQueueCapacity = 64;

   private struct PendingBallisticImpact
   {
       public bool Active;
       public float RemainingDelaySec;
       public Vector3 HitPos;
       public Vector3 HitNormal;
       public Vector3 ImpactVelocityDir;
       public BloodSurfaceKind SurfaceKind;
       public float BaseSizeM;
       public float Severity01;
       public float HoldDurationSec;
       public float FadeDurationSec;
   }
   ```
   - `private readonly PendingBallisticImpact[] _pendingImpacts = new PendingBallisticImpact[PendingImpactQueueCapacity];`
   - Expose read-only counters: `public int ActivePendingImpactCount { get; private set; }`, `public int TotalBallisticImpactsScheduled { get; private set; }`, `public int TotalBallisticImpactsLanded { get; private set; }`.

2. **Public Zero-GC Entry Point (`ScheduleBallisticBloodSpray`):**
   ```csharp
   public int ScheduleBallisticBloodSpray(
       Vector3 originWorldPos,
       Vector3 primarySprayVelocity,
       int rayCount = 3,
       float severity01 = 0.65f,
       uint seed = 0u,
       float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
       float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec)
   ```
   - Guards: returns `0` immediately if `CoopGoreSettings.ReducedGoreEnabled` or `rayCount <= 0`.
   - Clamps `rayCount` to `[1 .. BallisticBloodSplatterDomain.MaxRaysPerSprayEvent]` (`<= 4` raycasts per spray event!).
   - For each ray `r = 0 .. clampedRays - 1`:
     - Calls `PerturbSprayVelocity(...)` -> `BuildTwoSegmentArc(origin, rayVel, out seg1, out seg2)`.
     - **Probe Segment 1 (`seg1.StartPos -> seg1.EndPos`, max capped at `MaxBallisticWallRangeMeters`):**
       - Calls `TryFindNonZombieSurface(start1, dir1, dist1, out hitPos, out hitNormal)`.
     - **If Segment 1 misses, Probe Segment 2 (`seg2.StartPos -> seg2.EndPos`):**
       - Calls `TryFindNonZombieSurface(start2, dir2, dist2, out hitPos, out hitNormal)`.
     - **If NEITHER segment hits a solid non-zombie surface:** skip cleanly (**0 mid-air decals!**).
     - **If a solid surface is hit:** compute exact `arrivalDelaySec = ComputeImpactArrivalDelaySec(...)` and `surfaceKind = ClassifySurface(hitNormal.y)`, write into next ring slot in `_pendingImpacts` (overwriting oldest if full -> 0 GC!), and increment `TotalBallisticImpactsScheduled`!
   - Returns exact count of scheduled solid-surface impacts.

3. **Delayed Landing Execution inside `StepPools(float dt)` (Strictly 0 B/frame GC):**
   - Remember to remove the early-out bug if `ActivePendingImpactCount > 0`! Early-out ONLY when `ActiveDecalCount <= 0 && ActiveDripDecalCount <= 0 && ActiveWallDripCount <= 0 && ActivePendingImpactCount <= 0`.
   - Loop `i = 0 .. PendingImpactQueueCapacity - 1`:
     - Decrement `slot.RemainingDelaySec -= clampedDt;`.
     - When `slot.RemainingDelaySec <= 0f`:
       - Deactivate pending slot, decrement `ActivePendingImpactCount`, increment `TotalBallisticImpactsLanded`.
       - Dispatch cleanly by `slot.SurfaceKind`:
         - **`BloodSurfaceKind.VerticalWall`:** Calls `SpawnAnimatedWallDrip(slot.HitPos, slot.HitNormal, widthMeters: stretch.WidthMeters * 1.15f, severity01: slot.Severity01, slot.HoldDurationSec, slot.FadeDurationSec)`!
         - **`BloodSurfaceKind.Floor`:** Projects an **obliquely stretched directional wet splatter** (`size = (stretch.WidthMeters, stretch.LengthMeters, DecalProjectionDepthMeters)`) aligned along `Vector3.ProjectOnPlane(slot.ImpactVelocityDir, slot.HitNormal)` into `_dripDecals` (or `_decals` for `severity01 >= 0.85f`)!
         - **`BloodSurfaceKind.Ceiling`:** Stamps a compact dark wet ceiling stain into `_dripDecals` AND probes straight down (`Vector3.down`, `5.0m`) to schedule a secondary floor drip droplet `0.28s` later!
   - Ensure `ClearAll()` and `HandleReducedGoreChanged(true)` clear all `_pendingImpacts` immediately so toggling Reduced Gore mid-flight cancels airborne blood decals before they land!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`B2_S03_BallisticBloodTrajectory_DomainTests.cs`)
1. `EvaluateParabolicPosition_FollowsGravityCurve_AndHandlesInvalidInputs`
2. `ComputeObliqueStretch_ElongatesGrazingImpacts_AndKeepsPerpendicularHitsCompact`
3. `ClassifySurface_SeparatesFloorWallAndCeilingAccurately`
4. `PerturbSprayVelocity_IsDeterministic_AndSpreadsAcrossCone`

### 4.2 PlayMode Tests (`B2_S03_BallisticSurfaceBridge_PlayModeTests.cs`)
1. `BallisticSpray_HitsVerticalWallAfterExactFlightDelay_AndSpawnsAnimatedWallDrip`:
   - Places vertical wall `2.2m` away, calls `ScheduleBallisticBloodSpray` with speed `8 m/s` toward wall.
   - Asserts `ActivePendingImpactCount >= 1`, `ActiveWallDripCount == 0` at `t = 0.01s` (not landed yet!), then steps `0.35s` -> asserts `TotalBallisticImpactsLanded >= 1` and `ActiveWallDripCount >= 1` positioned on the wall face!
2. `BallisticSpray_HitsFloorAlongParabolicDropArc_WithObliqueDirectionalElongation`:
   - Removes wall, leaves floor at `y = 0m`, fires horizontal spray from `y = 1.2m` -> verifies Segment 2 catches floor and lands an elongated floor decal (`size.y > size.x`) aligned along spray direction!
3. `BallisticSpray_InEmptyVoid_SchedulesZeroFloatingDecals`:
   - Empty scene with zero colliders -> asserts `ScheduleBallisticBloodSpray(...) == 0`, `ActivePendingImpactCount == 0`, `ActiveDecalCount == 0`, `ActiveWallDripCount == 0`!
4. `ReducedGore_CancelsInFlightPendingImpactsBeforeLanding`:
   - Schedules spray toward wall, immediately sets `ReducedGore = true`, steps `0.5s` -> asserts `TotalBallisticImpactsLanded == 0` and `ActiveWallDripCount == 0`.
5. `BallisticSchedulingAndLanding_AllocatesZeroBytesPerFrame`:
   - Wall + floor colliders present, 10 warmup frames, 60 frames calling `ScheduleBallisticBloodSpray` + `StepPools(1f / 60f)` -> asserts `GC.GetAllocatedBytesForCurrentThread()` delta `== 0L`!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 6 read-only context files + target write files.
2. Implement `BallisticBloodSplatterDomain.cs`, extend `CoopExpandingBloodDecalPool.cs`, and create both test files.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and verify 100% pass rate on `B2_S03` (EditMode & PlayMode), `B1_S02`, `CoopGoreVfxAudioPlayModeTests`, `CoopPersistentBloodSplatterPlayModeTests`, `VisceralBloodPersistenceDomainTests`.
5. Report exact results and STOP cleanly before Sprint B2-S04.
