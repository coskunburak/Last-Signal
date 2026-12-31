# Last Signal — Hybrid Physics-Based Ballistics, Caliber/Surface Impact Decals, Debris & Micro-Destruction Master Architecture

**Repository:** `coskunburak/last-signal`  
**Engine & Render Pipeline:** Unity `6000.5.0f1` | URP `17.5.0` Forward+ (`m_RenderingMode: 2`) | `DecalRendererFeature` (**DBuffer** `technique: 2`, `surfaceData: 1` -> Albedo + Normal + Smoothness) | macOS Metal & Windows D3D11/Vulkan  
**Multiplayer Stack:** Unity Netcode for GameObjects (NGO 2.x) + Client-Side Prediction + Solo Loopback Parity + Deterministic `ShotId` PRNG (`DeterministicBallisticsPrng`)  
**Execution Environment:** Antigravity IDE + Live **Unity MCP Server**  
**Hard Performance & Regression Contracts:** `0 B/frame` steady-state GC across 60 full-auto shots (`CoopBallisticsPlayModeTests`) | `0` extra network bytes per shot (`FireCommandPacket` unchanged) | `BalanceCatalog` SHA-256 checksum 100% preserved (`BallisticsAndSpreadDomainTests`) | `S039` NavMesh & corridor topology 100% preserved.

---

## 1. Deep Repository Audit: Current Ballistics & Environment Impact Gaps

Direct line-by-line inspection of `CoopBallisticsResolver.cs`, `WeaponRuntimeAdapter.cs`, `BalanceCatalog.cs`, `CoopVfxPoolManager.cs`, `CoopWeaponAudioPresenter.cs`, `CoopAudioSurfaceTag.cs`, `CoopWeaponNetworkBridge.cs`, and `CoopBallisticsPlayModeTests.cs` revealed **six structural gaps** preventing weapon fire from feeling physically grounded:

| # | Current Limitation | Verified Codebase Root Cause | Responsible Files | Target Phase / Sprint |
|---|---|---|---|---|
| **1** | **7 of 8 shotgun pellets lose their environment impact positions** | `CoopBallisticsResolver.ResolveShot` iterates `p = 0..7` for `wpn_m870_pump`, but writes environment hits into a single scalar `LastShotEndPoint` / `LastShotEndNormal` / `LastShotHitEnvironment` — overwriting 7 out of 8 pellet hits! | `CoopBallisticsResolver.cs`<br>`WeaponRuntimeAdapter.cs` | **Phase 1** (`F1-S01`) |
| **2** | **No physical bullet ballistics (drag, drop, ricochet, material penetration)** | Pure instant hitscan: no muzzle velocity, no gravity drop, no low-angle metal/concrete ricochet (`Vector3.Reflect`), no thin-wood/glass/sheet-metal penetration with exit holes, and no `Collider` / `Rigidbody` / incidence angle metadata passed to VFX/Physics. | `CoopBallisticsResolver.cs`<br>`WeaponRuntimeAdapter.cs` | **Phase 1** (`F1-S01`, `F1-S02`) |
| **3** | **Identical generic spark burst on all surfaces; zero bullet hole decals** | `CoopVfxPoolManager.OnWeaponHitConfirmed` receives only `bool isEnvironment` (no `WeaponId`, no `CoopSurfaceAudioTag`, no impact velocity/angle, no `Collider`), firing identical `SpawnSparkBurst` on concrete, wood, metal, and glass with **zero bullet hole decals**. | `CoopVfxPoolManager.cs`<br>`CoopPlayerController.cs`<br>`ICoopWeaponDriver.cs` | **Phase 2** (`F2-S03`, `F2-S04`) |
| **4** | **No shotgun close-range shredded cluster ("saçaklı") blast vs long-range spread** | Even if 8 pellet decals were spawned naively at `< 4.5m`, stacking 8 circular decals on the same 20cm spot causes ugly black overdraw instead of a torn central blast crater + satellite pellets + flying splinters/concrete chips. | New `CoopBulletImpactDecalPool.cs`<br>New `LS_BulletImpact_DBuffer.shader` | **Phase 2** (`F2-S04`) |
| **5** | **No physical flying debris, no surface-specific impact audio, no `Rigidbody` knockback** | `Assets/LastSignal/Audio/CombatFeedback/` already contains `impactMetal_light_000..003.ogg`, `impactWood_light_000..003.ogg`, `impactMining_000..003.ogg` (concrete/stone), and `impactGeneric_light_000..003.ogg`—yet none are wired to environment bullet hits! And props with `Rigidbody` receive zero kinetic impulse (`AddForceAtPosition`). | `CoopWeaponAudioPresenter.cs`<br>`CoopVfxPoolManager.cs`<br>New `CoopImpactDebrisPool.cs`<br>New `CoopBallisticPhysicsProp.cs` | **Phase 3** (`F3-S05`, `F3-S06`) |
| **6** | **No controlled interactive micro-destruction (lamps, wooden crates, glass, barrels)** | Shooting emergency bulbs, crates, glass panes, or fuel barrels produces zero world reaction—missing a huge tactical horror-FPS pillar (especially shooting out lights in a dark bunker or detonating a fuel barrel into a zombie horde!). | New `DestructiblePropDomain.cs`<br>New `CoopDestructibleProp.cs`<br>`CoopWeaponNetworkBridge.cs` | **Phase 4** (`F4-S07`, `F4-S08`) |

---

## 2. Critical Engineering Invariants (MUST NEVER BREAK!)

1. **`BalanceCatalog` SHA-256 Checksum Lock (`BallisticsAndSpreadDomainTests`):**
   - `DefaultBallisticsSpecs_CoverAllSevenWeapons_AndChecksumIsLocaleInvariant` verifies `trCatalog.Ballistics.Count == 7` and locale-invariant SHA-256 checksum over `WeaponSpec` and `WeaponBallisticsSpec`.
   - **Rule:** NEVER alter existing `BalanceCatalog.cs` weapon specs or `WeaponBallisticsSpec` constructor fields! Store all new physical caliber/impact parameters in a pure C# companion domain table **`WeaponImpactCaliberDomain.cs`** keyed by the exact 7 `WeaponId` strings.
2. **Synchronous Same-Frame Zombie Damage Invariant (`CoopBallisticsPlayModeTests`):**
   - `Mk14Scout_PenetratesFirstZombieAndHitsSecond_WhileM9StopsAtFirst` calls `adapter.TryFire(...)` and IMMEDIATELY asserts `z1.CurrentHealth < z1HpBeforeM9` and `z2.CurrentHealth < z2HpBeforeMk14` on the **exact same frame**!
   - **Rule:** Keep `CoopBallisticsResolver.ResolveShot` resolving close/immediate zombie hits synchronously (including `SwarmGraceDistance = 0.45f` and zombie penetration), while driving **physical stepped projectile flight, long-range drop/drag, ricochet secondary rays, thin-cover penetration exits, visual tracers, delayed surface impact decals, debris bursts, and `Rigidbody` impulses** through our hybrid stepped ballistic layer (`CoopBallisticProjectilePool`)!
3. **`0 B/frame` Steady-State GC Allocation (`CoopBallisticsPlayModeTests.ContinuousFullAutoFiring_60Shots_AllocatesZeroBytes`):**
   - 60 consecutive `TryFire` calls against environment colliders MUST allocate **`0L` bytes** on the managed heap!
   - Every buffer (`EnvironmentImpact[16]`, `BallisticProjectileSlot[96]`, `RaycastHit[16]`, `DebrisSlot[64]`, `BulletDecalSlot[96]`) MUST be pre-allocated once in constructors / `EnsurePrewarmed()` with zero `List` growth, zero LINQ, zero boxing, zero `new` allocations during `TryFire` or `Tick`.
4. **Zero Extra Network Bytes Per Shot (`CoopWeaponNetworkBridge`):**
   - `FireCommandPacket` already carries `ShotId`, `Origin`, `Direction`, `WeaponIndex`, `OverclockTier`, and `Flags` to every Co-op peer (`RemoteShotObserved`).
   - All 8 shotgun pellets, concrete craters, ricochet sparks, wood splinters, and surface sounds are deterministically reproduced client-side from `ShotId` + `DeterministicBallisticsPrng` -> **`0` extra bytes per shot**.
   - Only gameplay-relevant `CoopDestructibleProp` stage transitions (intact -> damaged -> destroyed/ignited) broadcast a tiny 4-byte reliable event (`ushort PropNetId, byte Stage, byte Flags`).
5. **URP `DecalProjector` Slot Material Rule:**
   - Just like our blood pipeline, URP `DecalProjector` does NOT support `MaterialPropertyBlock`. Pre-warm lightweight per-slot cooling materials ONLY for the dedicated hot-glow / Arc-scorch slots (16 slots), while standard concrete/metal/wood/shotgun craters share 1 fast batched DBuffer material per surface atlas (using `uvScale` / `uvBias` 2×2 or 4×4 tile selection + `fadeFactor`).

---

## 3. Master 7-Weapon × 6-Surface Caliber Impact Matrix

| Weapon (`WeaponId`) | Caliber Class | Muzzle Vel (m/s) | Kinetic Impulse (N·s) | Material Pen Budget (m wood / metal) | Ricochet Max Grazing Angle | Concrete / Asphalt Crater | Metal Mark | Wood / Barricade Mark | Special Signature |
|---|---|---|---|---|---|---|---|---|---|
| `wpn_m9_9mm` | Light Pistol (9mm) | `360` | `3.5` | `0.06 / 0.00` | `20°` | Clean small pit (`0.06m`) | Bright dent (`0.05m`) | Tight hole (`0.05m`) | Low dust, crisp recoil |
| `wpn_compact_45` | Heavy Subsonic (.45) | `290` | `4.4` | `0.08 / 0.00` | `24°` | Wide shallow pit (`0.08m`) | Broad dull dent (`0.07m`) | Fibrous hole (`0.07m`) | High ricochet rate on metal |
| `wpn_357_revolver` | Magnum (.357) | `460` | `11.5` | `0.18 / 0.012` | `14°` | Deep cracked crater (`0.13m`) | Deep punch + heavy sparks | Splintered blowout exit | Knocks over steel barrels |
| `wpn_m870_pump` | 12-Gauge Buckshot (**8 pellets**) | `390` | `2.8 × 8` (`22.4` total) | `0.07 / 0.00` per pellet | `22°` | **`<4.5m`:** Torn **Cluster Blast Crater (`0.34m`)** + outer pellets<br>**`>=4.5m`:** 8 distinct spread pits | 8 dents + spark shower + multi-ricochets | **Shreds planks**, heavy splinter burst | Distance-driven **saçaklı cluster** + max prop knockback |
| `wpn_ar556_carbine` | Intermediate Rifle (5.56) | `860` | `7.2` | `0.22 / 0.018` | `12°` | Sharp crater (`0.09m`) + dust plume | Clean piercing hole + `0.7s` hot glow | Clean through-hole + sawdust | Flat trajectory, crisp wood/sheet-metal pierce |
| `wpn_mk14_scout` | Battle Rifle (7.62 NATO) | `840` | `14.5` | `0.36 / 0.030` | `10°` | Large star-cracked crater (`0.16m`) + heavy chips | Heavy pierce + long spark tail | Gouges heavy beams + huge exit splinter | Highest single-shot structural & prop damage |
| `wpn_arc_disruptor` | Directed Energy / Arc | `620` | `9.0` | `0.15 / 0.025` | `8°` | **Blackened scorch crater (`0.18m`)** + `1.8s` cyan ember cool | Melted slag pit + `0.5s` surface mini-arcs | Charred burn hole + smoke wisp | Instantly shorts out `DestructibleLightFixture` lamps! |

---

## 4. Master 4-Phase / 8-Sprint Breakdown

| Phase | Phase Objective | Sprint ID | Prompt File | Primary Scope & Deliverable | Context Files |
|---|---|---|---|---|---|
| **Phase 1**<br>*Hybrid Physics-Based Ballistics Core* | Capture all 8 shotgun pellets, add real caliber physics, gravity/drag stepped flight, ricochet & thin-cover penetration. | **F1-S01** | `prompts/F1_S01_Caliber_Specs_MultiPellet_EnvCapture_and_Ballistic_Physics_Domain.md` | Pure C# `WeaponImpactCaliberDomain.cs` (7 weapons) + `BallisticMaterialPhysicsDomain.cs` (6 surfaces) + `EnvironmentImpactResult[16]` multi-pellet capture buffer in `CoopBallisticsResolver` & `WeaponRuntimeAdapter`. | 6 |
| | | **F1-S02** | `prompts/F1_S02_Stepped_Ballistic_Flight_Ricochet_and_Material_Penetration_Runtime.md` | 96-slot zero-GC `CoopBallisticProjectilePool` (stepped gravity+drag flight, low-angle metal/concrete **ricochet** with reflection & gouge stretch, thin-wood/glass/sheet-metal **penetration** with reverse-ray thickness check & exit holes). | 6 |
| **Phase 2**<br>*URP DBuffer Recessed Bullet Holes & Shotgun Clustering* | Make concrete, metal, wood & Arc bullet holes look genuinely carved in 3D under the flashlight, with shredded close-range shotgun blasts. | **F2-S03** | `prompts/F2_S03_URP_DBuffer_Recessed_BulletImpact_Shader_and_Surface_Atlases.md` | Custom URP 17.5 DBuffer + ScreenSpace shader `LastSignal/VFX/Ballistics/BulletImpactDBuffer` (carved recessed Normal map + Smoothness + cooling `_HeatGlow` emissive) + `CoopBulletImpactAuthoringMenu` procedural 512×512 atlases (`Concrete`, `Metal`, `Wood`, `ShotgunBlast/ArcScorch`). | 5 |
| | | **F2-S04** | `prompts/F2_S04_Unified_BulletImpact_DecalPool_Shotgun_Clustering_and_EdgeGuard.md` | `CoopBulletImpactDecalPool` (High 96 / Med 48 / Low 24 pre-warmed `DecalProjector`s), **4-corner Edge Overhang Guard**, **M870 Pump distance-driven Clustered Saçaklı Blast (`<4.5m`)**, oblique ricochet gouges, cumulative spalling (3+ stacked hits -> wider chip), and prop-attached local decal tracking! | 6 |
| **Phase 3**<br>*Physical Debris, Surface Audio/VFX & Rigidbody Momentum* | Make bullets physically chip surfaces, play surface-authentic sounds, and knock/tumble environment props. | **F3-S05** | `prompts/F3_S05_Physical_Impact_Debris_Pool_and_Surface_VfxAudio_Routing.md` | 64-slot zero-GC `CoopImpactDebrisPool` (gravity + floor-bouncing concrete chips, wood splinters, glass shards, hot ricochet streaks — zero Rigidbodies!) + surface-aware `CoopVfxPoolManager` & `CoopWeaponAudioPresenter` wiring existing `impactMetal/Wood/Mining/Generic` `.ogg` clips! | 7 |
| | | **F3-S06** | `prompts/F3_S06_Ballistic_Rigidbody_Momentum_Props_and_Attached_Decals.md` | `CoopBallisticPhysicsProp` (sleeping-by-default `Rigidbody` barrels/crates/cones/extinguishers woken strictly on bullet impact with real caliber `AddForceAtPosition`, auto-sleep timer, and attached bullet decals moving seamlessly with tumbling props). | 6 |
| **Phase 4**<br>*Controlled Micro-Destruction & 4P Co-op Stress Gate* | Add tactical shootable lamps, breakable wooden crates, shatterable glass & pressurized fuel barrels + full 4P Co-op verification. | **F4-S07** | `prompts/F4_S07_MicroDestruction_Lamps_Crates_Glass_and_ExplosiveBarrels.md` | Pure C# `DestructiblePropDomain.cs` + `CoopDestructibleProp` (4 archetypes: Shootable Bunker Lamp, Wooden Crate, Glass Pane, Pressurized Explosive Barrel with 1.8s hissing jet warning!) + compact 4-byte Co-op state broadcast + zero NavMesh break. | 7 |
| | | **F4-S08** | `prompts/F4_S08_Full_Coop_Ballistics_Stress_Benchmark_and_Signoff_Gate.md` | Integrated `S057_PhysicsBallisticsAndImpacts_PlayModeTests.cs` (4-player M870 + MK14 + AR-556 + Arc-Disruptor simultaneous firing stress, `0 B/frame` GC, `0` extra bytes/shot, Metal/URP shader audit, full legacy+new regression run, and `01_S057_Completion_Report.md`). | 8 |
