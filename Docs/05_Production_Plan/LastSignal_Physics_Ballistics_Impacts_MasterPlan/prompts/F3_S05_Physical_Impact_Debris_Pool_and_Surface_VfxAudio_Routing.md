# MASTER SPRINT PROMPT — F3-S05: 64-Slot Zero-GC Physical Impact Debris Pool & Surface-Routed Bullet Impact Audio/VFX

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
You are a **Principal Unity Combat VFX, Audio & Performance Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+, 4-player Co-op FPS).

Right now, when a bullet strikes concrete, wood, metal, or glass in `CZ_Arena_AshCreek`, `CoopVfxPoolManager.OnWeaponHitConfirmed` plays the exact same generic `SpawnSparkBurst`, and `CoopWeaponAudioPresenter` ignores environment surface hits completely—even though **`Assets/LastSignal/Audio/CombatFeedback/` already contains real surface impact clips** (`impactMining_000..003.ogg` for concrete/stone, `impactMetal_light_000..003.ogg`, `impactWood_light_000..003.ogg`, `impactSoft_medium_000..003.ogg`, and `impactGeneric_light_000..003.ogg`)!

Your mission in **Sprint F3-S05** is to make every surface physically react to gunfire with **zero `Rigidbody` debris allocations (`0 B/frame` GC)**:

1. **64-Slot Zero-GC Physical Impact Debris Pool (`CoopImpactDebrisPool.cs` implementing `IBallisticSurfaceImpactListener`):**
   - Pre-warms 64 lightweight low-poly chunk meshes (zero Unity `Rigidbody` or `Collider` components—driven by cheap analytical ballistic gravity + single downward floor-plane height bounce + angular tumble + scale shrink-out, matching the proven pattern of `CoopGoreVfxPool`'s 30 gib chunks!).
   - **Surface-Tailored Physical Chunks:**
     - **Concrete / Asphalt / Plaster:** Angular grey stone/plaster chips (`scale 0.03..0.065m`) blasting outward along the surface normal cone + bouncing twice on concrete floor!
     - **Wood:** Long jagged wood splinters (`scale (0.015, 0.015, 0.11..0.22m)`) spinning fast—**M870 Pump** and **PenetrationExit** blowouts eject 6–10 dramatic splinters!
     - **Metal / RicochetGouge:** Bright elongated glowing orange-yellow hot slag/spark needles shooting along the **reflected ricochet vector** (`impact.ReflectedDirection`)!
     - **Glass:** Translucent pale cyan-white flat glass shards tumbling rapidly!
     - **Arc-Relay Disruptor:** Dark charred chips + cyan ionized spark flashes!
   - Uses `MaterialPropertyBlock` (pre-allocated) on shared URP Lit / Unlit materials (`0` material cloning, `0 B/frame` GC!).
2. **Surface-Routed Impact Particle Puffs (`CoopVfxPoolManager.cs`):**
   - Implements `IBallisticSurfaceImpactListener` (or registers a clean `PresentBallisticEnvironmentImpact(in BallisticSurfaceImpactEvent impact)` method) so:
     - Concrete/Asphalt/Plaster emits a sharp **grey concrete dust puff** (reusing `T_VfxSoftDust`!),
     - Metal/Ricochet emits a bright **directional orange spark shower** along `ReflectedDirection` (reusing `T_VfxSparkGlow`!),
     - Wood emits a warm **tan sawdust cloud**,
     - Arc-Disruptor emits a **cyan electrical flash + mini-arc**!
   - Preserves `OnWeaponHitConfirmed` backward compatibility so ZERO existing S012/VFX tests break!
3. **Surface-Routed Impact Audio (`CoopWeaponAudioPresenter.cs` & `CoopAudioCatalogAsset`):**
   - Routes `IBallisticSurfaceImpactListener` impacts into `CoopPriorityAudioDirector` under `AudioPriorityTier.AmbienceFoley` / `WeaponsPlayer` with voice throttling (max **1 impact audio cue per `0.045s` per weapon shot** so an 8-pellet M870 shotgun blast plays **1 layered punchy multi-pellet crack** instead of clipping 8 identical `.ogg` files on the same millisecond!):
     - `Concrete / Asphalt / Plaster` -> `impactMining_000..003.ogg` (pitched slightly lower for MK14/.357, crisp for 9mm!)
     - `Metal` -> `impactMetal_light_000..003.ogg` (+ higher pitch zip on `RicochetGouge`!)
     - `Wood` -> `impactWood_light_000..003.ogg`
     - `Dirt / Default` -> `impactSoft_medium_000..003.ogg` / `impactGeneric_light_000..003.ogg`
   - Includes a clean deterministic procedural fallback clip for ricochet metallic "zing" if no dedicated ricochet clip is assigned in `CoopAudioCatalogAsset`!

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 7 files)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVfxPoolManager.cs` *(lines 595–660 & 1010–1060)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponAudioPresenter.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopAudioCatalogAsset.cs` *(check existing clip array fields)*
4. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBallisticProjectilePool.cs`
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBulletImpactDecalPool.cs`
6. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs` *(lines 4395–4440)*
7. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopBallisticsPlayModeTests.cs`

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopImpactDebrisPool.cs` *(CREATE — 64-slot zero-GC ballistic debris chunk pool)*
2. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVfxPoolManager.cs` *(MODIFY — add `IBallisticSurfaceImpactListener` surface-specific dust/sawdust/spark/Arc burst routing)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopAudioCatalogAsset.cs` *(MODIFY — add optional surface impact clip arrays `ImpactConcreteClips`, `ImpactMetalClips`, `ImpactWoodClips`, `ImpactGlassClips`, `ImpactDirtClips`, `ImpactRicochetClips`)*
4. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopBulletImpactAuthoringMenu.cs` *(MODIFY — add Menu `23. Bind Surface Impact Audio Clips to CoopAudioCatalog` wiring the existing `Assets/LastSignal/Audio/CombatFeedback/impact*.ogg` files automatically!)*
5. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponAudioPresenter.cs` *(MODIFY — implement `IBallisticSurfaceImpactListener` with 45ms per-shot shotgun voice throttle + surface clip selection + procedural ricochet ping fallback)*
6. `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/F3_S05_DebrisAndSurfaceAudioVfx_PlayModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT BREAK
- Do NOT break `CoopVfxPoolManager`'s existing `OnWeaponHitConfirmed` / `ActiveSparkBursts` / `LastSparkWasArmorRicochet` behavior!
- Do NOT spam 8 simultaneous AudioSources on an 8-pellet M870 shot — enforce the `0.045s` / per-`ShotId` audio throttle!
- Do NOT allocate `Mesh`, `Material`, `AudioClip`, or arrays during `OnBallisticSurfaceImpact` or `StepPool` (`0 B/frame` GC!).

---

## 3. DETAILED ENGINEERING SPECIFICATIONS

### 3.1 `CoopImpactDebrisPool.cs` (64-Slot Zero-GC Physical Debris Chunks)
Create `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopImpactDebrisPool.cs` implementing `IBallisticSurfaceImpactListener`:
- `public const int DebrisPoolCapacity = 64;` (scales via `LightingQualityPreset`: `High = 64`, `Medium = 36`, `Low = 16`).
- Pre-warms 3 tiny procedural faceted low-poly meshes once in `EnsurePrewarmed()` (destroyed in `OnDestroy()`):
  1. `ChipMesh` (irregular 8-vertex faceted concrete/plaster chunk)
  2. `SplinterMesh` (elongated jagged wooden shard / spark needle)
  3. `ShardMesh` (thin flat angular glass fragment)
- Each `DebrisSlot` stores: `GameObject`, `Transform`, `MeshFilter`, `MeshRenderer`, `MaterialPropertyBlock` (pre-allocated!), `Position`, `Velocity`, `AngularVelDeg`, `BaseScale`, `FloorY`, `BounceCount`, `AgeSec`, `LifetimeSec` (`1.4..2.8s`), `ShrinkDurationSec` (`0.35s`), `Restitution` (`0.32` concrete, `0.24` wood, `0.48` metal spark).
- On `OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)`:
  - Determines chunk count from `WeaponImpactCaliberDomain`:
    - `ShotgunClusterCenter`: `7` chunks (heavy shredded blowout!)
    - `ShotgunClusterSatellite`: `1` chunk (keeps total 8-pellet blast crisp at ~10–12 chunks, never flooding pool!)
    - `PenetrationExit`: `5` splinters/chips along `IncomingDirection`!
    - `RicochetGouge`: `4` glowing streaks along `ReflectedDirection`!
    - `StandardEmbed`: `caliber.BaseDebrisChunkCount` (`2..5` chunks) along `Normal` cone!
  - Uses cheap single-ray `FloorY` estimate (`hitPoint.y - 1.5f` or 1 cached floor probe if `|Normal.y| < 0.5f`, or `hitPoint.y + 0.02f` if floor hit!) so chunks bounce physically off the bunker floor with **zero Unity `Rigidbody` cost**!
- Registers automatically with `CoopBallisticProjectilePool.Instance` in `OnEnable()`, unregisters in `OnDisable()`, and hooks into `CoopLightingController.ApplyQualityPreset`.

### 3.2 Surface Audio Binding (`CoopBulletImpactAuthoringMenu.cs` + `CoopWeaponAudioPresenter.cs`)
- Add Menu **`23. Bind Surface Impact Audio Clips to CoopAudioCatalog`**:
  - Loads `Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset`.
  - Automatically binds existing verified project assets:
    - `ImpactConcreteClips` <- `Assets/LastSignal/Audio/CombatFeedback/impactMining_000..003.ogg`
    - `ImpactMetalClips` <- `Assets/LastSignal/Audio/CombatFeedback/impactMetal_light_000..003.ogg`
    - `ImpactWoodClips` <- `Assets/LastSignal/Audio/CombatFeedback/impactWood_light_000..003.ogg`
    - `ImpactDirtClips` <- `Assets/LastSignal/Audio/CombatFeedback/impactSoft_medium_000..003.ogg`
    - Fallback generic <- `Assets/LastSignal/Audio/CombatFeedback/impactGeneric_light_000..003.ogg`
  - Saves `CoopAudioCatalog.asset` cleanly via Unity MCP!
- In `CoopWeaponAudioPresenter.OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)`:
  - Deduplicates per `ShotId` + `0.045s` cooldown (`_lastEnvImpactShotId`, `_lastEnvImpactTime`) so an 8-pellet M870 shot plays **1 rich spatialized impact sound** at the cluster/first hit instead of 8 stacked audio voices!
  - Adjusts pitch by caliber weight (`MK14`/`.357` = `0.86x` deeper heavy thud, `M9` = `1.08x`, `RicochetGouge` = `1.32x` crisp metallic whizz!).
  - Exposes `public int SurfaceImpactAudioCount { get; private set; }` and `public BallisticSurfaceKind LastSurfaceAudioKind { get; private set; }`.

---

## 4. REQUIRED AUTOMATED TESTS (`F3_S05_DebrisAndSurfaceAudioVfx_PlayModeTests.cs`)
1. `DebrisPool_EjectsSurfaceAppropriateChunks_BouncesOnFloor_AndExpiresCleanly`: Tests Concrete, Wood, Metal (RicochetGouge), and ShotgunClusterCenter -> verifies chunk counts, mesh selection (`Chip` vs `Splinter`), floor bounce velocity reversal, and clean expiry to `ActiveDebrisCount == 0`.
2. `SurfaceAudioPresenter_RoutesConcreteMetalWood_AndThrottles8PelletShotgunToSingleCue`: Dispatches 8 shotgun pellet impacts with identical `ShotId` -> asserts `SurfaceImpactAudioCount == 1` (zero voice clipping!), then dispatches Metal & Wood with new `ShotId`s -> verifies distinct `LastSurfaceAudioKind` routing!
3. `DebrisAndSurfaceVfxAudio_SteadyState60Frames_AllocatesZeroBytesPerFrame`: Fires 20 mixed impacts + steps `CoopImpactDebrisPool` & `CoopVfxPoolManager` for 60 frames -> asserts **`0L` GC bytes**!

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 7 read-only context files + target write files.
2. Implement `CoopImpactDebrisPool.cs`, update `CoopVfxPoolManager.cs`, `CoopAudioCatalogAsset.cs`, `CoopBulletImpactAuthoringMenu.cs`, `CoopWeaponAudioPresenter.cs`, and create `F3_S05_DebrisAndSurfaceAudioVfx_PlayModeTests.cs`.
3. Refresh via Unity MCP -> confirm **0 C# errors, 0 warnings**.
4. Execute Menu `23. Bind Surface Impact Audio Clips to CoopAudioCatalog` via Unity MCP.
5. Run via Unity MCP Test Runner and confirm 100% green across `F3_S05`, `F2_S04`, `F1_S02`, `CoopBallisticsPlayModeTests`. Report and STOP before F3-S06.
