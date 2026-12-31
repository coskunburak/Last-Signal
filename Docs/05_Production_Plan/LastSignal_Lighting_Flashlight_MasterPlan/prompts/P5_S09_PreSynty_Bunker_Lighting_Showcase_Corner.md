# MASTER SPRINT PROMPT — P5-S09: Pre-Synty Architectural Lighting Showcase Corner in CZ_Arena_AshCreek

## 1. ROLE, MISSION & ARCHITECTURAL CONTEXT
You are a **Principal Unity Technical Level Designer & Lighting Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP 17.5.0 Forward+).

Blank greybox floors and flat walls cannot truly validate our Phase 1–4 upgrades (512px multi-ring cookie sharpness, slatted shadow projection, zero peter-panning bias, SSAO contact grounding, metallic specular highlights, SphereCast wall clamping, bounce light reflection, and HDR zombie eye contrast).

Before importing SyntyPass, your mission in **Sprint P5-S09** is to build a **deterministic, idempotent, 1-click removable Pre-Synty Architectural Lighting Showcase Corner** (`Environment_LightingShowcase_Temp`) tucked cleanly inside the **South-West Courtyard pocket** of `CZ_Arena_AshCreek.unity`—strictly preserving every `S039` topology invariant (`>= 4.5m` corridors, `14.0m` kiting ring, zero obstruction to any of the 22 zombie windows, zero `BalanceCatalog` edits, clean NavMesh isolation).

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 5 files — DO NOT open `CZ_Arena_AshCreek.unity` YAML!)
1. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs`
2. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs`
3. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopBunkerCeilingAuthoringUtility.cs` *(created in P3-S05)*
4. `Assets/LastSignal/Scripts/Tests/CoopZombies/S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests.cs`
5. `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`

### TARGET WRITE FILES (Authorized Modifications / Additions ONLY)
1. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopLightingShowcaseCornerUtility.cs` *(CREATE — deterministic vignette builder + 1-click remover)*
2. `Assets/LastSignal/Scripts/Tests/CoopZombies/P5_S09_LightingShowcaseCorner_EditModeTests.cs` *(CREATE — spatial pocket bounds, window clearance, shadow-caster, idempotency & removal tests)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT touch `BalanceCatalog`, zone slabs, doors, windows, or `CoopZombiesArenaAuthoringMenu.cs` coordinates.
- Do NOT place ANY object outside the verified South-West pocket `X: [-16.6 .. -10.8]`, `Z: [-14.6 .. -8.8]`.
- Do NOT hand-edit `CZ_Arena_AshCreek.unity` YAML—author purely via Unity Editor C# API and save cleanly.

---

## 3. VERIFIED SAFE SPATIAL POCKET & ARCHITECTURAL VIGNETTE SPECIFICATION

### Safe Placement Pocket Verification
- Courtyard interior: `X: [-17.0 .. +17.0]`, `Z: [-15.0 .. +11.0]`.
- Nearest windows: South Courtyard Window at `(-8.0, 1.4, -15.5)` and West Courtyard Window at `(-17.5, 1.4, -6.0)`.
- Central kiting ring: diameter `14.0m` (`radius = 7.0m`) centered around `(0, 0, -2)`.
- **Approved Showcase Pocket:** **`X: [-16.6 .. -10.8]`**, **`Z: [-14.6 .. -8.8]`**:
  - Clearance to South window (`x = -8`): **`>= 2.8m`** clear!
  - Clearance to West window (`z = -6`): **`>= 2.8m`** clear!
  - Clearance to kiting ring center `(0, 0, -2)`: **`> 12.5m`** clear!

### `CoopLightingShowcaseCornerUtility.cs` Specifications
Create under namespace `LastSignal.CoopZombies.Editor` with:
- `public const string ShowcaseRootName = "Environment_LightingShowcase_Temp";`
- `public const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";`
- `[MenuItem("Last Signal/Coop Zombies/19. Build Lighting Showcase Corner (Pre-Synty Temp)")]`
- `[MenuItem("Last Signal/Coop Zombies/20. Remove Temp Lighting Showcase Corner (SyntyPass Ready)")]`
- `public static GameObject BuildOrUpdateShowcaseInActiveScene()`
- `public static bool RemoveShowcaseInActiveScene()`

Reuse existing URP Lit arena materials (`LP_BunkerConcrete`, `LP_Concrete`, `LP_PlankWood`, `LP_Metal`, `LP_DoorAmber`, `LP_WallDark`, `M_ZombieEyes_HDR_Red`, `LP_Stalker_CyanEye`) to construct **5 targeted lighting-validation vignettes** under `Environment_LightingShowcase_Temp`:

1. **Twin Floor-to-Ceiling Structural Concrete Pillars (`Pillar_SW_A`, `Pillar_SW_B`):**
   - Placed at `(-14.2f, 0f, -11.4f)` and `(-11.4f, 0f, -13.8f)`.
   - Multi-part Synty-like low-poly silhouette: base plinth (`0.78 x 0.34 x 0.78m`), tapered/square concrete shaft (`0.54 x 3.40 x 0.54m`), top capital (`0.76 x 0.28 x 0.76m`), meeting ceiling slab cleanly at `Y = 4.02m`.
   - **Validates:** SSAO floor/ceiling contact creases and sweeping long tactical spotlight shadows.
2. **Slatted Tactical Barricade / Security Grate (`Barricade_SlattedGrate`):**
   - Placed at `(-12.6f, 0f, -10.6f)`, rotated `35°` Y toward Courtyard center.
   - Dark steel outer frame (`1.90m` wide x `1.85m` tall) + 6 vertical/horizontal spaced wooden/steel slats (`0.08m` thick, `0.15m` gaps) + top brace.
   - **Validates:** **P4-S08** shadow bias (`0.025`) & normal bias (`0.18`)—sweeping the flashlight across the grate MUST cast razor-sharp striped venetian-blind shadow bars onto the concrete corner wall with ZERO detached peter-panning gaps!
3. **Stepped Supply Crate Cluster & Reflective Metal Oil Drums (`Props_CrateAndBarrel`):**
   - Placed at `(-15.5f, 0f, -13.5f)`: 3 off-axis stacked low-poly wooden/concrete crates (`0.90m`, `0.68m`, `0.52m`) + 2 metallic drums (`Cylinder`, radius `0.30m`, height `0.95m`, `LP_Metal` glossy smoothness `0.42f`, one upright + one tipped diagonally).
   - **Validates:** Matte concrete vs metallic specular highlight contrast, SSAO contact darkening between stacked boxes, close-range **P2-S04** `SphereCastNonAlloc` beam clamping, and warm **P1-S01** bounce PointLight reflection!
4. **Corner Cable Conduit & Warm Amber Hazard Accent (`Fixture_CornerConduit`):**
   - Vertical steel conduit pipe along `(-16.55f, 0..3.95f, -14.55f)` + junction box + subtle amber warning strip (`LP_DoorAmber`) + tight low-intensity warm accent PointLight (`range = 4.2f, intensity = 1.4f, shadows = None`, excludes ViewModel layer).
   - **Validates:** Warm-vs-cool **P4-S07** `SplitToning` and ACES highlight rolloff beside deep obsidian corner shadow.
5. **Static Horror Silhouette Markers (`TargetSilhouette_Stalker`, `TargetSilhouette_Shambler`):**
   - Non-AI, non-networked static dark low-poly humanoid silhouette props (simple dark concrete/wall-material capsule torso + head + shoulders; standing `1.78m` at `(-15.3f, 0f, -10.2f)` behind the slatted grate, crouched `1.38m` at `(-13.7f, 0f, -13.9f)` beside the crates) with tiny paired HDR eye quads (`LP_Stalker_CyanEye` on Stalker, `M_ZombieEyes_HDR_Red` on Shambler, `shadowCastingMode = Off` on eye quads only).
   - **Validates:** Confirms **P3-S06** dark ambient + **P4-S07** selective HDR Bloom make cyan Stalker eyes and red Zombie eyes pierce the bunker darkness dramatically without illuminating the dark silhouette body until the player's flashlight sweeps over them!

All solid structural props MUST have `ShadowCastingMode.On`, `receiveShadows = true`, and clean `BoxCollider`s. Keep `Environment_LightingShowcase_Temp` at scene root (NOT under `Environment_LowPolyArena`) with `NavMeshModifier` (`ignoreFromBuild = true`) if desired or clean obstacle footprint strictly inside the safe pocket.

---

## 4. REQUIRED AUTOMATED TESTS (`P5_S09_LightingShowcaseCorner_EditModeTests.cs`)
1. `ShowcaseCorner_StaysStrictlyInsideSafeSouthWestPocket_WithWindowClearance`: Opens `CZ_Arena_AshCreek.unity`, invokes `BuildOrUpdateShowcaseInActiveScene()`, asserts EVERY child renderer's world `bounds` stays strictly inside `X: [-17.0 .. -10.2]`, `Z: [-15.0 .. -8.2]`, `Y: [-0.05 .. 4.10]`, and minimum 2D horizontal distance to both nearest window openings `(-8, -15.5)` and `(-17.5, -6)` is `>= 2.0m`.
2. `ShowcaseCorner_EnforcesShadowCasters_AndNonShadowAccentLight`: Asserts pillars, grate slats, and crates all have `ShadowCastingMode.On`, and accent light uses `LightShadows.None` and excludes ViewModel layer.
3. `ShowcaseCorner_IsIdempotent_AndSupportsOneClickRemoval`: Double build produces exact same child count; `RemoveShowcaseInActiveScene()` deletes root cleanly; scene remains saved with showcase active after test.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 5 read-only files + target write files.
2. Implement `CoopLightingShowcaseCornerUtility.cs`, run Menu `19. Build Lighting Showcase Corner (Pre-Synty Temp)` on `CZ_Arena_AshCreek.unity`, and save scene.
3. Create and run `P5_S09`, `P3_S05`, and `S039` EditMode tests -> **100% pass rate, 0 console errors**.
4. Report exact pass counts and STOP before final Sprint P5-S10.
