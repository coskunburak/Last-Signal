# MASTER SPRINT PROMPT — F2-S03: URP 17.5 DBuffer Recessed-Normal Bullet Impact Shader & Procedural 512x512 Caliber/Surface Atlases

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
You are a **Principal Unity URP Shader & Technical Art Systems Engineer** working on **Last Signal** (Unity `6000.5.0f1`, URP `17.5.0` Forward+ `m_RenderingMode: 2`, `DecalRendererFeature` active in **DBuffer** mode `technique: 2, surfaceData: 1` -> Albedo + Normal + Smoothness, targeting **macOS Metal** and **Windows D3D11/Vulkan**).

### Why Flat Bullet Stickers Fail Under Synty POLYGON + Flashlight Lighting
On flat-shaded low-poly Synty bunker concrete, metal, and wood walls, a simple black circular PNG decal looks cheap and pasted-on. Because `PC_Renderer.asset` already runs URP **DBuffer Decals (Albedo + Normal + Smoothness)** AND our game is lit dynamically by the player's sweeping tactical flashlight:
- Writing a **carved concave Normal Map** directly into the URP DBuffer causes the tactical flashlight beam to shade the interior far rim brightly while casting deep pit shadow across the near rim—creating an unmistakable **3D carved bullet crater** on a completely flat 2-triangle wall!
- Writing per-surface **Smoothness** (matte powdered concrete dust `0.12`, exposed gleaming sheared steel rim `0.88`, rough splintered wood `0.18`, glossy cracked glass `0.94`) makes metal bullet dents catch bright metallic glints while concrete craters read like raw pulverized stone!
- Adding a real-time cooling **Emissive / Hot-Glow Pass (`_HeatGlowIntensity`, `_HeatGlowColor`)** causes fresh rifle hits on steel, `IncendiaryBurn` shots, and `Arc-Relay Disruptor` scorch marks to glow orange-amber or cyan-blue for `0.6–1.8 seconds` before cooling into blackened charred craters!

### Sprint F2-S03 Deliverables
1. **Custom URP 17.5 DBuffer + Forward Emissive + ScreenSpace Fallback Shader:**
   - `Assets/LastSignal/Shaders/VFX/Ballistics/LS_BulletImpact_DBuffer.shader` (`"LastSignal/VFX/Ballistics/BulletImpactDBuffer"`).
2. **Deterministic Procedural Texture & Material Authoring Utility (`CoopBulletImpactAuthoringMenu.cs`):**
   - Generates **4 crisp `512x512` 2x2 Albedo+Alpha atlases** + **4 matching `512x512` 2x2 Normal+Height/Roughness atlases** under `Assets/LastSignal/Resources/VFX/Ballistics/`:
     1. **`Concrete`** (`T_LS_BulletImpact_Concrete_Albedo2x2.png` + `_Normal2x2.png`): 4 distinct jagged spalled concrete craters (pistol pit, rifle crater, magnum star-crack, heavy spall) with light powdered concrete rim + dark deep pit core + radial hairline cracks.
     2. **`Metal`** (`T_LS_BulletImpact_Metal_Albedo2x2.png` + `_Normal2x2.png`): 4 distinct metal dents/pierce holes with bright peeled-steel beveled lip, dark punched core, and heat-blued outer scorch ring.
     3. **`Wood`** (`T_LS_BulletImpact_Wood_Albedo2x2.png` + `_Normal2x2.png`): 4 distinct fibrous splintered wood punctures with directional wood-grain tears and exposed pale inner splinters around dark holes.
     4. **`ShotgunBlast_And_ArcScorch`** (`T_LS_BulletImpact_Special_Albedo2x2.png` + `_Normal2x2.png`):
        - Tiles `0` & `1`: **M870 Pump Close-Range Shredded ("Saçaklı") Blast Craters** (irregular overlapping multi-pellet gouged center + radial concrete/wood tear fingers + scattered pellet pockmarks!).
        - Tile `2`: **Elongated Ricochet Gouge Trench** (directional skimming scrape for grazing metal/concrete ricochets!).
        - Tile `3`: **Arc-Relay Disruptor / Incendiary Charred Scorch Crater** (blackened soot halo + glowing molten core mask in alpha/height!).
   - Generates 5 pre-configured URP Decal Material templates (`M_LS_BulletImpact_Concrete`, `_Metal`, `_Wood`, `_SpecialBlast`, `_GlassCrack`).
3. **Zero-GC Asset Cache (`CoopBulletImpactAssetLibrary.cs`):** Loads and caches all atlases, shader, and template materials once per session via `Resources` (reset cleanly on Domain Reload disabled!).

---

## 2. STRICT ANTIGRAVITY TOKEN-EFFICIENCY & FILE SCOPE MANIFEST

### READ-ONLY CONTEXT (Load ONLY these 5 files)
1. `Assets/LastSignal/Settings/Rendering/PC_Renderer.asset`
2. `Assets/LastSignal/Shaders/VFX/Blood/LS_BloodDecal_WetDrip.shader` *(or URP `Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl` & `DecalInput.hlsl` to match exact Unity 6000.5 URP 17.5 DBuffer macros!)*
3. `Assets/LastSignal/Scripts/CoopZombies/Domain/WeaponImpactCaliberDomain.cs`
4. `Assets/LastSignal/Scripts/CoopZombies/Domain/BallisticMaterialPhysicsDomain.cs`
5. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS033LightingAuthoringMenu.cs` *(for Editor menu convention only)*

### TARGET WRITE FILES (Authorized Creations / Modifications ONLY)
1. `Assets/LastSignal/Shaders/VFX/Ballistics/LS_BulletImpact_DBuffer.shader` *(CREATE)*
2. `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopBulletImpactAuthoringMenu.cs` *(CREATE — Menu `22. Build Recessed Bullet Impact Atlases & DBuffer Materials`)*
3. `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopBulletImpactAssetLibrary.cs` *(CREATE — zero-GC cached asset loader)*
4. `Assets/LastSignal/Resources/VFX/Ballistics/*.png` & `*.mat` *(GENERATED via Unity MCP executing Menu `22`!)*
5. `Assets/LastSignal/Scripts/Tests/CoopZombies/F2_S03_BulletImpactShaderAndAtlas_EditModeTests.cs` *(CREATE)*

### EXPLICITLY FORBIDDEN / DO NOT OPEN OR MODIFY
- Do NOT create `CoopBulletImpactDecalPool.cs` yet (reserved for Sprint **F2-S04**).
- Do NOT modify `CoopBallisticsResolver.cs`, `CoopBallisticProjectilePool.cs`, `CoopVfxPoolManager.cs`, or `CZ_Arena_AshCreek.unity`.
- Do NOT open `Assets/ThirdParty/**`.

---

## 3. DETAILED TECHNICAL SPECIFICATIONS

### 3.1 `LS_BulletImpact_DBuffer.shader` (`"LastSignal/VFX/Ballistics/BulletImpactDBuffer"`)
Must be 100% SRP Batcher compatible (`CBUFFER_START(UnityPerMaterial)`) and compile with **0 errors & 0 warnings on macOS Metal + D3D11**:

```hlsl
Properties
{
    _BaseMap("Impact Albedo + Alpha (2x2 Atlas)", 2D) = "white" {}
    _NormalMap("Carved Crater Normal Map (2x2 Atlas)", 2D) = "bump" {}
    _MaskMap("R:Smoothness G:EmissiveCoreMask B:CavityAO A:Unused", 2D) = "white" {}
    _BaseColor("Surface Tint", Color) = (1.0, 1.0, 1.0, 1.0)
    _NormalStrength("Carved Depth Normal Strength", Range(0.0, 3.0)) = 1.45
    _SmoothnessMin("Pit/Dust Smoothness", Range(0.0, 1.0)) = 0.12
    _SmoothnessMax("Rim/Sheared Metal Smoothness", Range(0.0, 1.0)) = 0.85
    [HDR] _HeatGlowColor("Hot Ember / Arc Glow Color", Color) = (2.8, 0.95, 0.25, 1.0)
    _HeatGlowIntensity("Active Cooling Glow (0..1)", Range(0.0, 2.0)) = 0.0
    _AlphaCutoff("Edge Alpha Cutoff", Range(0.001, 0.5)) = 0.03
    _Opacity("Overall Opacity", Range(0.0, 1.0)) = 0.98
    [HideInInspector] _DrawOrder("Draw Order", Range(-50, 50)) = 5
    [HideInInspector] _DecalMeshBiasType("Decal Mesh Bias Type", Float) = 0
    [HideInInspector] _DecalMeshDepthBias("Decal Mesh Depth Bias", Float) = 0
    [HideInInspector] _DecalMeshViewBias("Decal Mesh View Bias", Float) = 0
    [HideInInspector] _DecalAngleFadeSupported("Decal Angle Fade Supported", Float) = 1
}
```

#### Mandatory 3 Passes in `LS_BulletImpact_DBuffer.shader`
1. **Pass 1 — `Name "DBufferProjector"` (`Tags { "LightMode" = "DBufferProjector" }`):**
   - Writes **Albedo** (darkened inside the crater via `CavityAO` from `_MaskMap.b` so the pit reads deep and dark even under direct flashlight!), **Carved World Normal** (unpacked from `_NormalMap` via `UnpackNormalScale(..., _NormalStrength)` and transformed cleanly through projector tangent basis!), and **Per-Pixel Smoothness** (`lerp(_SmoothnessMin, _SmoothnessMax, mask.r)`) into URP's DBuffer MRTs (`_DBUFFER_MRT1/2/3`).
   - Strictly honors URP `DecalProjector.uvScale`, `uvBias` (2x2 atlas tiling!), `fadeFactor` (smooth lifetime fade-out!), and angle-fade so impacts never smear across 90° edges!
2. **Pass 2 — `Name "DecalProjectorForwardEmissive"` (`Tags { "LightMode" = "DecalProjectorForwardEmissive" }`):**
   - **Why this pass matters:** URP DBuffer passes do NOT output HDR Emissive directly! URP runs `DecalProjectorForwardEmissive` right after lighting so glowing orange metal impacts, incendiary shots, and cyan `Arc-Relay Disruptor` scorches radiate genuine **HDR Bloom** in dark bunker corridors while `_HeatGlowIntensity` cools down to `0` over `0.6–1.8s`!
   - When `_HeatGlowIntensity <= 0.001`: early-clip (`clip(-1)`) so cool craters pay near-zero cost!
   - Otherwise outputs additive `Blend One One`, `ZWrite Off`, `ZTest Greater`, `Cull Front`: `half3 emissive = _HeatGlowColor.rgb * (mask.g * _HeatGlowIntensity * projectorFadeFactor);`!
3. **Pass 3 — `Name "DecalScreenSpaceProjector"` (`Tags { "LightMode" = "DecalScreenSpaceProjector" }`):**
   - Clean fallback for Mobile/ScreenSpace Decal rendering (`Blend SrcAlpha OneMinusSrcAlpha`).

---

### 3.2 Procedural 512x512 2x2 Surface Atlas Generator (`CoopBulletImpactAuthoringMenu.cs`)
Menu command: **`[MenuItem("Last Signal/Coop Zombies/22. Build Recessed Bullet Impact Atlases & DBuffer Materials")]`**

Generate 4 deterministic `512x512` 2x2 atlas triplets (`Albedo`, `Normal`, `Mask`) + 1 `Glass` crack atlas (`512x512` 2x2):
- **Strict 6-Pixel Zero Border** around every `256x256` quadrant (zero atlas bleed under mipmapping/bilinear filtering!).
- **Analytical Height-to-Normal Map Generation:** For every procedural crater, compute an explicit `float height[256*256]` surface relief field (raised spall/peeled-metal rim `+0.35`, deep concave bullet pit `-1.0`, sharp radial crack crevices `-0.45`, wood grain splinters), then derive a crisp Sobel/central-difference tangent-space Normal Map `(dx, dy, 1).normalized * 0.5 + 0.5`!
  - **Concrete Atlas (`Concrete_2x2`):**
    - Tile 0: Small 9mm/SMG pitted chip (tight dark center + dusty light-grey pulverized concrete collar + 3 short cracks).
    - Tile 1: 5.56 Rifle sharp spall crater (wider fractured concrete lip + deeper pit + 5 jagged radial cracks).
    - Tile 2: .357 / MK14 heavy star-cracked crater (deep asymmetric cavity + 7 long spider-web cracks + wide dust ring).
    - Tile 3: Cumulative spall / rebar-exposed plaster-concrete chunk-out (for 3+ stacked hits!).
  - **Metal Atlas (`Metal_2x2`):**
    - Tile 0: Small bright dimple dent (no full pierce, shiny scraped steel rim `Smoothness = 0.88`, dark recessed center).
    - Tile 1: Clean rifle punch-hole (dark void core + outward-curled bright metallic burr + subtle heat-blued outer ring + `Mask.g` hot rim!).
    - Tile 2: Heavy magnum/7.62 tear-through (asymmetric jagged metal petals + dark soot + strong `Mask.g` glowing rim).
    - Tile 3: Shallow metallic deflection scuff (bright metallic scratch streak).
  - **Wood Atlas (`Wood_2x2`):**
    - Tiles 0–3: Elongated directional wood-grain splinter punctures (vertical/horizontal grain striations in height map, exposed pale tan fresh wood fibers bordering dark splintered hole, low smoothness `0.18`).
  - **Special Blast & Scorch Atlas (`Special_2x2`):**
    - **Tiles 0 & 1 — M870 Pump Close-Range Shredded ("Saçaklı") Blast Craters:** Large ragged multi-lobed torn core (`r ~ 0.35..0.55` of tile) surrounded by 5–7 jagged tearing fingers + 6–9 satellite buckshot pockmarks + wide radial fracture cracks! Looks genuinely torn apart rather than a clean circle!
    - **Tile 2 — Elongated Ricochet Gouge Trench:** Long directional skimming scrape (`u` narrow, `v` spanning `0.12..0.88`) with a deep starting entry notch tapering to a shallow bright exit scratch + hot rim mask!
    - **Tile 3 — Arc-Relay Disruptor / Incendiary Scorch Crater:** Heavy blackened radial soot halo + molten cracked core encoded strongly into `Mask.g` so `_HeatGlowColor` (cyan for Arc, ember-orange for Incendiary) illuminates the cracks vividly in darkness!
  - **Glass Crack Atlas (`Glass_2x2`):**
    - 4 distinct spider-web shattered glass impact stars (bright white-cyan specular fracture rings, `Smoothness = 0.94`, subtle dark entry pinhole).

Configure `TextureImporter` cleanly:
- `_Albedo2x2.png`: `sRGBTexture = true`, `alphaIsTransparency = true`, `wrapMode = Clamp`, `mipmapEnabled = true`.
- `_Normal2x2.png`: `textureType = TextureImporterType.NormalMap`, `sRGBTexture = false`, `wrapMode = Clamp`, `mipmapEnabled = true`.
- `_Mask2x2.png`: `sRGBTexture = false` (linear data!), `wrapMode = Clamp`, `mipmapEnabled = true`.

---

### 3.3 `CoopBulletImpactAssetLibrary.cs` (Zero-GC Cached Loader)
- Loads and caches `LS_BulletImpact_DBuffer` shader + all 5 template materials (`Concrete`, `Metal`, `Wood`, `SpecialBlast`, `Glass`) via `Resources.Load<Material>` once on first use, cleared in `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`.
- Exposes `CreateCoolingEmissiveMaterialInstance(string name, BallisticSurfaceKind surface, bool isSpecialBlast)` for the 16 pre-warmed cooling-glow slots in Sprint F2-S04, plus fallback to `Shader Graphs/Decal` if resources are ever stripped.

---

## 4. REQUIRED AUTOMATED TESTS (`F2_S03_BulletImpactShaderAndAtlas_EditModeTests.cs`)
1. `BulletImpactDBufferShader_CompilesWithZeroErrors_AndExposesAllProperties`: Verifies `Shader.Find("LastSignal/VFX/Ballistics/BulletImpactDBuffer")` is supported with `ShaderUtil.ShaderHasError == false` and all properties (`_BaseMap`, `_NormalMap`, `_MaskMap`, `_NormalStrength`, `_HeatGlowColor`, `_HeatGlowIntensity`) exist.
2. `AllFiveProceduralImpactAtlases_ExistAt512x512_WithValidNormalAndLinearImporters_AndZeroTileBorders`: Verifies all `Albedo`, `Normal` (`TextureImporterType.NormalMap`), and `Mask` (`sRGBTexture == false`) atlases exist at `512x512`, have non-zero pixel content in all 4 quadrants, and maintain strict 4-pixel zero borders around every tile!
3. `AllFiveTemplateDecalMaterials_BindValidShaderAndTextures`: Verifies `M_LS_BulletImpact_Concrete/Metal/Wood/SpecialBlast/Glass` bind `BulletImpactDBuffer` with non-null `_BaseMap`, `_NormalMap`, and `_MaskMap`.

---

## 5. EXECUTION PROTOCOL & EXIT GATE
1. Read ONLY the 5 read-only context files (+ URP `DBuffer.hlsl`/`DecalInput.hlsl` if verifying macro signatures).
2. Author `LS_BulletImpact_DBuffer.shader`, `CoopBulletImpactAuthoringMenu.cs`, `CoopBulletImpactAssetLibrary.cs`, and `F2_S03_BulletImpactShaderAndAtlas_EditModeTests.cs`.
3. Refresh via Unity MCP -> confirm **0 C# errors, 0 Metal/URP shader errors/warnings**.
4. Execute Menu `22. Build Recessed Bullet Impact Atlases & DBuffer Materials` via Unity MCP.
5. Run `F2_S03_BulletImpactShaderAndAtlas_EditModeTests` via Unity MCP Test Runner -> **100% pass rate**. Report exact results and STOP before F2-S04.
