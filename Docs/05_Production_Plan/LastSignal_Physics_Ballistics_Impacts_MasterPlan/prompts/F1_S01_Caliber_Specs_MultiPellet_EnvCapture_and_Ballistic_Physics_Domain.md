# MASTER SPRINT PROMPT — F1-S01: 7-Weapon Caliber Physics Catalog, 6-Surface Material Rules & Multi-Pellet Zero-GC Environment Capture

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
You are a **Principal Unity Combat Systems, Ballistics & Multiplayer Architecture Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op NGO 2.x + Solo Loopback Parity).

### Verified Repository Root Cause
Audit of `CoopBallisticsResolver.cs` (496 lines) and `BalanceCatalog.cs` revealed why environment bullet impacts feel dead and why shotgun blasts cannot produce realistic multi-pellet ("saçaklı") destruction:
1. `BalanceCatalog.cs` defines 7 weapons including `wpn_m870_pump` (`PelletCount = 8`, `HipfireSpread = 3.8°`, `AdsSpread = 2.2°`), `wpn_mk14_scout` (`PenetrationCount = 1`), `wpn_357_revolver`, `wpn_ar556_carbine`, `wpn_compact_45`, `wpn_m9_9mm`, and `wpn_arc_disruptor`.
2. In `CoopBallisticsResolver.ResolveSinglePellet(...)`, when a pellet strikes solid non-damageable geometry (wall, floor, pillar, crate, barrel), it overwrites a **single scalar** `LastShotEndPoint` / `LastShotEndNormal` / `LastShotHitEnvironment`. For `wpn_m870_pump`, **7 out of 8 pellet environment impacts are completely lost!**
3. Furthermore, NO surface material (`Concrete`, `Metal`, `Wood`, `Glass`, `Plaster`, `Dirt`), NO struck `Collider` / `Rigidbody` reference, NO incoming ray direction, and NO incidence angle are preserved for downstream decal, debris, ricochet, penetration, or momentum systems.
4. **CRITICAL LOCK:** `BallisticsAndSpreadDomainTests.DefaultBallisticsSpecs_CoverAllSevenWeapons_AndChecksumIsLocaleInvariant` verifies the exact 64-char SHA-256 checksum of `BalanceCatalog.CreateDefaultV2()`. Therefore, **NEVER modify `BalanceCatalog.cs` fields or `WeaponBallisticsSpec`!** Instead, build pure C# companion domains (`WeaponImpactCaliberDomain.cs` and `BallisticMaterialPhysicsDomain.cs`) keyed cleanly by `WeaponId` and `BallisticSurfaceKind`!

### Sprint F1-S01 Deliverables
1. **`WeaponImpactCaliberDomain.cs` (Pure C#):** Complete physical ballistic & impact profile for all 7 weapons (`MuzzleVelocityMps`, `ProjectileMassKg`, `AirDragCoefficient`, `KineticImpulseNs`, `StructuralDamage`, `WoodPenetrationMeters`, `MetalPenetrationMeters`, `MaxRicochetGrazingDeg`, `BaseDecalSizeMeters`, `ShotgunClusterBlastRadiusMeters`, `HeatGlowDurationSec`, `IsEnergyScorch`, `IsShotgunBuckshot`).
2. **`BallisticMaterialPhysicsDomain.cs` (Pure C#):** Complete physical surface response catalog for 7 materials (`DefaultConcrete`, `Asphalt`, `Metal`, `Wood`, `Glass`, `PlasterDrywall`, `DirtGravel`) including penetration resistance multiplier, ricochet probability/angle threshold, energy retention on ricochet, debris count/color tint, and oblique gouge elongation math!
3. **`CoopBallisticSurfaceTag.cs` (Runtime Surface Resolver):** Zero-allocation resolver unifying existing `CoopAudioSurfaceTag` (Asphalt/Concrete/Wood/Metal/Dirt/Grass/Gravel), optional explicit `CoopBallisticSurfaceOverride` (Glass, PlasterDrywall, ThinSheetMetal, ReinforcedConcrete), and `TerrainCollider` fallback.
4. **Multi-Pellet Environment Capture Buffer inside `CoopBallisticsResolver.cs`:**
   - Pre-allocated `private readonly BallisticEnvironmentHit[] _environmentHits = new BallisticEnvironmentHit[16];` (`0 B/frame` GC!).
   - Records EVERY pellet's solid environment strike (all 8 pellets of `wpn_m870_pump`!), capturing `PelletIndex`, `Point`, `Normal`, `IncomingDirection`, `DistanceMeters`, `IncidenceCosine`, `SurfaceKind`, `HitCollider`, `AttachedRigidbody`, `WasPenetratedThroughZombie`, and `WeaponId`!
   - Exposes `public int LastEnvironmentHitCount { get; private set; }` and `public BallisticEnvironmentHit GetEnvironmentHit(int index)` while keeping `LastShotEndPoint`, `LastShotEndNormal`, `LastShotHitEnvironment`, and `GetResult(index)` 100% backward compatible!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 6 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs` *(read ONLY lines 155–220 and 985–1020)*
2. `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Bridge/WeaponRuntimeAdapter.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopAudioSurfaceTag.cs`
5. `Assets/LastSignal/Scripts/Tests/CoopZombies/BallisticsAndSpreadDomainTests.cs`
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopBallisticsPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/WeaponImpactCaliberDomain.cs` *(CREATE — pure C# 7-weapon physical caliber catalog)*
2. `Assets/LastSignal/Scripts/CoopZombies/Domain/BallisticMaterialPhysicsDomain.cs` *(CREATE — pure C# surface physics, ricochet, penetration & oblique stretch math)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/BallisticEnvironmentHit.cs` *(CREATE — zero-GC readonly struct capturing per-pellet solid hit telemetry)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticSurfaceTag.cs` *(CREATE — zero-GC surface resolver + optional override component for Glass/Plaster/ThinMetal)*
5. `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs` *(MODIFY — populate `_environmentHits[16]` for all pellets at 0 B/frame GC)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombies/F1_S01_BallisticsCaliberAndMaterial_DomainTests.cs` *(CREATE)*
7. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/F1_S01_MultiPelletEnvCapture_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- **NEVER** modify `BalanceCatalog.cs` (protects SHA-256 checksum tests!).
- Do NOT modify `CoopVfxPoolManager.cs`, `CoopWeaponAudioPresenter.cs`, `CoopPlayerController.cs`, or `CoopWeaponNetworkBridge.cs` yet (Phases 2–4).
- Do NOT modify `ICoopShotFeedbackSink` signatures (keeps all existing mock/presenter sinks compiling cleanly!).
- Do NOT spawn any decals, debris, or projectiles in F1-S01 (pure data capture & domain math only!).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `WeaponImpactCaliberDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/WeaponImpactCaliberDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

```csharp
public enum WeaponCaliberClass : byte
{
    LightPistol9mm = 0,
    HeavySubsonic45 = 1,
    Magnum357 = 2,
    Shotgun12GaugeBuckshot = 3,
    IntermediateRifle556 = 4,
    BattleRifle762 = 5,
    DirectedEnergyArc = 6
}
```

Define `public readonly struct WeaponCaliberPhysicsSpec`:
- `WeaponCaliberClass CaliberClass`
- `float MuzzleVelocityMps` *(real ballistic speed for flight/drop/drag)*
- `float AirDragCoefficient` *(quadratic drag factor `k`, higher for round buckshot pellets!)*
- `float GravityScale` *(`1.0f` ballistic bullets, `0.05f` directed Arc energy)*
- `float KineticImpulsePerPelletNs` *(applied to `Rigidbody` props via `AddForceAtPosition`)*
- `float StructuralPropDamagePerPellet` *(applied to `CoopDestructibleProp` HP!)*
- `float MaxWoodPenetrationMeters`
- `float MaxMetalPenetrationMeters`
- `float MaxPlasterPenetrationMeters`
- `float MaxGlassPenetrationMeters`
- `float MaxRicochetGrazingAngleDeg` *(measured from surface tangent plane; e.g. `22°` means hitting within 22° of parallel can ricochet!)*
- `float BaseDecalRadiusMeters` *(individual pellet bullet hole radius)*
- `float ShotgunClusterMaxRangeMeters` *(`4.5f` for `wpn_m870_pump`, `0f` for non-shotguns)*
- `float ShotgunClusterBlastRadiusMeters` *(`0.19f` -> `0.38m` torn central crater diameter on close-range blast!)*
- `float HeatGlowDurationSec` *(`0f` pistol, `0.70f` rifle/magnum on metal, `1.80f` Arc scorch!)*
- `bool IsShotgunBuckshot`
- `bool IsEnergyScorch`
- `int BaseDebrisChunkCount` *(concrete chips / wood splinters per impact)*

Implement static lookup `WeaponImpactCaliberDomain.Resolve(WeaponId weaponId, OverclockTier overclockTier = OverclockTier.Tier0, AmmoModType ammoMod = AmmoModType.None)`:
- Exact calibrated values for all 7 weapons in `BalanceCatalog.cs`:
  1. **`wpn_m9_9mm`:** `vel=360f, drag=0.0022f, grav=1f, impulse=3.5f, propDmg=22f, woodPen=0.06f, metalPen=0f, plasterPen=0.10f, glassPen=0.25f, ricochetDeg=20f, decalR=0.032f, heatGlow=0f, debris=2`
  2. **`wpn_compact_45`:** `vel=290f, drag=0.0028f, grav=1f, impulse=4.4f, propDmg=24f, woodPen=0.08f, metalPen=0f, plasterPen=0.12f, glassPen=0.25f, ricochetDeg=24f, decalR=0.040f, heatGlow=0f, debris=2`
  3. **`wpn_357_revolver`:** `vel=460f, drag=0.0018f, grav=1f, impulse=11.5f, propDmg=65f, woodPen=0.18f, metalPen=0.012f, plasterPen=0.24f, glassPen=0.40f, ricochetDeg=14f, decalR=0.062f, heatGlow=0.45f, debris=4`
  4. **`wpn_m870_pump`:** `vel=390f, drag=0.0055f` *(buckshot loses speed quickly over distance!)*, `grav=1f, impulse=2.8f` *(x8 pellets = `22.4 N·s` total!)*, `propDmg=18f` *(x8 = `144` structural dmg — shreds wooden crates in 1 close blast!)*, `woodPen=0.07f, metalPen=0f, plasterPen=0.11f, glassPen=0.30f, ricochetDeg=22f, decalR=0.028f, clusterMaxRange=4.5f, clusterBlastR=0.19f, heatGlow=0.20f, isShotgun=true, debris=2`
  5. **`wpn_ar556_carbine`:** `vel=860f, drag=0.0010f, grav=1f, impulse=7.2f, propDmg=36f, woodPen=0.22f, metalPen=0.018f, plasterPen=0.28f, glassPen=0.45f, ricochetDeg=12f, decalR=0.046f, heatGlow=0.70f, debris=3`
  6. **`wpn_mk14_scout`:** `vel=840f, drag=0.0009f, grav=1f, impulse=14.5f, propDmg=78f, woodPen=0.36f, metalPen=0.030f, plasterPen=0.42f, glassPen=0.55f, ricochetDeg=10f, decalR=0.078f, heatGlow=0.85f, debris=5`
  7. **`wpn_arc_disruptor`:** `vel=620f, drag=0.0004f, grav=0.05f, impulse=9.0f, propDmg=95f, woodPen=0.15f, metalPen=0.025f, plasterPen=0.22f, glassPen=0.50f, ricochetDeg=8f, decalR=0.090f, heatGlow=1.80f, isEnergy=true, debris=3`
- **Overclock & AmmoMod Modifiers (Zero Allocations!):**
  - `OverclockTier >= Tier1`: scales `KineticImpulse` by `+20%` per tier, scales penetration depth by `+25%` per tier, boosts `HeatGlowDurationSec` by `+0.35s`!
  - `AmmoModType.IncendiaryBurn`: ensures `HeatGlowDurationSec >= 1.25f` on all surfaces!
  - `AmmoModType.ArcChain`: ensures `HeatGlowDurationSec >= 0.90f` (cyan arc ember glow!).

---

### 3.2 `BallisticMaterialPhysicsDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/BallisticMaterialPhysicsDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

```csharp
public enum BallisticSurfaceKind : byte
{
    Concrete = 0,
    Asphalt = 1,
    Metal = 2,
    Wood = 3,
    Glass = 4,
    Plaster = 5,
    Dirt = 6
}

public enum BallisticImpactOutcome : byte
{
    Embed = 0,
    Ricochet = 1,
    Penetrate = 2
}
```

Implement deterministic, zero-GC pure math methods:
1. `public static BallisticSurfaceKind FromAudioSurfaceTag(CoopSurfaceAudioTag audioTag)`:
   - Maps `Asphalt -> Asphalt`, `Concrete/Default -> Concrete`, `Wood -> Wood`, `Metal -> Metal`, `Dirt/Grass/Gravel -> Dirt`.
2. `public static float ComputeGrazingAngleDegrees(float incomingDotNormal)`:
   - Given `dot = Dot(normalizedIncomingDir, normalizedSurfaceNormal)` (negative when hitting front face):
   - `float cosIncidence = Clamp01(MathF.Abs(incomingDotNormal));`
   - `float grazingDeg = (float)(Math.Asin(cosIncidence) * (180.0 / Math.PI));` *(0° = parallel skim, 90° = dead perpendicular hit!)*
3. `public static bool ShouldRicochet(in WeaponCaliberPhysicsSpec caliber, BallisticSurfaceKind surface, float grazingAngleDeg, float speedRetention01, uint seed)`:
   - Never ricochets off `Glass`, `Wood`, `Plaster`, or `Dirt` (or if `speedRetention01 < 0.45f`).
   - On `Metal`: ricochets reliably when `grazingAngleDeg <= caliber.MaxRicochetGrazingAngleDeg * 1.15f`!
   - On `Concrete` / `Asphalt`: ricochets when `grazingAngleDeg <= caliber.MaxRicochetGrazingAngleDeg * 0.72f` (shallow wall skims!).
   - Uses deterministic bit-mix on `seed` near the boundary band `[0.75 * maxAngle .. maxAngle]` so grazing angles feel organic yet 100% deterministic across all 4 Co-op clients!
4. `public static float ResolveMaxPenetrationDepthMeters(in WeaponCaliberPhysicsSpec caliber, BallisticSurfaceKind surface, float energyRatio01)`:
   - `Glass`: `caliber.MaxGlassPenetrationMeters * energyRatio01`
   - `Plaster`: `caliber.MaxPlasterPenetrationMeters * energyRatio01`
   - `Wood`: `caliber.MaxWoodPenetrationMeters * energyRatio01`
   - `Metal`: `caliber.MaxMetalPenetrationMeters * energyRatio01`
   - `Concrete` / `Asphalt` / `Dirt`: `0f` (solid bunker walls stop bullets cleanly—only chipping/spalling!).
5. `public static float ComputePostPenetrationEnergyRatio(float incomingEnergy01, float measuredThicknessM, float maxPenetrationM, BallisticSurfaceKind surface)`:
   - `Glass`: retains `0.90f` of incoming energy (shatters cleanly without stopping bullets!).
   - Others: `Clamp01(incomingEnergy01 * (1f - 0.72f * Clamp01(measuredThicknessM / maxPenetrationM)))`.
6. `public static float ComputeObliqueGougeElongation(float grazingAngleDeg, bool isRicochet)`:
   - Perpendicular (`90°`) -> `1.0f`; grazing ricochet (`< 20°`) -> stretches decal length up to **`2.55f`** along the bullet's surface-projected travel vector, creating authentic elongated metal/concrete gouge trenches!

---

### 3.3 `BallisticEnvironmentHit.cs` & `CoopBallisticSurfaceTag.cs`
1. Create `Assets/LastSignal/Scripts/CoopZombies/Runtime/BallisticEnvironmentHit.cs`:
   - `public readonly struct BallisticEnvironmentHit` containing:
     - `int PelletIndex`, `uint ShotId`, `WeaponId WeaponId`, `OverclockTier OverclockTier`, `AmmoModType AmmoMod`
     - `Vector3 Point`, `Vector3 Normal`, `Vector3 IncomingDirection`, `float DistanceMeters`, `float GrazingAngleDeg`
     - `BallisticSurfaceKind SurfaceKind`, `bool WasPenetratedThroughZombie`
     - `Collider HitCollider`, `Rigidbody AttachedRigidbody`
2. Create `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticSurfaceTag.cs`:
   - Optional `[DisallowMultipleComponent]` MonoBehaviour override allowing any prop/window/wall to declare `BallisticSurfaceKind Surface = BallisticSurfaceKind.Glass` (or `Plaster`, `Metal`, `Wood`, etc.).
   - Static zero-GC resolver `CoopBallisticSurfaceTag.Resolve(Collider col)`:
     1. Check `col.TryGetComponent<CoopBallisticSurfaceTag>(out var direct)` -> return `direct.Surface`.
     2. Check `col.GetComponentInParent<CoopBallisticSurfaceTag>()` -> if found return `Surface`.
     3. Fallback to `BallisticMaterialPhysicsDomain.FromAudioSurfaceTag(CoopAudioSurfaceTag.Resolve(col))`!
     4. If `col is TerrainCollider` -> `BallisticSurfaceKind.Dirt`.

---

### 3.4 `CoopBallisticsResolver.cs` — Multi-Pellet Environment Hit Capture (`0 B/frame` GC)
Update `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs`:
1. Add pre-allocated field: `private readonly BallisticEnvironmentHit[] _environmentHits = new BallisticEnvironmentHit[16];`
2. Expose:
   - `public int LastEnvironmentHitCount { get; private set; }`
   - `public BallisticEnvironmentHit GetEnvironmentHit(int index)` (bounds-safe, returns `default` if out of range).
3. At start of `ResolveShot(...)`: reset `LastEnvironmentHitCount = 0;`.
4. Inside `ResolveSinglePellet(...)` when solid non-damageable geometry is hit (the `LastShotHitEnvironment = true; break;` branch!):
   - Compute `float dot = Vector3.Dot(pelletDir, hit.normal);`
   - Compute `float grazingDeg = BallisticMaterialPhysicsDomain.ComputeGrazingAngleDegrees(dot);`
   - Resolve `BallisticSurfaceKind surface = CoopBallisticSurfaceTag.Resolve(hit.collider);`
   - Record into `_environmentHits[LastEnvironmentHitCount++]` (guarded `< _environmentHits.Length`) with `pelletIndex`, `shotId`, `spec.WeaponId`, `overclockTier`, `ammoMod`, `hit.point`, `hit.normal`, `pelletDir`, `hit.distance`, `grazingDeg`, `surface`, `recordedEntityCount > 0`, `hit.collider`, `hit.collider.attachedRigidbody`!
   - Keep `LastShotEndPoint`, `LastShotEndNormal`, and `LastShotHitEnvironment = true` updated exactly as before so ZERO existing callers break!
   - **ZERO ALLOCATIONS VERIFICATION:** `TryGetComponent` + `GetComponentInParent` on Unity `6000.5` return references without allocating managed heap memory—verify strictly with `GC.GetAllocatedBytesForCurrentThread()` in PlayMode tests!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`F1_S01_BallisticsCaliberAndMaterial_DomainTests.cs`)
1. `CaliberCatalog_CoversAllSevenWeapons_WithDistinctImpulseAndPenetrationHierarchy`: Verifies all 7 `WeaponId`s resolve distinct specs (`MK14.KineticImpulse > AR556 > M9`, `M870.IsShotgunBuckshot == true && ShotgunClusterMaxRangeMeters == 4.5f`, `ArcDisruptor.IsEnergyScorch == true && HeatGlowDurationSec >= 1.5f`, `OverclockTier2` boosts impulse & penetration).
2. `MaterialPhysics_EnforcesRicochetAngles_PenetrationDepths_AndObliqueGougeStretch`: Verifies metal ricochets at `12°` grazing angle, perpendicular `85°` never ricochets, glass retains `90%` energy on penetration, concrete has `0f` penetration depth, and ricochet gouge stretches `> 2.0x`.
3. `BalanceCatalogChecksum_RemainsCompletelyUnchanged`: Confirms `BalanceCatalog.CreateDefaultV2().ComputeChecksum()` is 100% untouched.

### 4.2 PlayMode Tests (`F1_S01_MultiPelletEnvCapture_PlayModeTests.cs`)
1. `ShotgunM870Pump_CapturesAll8PelletEnvironmentHitsWithSurfaceTagsAndColliderRefs`: Spawns a concrete wall + wood crate in front of `WeaponRuntimeAdapter` equipped with `wpn_m870_pump`, fires 1 shot -> asserts `Ballistics.LastEnvironmentHitCount == 8`, every hit has non-null `HitCollider`, valid `SurfaceKind`, distinct spread `Point`s, and deterministic repeatability for identical `shotId`!
2. `MultiPelletEnvCapture_60FullAutoAndShotgunShots_AllocatesZeroBytes`: Measures `GC.GetAllocatedBytesForCurrentThread()` across 60 shots against tagged concrete/metal/wood cubes -> asserts **`0L` bytes allocated**!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 6 read-only context files + target write files.
2. Create `WeaponImpactCaliberDomain.cs`, `BallisticMaterialPhysicsDomain.cs`, `BallisticEnvironmentHit.cs`, `CoopBallisticSurfaceTag.cs`, update `CoopBallisticsResolver.cs`, and create both test files.
3. Refresh via Unity MCP -> verify **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and confirm 100% pass rate on:
   - `F1_S01_BallisticsCaliberAndMaterial_DomainTests`
   - `F1_S01_MultiPelletEnvCapture_PlayModeTests`
   - `BallisticsAndSpreadDomainTests`
   - `CoopBallisticsPlayModeTests`
5. Deliver concise **Sprint F1-S01 Completion Report** and STOP cleanly before Sprint F1-S02.
