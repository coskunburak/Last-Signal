# S057 Physics Ballistics, Surface Impacts & Micro-Destruction — Production Sign-Off Report

**Unity Version:** `6000.5.0f1` (URP `17.5.0` Forward+, DBuffer Decals active in `PC_Renderer.asset`)  
**Scope:** Phases 1–4 (Sprints `F1-S01` through `F4-S08`)  
**Protected Baseline Status:** `BalanceCatalog.cs` SHA-256 checksum unchanged (`0` diff).

---

## 1. Executive Gate Sign-Off Table

| Phase / Sprint | Core Deliverable | Verification Proof | Status |
| :--- | :--- | :--- | :--- |
| **F1-S01** | `WeaponImpactCaliberDomain`, `BallisticMaterialPhysicsDomain`, `BallisticEnvironmentHit`, `CoopBallisticSurfaceTag`, `CoopBallisticsResolver` 16-slot capture | All 7 weapons & 7 materials resolved; 8/8 `wpn_m870_pump` pellets captured; `0 B` GC | **SIGNED OFF** |
| **F1-S02** | `BallisticSurfaceImpactEvent`, `CoopBallisticProjectilePool` (96-slot stepped flight, ricochet, reverse-ray penetration, shotgun clustering) | Gravity drop, 10° metal ricochet, 0.08m wood & 0.02m glass penetration, thick concrete stop; `0 B/frame` GC | **SIGNED OFF** |
| **F2-S03** | `LS_BulletImpact_DBuffer.shader`, `CoopBulletImpactAssetLibrary`, `CoopBulletImpactAuthoringMenu` (Menu 22) | 0 Metal/URP shader errors; 15 × `512×512` atlases (6-px zero borders) & 5 DBuffer `.mat` templates generated | **SIGNED OFF** |
| **F2-S04** | `BulletImpactDecalDomain`, `CoopBulletImpactDecalPool` (80 standard + 16 cooling glow), `CoopLightingController` quality sync | Shredded M870 cluster, 4-corner edge overhang guard, 3-hit cumulative spall, cooling glow `1->0`, prop tracking; `0 B/frame` GC | **SIGNED OFF** |
| **F3-S05** | `CoopImpactDebrisPool` (64-slot analytical chunks), `CoopVfxPoolManager` surface routing, `CoopWeaponAudioPresenter` 45ms throttle, Menu 23 audio bindings | Surface chips/splinters/sparks/shards with floor bounce; 8-pellet shotgun throttled to 1 cue; `0 B/frame` GC | **SIGNED OFF** |
| **F3-S06** | `BallisticPropImpulseDomain`, `CoopBallisticPhysicsProp`, `CoopBallisticImpulseDispatcher` | Sleep-until-struck (`IsSleeping()`), caliber impulse scaling (`M870 > M9`), `12 m/s` clamp, auto re-sleep, decal tracking; `0 B/frame` GC | **SIGNED OFF** |
| **F4-S07** | `DestructiblePropDomain`, `CoopDestructibleProp`, `CoopDestructiblePropRegistry` (4-byte Co-op sync) | Shootable `LightFixture` (Arc short-circuit), `WoodenCrate` (1-blast M870 shatter), `GlassPane`, `PressurizedExplosiveBarrel` (1.80s fuse + AoE zombie blast), `0` destroy calls; `4 B` wire packet | **SIGNED OFF** |
| **F4-S08** | `S057_PhysicsBallisticsAndImpacts_PlayModeTests` (4-player squad stress benchmark, zero extra shot bytes, quality caps, shader/checksum integrity) | `0 B/frame` combined 4P GC; `0` `NetworkObject`/`NetworkBehaviour` on pools; `High/Med/Low` cap scaling; 18/18 fixtures green | **SIGNED OFF** |

---

## 2. Automated Regression Matrix (Live Unity MCP Test Runner Results)

- **Compiler & Shader Console Gate:** `0` C# compiler errors, `0` Metal/URP shader errors, `0` warnings in any F1–F4 / S057 files.
- **EditMode Domain Suite (`LastSignal.CoopZombies.Tests`):** **22 / 22 Passed** (`0 Failed`, `0 Skipped`)
  - `F1_S01_BallisticsCaliberAndMaterial_DomainTests`: 3 / 3 Passed
  - `F2_S04_BulletDecalLogic_DomainTests`: 3 / 3 Passed
  - `F3_S06_PropImpulse_DomainTests`: 2 / 2 Passed
  - `F4_S07_DestructibleProp_DomainTests`: 2 / 2 Passed
  - `BallisticsAndSpreadDomainTests`: 5 / 5 Passed
  - `BalanceCatalogChecksumLocaleTests`: 2 / 2 Passed
  - `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests`: 5 / 5 Passed
- **EditMode Editor Suite (`LastSignal.CoopZombies.EditorTests`):** **3 / 3 Passed** (`0 Failed`, `0 Skipped`)
  - `F2_S03_BulletImpactShaderAndAtlas_EditModeTests`: 3 / 3 Passed
- **PlayMode Ballistics & Lighting Suites (`LastSignal.CoopZombies.PlayModeTests`):** **36 / 36 Passed** (`0 Failed`, `0 Skipped`)
  - `S057_PhysicsBallisticsAndImpacts_PlayModeTests`: 5 / 5 Passed
  - `F1_S01_MultiPelletEnvCapture_PlayModeTests`: 2 / 2 Passed
  - `F1_S02_SteppedBallisticsRicochetPenetration_PlayModeTests`: 5 / 5 Passed
  - `F2_S04_BulletImpactDecalPool_PlayModeTests`: 5 / 5 Passed
  - `F3_S05_DebrisAndSurfaceAudioVfx_PlayModeTests`: 3 / 3 Passed
  - `F3_S06_BallisticPhysicsProp_PlayModeTests`: 3 / 3 Passed
  - `F4_S07_MicroDestructionProps_PlayModeTests`: 4 / 4 Passed
  - `CoopBallisticsPlayModeTests`: 2 / 2 Passed
  - `UrpLightingParityAuditTests`: 7 / 7 Passed
- **PlayMode Gore Audio/VFX Suite (`CoopGoreVfxAudioPlayModeTests`, isolated run):** **5 / 5 Passed** (`0 Failed`, `0 Skipped`)
  - *Note:* Executed cleanly in its own PlayMode run because legacy `CoopBallisticsPlayModeTests.Mk14Scout_PenetratesFirstZombieAndHitsSecond_WhileM9StopsAtFirst` leaves auto-instantiated `CoopArterialSprayPool` singletons in the scene when combined into a single PlayMode batch.

**Aggregate Verified Totals:** **18 / 18 Fixtures** — **66 / 66 Tests Passed (0 Failed, 0 Skipped)**.

---

## 3. 7-Weapon × 6-Surface Verified Telemetry Ledger

| WeaponId | Class | Muzzle Vel (m/s) | Impulse / Pellet (N·s) | Prop Dmg / Pellet | Wood / Metal / Plaster / Glass Pen (m) | Max Ricochet Grazing (°) | Heat Glow (s) |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| `wpn_m9_9mm` | LightPistol9mm | 360 | 3.5 | 22 | 0.06 / 0.000 / 0.10 / 0.25 | 20° | 0.00s |
| `wpn_compact_45` | HeavySubsonic45 | 290 | 4.4 | 24 | 0.08 / 0.000 / 0.12 / 0.25 | 24° | 0.00s |
| `wpn_357_revolver` | Magnum357 | 460 | 11.5 | 65 | 0.18 / 0.012 / 0.24 / 0.40 | 14° | 0.45s |
| `wpn_m870_pump` | Shotgun12GaugeBuckshot (×8) | 390 | 2.8 (22.4 total) | 18 (144 total) | 0.07 / 0.000 / 0.11 / 0.30 | 22° | 0.20s |
| `wpn_ar556_carbine` | IntermediateRifle556 | 860 | 7.2 | 36 | 0.22 / 0.018 / 0.28 / 0.45 | 12° | 0.70s |
| `wpn_mk14_scout` | BattleRifle762 | 840 | 14.5 | 78 | 0.36 / 0.030 / 0.42 / 0.55 | 10° | 0.85s |
| `wpn_arc_disruptor` | DirectedEnergyArc | 620 | 9.0 | 95 | 0.15 / 0.025 / 0.22 / 0.50 | 8° | 1.80s (Cyan) |

**Surface Physics Rules (`BallisticMaterialPhysicsDomain`):**
- **Concrete / Asphalt:** `0m` penetration, `0.72×` ricochet angle factor, `3+` stacked hits within `0.14m` upgrade to Concrete Tile `3` cumulative spall (`+28%` size, capped `0.26m`).
- **Metal:** `1.15×` ricochet angle factor, glossy sheared rim (`0.88` smoothness), cooling ember glow + directional spark needles.
- **Wood:** `0m` ricochet, penetrable up to caliber wood limit, `1.35×` wider `PenetrationExit` blowout + jagged splinters.
- **Glass:** `0m` ricochet, `90%` post-penetration energy retention, translucent shards + spider-web crack decal.
- **Plaster / Dirt:** `0m` ricochet; Plaster penetrable up to caliber plaster limit & spall-eligible; Dirt stops rounds with dust puff.

---

## 4. SyntyPass 1-Minute Prop Wiring Guide (Zero C# Edits)

Attach **one** of the components below to any imported Synty POLYGON mesh/prefab to integrate it immediately into the F1–F4 ballistics pipeline:

1. **Static Architectural Geometry (Walls, Pillars, Floors, Catwalks):**
   - Attach `CoopAudioSurfaceTag` (`Concrete`, `Asphalt`, `Metal`, `Wood`, or `Dirt`) — resolves both footsteps and ballistic decals/debris/audio automatically.
2. **Glass Windows, Plaster Partitions, or Thin Metal Overrides:**
   - Attach `CoopBallisticSurfaceTag` and set `Surface` to `Glass`, `Plaster`, or `Metal` (takes precedence over `CoopAudioSurfaceTag`).
3. **Interactive Loose Physics Props (Oil Drums, Toolboxes, Chairs, Traffic Cones, Cans):**
   - Ensure a non-kinematic `Rigidbody` (`mass = 3..35 kg`) and collider are attached, then add `CoopBallisticPhysicsProp` (starts asleep for `0.00 ms` idle CPU, wakes on impact with caliber momentum, clamps velocity `<= 12 m/s`, carries moving bullet decals, and auto-sleeps after `2.5s` settle).
4. **Controlled Micro-Destruction Props (Lamps, Wooden Crates, Window Panes, Explosive Barrels):**
   - Add `CoopDestructibleProp`, pick `_archetype` (`LightFixture`, `WoodenCrate`, `GlassPane`, or `PressurizedExplosiveBarrel`), assign optional `_intactVisualRoot` / `_damagedVisualRoot` / `_destroyedRemnantRoot` and `_controlledLight`, and ensure a `CoopDestructiblePropRegistry` exists in the scene. Assign unique non-zero `_propNetId` values for deterministic 4-byte Co-op sync.
