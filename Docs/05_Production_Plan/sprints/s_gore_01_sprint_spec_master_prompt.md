---
doc_id: LS-PLAN-SGORE01
sprint_id: S-GORE-01
project: Project Last Signal
version: 4.0.0
date: 2026-12-15
language: en
phase: P03
days: 2 Focused Engineering Days (~12-14 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Custom URP Wound Shader & Procedural Jagged Stumps)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-COMBAT-001, REQ-PERF-003, REQ-NET-001, ADR-002, ADR-012]
---

# `S-GORE-01` — Progressive URP Wound Shader, 7-Zone Limb Damage Domain & Jagged Bone/Flesh Stumps (Anti-Lego Foundation)

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Upstream Dependencies:** `S-FEEL-05` (`LocationalHitReactionDomain`), `CoopZombieEyeGlowController`, `CoopPolygonThemeCatalog.asset`.

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission (Eliminating the "Linear Lego Brick" Look)
Runtime mesh slicers produce flat, laser-cut plastic edges, break `SkinnedMeshRenderer` rigs, and cause massive GC spikes. Inspired by **Killing Floor 2's M.E.A.T. system**, `S-GORE-01` replaces binary/linear detachment with an **organic, zero-GC (`0 B/frame`), multi-stage dismemberment foundation**:

1. **Pure C# `OrganicDismembermentDomain.cs`** (`LastSignal.CoopZombies.Domain`):
   - Tracks **7 independent anatomical limb zones** (`Head`, `LeftUpperArm`, `LeftForearm`, `RightUpperArm`, `RightForearm`, `LeftLeg`, `RightLeg`) plus a compact **`ushort` Dismemberment Bitmask** (`2 bytes` total—ready for 4P co-op sync in `S-GORE-02`).
   - **Caliber Kinetic Energy Thresholds:** Distinguishes low-energy rounds (`M9 Tact-9mm` -> progressive tearing, jaw/cranium crack on 1st headshot, full pop on 2nd) from high-energy blasts (`M870 Pump` close-range -> instant hydrostatic head-pop or limb obliteration).
   - **Multi-Stage Head Damage (`HeadIntact -> HeadMangled/HalfJaw -> HeadObliterated`):** Before a pistol pops a head completely, the first heavy headshot can mangle the jaw/face and extinguish **one** glowing eye (`LeftEye` or `RightEye`) while the zombie keeps charging—creating unforgettable survival-horror tension.
2. **Progressive URP Wound & Blood-Tear Shader (`SG_ZombieOrganicWound.shadergraph` / `.shader`):**
   - Custom **URP 17.5.0 Lit** shader (100% SRP Batcher compatible) driven via cached `MaterialPropertyBlock` (`0` material instances created at runtime).
   - Supports **4 simultaneous local-space spherical wound masks** (`_WoundSpheres[4]`: `xyz = localPos`, `w = radius`) perturbed by 3D procedural Voronoi/Simplex noise so bullet wounds tear **irregular, jagged, wet dark-crimson flesh edges** (`Smoothness = 0.88` to glint under the tactical flashlight) *before* a limb ever detaches.
   - Supports an alpha-clip / flesh-rim noise collar around severed joints so transitions into stumps never look like straight lines.
3. **Procedural Jagged Bone & Torn-Flesh Stumps (`CoopJaggedStumpRig.cs`):**
   - When a limb or head severs, the target bone scales cleanly to `0` (`localScale = Vector3.zero`) and a **pre-allocated, irregular jagged stump mesh** (protruding fractured bone splinter + torn wet-flesh collar, procedurally generated once at boot/Editor and pooled) snaps onto the exact parent joint with randomized roll so no two severed limbs look identical.
   - Supports clean **object-pool restoration**: respawning a zombie resets the `ushort` bitmask, restores all bone scales to `Vector3.one`, clears `_WoundSpheres[4]` to `0`, and returns all stumps to the pool (`0 B/frame` GC).

---

### 2. Mathematical Model (`OrganicDismembermentDomain.cs`)

All deterministic damage, energy, and bitmask math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture`).

#### 2.1 Anatomical Bitmask (`ushort` — 16 bits, 2 bytes on wire)
```csharp
[Flags]
public enum DismembermentMask : ushort
{
    None            = 0,
    HeadMangled     = 1 << 0, // Stage 1: Jaw/cranium cracked, 1 eye extinguished
    HeadObliterated = 1 << 1, // Stage 2: Full ballistic head-pop
    LeftForearm     = 1 << 2,
    LeftUpperArm    = 1 << 3, // Implies LeftForearm severed
    RightForearm    = 1 << 4,
    RightUpperArm   = 1 << 5, // Implies RightForearm severed
    LeftLeg         = 1 << 6, // Triggers Crawler transition in S-GORE-02
    RightLeg        = 1 << 7, // Triggers Crawler transition in S-GORE-02
    TorsoEviscerated= 1 << 8  // Deep chest cavity wound mask
}
```

#### 2.2 Caliber Energy & Distance Falloff
Given weapon `baseDismemberEnergy`, distance to target $d$ (meters), and `effectiveRange`:
$$E_{\text{impact}} = E_{\text{base}} \cdot \text{Clamp}\left(1.15 - 0.55 \cdot \frac{d}{\text{effectiveRange}}, 0.40, 1.15\right)$$
- **`M9 Tact-9mm`:** $E_{\text{base}} = 28.0$, `effectiveRange = 20m` (1 headshot -> `HeadMangled`; 2nd headshot -> `HeadObliterated`; limbs require 3–4 focused shots).
- **`M870 Pump` (per pellet, 8 pellets):** $E_{\text{base}} = 22.0$, `effectiveRange = 12m` (point-blank `< 5m` blast delivers `> 160` energy -> instant `HeadObliterated` or instant arm/leg obliteration!).

#### 2.3 Progressive Wound Radius Growth
Each bullet impact writes into the zombie's 4-slot ring buffer of `_WoundSpheres[4]`:
$$R_{\text{wound}} = \text{Clamp}\left(0.065 + 0.0018 \cdot E_{\text{impact}}, 0.07, 0.22\right)\text{ meters}$$
If an impact lands within `0.12m` of an existing wound sphere, it **expands** that sphere's radius by `+0.04m` (capped at `0.26m`) instead of wasting a new slot—making repeated shots visually tear open a larger ragged wound.

---

### 3. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/OrganicDismembermentDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Shaders** | `Assets/LastSignal/Shaders/URP_ZombieOrganicWound.shader` (or ShaderGraph) | Create | URP `17.5.0` Lit, SRP Batcher compatible, `0` pink pixels |
| **Materials** | `Assets/LastSignal/Materials/M_ZombieWound_URPLit.mat`, `M_JaggedStump_WetFlesh.mat`, `M_JaggedStump_Bone.mat` | Create | Wet glossy blood (`Smoothness 0.85–0.90`) |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopOrganicWoundRenderer.cs` | Create | `MaterialPropertyBlock` 4-sphere wound driver (`0 B/frame` GC) |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopJaggedStumpPool.cs` | Create | Procedural jagged bone/flesh stump mesh builder + pool |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopOrganicDismembermentController.cs` | Create | Orchestrates 7-zone HP, bone scaling, stump attachment & partial eye extinguish |
| **Tests** | `Tools/CzDomainVerify/OrganicDismembermentDomainTests.cs`, `CoopOrganicDismembermentPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + Unity PlayMode `0 B/frame` GC |

```csharp
// Namespace: LastSignal.CoopZombies.Domain (NO UnityEngine references)
public enum LimbZone : byte
{
    Head = 0, LeftUpperArm = 1, LeftForearm = 2,
    RightUpperArm = 3, RightForearm = 4, LeftLeg = 5, RightLeg = 6, Torso = 7
}

public readonly struct LimbDamageResult
{
    public readonly DismembermentMask NewlySeveredFlags;
    public readonly DismembermentMask FullMask;
    public readonly bool EnteredHeadMangled;
    public readonly bool EnteredHeadObliterated;
    public readonly bool EnteredLegSevered;
    public readonly float WoundRadiusMeters;
    public readonly bool IsFatalFromDismemberment;
}

public struct OrganicDismembermentState
{
    public DismembermentMask Mask;
    public float HeadHp, LeftArmHp, RightArmHp, LeftLegHp, RightLegHp;

    public void InitializeForArchetype(byte archetypeId);
    public LimbDamageResult ApplyLimbImpact(LimbZone zone, float damage, float dismemberEnergy, float distanceMeters, float effectiveRangeMeters);
    public void Reset(byte archetypeId);
}
```

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO ANTIGRAVITY)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-GORE-01)
You are a Principal Unity URP Shader, Procedural Mesh & Combat Systems Engineer executing **Sprint `S-GORE-01` — Progressive URP Wound Shader, 7-Zone Limb Damage Domain & Jagged Bone/Flesh Stumps** for **Project Last Signal** (`Unity 6000.5.0f1`, `URP 17.5.0`, `CZ_Arena_AshCreek.unity`, Phase `P03`, Target Gate `G3`).

## PROBLEM STATEMENT
Current zombie dismemberment feels like a flat, linear Lego brick detaching with zero progressive tissue tearing, zero jagged bone/flesh stump caps, and no multi-stage head destruction.

## SPRINT MISSION (`S-GORE-01`)
Build the zero-GC (`0 B/frame`) organic dismemberment foundation (Killing Floor 2 M.E.A.T.-inspired):
1. Pure C# `OrganicDismembermentDomain.cs` (`LastSignal.CoopZombies.Domain`): 7-zone limb HP, compact `ushort` `DismembermentMask`, caliber kinetic-energy distance falloff (`M9` progressive vs. `M870` close-range obliteration), and 2-stage head damage (`HeadMangled` -> `HeadObliterated`).
2. Custom URP `17.5.0` Lit Shader (`URP_ZombieOrganicWound.shader`): SRP Batcher compatible, driven via `MaterialPropertyBlock` (`_WoundSpheres[4]`) with 3D procedural noise edges that tear irregular wet dark-crimson flesh (`Smoothness 0.88`) onto zombies *before* limbs sever.
3. `CoopJaggedStumpPool.cs`: Procedurally generates irregular jagged torn-flesh collar + fractured white-bone splinter meshes once in `Awake()` and pools them (`0` runtime allocations).
4. `CoopOrganicDismembermentController.cs`: Scales severed bones to `0`, attaches randomized-roll jagged stumps to parent joints, extinguishes **one** glowing eye on `HeadMangled` and both on `HeadObliterated`, and restores everything cleanly on zombie object-pool recycle.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`, `cz-s001`):** `0` paid assets; **NEVER** add custom scripts or modify vendor files under `Assets/ThirdParty/`. Do NOT use runtime mesh slicers (Ezy-Slice, etc.).
- **Assembly Boundaries:** `OrganicDismembermentDomain.cs` MUST live in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`). Isolate NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()`/`LateUpdate()`. Use `MaterialPropertyBlock` (`Vector4[4]` cached in `Awake()`)—NEVER call `renderer.material` (which leaks material instances).
- **Rendering Budget:** `<= 150` Draw Calls, `0` pink shaders, SRP Batcher compatible.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout branch `feat/s-gore-01-organic-wound-shader-jagged-stumps`.
2. Run Bucket A audits:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect zombie prefabs (`CoopPolygonThemeCatalog.asset`), Humanoid bone hierarchy (`Head`, `LeftUpperArm`, `LeftLowerArm`, `RightUpperArm`, `RightLowerArm`, `LeftUpperLeg`, `RightUpperLeg`), `CoopZombieEyeGlowController.cs`, and zombie hitbox/damage receiver.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
- **WP-01:** Implement `OrganicDismembermentDomain.cs` (`DismembermentMask`, `LimbZone`, `LimbDamageResult`, `OrganicDismembermentState`, caliber energy falloff, 2-stage head logic, archetype HP presets).
- **WP-02:** Author `URP_ZombieOrganicWound.shader` (URP 17.5.0 Lit, `MaterialPropertyBlock` `_WoundSpheres[4]` with 3D noise-perturbed jagged crimson wet flesh edges) and `CoopOrganicWoundRenderer.cs` (4-slot ring buffer that expands nearby wounds).
- **WP-03:** Implement `CoopJaggedStumpPool.cs` (procedural irregular bone-splinter + torn-flesh collar mesh built once at init, pre-warmed pool of `24` stumps, wet glossy URP Lit materials).
- **WP-04:** Implement `CoopOrganicDismembermentController.cs` wiring 7-zone damage -> wound spheres -> bone scale-to-zero -> jagged stump attachment (randomized roll) -> single-eye extinguish on `HeadMangled` & full extinguish on `HeadObliterated`.
- **WP-05:** Guarantee 100% clean zombie object-pool recycle (`Reset()` restores all bone scales to `Vector3.one`, clears `_WoundSpheres`, returns stumps to pool, restores both eyes).
- **WP-06:** Add `OrganicDismembermentDomainTests.cs` (`.NET 9`) and `CoopOrganicDismembermentPlayModeTests.cs` (`0 B/frame` GC, wound sphere merge, stump attach & pool recycle) and run all Bucket A audits.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Report: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if no live Unity Editor.
```