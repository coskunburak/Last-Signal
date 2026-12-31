# MASTER SPRINT PROMPT — F2-S04: 96-Slot Bullet Impact Decal Pool, M870 Shredded Shotgun Clustering, Edge Overhang Guard & Cooling Glow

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
You are a **Principal Unity Rendering & Combat VFX Systems Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+ DBuffer Decals, 4-player Co-op FPS).

In **F2-S03**, we created `LastSignal/VFX/Ballistics/BulletImpactDBuffer` and the 5 recessed-normal 512×512 surface atlases (including the shredded **M870 Pump** close-range blast crater, ricochet gouge trench, and Arc scorch crater).

Your mission in **Sprint F2-S04** is to build **`CoopBulletImpactDecalPool.cs`**—a single authoritative, strictly **`0 B/frame` GC**, quality-scaled URP `DecalProjector` pool implementing `IBallisticSurfaceImpactListener` (plugged directly into `CoopBallisticProjectilePool`!) with five production-grade visual features:

1. **Caliber & Surface-Specific Decal Sizing + 2x2 Atlas Tile Selection:**
   - Every weapon (`M9`, `Compact-45`, `.357`, `M870`, `AR-556`, `MK14`, `Arc-Disruptor`) selects the exact tile and physical diameter matching its caliber & surface (`0.06m` 9mm pit vs `0.16m` MK14 star-crater vs `0.18m` Arc charred scorch!).
   - **`PenetrationExit`** holes automatically scale `1.35x` wider than **`PenetrationEntry`** holes (realistic wood/plaster exit blowout!).
   - **`RicochetGouge`** impacts select the elongated gouge trench tile (Special Tile 2), orient projector local `+Y` along the surface-projected velocity vector, and stretch length up to `2.55x` (`ComputeObliqueGougeElongation`)!
2. **M870 Pump Distance-Driven Shredded ("Saçaklı") Blast Clustering:**
   - **`ShotgunClusterCenter` (`< 4.5m` close blast):** Stamps **1 large torn shredded blast crater (`0.34m–0.44m`, Special Tile 0/1)** with random roll + subtle heat glow, avoiding ugly 8-decal black overdraw stacking while making close-range shotgun blasts visually chew chunks out of walls and wooden crates!
   - **`ShotgunClusterSatellite`:** Places smaller staggered peripheral buckshot pockmarks (`0.045m–0.065m`) ONLY for outer pellets `>= 0.14m` from the cluster center, giving an authentic shredded scatter halo!
   - **Long-range `M870` (`>= 4.5m`):** Every spread pellet lands independently as a distinct `StandardEmbed` crater across the wall!
3. **4-Corner Edge Overhang Guard (Inspired by `BallisticFeedbackPool.Supported`, Upgraded for 0-GC):**
   - Before projecting a crater onto a narrow concrete pillar, crate edge, or barricade plank, probes 4 perimeter corners of the decal rectangle (`Physics.RaycastNonAlloc` onto the SAME `hitCollider`)!
   - If corners hang off into empty air, automatically **clamps/shrinks the decal radius** (or skips placement if `< 0.03m` support remains) — guaranteeing **ZERO ugly bullet craters floating off the edges of pillars or thin wooden slats**!
4. **Cumulative Localized Spalling (Stacked Hit Upgrade):**
   - When 3 or more hits strike within `0.14m` of an existing static concrete/plaster decal on the same surface normal (`dot > 0.90f`), instead of wasting 3 more decal slots on the exact same pixel, **upgrades** the existing decal to the heavy spall tile (Concrete Tile 3) and widens it slightly (`+28%`, capped `0.26m`) — saving decal budget during full-auto SMG/AR wall sprays while making sustained fire visibly chew away concrete!
5. **Pre-Warmed 16-Slot Cooling Emissive Ring + Dynamic Prop Attachment + Quality Tiers:**
   - Dedicated **16-slot Cooling Hot-Glow Sub-Pool** (each slot has its own pre-warmed `Material` instance destroyed cleanly in `OnDestroy()`, animating `_HeatGlowIntensity` from `1.0 -> 0.0` over `HeatGlowDurationSec` with `0 B/frame` GC — cyan glow for `Arc-Disruptor` / `AmmoModType.ArcChain`, molten orange-amber glow for `IncendiaryBurn` / high-velocity steel hits!).
   - Standard **80-slot Batched Static/Prop Decal Ring** sharing the 5 template DBuffer materials (`Concrete`, `Metal`, `Wood`, `Special`, `Glass`).
   - **Moving `Rigidbody` Prop Attachment (Ready for Sprint F3-S06!):** If `impact.AttachedRigidbody != null`, stores `LocalPos` and `LocalRot` relative to `impact.HitCollider.transform` and updates world transform cleanly while moving (zero `Transform.SetParent` hierarchy churn on pooled props, zero errors if prop is deactivated/destroyed!).
   - **Quality Tier Scaling (`LightingQualityPreset`):** `High = 96` total (`80 + 16`), `Medium = 48` (`40 + 8`), `Low = 24` (`20 + 4`, cooling glow disabled).

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 6 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticProjectilePool.cs` *(created in F1-S02)*
3. `Assets/LastSignal/Shaders/VFX/Ballistics/LS_BulletImpact_DBuffer.shader` *(created in F2-S03)*
4. `Assets/LastSignal/Scripts/Runtime/Combat/BallisticFeedbackPool.cs` *(inspect `Supported()` pattern only)*
5. `Assets/LastSignal/Scripts/CoopZombies/Domain/ArenaLightingDomain.cs`
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopBallisticsPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BulletImpactDecalDomain.cs` *(CREATE — pure C# decal sizing, tile selection, cooling glow curve, quality budgets & cumulative spall logic)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBulletImpactDecalPool.cs` *(CREATE — 96-slot pre-warmed DBuffer decal pool implementing `IBallisticSurfaceImpactListener`)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopLightingController.cs` *(MODIFY — 1-line quality sync forwarding `ApplyQualityPreset` to `CoopBulletImpactDecalPool.Instance?.ApplyQualityPreset(preset)`)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombies/F2_S04_BulletDecalLogic_DomainTests.cs` *(CREATE)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/F2_S04_BulletImpactDecalPool_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT implement flying debris chunks or surface audio yet (Sprint **F3-S05**).
- Do NOT apply `Rigidbody.AddForceAtPosition` yet (Sprint **F3-S06**).
- **NEVER** call `proj.SetPropertyBlock(...)` (not supported on `DecalProjector`!) or `new Material(...)` during gameplay ticks.
- **NEVER** call `Transform.SetParent` onto external prop transforms that may get disabled/destroyed (track `Transform FollowTarget` + `Vector3 LocalPos` + `Quaternion LocalRot` instead—100% safe against `SetParent` Unity errors when props shatter or pool-recycle!).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `BulletImpactDecalDomain.cs` (Pure C# — Zero UnityEngine Dependencies)
Create `Assets/LastSignal/Scripts/CoopZombies/Domain/BulletImpactDecalDomain.cs` in namespace `LastSignal.CoopZombies.Domain`:

1. **Quality Budget Struct `BulletDecalBudgetSpec`:**
   - `High`: `MaxStandardDecals = 80`, `MaxCoolingGlowDecals = 16` (**96 total**), `HoldDurationSec = 40f`, `FadeDurationSec = 10f`, `CoolingGlowEnabled = true`.
   - `Medium`: `MaxStandardDecals = 40`, `MaxCoolingGlowDecals = 8` (**48 total**), `HoldDurationSec = 25f`, `FadeDurationSec = 8f`, `CoolingGlowEnabled = true`.
   - `Low`: `MaxStandardDecals = 24`, `MaxCoolingGlowDecals = 0` (**24 total**), `HoldDurationSec = 12f`, `FadeDurationSec = 4f`, `CoolingGlowEnabled = false`.
2. **Caliber-to-Tile & Size Resolver (`ResolveDecalPlan`):**
   - Inputs: `in WeaponCaliberPhysicsSpec caliber, BallisticSurfaceKind surface, BallisticImpactRole role, float grazingAngleDeg, uint seed`.
   - Outputs `BulletDecalPlan(AtlasCategory, TileIndex0to3, WidthMeters, LengthMeters, UseCoolingSlot, HeatGlowDurationSec, IsCyanArcGlow)`:
     - `ShotgunClusterCenter`: `Atlas = SpecialBlast`, `Tile = seed & 1` (Tiles 0 or 1), `Width = Length = caliber.ShotgunClusterBlastRadiusMeters * 2f` (`~0.38m` torn cluster!).
     - `ShotgunClusterSatellite`: `Atlas = surface`, small pockmark `0.055m`.
     - `RicochetGouge`: `Atlas = SpecialBlast`, `Tile = 2` (gouge trench), `Width = max(0.05f, caliber.BaseDecalRadiusMeters * 1.4f)`, `Length = Width * ComputeObliqueGougeElongation(grazingAngleDeg, isRicochet: true)`.
     - `caliber.IsEnergyScorch` (`wpn_arc_disruptor`): `Atlas = SpecialBlast`, `Tile = 3` (Arc scorch), `Width = Length = 0.20m`, `UseCoolingSlot = true`, `IsCyanArcGlow = true`.
     - `PenetrationExit`: `1.35x` wider than standard entry (`BaseDecalRadiusMeters * 2f * 1.35f`).
     - `Concrete`: picks tile `0` (light pistol), `1` (AR/SMG), `2` (357/MK14 heavy star-crack); cumulative spall upgrades to tile `3`!
     - `Metal` with `caliber.HeatGlowDurationSec > 0.1f` or `AmmoModType.IncendiaryBurn` / `ArcChain`: sets `UseCoolingSlot = true`!
3. **Cooling Emissive Curve (`EvaluateHeatGlow01(float ageSec, float glowDurationSec)`):**
   - Rapid exponential cooling: `pow(saturate(1 - ageSec / glowDurationSec), 2.1f)` — bright incandescent flash at `t = 0`, fading smoothly into dark glowing ember before vanishing cleanly!

---

### 3.2 `CoopBulletImpactDecalPool.cs` — Pre-Warmed 96-Slot Pool + 4-Corner Edge Guard
Create `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBulletImpactDecalPool.cs`:
1. Implements `IBallisticSurfaceImpactListener`. Automatically registers with `CoopBallisticProjectilePool.Instance` in `OnEnable()` and unregisters in `OnDisable()` (also exposes `OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)` publicly for direct tests!).
2. **Pre-Warmed Slots (`EnsurePrewarmed()`):**
   - `StandardPoolCapacity = 80` (`DecalProjector` slots swapping shared template material `Concrete/Metal/Wood/Special/Glass` with `0` allocations!).
   - `CoolingGlowPoolCapacity = 16` (`DecalProjector` slots each owning 1 pre-warmed `Material` instance for independent `_HeatGlowIntensity` & `_HeatGlowColor` cooling with `0 B/frame` GC!).
3. **Zero-GC 4-Corner Edge Overhang Guard (`TryFitWithinSurfaceSupport`):**
   - Given `hitCollider`, `hitPoint`, `hitNormal`, `decalRotation`, `ref float width`, `ref float length`:
   - If `width <= 0.08f && length <= 0.08f` (tiny 9mm pinhole), fast-accept without 4 corner casts!
   - For larger craters (`> 0.08m` — shotgun blast, MK14 star-crack, ricochet gouge):
     - Probe 4 corners at `hitPoint + hitNormal * 0.06f + decalRotation * cornerOffset` shooting `-hitNormal` distance `0.14f` via `Physics.RaycastNonAlloc` checking `ReferenceEquals(hit.collider, hitCollider)`!
     - If all 4 corners hit -> keep full size!
     - If 2–3 corners hit -> shrink size by `0.62x` and re-verify (fits neatly onto narrow Synty pillars and crates!).
     - If `< 2` corners hit -> skip placement (`return false`, zero floating overhang decals!).
4. **Cumulative Spalling Check (`TryUpgradeNearbyStaticSpall`):**
   - Before consuming a new slot for `StandardEmbed` on `Concrete` / `Asphalt` / `Plaster` (static collider, `AttachedRigidbody == null`):
     - Scans active static decals on the same surface: if an existing decal is within `0.14m` (`sqrMagnitude < 0.0196f`) and `Vector3.Dot(existingNormal, hitNormal) > 0.90f`:
       - Increments `slot.StackedHitCount`; at `>= 3`, switches tile to Concrete Tile `3` (heavy spall), expands diameter by `+28%` (capped `0.26m`), resets `AgeSec = 0f` (refreshes lifetime!), increments `TotalCumulativeSpallUpgrades`, and returns without consuming a new slot!
5. **Local-Space Tracking for Moving `Rigidbody` Props:**
   - When `impact.AttachedRigidbody != null && impact.HitCollider != null`:
     - Stores `slot.FollowTransform = impact.HitCollider.transform`, `slot.FollowLocalPos = tr.InverseTransformPoint(decalPos)`, `slot.FollowLocalRot = Quaternion.Inverse(tr.rotation) * decalRot`, `slot.HasFollowTarget = true`.
     - In `StepPools(dt)`: if `slot.HasFollowTarget`, checks `if (slot.FollowTransform == null || !slot.FollowTransform.gameObject.activeInHierarchy)` -> immediately deactivates slot cleanly! Otherwise updates `slot.Tr.SetPositionAndRotation(tr.TransformPoint(localPos), tr.rotation * localRot)`!

---

## 4. REQUIRED AUTOMATED TESTS

### 4.1 EditMode Tests (`F2_S04_BulletDecalLogic_DomainTests.cs`)
1. `ResolveDecalPlan_DifferentiatesAllSevenWeapons_ShotgunCluster_Ricochet_AndArcScorch`
2. `EvaluateHeatGlow01_DecaysMonotonicallyToZero_AndGuardsNaN`
3. `QualityBudget_ScalesMonotonicallyAcrossLowMediumHigh`

### 4.2 PlayMode Tests (`F2_S04_BulletImpactDecalPool_PlayModeTests.cs`)
1. `ShotgunCloseCluster_SpawnsShreddedBlastDecal_AndSatellites_WithinBudget`: Fires `ShotgunClusterCenter` + satellites -> verifies Special Blast material + `~0.38m` diameter!
2. `EdgeOverhangGuard_ShrinksOrRejectsLargeCraterOnThinPillarEdge`: Fires a `0.40m` crater near the sharp corner of a `0.20m` wide pillar -> verifies decal either shrinks to fit pillar width or rejects cleanly with zero edge overhang!
3. `CumulativeSpalling_ThreeStackedConcreteHits_UpgradesExistingDecalInsteadOfAllocatingNewSlots`: Fires 4 hits onto the exact same concrete spot -> asserts `ActiveStandardDecalCount == 1` and `TotalCumulativeSpallUpgrades >= 1`!
4. `CoolingGlowSubPool_AnimatesArcAndMetalEmberToZero_AndPropTrackingFollowsMovingBox`: Verifies `_HeatGlowIntensity` drops from `> 0.8f` to `0f` cleanly; rotates & moves a `Rigidbody` box and verifies attached bullet decal moves with it and cleanly deactivates if box is disabled!
5. `Full96SlotBulletDecalPool_SteppingAndSpawning_AllocatesZeroBytesPerFrame`: Warms up, fires 30 mixed impacts + steps 60 frames -> asserts **`0L` GC bytes**!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 6 read-only files + target write files.
2. Implement `BulletImpactDecalDomain.cs`, `CoopBulletImpactDecalPool.cs`, update `CoopLightingController.cs`, and create both test suites.
3. Refresh via Unity MCP -> confirm **0 C# compiler errors, 0 warnings**.
4. Run via Unity MCP Test Runner and confirm 100% pass rate on `F2_S04` (EditMode & PlayMode), `F2_S03`, `F1_S02`, `F1_S01`, `CoopBallisticsPlayModeTests`, `UrpLightingParityAuditTests`.
5. Deliver concise **Sprint F2-S04 & Phase 2 Completion Report** and STOP cleanly before Phase 3.
