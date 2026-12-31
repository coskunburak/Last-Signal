# MASTER SPRINT PROMPT — F1-S02: 96-Slot Zero-GC Hybrid Stepped Ballistic Projectile Pool, Ricochet Reflection & Thin-Cover Penetration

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
You are a **Principal Unity Ballistics Simulation & Co-op Physics Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op NGO 2.x).

In **F1-S01**, we built the 7-weapon physical caliber catalog (`WeaponImpactCaliberDomain`), 7-surface material rules (`BallisticMaterialPhysicsDomain`), and zero-GC multi-pellet environment hit capture (`_environmentHits[16]`).

Your mission in **Sprint F1-S02** is to bring **real physical bullet behavior** into runtime gameplay via a **96-slot pre-allocated `CoopBallisticProjectilePool`** (`0 B/frame` GC, zero `Rigidbody` bullets, zero tunneling!) that delivers:
1. **Gravity & Air-Drag Stepped Flight (`v += (g - k*|v|*v)*dt`, `p += v*dt`):**
   - Visual/environment ballistic projectiles travel physically across the arena (`360–860 m/s`), so long shots across North Signal Yard or East Armory show subtle drop, crisp physical tracer flight, and accurate surface arrival timing—while keeping `CoopBallisticsResolver.ResolveShot` synchronous for close-range zombie damage so `CoopBallisticsPlayModeTests` (`Mk14Scout_PenetratesFirstZombieAndHitsSecond`) remains 100% instant and snappy!
2. **Low-Angle Metal & Concrete Ricochet (Up to 1 Secondary Bounce):**
   - When a bullet/pellet strikes `Metal` or `Concrete`/`Asphalt` at a shallow grazing angle (`ShouldRicochet == true`), it reflects along `Vector3.Reflect(dir, normal)` with deterministic +/- 4° surface roughness scatter, retains `52%` speed, emits a **`Ricochet`** surface event (triggering an elongated gouge mark + hot spark streak in Phase 2/3!), and continues flying as a live secondary ballistic ray that can strike an adjacent wall, crate, or prop!
3. **Thin-Cover Material Penetration (Wood Planks, Plaster, Glass, Thin Sheet Metal):**
   - When a bullet strikes a penetrable surface (`ResolveMaxPenetrationDepthMeters > 0`), we cast a **reverse-direction thickness probe** (`Physics.RaycastNonAlloc` from `hitPoint + dir * maxPenDepth` back toward `hitPoint` against the struck collider!):
     - If the material thickness `<= maxPenDepth`:
       - Emits **BOTH** a clean **Entry Impact** event AND a wider, jagged **Exit Impact** event on the far side of the plank/crate/pane!
       - Reduces bullet energy via `ComputePostPenetrationEnergyRatio(...)` (Glass retains `90%` energy!) and continues flying through the back side to strike walls, props, or zombies behind cover!
     - If the material is thicker than `maxPenDepth`: bullet embeds cleanly with zero false pass-through!
4. **Unified Zero-GC Surface Impact Event Bus (`OnBallisticSurfaceImpact`):**
   - Dispatches a compact `in BallisticSurfaceImpactEvent` struct (zero allocations!) to Phase 2 (`CoopBulletImpactDecalPool`), Phase 3 (`CoopImpactDebrisPool`, `CoopVfxPoolManager`, `CoopWeaponAudioPresenter`, `CoopBallisticPhysicsProp`), and Phase 4 (`CoopDestructibleProp`).
   - Also plugs into `CoopWeaponNetworkBridge.RemoteShotObserved` so **remote Co-op teammates' shots** simulate identical visual/environment ballistics locally from `ShotId` + `DeterministicBallisticsPrng` with **0 extra network bytes**!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 6 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs` *(updated in F1-S01)*
2. `Assets/LastSignal/Scripts/CoopZombies/Bridge/WeaponRuntimeAdapter.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Domain/WeaponImpactCaliberDomain.cs` *(created in F1-S01)*
4. `Assets/LastSignal/Scripts/CoopZombies/Domain/BallisticMaterialPhysicsDomain.cs` *(created in F1-S01)*
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponNetworkBridge.cs`
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopBallisticsPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/BallisticSurfaceImpactEvent.cs` *(CREATE — zero-GC readonly struct + listener interface `IBallisticSurfaceImpactListener`)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticProjectilePool.cs` *(CREATE — 96-slot zero-GC stepped ballistic simulation, ricochet, thin-cover penetration & listener dispatch)*
3. `Assets/LastSignal/Scripts/CoopZombies/Bridge/WeaponRuntimeAdapter.cs` *(MODIFY — feed fired shot into `CoopBallisticProjectilePool.Instance` when present, keeping 0 B/frame GC when absent!)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/F1_S02_SteppedBallisticsRicochetPenetration_PlayModeTests.cs` *(CREATE — PlayMode tests for gravity drop, metal ricochet, thin-wood/glass penetration entry+exit, thick-wall stop, and 0 B/frame GC!)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- **NEVER** spawn Unity `GameObject` + `Rigidbody` bullets! Every projectile lives in a flat `struct[]` array (`96` slots).
- **NEVER** call `CoopBallisticProjectilePool.EnsureInstance()` inside `WeaponRuntimeAdapter.TryFire(...)`! Always use `CoopBallisticProjectilePool.Instance` so isolated tests like `CoopBallisticsPlayModeTests.ContinuousFullAutoFiring_60Shots_AllocatesZeroBytes` allocate **`0L` bytes** when no pool is present, AND also allocate **`0L` bytes** when the pool IS present!
- Do NOT break `Mk14Scout_PenetratesFirstZombieAndHitsSecond_WhileM9StopsAtFirst` (synchronous zombie hit resolution stays intact!).
- Do NOT add any new network RPCs or alter `FireCommandPacket` byte size!

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `BallisticSurfaceImpactEvent.cs` — Unified Zero-GC Event Contract
Create `Assets/LastSignal/Scripts/CoopZombies/Runtime/BallisticSurfaceImpactEvent.cs` in namespace `LastSignal.CoopZombies.Runtime`:

```csharp
public enum BallisticImpactRole : byte
{
    StandardEmbed = 0,
    RicochetGouge = 1,
    PenetrationEntry = 2,
    PenetrationExit = 3,
    ShotgunClusterCenter = 4,
    ShotgunClusterSatellite = 5
}

public readonly struct BallisticSurfaceImpactEvent
{
    public readonly uint ShotId;
    public readonly int PelletIndex;
    public readonly int TotalPelletsInShot;
    public readonly WeaponId WeaponId;
    public readonly OverclockTier OverclockTier;
    public readonly AmmoModType AmmoMod;
    public readonly Vector3 Point;
    public readonly Vector3 Normal;
    public readonly Vector3 IncomingDirection;
    public readonly Vector3 ReflectedDirection; // Valid for RicochetGouge
    public readonly float DistanceFromMuzzleMeters;
    public readonly float GrazingAngleDeg;
    public readonly float EnergyRatio01;
    public readonly float ImpulseNs;
    public readonly float StructuralDamage;
    public readonly BallisticSurfaceKind SurfaceKind;
    public readonly BallisticImpactRole Role;
    public readonly Collider HitCollider;
    public readonly Rigidbody AttachedRigidbody;
    public readonly bool IsRemoteCosmeticOnly;
}

public interface IBallisticSurfaceImpactListener
{
    void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact);
}
```
Notice how clean and decoupled this contract is: Phases 2, 3, and 4 simply register as `IBallisticSurfaceImpactListener` (up to 8 pre-allocated slots, zero `event Action<>` delegate allocations!) and react with 0 GC!

---

### 3.2 `CoopBallisticProjectilePool.cs` — 96-Slot Zero-GC Stepped Physics Engine
Create `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticProjectilePool.cs` (`[DisallowMultipleComponent]`):

1. **Constants & Pre-Allocated Buffers:**
   - `public const int ProjectilePoolCapacity = 96;`
   - `public const int MaxImpactListeners = 8;`
   - `public const float MaxProjectileLifetimeSec = 1.60f;`
   - `public const float MaxStepDtSec = 0.05f;`
   - `public const int MaxBouncesPerProjectile = 1;`
   - `public const int MaxMaterialPenetrationsPerProjectile = 2;`
   - `private readonly ProjectileSlot[] _slots = new ProjectileSlot[ProjectilePoolCapacity];`
   - `private readonly IBallisticSurfaceImpactListener[] _listeners = new IBallisticSurfaceImpactListener[MaxImpactListeners];`
   - `private readonly RaycastHit[] _stepHits = new RaycastHit[8];`
   - `private readonly RaycastHit[] _reverseHits = new RaycastHit[4];`
   - `private readonly BallisticEnvironmentHit[] _shotgunScratch = new BallisticEnvironmentHit[16];` *(zero-GC scratch buffer for shotgun cluster grouping!)*
2. **Telemetry Properties:**
   - `public static CoopBallisticProjectilePool Instance { get; private set; }` (reset in `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`)
   - `public int ActiveProjectileCount { get; private set; }`
   - `public int TotalProjectilesLaunched { get; private set; }`
   - `public int TotalSurfaceImpactsEmitted { get; private set; }`
   - `public int TotalRicochets { get; private set; }`
   - `public int TotalMaterialPenetrations { get; private set; }`
3. **Hybrid Launch Modes (`LaunchFromResolvedShot` & `LaunchDeterministicVisualShot`):**
   - **Mode A — Immediate Local Shot Dispatch (`EmitFromResolverEnvironmentHits`):**
     - Called right after `CoopBallisticsResolver.ResolveShot(...)` completes!
     - For **close-range hits (`distance <= 14.0m`)** — where flight time at `390–860 m/s` is `< 0.035s` (1–2 frames): evaluates ricochet & thin-cover penetration immediately AND if it's `wpn_m870_pump` at `< 4.5m` with `>= 4` pellets hitting the same plane (`dot(n_i, n_0) > 0.90f` and pairwise centroid spread `< 0.65m`), automatically tags the centroid hit as **`BallisticImpactRole.ShotgunClusterCenter`** and outer hits as **`BallisticImpactRole.ShotgunClusterSatellite`** (fueling Phase 2's shredded close-range shotgun crater!).
     - If a close-range pellet **ricochets** or **penetrates** thin wood/glass/sheet-metal, launches the post-bounce / post-penetration continuation into `_slots` as a real stepped ballistic projectile!
     - For **mid/long-range shots (`distance > 14.0m`) or open-air pellets**: launches directly into `_slots` with real `MuzzleVelocityMps`, `AirDragCoefficient`, and `GravityScale` so distant walls/crates receive physically delayed drop-curved impacts!
   - **Mode B — Pure Stepped Projectile Launch (`LaunchSingleProjectile(...)`):**
     - Exposed publicly for direct unit testing (gravity drop test, ricochet test, wood/glass penetration test) AND for `RemoteShotObserved` Co-op remote shots (`isRemoteCosmeticOnly: true`)!
4. **Stepped Simulation Loop (`StepPool(float dt)` called from `FixedUpdate` or `Update`, deduplicated per frame):**
   - For each active slot:
     - `slot.AgeSec += clampedDt;` -> expire cleanly if `AgeSec >= MaxProjectileLifetimeSec` or `DistanceTraveled >= MaxRangeMeters` or `EnergyRatio01 < 0.12f`.
     - Integrate quadratic air drag + gravity:
       ```csharp
       float speed = slot.Velocity.magnitude;
       Vector3 dragAccel = -slot.Velocity * (speed * slot.Caliber.AirDragCoefficient);
       Vector3 gravityAccel = Vector3.down * (9.81f * slot.Caliber.GravityScale);
       Vector3 nextVelocity = slot.Velocity + (dragAccel + gravityAccel) * clampedDt;
       Vector3 nextPos = slot.Position + (slot.Velocity + nextVelocity) * (0.5f * clampedDt);
       ```
     - Cast `Physics.RaycastNonAlloc(slot.Position, stepDir, _stepHits, stepDist, _hitMask, QueryTriggerInteraction.Ignore)` (skipping instigator self-colliders & zombie hitboxes on purely environmental follow-through rays, or optionally applying reduced secondary ricochet/penetration damage to zombies when `!isRemoteCosmeticOnly`!).
     - On closest valid solid hit:
       - Resolve `BallisticSurfaceKind surface = CoopBallisticSurfaceTag.Resolve(hit.collider);`
       - Compute `grazingDeg = BallisticMaterialPhysicsDomain.ComputeGrazingAngleDegrees(Vector3.Dot(stepDir, hit.normal));`
       - **Branch 1 — Ricochet Check (`slot.BouncesRemaining > 0 && ShouldRicochet(...)`):**
         - Reflect velocity: `Vector3 refl = Vector3.Reflect(stepDir, hit.normal);` with tiny deterministic scatter (`+/- 3.5°` via `DeterministicBallisticsPrng`).
         - Emit `BallisticImpactRole.RicochetGouge` event!
         - Update `slot.Position = hit.point + hit.normal * 0.02f; slot.Velocity = refl * (speed * 0.54f); slot.EnergyRatio01 *= 0.48f; slot.BouncesRemaining--; TotalRicochets++;`.
         - Continue alive in pool!
       - **Branch 2 — Thin-Cover Penetration Check (`slot.PenetrationsRemaining > 0 && maxPenDepth > 0.005f`):**
         - **Reverse-Ray Thickness Probe:** Cast from `probeStart = hit.point + stepDir * (maxPenDepth + 0.02f)` backward along `-stepDir` distance `maxPenDepth + 0.02f` via `Physics.RaycastNonAlloc(..., _reverseHits, ...)`.
         - Look for hit on the **exact same `hit.collider`** (`ReferenceEquals(_reverseHits[k].collider, hit.collider)`):
           - If found, `thickness = Vector3.Distance(hit.point, exitHit.point)`!
           - If `thickness > 0.001f && thickness <= maxPenDepth`:
             - Emit **`BallisticImpactRole.PenetrationEntry`** at `hit.point`!
             - Emit **`BallisticImpactRole.PenetrationExit`** at `exitHit.point` with `exitHit.normal`!
             - Update `slot.EnergyRatio01 = ComputePostPenetrationEnergyRatio(...)`; `slot.Position = exitHit.point + stepDir * 0.02f; slot.Velocity = stepDir * (speed * Mathf.Sqrt(slot.EnergyRatio01)); slot.PenetrationsRemaining--; TotalMaterialPenetrations++;`.
             - Continue alive in pool to strike whatever is behind the plank/crate/glass!
           - Else (solid wall thicker than `maxPenDepth`): fall through to Branch 3!
       - **Branch 3 — Standard Embed:**
         - Emit **`BallisticImpactRole.StandardEmbed`** event and deactivate slot!

---

## 4. REQUIRED AUTOMATED TESTS (`F1_S02_SteppedBallisticsRicochetPenetration_PlayModeTests.cs`)
Create `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/F1_S02_SteppedBallisticsRicochetPenetration_PlayModeTests.cs`:
1. `SteppedProjectile_ExperiencesRealGravityDrop_OverLongDistance`: Launches `wpn_compact_45` (`290 m/s`) horizontally at `y = 1.6m` toward a wall `40m` away, steps pool until impact -> asserts impact `Point.y < 1.52f` (genuine ballistic gravity drop!).
2. `LowAngleMetalHit_TriggersRicochetGouge_AndStrikesSecondaryWall`: Places angled steel plate (`10°` grazing angle) + catch wall behind reflection vector -> fires `wpn_m9_9mm` -> asserts `TotalRicochets == 1`, first event has `Role == RicochetGouge`, and reflected projectile strikes the secondary catch wall!
3. `RifleAndMagnum_PenetrateThinWoodPlankAndGlass_EmitEntryAndExit_WhileStoppingOnThickConcrete`:
   - Fires `wpn_ar556_carbine` through a `0.08m` thick `Wood` plank (`CoopAudioSurfaceTag.Wood`) with a back wall `3m` behind -> asserts `TotalMaterialPenetrations == 1`, emits `PenetrationEntry`, `PenetrationExit`, AND hits the back wall!
   - Fires `wpn_m9_9mm` through `0.02m` `Glass` -> asserts `TotalMaterialPenetrations == 1` with `>= 0.85f` energy retention!
   - Fires `wpn_mk14_scout` at a `1.0m` thick `Concrete` wall -> asserts `TotalMaterialPenetrations == 0`, embeds cleanly!
4. `CloseRangeShotgunM870_GroupsIntoClusterCenterAndSatellites`: Fires `wpn_m870_pump` at concrete wall `2.5m` away -> asserts 1 `ShotgunClusterCenter` + outer `ShotgunClusterSatellite` events emitted; fires at `10.0m` away -> asserts individual `StandardEmbed` impacts!
5. `FullSteppedBallisticsRicochetAndPenetration_AllocatesZeroBytesPerFrame`: 10 warmup shots + 60 frames stepping active projectiles with ricochets & penetrations -> asserts `GC.GetAllocatedBytesForCurrentThread()` delta **`== 0L`**!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 6 read-only context files + target write files.
2. Implement `BallisticSurfaceImpactEvent.cs`, `CoopBallisticProjectilePool.cs`, wire into `WeaponRuntimeAdapter.cs`, and create `F1_S02_SteppedBallisticsRicochetPenetration_PlayModeTests.cs`.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and confirm 100% green across:
   - `F1_S01_BallisticsCaliberAndMaterial_DomainTests`
   - `F1_S01_MultiPelletEnvCapture_PlayModeTests`
   - `F1_S02_SteppedBallisticsRicochetPenetration_PlayModeTests`
   - `BallisticsAndSpreadDomainTests`
   - `CoopBallisticsPlayModeTests`
5. Deliver concise **Sprint F1-S02 & Phase 1 Completion Report** and STOP cleanly before Phase 2.
