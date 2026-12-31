# Last Signal — Visceral Wet, Ballistic & Gravity-Dripping Blood Pipeline Master Architecture

**Repository:** `coskunburak/last-signal`  
**Engine & Pipeline:** Unity `6000.5.0f1` | URP `17.5.0` Forward+ (`m_RenderingMode: 2`) | `DecalRendererFeature` (**DBuffer** `technique: 2`, `surfaceData: 1` -> Albedo + Normal + Smoothness) | macOS Metal & Windows D3D11/Vulkan  
**Execution Mode:** Antigravity IDE + Live **Unity MCP Server**  
**Performance Contract:** `0 B/frame` steady-state GC | `0` extra network bytes in 4-player Co-op | `100%` backward compatibility with existing `S014`, `S025`, `S-GORE-03`, `VisceralBloodPersistence`, `CoopGoreVfxAudio`, and `CoopPersistentBloodSplatter` tests.

---

## 1. Deep Repository Audit: Why Current Blood Looks Flat, Matte & Detached

Direct inspection of `coskunburak/last-signal` (119 blood/gore files) plus PlayMode screenshots of `CZ_Arena_AshCreek` uncovered **five verified engineering root causes**:

| # | Observed Visual / Gameplay Defect | Verified Codebase Root Cause | Exact Responsible Files | Target Phase / Sprint |
|---|---|---|---|---|
| **1** | **Bright tomato-red matte sticker splats on floor** | (a) `LP_BloodDecal_Splatter.mat` has **`_Smoothness: 0`** and pinkish-red `_BaseColor: (0.58, 0.44, 0.44, 0.88)`.<br>(b) `CoopExpandingBloodDecalPool.BuildDecalMaterials()` uses generic `Shader Graphs/Decal` with over-bright tint `(0.84, 0.74, 0.74)` and procedural fallback red up to `0.78f`—when the flashlight hits it, blood blows out to bright red/pink instead of glossy dark arterial burgundy (`#240203`–`#540608`). | `LP_BloodDecal_Splatter.mat`<br>`CoopExpandingBloodDecalPool.cs`<br>`CoopVfxPoolManager.cs`<br>`CoopBloodAssetLibrary.cs` | **Phase 1** (`B1-S01`, `B1-S02`) |
| **2** | **Wall splatters never drip down gravity & sometimes spawn in mid-air** | `CoopExpandingBloodDecalPool.ProjectWallExitSplatter()` falls back to `impactWorldPos + dir * 0.65f` in empty air if raycast misses! Even when it hits a wall (`|normal.y| < 0.35f`), it stamps the flat floor atlas with **no vertical gravity drip streaks** and **no drying/coagulation progression**. | `CoopExpandingBloodDecalPool.cs`<br>`LS_BloodSurface.shader` | **Phase 1** (`B1-S01`, `B1-S02`) & **Phase 2** (`B2-S03`) |
| **3** | **Airborne blood jets/bursts vanish without sticking to walls, pillars, or floors** | `CoopGoreVfxPool` (`SpurtPs`, `SprayPs`), `CoopArterialSprayPool`, and `CoopVfxPoolManager` (`BloodPs`, `BloodStreamPs`) emit particles for `0.32–0.72s` with no physics-synchronized landing bridge. Ground dots scatter randomly under the zombie instead of landing where the spray arc actually hits a wall, crate, or floor! | `CoopArterialSprayPool.cs`<br>`CoopVfxPoolManager.cs`<br>`CoopGoreVfxPool.cs`<br>`CoopExplosiveGoreOrchestrator.cs` | **Phase 2** (`B2-S03`, `B2-S04`) |
| **4** | **Wounded & crawling zombies leave zero live blood trail** | `CoopZombieAgent` tracks `CurrentHealth / MaxHealth`, `IsCrawler`, and `DismemberMask` (both Host and `ApplyRemoteSnapshot` on Remote Clients!), yet nothing emits distance-stepped floor bleed droplets or elongated crawler drag smears as injured zombies move through bunker corridors. | `CoopZombieAgent.cs`<br>`CoopExpandingBloodDecalPool.cs` | **Phase 3** (`B3-S05`) |
| **5** | **Three fragmented decal pools & overly short 5.5s persistence** | Three parallel pools compete: `CoopVfxPoolManager._bloodDecalPool` (flat quads, 7.5s), `CoopGoreVfxPool._decals` (24 projectors), and `CoopExpandingBloodDecalPool` (24 + 36 projectors, **`5.5s` hold + `3.0s` fade**). Halfway through Wave 2, the arena wipes clean! | `CoopExpandingBloodDecalPool.cs`<br>`CoopGoreVfxPool.cs`<br>`CoopVfxPoolManager.cs`<br>`VisceralBloodPersistenceDomain.cs` | **Phase 4** (`B4-S06`) & **Phase 5** (`B5-S07`) |

---

## 2. Critical Technical Discovery: URP `DecalProjector` Per-Slot Animation & Existing Test Contracts

### A. Unity URP `DecalProjector` Does NOT Support `MaterialPropertyBlock`!
Unlike `MeshRenderer`, Unity URP's `DecalProjector` renders via `DecalEntityManager` and exposes only `material`, `uvScale`, `uvBias`, `fadeFactor`, and `size`. Attempting `proj.SetPropertyBlock(...)` will NOT compile!
- **Production Zero-GC Solution:** For the dedicated **24-slot Animated Wall-Drip Sub-Pool** (`WallDripDecalPoolCapacity = 24`) and **24-slot Expanding Floor/Impact Sub-Pool**, pre-warm **one lightweight `Material` instance per slot once in `EnsurePrewarmed()`** (destroyed cleanly in `CleanupAssets()`). Mutating `slot.SlotMaterial.SetFloat(DripProgressId, ...)` and `slot.SlotMaterial.SetFloat(DryProgressId, ...)` per active slot executes with **`0 B/frame` heap GC** and gives every wall splatter its own independent gravity drip timeline and wet-to-coagulated drying curve! For high-count drip/trail sub-pools (`DripDecalPoolCapacity = 36`, `BleedTrailDecalPoolCapacity = 36`), share a single glossy wet-blood DBuffer material (with `uvScale`/`uvBias` 2x2 atlas selection + `fadeFactor`) to keep URP Decal batching maximally fast!

### B. Non-Negotiable Legacy Test Invariants (Verified Line-by-Line)
Every sprint prompt strictly preserves these verified NUnit assertions:
1. **`CoopGoreVfxAudioPlayModeTests.ExpandingBloodDecalPool_25ConsecutiveDecals_RecyclesSlot0ViaFifo_AndExpandsFloorPool`:**
   - `CoopExpandingBloodDecalPool.DecalPoolCapacity` MUST remain **`24`**!
   - Calling `ProjectWallExitSplatter(pos, dir, 1.0f)` 25 times in an empty scene (NO colliders!) MUST return `i % 24`, leave `ActiveDecalCount == 24`, `LastDecalSlotIndex == 0`, `TotalDecalsPlaced == 25`.
   - **Design Solution:** Keep `DecalPoolCapacity = 24` & `DripDecalPoolCapacity = 36` intact, add optional `bool requireSolidSurface = false` to `ProjectWallExitSplatter` (default `false` for legacy tests; runtime callers pass `true` or call the new `ProjectBallisticSurfaceSplatter`), and add **two new pre-warmed sub-pools**: `WallDripDecalPoolCapacity = 24` + `BleedTrailDecalPoolCapacity = 36` -> **120 total pre-warmed slots**!
2. **Floor Pool Expansion Curve (`GoreAudioVfxDomain`):**
   - `DefaultBloodPoolMinRadiusM = 0.25f`, `DefaultBloodPoolMaxRadiusM = 1.35f`, `DefaultBloodPoolDurationSec = 2.5f` MUST stay untouched (`proj.size.x == 0.50f -> 2.70f`).
3. **`CoopPersistentBloodSplatterPlayModeTests`:**
   - Explicit `holdDurationSec` and `fadeDurationSec` arguments MUST always override quality-tier defaults.
   - `LensBloodSplatterHud` bezel layout and `ReducedGore` instant clear (`ActiveDecalCount == 0`, `ActiveWallDripCount == 0`, `ActiveBleedTrailCount == 0`) MUST remain spotless.
4. **`VisceralBloodPersistenceDomainTests`:**
   - All existing static methods & severity ordering (`ExplosiveOverkill >= LimbSever >= StandardKill >= Hit`) MUST remain 100% green.
5. **Strict `0 B/frame` GC & `0` Extra Network Bytes:**
   - Zero `ParticleSystem.OnParticleCollision` callbacks! Use deterministic 2-segment parabolic `Physics.RaycastNonAlloc` (pre-allocated `RaycastHit[4]`) + pre-allocated 64-slot delayed impact ring buffer.
   - 100% client-side execution driven by existing damage/dismemberment/snapshot RPCs (`CompactDismemberPayload` 5 bytes, `ApplyRemoteSnapshot`).

---

## 3. Master 5-Phase / 7-Sprint Production Roadmap

| Phase | Phase Objective | Sprint ID | Prompt File | Core Deliverable | Context Files |
|---|---|---|---|---|---|
| **Phase 1**<br>*URP DBuffer Wet & Gravity-Dripping Decal Shader* | Replace matte pink stickers with glossy, dark arterial burgundy DBuffer decals that physically dry/coagulate and drip down walls. | **B1-S01** | `prompts/B1_S01_URP_DBuffer_WetDrip_Blood_Decal_Shader_and_Atlas.md` | Custom URP 17.5 DBuffer shader `LastSignal/VFX/Blood/WetDripDecal` (Albedo + Meniscus Normal + Smoothness `0.92 -> 0.24`, R-splat + G-gravity drip reveal), procedural 512x512 2-channel Wall-Drip Atlas + `CoopBloodDecalAuthoringMenu`, wet calibration of `LP_BloodDecal_Splatter.mat`. | 6 |
| | | **B1-S02** | `prompts/B1_S02_WallDrip_SubPool_and_Drying_Coagulation_Runtime.md` | Pure C# `BloodDripAndCoagulationDomain.cs` + 24-slot `WallDripDecal` sub-pool inside `CoopExpandingBloodDecalPool` with per-slot pre-warmed wet/drip materials, vertical surface orientation (`Vector3.up` gravity lock!), and automatic wall-base drip puddle spawning! | 6 |
| **Phase 2**<br>*Zero-GC Ballistic Trajectory Splatter Bridge* | Make airborne blood sprays and arterial spurts stick to the exact walls, pillars, crates, and floors they physically hit. | **B2-S03** | `prompts/B2_S03_Ballistic_Blood_Trajectory_Domain_and_Surface_Impact_Bridge.md` | Pure C# `BallisticBloodSplatterDomain.cs` (2-segment parabolic arc solver, oblique shear elongation, arrival delay `t_impact`, vertical-vs-floor routing) + 64-slot zero-GC `PendingBallisticImpact` queue using `Physics.RaycastNonAlloc` (zero mid-air floating decals!). | 6 |
| | | **B2-S04** | `prompts/B2_S04_Arterial_Spurt_and_VfxBurst_Ballistic_Coupling.md` | Wire `CoopArterialSprayPool`, `CoopVfxPoolManager`, `CoopOrganicDismembermentController`, `CoopExplosiveGoreOrchestrator`, and `CoopVisceralGoreController` into the ballistic impact queue for synchronized wall/floor splatter impacts. | 7 |
| **Phase 3**<br>*Wounded Zombie Bleed & Crawler Drag Trails* | Make injured and dismembered zombies continuously bleed and smear trails across bunker corridors. | **B3-S05** | `prompts/B3_S05_Zombie_Bleed_and_Crawler_Drag_Trail_System.md` | Pure C# `ZombieBleedTrailDomain.cs` + 36-slot `BleedTrailDecal` sub-pool in `CoopExpandingBloodDecalPool` + lightweight zero-GC `CoopZombieBleedTrailEmitter` attached to `CoopZombieAgent` (Host + Remote `ApplyRemoteSnapshot` parity!) + death corpse pool coupling. | 6 |
| **Phase 4**<br>*Unified 120-Slot Pool, Long Persistence & Quality Tiers* | Eliminate competing decal pools and retain dramatic battlefield blood memory across full waves. | **B4-S06** | `prompts/B4_S06_Unified_Blood_Pool_Persistence_and_Quality_Tier_Scaling.md` | Delegate `CoopGoreVfxPool.ProjectBloodDecal` cleanly into `CoopExpandingBloodDecalPool`, add `BloodQualityPreset` (`High`: 96–120 slots / 45s+15s, `Medium`: 60 slots / 30s+10s, `Low`: 24 slots / 15s+5s, `ReducedGore`: 0), sync `CoopLightingController` quality changes. | 7 |
| **Phase 5**<br>*4P Co-op Zero-Bandwidth Parity & Final Gate* | Prove 40-zombie + 4-player Co-op stress stability, Metal/D3D11 shader integrity, and `0 B/frame` GC. | **B5-S07** | `prompts/B5_S07_Coop_Blood_Parity_Stress_Benchmark_and_Final_Signoff_Gate.md` | Integrated `S056_VisceralWetDripBloodPipeline_PlayModeTests.cs` (40 zombies + 4 players stress, 0 net bytes, 0 GC, wall drip + drying + crawler trails + ReducedGore wipe), full legacy+new regression run, and `01_S056_Completion_Report.md`. | 8 |
