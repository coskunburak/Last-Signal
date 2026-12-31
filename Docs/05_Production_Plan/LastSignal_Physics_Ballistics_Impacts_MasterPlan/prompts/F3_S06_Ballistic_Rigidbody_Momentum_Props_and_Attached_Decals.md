# MASTER SPRINT PROMPT — F3-S06: Sleeping-By-Default Ballistic Physics Props, Real Caliber Impulse Transfer & Moving-Prop Decal Tracking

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
You are a **Principal Unity Gameplay Physics & Interactive Environment Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op FPS).

Static concrete walls should chip and scar; meanwhile, **loose bunker props** (empty oil drums, wooden crates, traffic cones, toolboxes, fire extinguishers, folding chairs, metal cans—the exact prop library you will drop in from SyntyPass!) should **physically jump, spin, tip over, and tumble** proportionally to the exact weapon caliber that hits them—with bullet hole decals staying glued to the rolling prop!

### Production Physics Performance Rules (40-Zombie Co-op Safe!)
1. **Sleep-Until-Struck Discipline:** Loose physics props MUST call `rb.Sleep()` on `Start()` and automatically return to sleep (`rb.Sleep()`) once linear & angular velocities settle below threshold for `2.5s`—consuming **`0.00 ms` CPU** when idle!
2. **Real Caliber Kinetic Momentum (`AddForceAtPosition`):**
   - `M9 9mm` (`3.5 N·s`): lightly nudges/spins a wooden crate or rattles a metal barrel.
   - `.357 Revolver` (`11.5 N·s`) & `MK14 Scout` (`14.5 N·s`): slams a heavy metal barrel onto its side or spins a crate sharply around its off-center impact point!
   - `M870 Pump` (`8 × 2.8 = 22.4 N·s` total close blast): sends crates, cones, and empty barrels tumbling dramatically across the bunker floor!
   - **Anti-Orbit Velocity Clamp (`MaxLinearSpeedMps = 12.0f`, `MaxAngularSpeedRad = 18.0f`):** Prevents 8 simultaneous shotgun pellets or an Overclock Tier 3 MK14 from launching a crate into outer space or clipping through bunker walls!
3. **NavMesh & Zombie Pathfinding Safety:**
   - Physics props MUST live on a clean layer/collision setup that NEVER traps zombies in infinite deadlocks (lightweight props use `mass` in `3..35 kg`, optional `NavMeshObstacle` disabled while moving or omitted for small kickable props so `S039` 4.5m corridors stay 100% passable!).
4. **Bullet Hole Decal Tracking:**
   - Because Sprint **F2-S04** (`CoopBulletImpactDecalPool`) already tracks `FollowTransform + LocalPos + LocalRot` whenever `impact.AttachedRigidbody != null`, any bullet hole stamped onto a `CoopBallisticPhysicsProp` automatically rotates and rolls with the barrel or crate—with **zero `SetParent` leaks**!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 6 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticProjectilePool.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBulletImpactDecalPool.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Domain/WeaponImpactCaliberDomain.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopAudioSurfaceTag.cs`
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBarricadeWindow.cs` *(L1–90 reference only)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopBallisticsPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BallisticPropImpulseDomain.cs` *(CREATE — pure C# impulse scaling, off-center torque clamping, anti-launch speed clamp & sleep settle logic)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticPhysicsProp.cs` *(CREATE — sleeping-by-default interactive Rigidbody prop component)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticImpulseDispatcher.cs` *(CREATE — zero-GC `IBallisticSurfaceImpactListener` applying caliber momentum onto `CoopBallisticPhysicsProp` or generic dynamic `Rigidbody`s)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombies/F3_S06_PropImpulse_DomainTests.cs` *(CREATE)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/F3_S06_BallisticPhysicsProp_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- Do NOT apply impulse to `isKinematic == true` Rigidbodies, `CoopZombieAgent` NavMesh bodies (zombies have their own flinch/ragdoll systems!), or `CharacterController` player bodies!
- Do NOT introduce any per-frame heap allocations (`0 B/frame` GC!).
- Do NOT add `NetworkTransform` onto cosmetic debris/kickable props (keep physics props purely local cosmetic reactions; gameplay-critical destructibles come in Phase 4!).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `BallisticPropImpulseDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/BallisticPropImpulseDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:
- Constants:
  - `MaxSingleImpactImpulseNs = 28.0f`, `MaxPropLinearSpeedMps = 12.0f`, `MaxPropAngularSpeedRad = 18.0f`
  - `SleepLinearSpeedThresholdMps = 0.08f`, `SleepAngularSpeedThresholdRad = 0.12f`, `SleepSettleDurationSec = 2.50f`
  - `UpwardLiftBiasFactor = 0.18f` *(slight upward component makes tipped barrels and crates hop realistically instead of scraping awkwardly on the floor!)*
- Methods:
  - `ComputeEffectiveImpulseNs(float rawCaliberImpulseNs, float energyRatio01, float propMassKg, float propImpulseMultiplier, bool isRicochet)`:
    - Scales down to `0.45x` on grazing ricochets (glancing bounce transfers less linear push than a direct embed!).
    - Caps safely relative to `propMassKg * MaxPropLinearSpeedMps` so lightweight `2 kg` traffic cones fly briskly without breaking physics tunneling bounds!
  - `EvaluateShouldForceSleep(float linearSpeedMps, float angularSpeedRad, ref float quietAccumSec, float dt)`:
    - Accumulates `quietAccumSec` when both speeds are below thresholds; returns `true` when `quietAccumSec >= SleepSettleDurationSec`.

### 3.2 `CoopBallisticPhysicsProp.cs` & `CoopBallisticImpulseDispatcher.cs`
1. **`CoopBallisticPhysicsProp.cs`** (`[RequireComponent(typeof(Rigidbody))]`, `[DisallowMultipleComponent]`):
   - Serialized fields: `BallisticSurfaceKind _surfaceKind = BallisticSurfaceKind.Metal`, `float _impulseMultiplier = 1.0f`, `float _maxLinearSpeed = 12.0f`, `bool _sleepOnStart = true`, `bool _playClatterAudioOnCollision = true`.
   - On `Awake()` / `Start()`: configures `rb.interpolation = RigidbodyInterpolation.Interpolate`, `rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative` (prevents fast shotgun-blasted crates from tunneling through bunker walls!), and calls `rb.Sleep()` when `_sleepOnStart == true`.
   - Public `ApplyBallisticImpulse(Vector3 worldPoint, Vector3 incomingDirection, float rawImpulseNs, float energyRatio01, bool isRicochet)`:
     - Wakes `rb`, computes clamped impulse + subtle `UpwardLiftBiasFactor`, executes `rb.AddForceAtPosition(finalImpulseVec, worldPoint, ForceMode.Impulse)`.
     - Clamps resulting `rb.linearVelocity` (`<= _maxLinearSpeed`) and `rb.angularVelocity` (`<= MaxPropAngularSpeedRad`).
     - Increments `TotalImpulsesReceived` and resets `_quietTimer = 0f`.
   - `FixedUpdate()`: skips immediately if `rb.IsSleeping()` (`0` cost!); otherwise steps `EvaluateShouldForceSleep` and calls `rb.Sleep()` once settled!
2. **`CoopBallisticImpulseDispatcher.cs`** (implements `IBallisticSurfaceImpactListener`):
   - Automatically registers with `CoopBallisticProjectilePool.Instance` in `OnEnable()`, unregisters in `OnDisable()`.
   - On `OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)`:
     - Guards `impact.AttachedRigidbody == null || impact.AttachedRigidbody.isKinematic` -> return immediately!
     - Guards `impact.HitCollider.GetComponentInParent<CoopZombieAgent>() != null` -> return immediately (never interfere with zombie NavMesh/ragdoll!).
     - If `impact.AttachedRigidbody.TryGetComponent<CoopBallisticPhysicsProp>(out var prop)` -> calls `prop.ApplyBallisticImpulse(...)`!
     - Else (any generic non-kinematic dynamic Rigidbody prop dropped from SyntyPass!): computes safe clamped impulse via `BallisticPropImpulseDomain` and applies `AddForceAtPosition` directly!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`F3_S06_PropImpulse_DomainTests.cs`)
1. `ComputeEffectiveImpulseNs_RespectsMassVelocityCap_RicochetReduction_AndGuardsNaN`
2. `EvaluateShouldForceSleep_SleepsAfterQuietWindow_AndResetsOnMotion`

### 4.2 PlayMode Tests (`F3_S06_BallisticPhysicsProp_PlayModeTests.cs`)
1. `PhysicsProp_StartsAsleep_WakesOnCaliberImpact_ScalesShotgunAbovePistol_AndResleeps`:
   - Spawns two identical `12 kg` `CoopBallisticPhysicsProp` metal barrels on a floor (`IsSleeping() == true` initially).
   - Hits Barrel A with `wpn_m9_9mm` (`3.5 N·s`) and Barrel B with `wpn_m870_pump` 8 pellets (`22.4 N·s`) via `CoopBallisticProjectilePool`.
   - Verifies both wake & move, Barrel B's post-impact speed is strictly greater than Barrel A's AND stays `<= MaxPropLinearSpeedMps` (no orbit launch!), and Barrel A returns to `IsSleeping() == true` after settling!
2. `AttachedBulletDecal_MovesAndRotatesWithTumblingPhysicsProp`:
   - Hits a `CoopBallisticPhysicsProp` crate with both `CoopBulletImpactDecalPool` and `CoopBallisticImpulseDispatcher` active; steps physics 20 frames while crate tumbles -> asserts decal world position tracks the crate's moved surface within `0.06m`!
3. `DispatcherAndSleepingProps_SteadyStateTick_AllocatesZeroBytesPerFrame`: 60 frames with active hits + tumbling props -> asserts **`0L` GC bytes**!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 6 read-only context files + target write files.
2. Implement `BallisticPropImpulseDomain.cs`, `CoopBallisticPhysicsProp.cs`, `CoopBallisticImpulseDispatcher.cs`, and both test suites.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and confirm 100% green across `F3_S06`, `F3_S05`, `F2_S04`, `F1_S02`, `CoopBallisticsPlayModeTests`.
5. Deliver concise **Sprint F3-S06 & Phase 3 Completion Report** and STOP cleanly before Phase 4.
