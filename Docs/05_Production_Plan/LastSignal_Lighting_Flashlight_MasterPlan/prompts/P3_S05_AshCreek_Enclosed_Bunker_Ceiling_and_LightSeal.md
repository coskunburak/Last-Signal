# MASTER SPRINT PROMPT — P3-S05: Deterministic Enclosed Bunker Ceiling & Skybox Light-Leak Seal for CZ_Arena_AshCreek

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity Level-Pipeline & Lighting Architecture Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+).

Because **SyntyPass** has not been imported yet and `CZ_Arena_AshCreek.unity` currently has **open-top 4.0m perimeter walls** exposed to Unity's default skybox and directional light, bright blue ambient sky light floods the entire arena floor—making accurate tactical darkness and flashlight contrast calibration impossible.

Your mission in **Sprint P3-S05** is to build a **deterministic, idempotent, 1-click removable Enclosed Bunker Ceiling & Perimeter Light-Seal System** (`Environment_BunkerCeiling_Temp`) over all 3 interior zones of `CZ_Arena_AshCreek.unity`, authored purely via C# Editor utility and hooked cleanly into `CoopZombiesArenaAuthoringMenu`—while guaranteeing:
1. **Zero Sky-Leak Seams:** Two-sided shadow-casting roof slabs overlapping perimeter walls by `0.75m` + exterior window awning visors blocking steep moonlight while leaving all 22 window vault openings (`0.45..2.40m`) 100% clear.
2. **Zero NavMesh / S039 Topology Regressions:** Placed outside `Environment_LowPolyArena` (so `NavMeshSurface` never bakes bogus roof polygons), vertical clearance `>= 3.65m` everywhere (above `2.95m` exit signs and `2.40m` window lintels), zero changes to `BalanceCatalog` or corridor/door bounds.
3. **1-Click SyntyPass Clean Removal:** Dedicated menu item removes `Environment_BunkerCeiling_Temp` cleanly with zero leftover references when SyntyPass modular ceilings arrive.

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 4 files — DO NOT open `CZ_Arena_AshCreek.unity` YAML!)
1. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs`
3. `Assets/LastSignal/Scripts/Tests/CoopZombies/S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Domain/ArenaLightingDomain.cs`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopBunkerCeilingAuthoringUtility.cs` *(CREATE — deterministic builder + 1-click remover)*
2. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs` *(MODIFY — invoke `CoopBunkerCeilingAuthoringUtility.BuildOrUpdateTempCeilingInActiveScene()` cleanly AFTER NavMesh bake so arena rebuilds stay enclosed!)*
3. `Assets/LastSignal/Scripts/Tests/CoopZombies/P3_S05_BunkerCeiling_EditModeTests.cs` *(CREATE — EditMode spatial, clearance, shadow-casting, coverage raycast, idempotency & removal verification)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- NEVER hand-edit `CZ_Arena_AshCreek.unity` raw YAML! Always modify via `EditorSceneManager.OpenScene` + `CoopBunkerCeilingAuthoringUtility` + `EditorSceneManager.SaveScene`.
- Do NOT alter `BalanceCatalog`, zone slabs, wall coordinates, door openings, or window coordinates.
- Do NOT modify `ArenaLightingDomain.cs` or `CoopLightingController.cs` (reserved for **P3-S06**).

---

## 3. EXACT VERIFIED `CZ_Arena_AshCreek` SPATIAL BLUEPRINT

Extracted directly from `CoopZombiesArenaAuthoringMenu.cs`:
- **Zone 0 — Courtyard (`Slab_Courtyard`):** `X: [-17.0 .. +17.0]`, `Z: [-15.0 .. +11.0]`
  - South Wall `z = -15.5` (windows `x = -8, +8`); West Wall `x = -17.5` (windows `z = -6, +4`); North Divider `z = +11.5`; East Divider `x = +17.5`.
- **Zone 1 — North Signal Yard (`Slab_NorthSignalYard`):** `X: [-17.0 .. +17.0]`, `Z: [+12.0 .. +32.0]`
  - North Top Wall `z = +32.5` (windows `x = -8, +8`); East Wall `x = +17.5`; West Wall `x = -17.5`.
- **Zone 2 — East Armory (`Slab_EastArmory`):** `X: [+18.0 .. +36.0]`, `Z: [-11.0 .. +13.0]`
  - North Wall `z = +13.5`; South Wall `z = -11.5`; Far East Wall `x = +36.5` (windows `z = -4, +6`).
- **Vertical Elevations:**
  - Floor top: `Y = 0.03m`
  - Window vault opening: `Y = 0.45m .. 2.40m` (lintel `2.40m .. 4.00m`)
  - Emergency Sconces: `Y = 2.35m`
  - Emergency Exit Signs: `Y = 2.95m`
  - Perimeter Wall Top: **`Y = 4.00m`**

---

## 4. DETAILED ENGINEERING SPECIFICATIONS (`CoopBunkerCeilingAuthoringUtility.cs`)

Create `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopBunkerCeilingAuthoringUtility.cs` in namespace `LastSignal.CoopZombies.Editor`:

### 4.1 Menu Commands & Public API
- `public const string CeilingRootName = "Environment_BunkerCeiling_Temp";`
- `public const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";`
- `[MenuItem("Last Signal/Coop Zombies/17. Build Enclosed Bunker Ceiling (Pre-Synty Temp)")]` -> opens `CZ_Arena_AshCreek.unity`, builds/rebuilds ceiling idempotently, marks dirty, saves scene.
- `[MenuItem("Last Signal/Coop Zombies/18. Remove Temp Bunker Ceiling (SyntyPass Ready)")]` -> opens `CZ_Arena_AshCreek.unity`, destroys `Environment_BunkerCeiling_Temp`, marks dirty, saves scene.
- `public static GameObject BuildOrUpdateTempCeilingInActiveScene()` -> callable both from `CoopZombiesArenaAuthoringMenu.BuildPlayableArena()` and EditMode tests!
- `public static bool RemoveTempCeilingInActiveScene()` -> destroys root cleanly if present, returns true if removed.

### 4.2 Materials & Static Flags
- Load `Assets/LastSignal/Art/LowPolyArena/Materials/LP_BunkerConcrete.mat` (fallback `LP_WallDark.mat`) for roof slabs & fascia; load `Assets/LastSignal/Art/LowPolyArena/Materials/LP_Metal.mat` for structural I-beam ceiling ribs and window light-baffle visors.
- Ensure matte concrete smoothness (`<= 0.18f`) so flashlight pointing upward reads like rough poured bunker concrete instead of shiny plastic.
- Set `GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic)` on every generated mesh.

### 4.3 Hierarchical Structural Sub-Assemblies (Under `Environment_BunkerCeiling_Temp`)
Destroy any existing `GameObject.Find(CeilingRootName)` before constructing fresh children (100% idempotent!):

1. **Primary Two-Sided Shadow-Casting Roof Slabs (`RoofSlabs`):**
   - **`RoofSlab_MainWest`** (covers Courtyard + North Signal Yard continuously with `0.75m` perimeter overlap):
     - Center: `(0f, 4.22f, 8.50f)`
     - Scale: `(36.50f, 0.40f, 49.50f)` -> spans `X: [-18.25 .. +18.25]`, `Z: [-16.25 .. +33.25]`, underside **`Y = 4.02m`**, topside `Y = 4.42m`.
   - **`RoofSlab_EastArmory`** (covers East Armory with `0.75m` perimeter overlap and seals tightly into `RoofSlab_MainWest` at `X = +17.25`):
     - Center: `(27.25f, 4.22f, 1.00f)`
     - Scale: `(20.00f, 0.40f, 26.50f)` -> spans `X: [+17.25 .. +37.25]`, `Z: [-12.25 .. +14.25]`, underside **`Y = 4.02m`**, topside `Y = 4.42m`.
   - **CRITICAL URP SHADOW RULE:** Set `Renderer.shadowCastingMode = ShadowCastingMode.TwoSided` and `receiveShadows = true` on both slabs! In URP, single-sided box ceilings can leak grazing directional light through back faces; `TwoSided` guarantees 100% airtight light occlusion.
   - Keep `BoxCollider` enabled on both roof slabs so grenades, Molotovs, and Phase 2 flashlight `SphereCastNonAlloc` hit the ceiling realistically!
   - Attach `NavMeshModifier` (`overrideArea = false`, `ignoreFromBuild = true`) if `Unity.AI.Navigation` is available, AND keep `Environment_BunkerCeiling_Temp` at scene root (NOT under `Environment_LowPolyArena`) so `NavMeshSurface` never bakes roof surfaces.

2. **Structural Overhead Concrete/Steel Ceiling Ribs (`CeilingBeams`):**
   - Creates rich overhead shadow relief and architectural scale when sweeping the flashlight across the bunker ceiling!
   - Dimensions: height `0.32m`, width `0.42m`, center `Y = 3.86m` -> **bottom clearance = `Y = 3.70m`** (safely above `2.95m` exit signs, `2.40m` window lintels, and player jump height!).
   - **Courtyard transverse beams** (spanning `X: [-17.0 .. +17.0]`, width `34.0m`): at `Z = -11.5f, -5.5f, +0.5f, +6.5f`.
   - **North Signal Yard transverse beams** (spanning `X: [-17.0 .. +17.0]`, width `34.0m`): at `Z = +16.5f, +22.5f, +28.5f`.
   - **East Armory transverse beams** (spanning `Z: [-11.0 .. +13.0]`, length `24.0m`): at `X = +21.5f, +27.0f, +32.5f`.
   - Remove colliders on overhead decorative ribs (keep physics lean), set `ShadowCastingMode.On`, `receiveShadows = true`.

3. **Perimeter Roof-Wall Light-Seal Fascia (`PerimeterLightSeal`):**
   - Dark concrete collar beams (`height = 0.50m`, `thickness = 0.45m`, centered at `Y = 4.10m`) hugging the exterior perimeter wall tops so diagonal directional light can never leak along the wall-roof junction. `ShadowCastingMode.TwoSided`, no colliders.

4. **Exterior Window Hood Visors (`WindowLightBaffles`):**
   - Angled `15°` exterior concrete/metal awnings (`width = 2.8m`, `depth = 1.1m`, `thickness = 0.14m`) mounted strictly on the **exterior face** above each of the 6 primary exterior window bays at `Y = 2.65m` (`Wall_Courtyard_South` `x=-8,+8`; `Wall_Courtyard_West` `z=-6,+4`; `Wall_North_Top` `x=-8,+8`; `Wall_EastArmory_Far` `z=-4,+6`):
   - Blocks steep overhead moonlight from flooding interior concrete floors through window cutouts while leaving the `0.45..2.40m` zombie vault opening 100% unobstructed (`no colliders` so `LS_Zombie_VaultWindow` never snags!).

---

## 5. REQUIRED AUTOMATED TESTS (`P3_S05_BunkerCeiling_EditModeTests.cs`)
Create `Assets/LastSignal/Scripts/Tests/CoopZombies/P3_S05_BunkerCeiling_EditModeTests.cs`:
1. `BunkerCeiling_CoversAllThreeZonesWithZeroSkyGaps`: Opens `CZ_Arena_AshCreek.unity`, invokes `BuildOrUpdateTempCeilingInActiveScene()`, casts 12 upward `Physics.Raycast` probes from `Y = 1.65m` across Courtyard (`(-12,-10)`, `(0,-2)`, `(12,6)`, `(-12,6)`), North Signal Yard (`(-10,16)`, `(0,22)`, `(10,28)`, `(0,30)`), and East Armory (`(21,-7)`, `(27,1)`, `(33,9)`, `(33,-7)`), asserting **12/12 hit a collider inside `Environment_BunkerCeiling_Temp`**!
2. `BunkerCeiling_EnforcesClearance_TwoSidedShadows_AndNavMeshIsolation`: Asserts `Environment_BunkerCeiling_Temp.transform.parent == null` (not under `Environment_LowPolyArena`), every roof slab has `ShadowCastingMode.TwoSided` and `BoxCollider`, and every interior ceiling/beam renderer satisfies `bounds.min.y >= 3.60f`.
3. `BunkerCeiling_IsIdempotent_AndSupportsOneClickCleanRemoval`: Runs builder twice -> asserts identical child count; runs `RemoveTempCeilingInActiveScene()` -> asserts `GameObject.Find(CeilingRootName) == null`; restores ceiling cleanly in `[TearDown]` or runs on a temporary scene copy so `CZ_Arena_AshCreek.unity` remains saved with ceiling intact!

---

## 6. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 4 read-only files + target write files.
2. Implement `CoopBunkerCeilingAuthoringUtility.cs`, hook cleanly into `CoopZombiesArenaAuthoringMenu.cs` (after NavMesh bake), execute Menu `17. Build Enclosed Bunker Ceiling (Pre-Synty Temp)` on `CZ_Arena_AshCreek.unity` and save scene.
3. Create and run `P3_S05_BunkerCeiling_EditModeTests` + `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests` -> **100% pass rate, 0 errors**.
4. Report exact pass counts and STOP before Sprint P3-S06.
