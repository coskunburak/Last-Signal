---
doc_id: LS-PLAN-SCHAR03
sprint_id: S-CHAR-03
project: Project Last Signal
version: 4.0.0
date: 2026-12-13
language: en
phase: P03
days: 2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — CC0/Free Humanoid + Mixamo Animations)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-ART-001, REQ-PERF-003, ADR-012, D-001]
---

# `S-CHAR-03` — 3P Humanoid Character, Upper-Body Aim Pitch IK & Shadow Parity

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Prerequisites:** `S-CHAR-02` signed off · Free Humanoid 3P character & Mixamo Humanoid clips imported under `Assets/ThirdParty/`.

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Build the **Third-Person (3P) Full-Body Humanoid Character** visible to co-op teammates (and casting the local player's ground shadow via `ShadowCastingMode.ShadowsOnly`), featuring an **8-way Locomotion BlendTree**, **Upper-Body Avatar Mask** (Pistol/Rifle/Reload/Melee), **Spine/Head Aim Pitch IK** (`MultiAimConstraint`), **3P World Weapon Socket IK**, and **Downed/Revive** states—resolved via `CoopPolygonThemeCatalog.asset` for zero-code POLYGON replacement post-`G3`.

### 2. Technical Architecture & File Ownership
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopThirdPersonRigController.cs`, `CoopCharacterVisibilityController.cs` | Implement / Wire | Zero `UnityEngine.Input.`, `#if LS_HAS_NGO` isolated |
| **Animation & Prefabs** | `AC_Survivor_3P.controller`, `Mask_UpperBody.mask`, `PF_Survivor_3P_CC0.prefab` | Create / Wire | Humanoid Avatar retargetable to Synty POLYGON (`D-001`) |
| **Config** | `CoopPolygonThemeCatalog.asset` | Update | Register 3P survivor prefab & 3P world weapon anchors |
| **Verification (`LastSignal.CoopZombies.Tests`)** | `SChar03_ThirdPersonRigPlayModeTests.cs` | Add / Execute | Local vs Remote visibility + `0 B/frame` GC |

### 3. Authoritative C# Contract
```csharp
// Namespace: LastSignal.CoopZombies.Runtime
public sealed class CoopThirdPersonRigController : MonoBehaviour
{
    public void ApplyLocomotion(float moveX, float moveY, bool isSprinting, bool isCrouching, bool isGrounded);
    public void ApplyUpperBodyState(float aimPitchDegrees, int weaponArchetype, bool isAds, bool isDowned, bool isReviving);
    public void TriggerFire();
    public void TriggerReload();
    public void TriggerMelee();
}

public sealed class CoopCharacterVisibilityController : MonoBehaviour
{
    public void ConfigureForLocalOwner(bool isLocalOwner);
}
```

### 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` — 3P Humanoid Prefab & `CoopPolygonThemeCatalog` Binding:** Wrap the free Humanoid character into `PF_Survivor_3P_CC0.prefab` (URP Lit/Simple Lit materials, SRP Batcher compatible) and register it in `CoopPolygonThemeCatalog.asset`.
- **`WP-02` — Base Layer 8-Way Locomotion, Crouch & Downed/Revive States:** Build `AC_Survivor_3P.controller` Base Layer with 2D Freeform Directional BlendTree (`MoveX`, `MoveY`), Sprint, Crouch, Jump/Airborne, Downed/Crawling, and Reviving states using pre-hashed `Animator.StringToHash` IDs.
- **`WP-03` — Upper-Body Avatar Mask & 3P World Weapon IK:** Create `Mask_UpperBody.mask` (Spine, Chest, Arms, Head) for Pistol/Rifle idle, Reload, and Melee overrides; bind 3P world weapon to the right hand socket and Left Hand via `TwoBoneIKConstraint`.
- **`WP-04` — Spine & Head Aim Pitch IK (`MultiAimConstraint`):** Add `MultiAimConstraint` on UpperChest/Head targeting a pitch-driven aim transform so teammates visually see exact vertical aim direction (looking up at roofs or down at Crawlers).
- **`WP-05` — Local vs. Remote Visibility & Shadow Parity (`CoopCharacterVisibilityController`):** When `isLocalOwner == true`: enable 1P ViewModel + Overlay Camera, set all 3P `SkinnedMeshRenderer`/`MeshRenderer` components to `ShadowCastingMode.ShadowsOnly` (zero self-clipping, full ground shadow). When `isLocalOwner == false`: disable 1P ViewModel, set 3P meshes to `ShadowCastingMode.On`.
- **`WP-06` — Automated Verification:** Author `SChar03_ThirdPersonRigPlayModeTests.cs` verifying local `ShadowsOnly` parity, remote full visibility, Animator hash caching (`0 B/frame` GC), and clean `OnDisable()` teardown.

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO CODING AGENT)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-CHAR-03)
You are a Principal Unity Character Rigging & Animation Engineer executing **Sprint `S-CHAR-03` — 3P Humanoid Character, Upper-Body Aim Pitch IK & Shadow Parity** for **Project Last Signal** (Phase `P03`, Target Gate `G3`).

Your mission is to implement the **Third-Person (3P) Humanoid Character** for co-op teammates and local shadow casting:
1. `PF_Survivor_3P_CC0.prefab` (Humanoid Avatar, URP Lit/Simple Lit) registered in `CoopPolygonThemeCatalog.asset` (`D-001`).
2. `AC_Survivor_3P.controller` with Base Layer (8-way BlendTree, Sprint, Crouch, Downed/Crawling, Reviving) and Upper-Body Avatar Mask (`Mask_UpperBody.mask` for Pistol/Rifle/Reload/Melee).
3. `com.unity.animation.rigging` **Multi-Aim Constraint** (Spine/Head vertical Aim Pitch) + **Two-Bone IK** for 3P world weapon grip.
4. `CoopCharacterVisibilityController.cs` enforcing `ShadowCastingMode.ShadowsOnly` for Local Owner (with 1P ViewModel active) and full 3P visibility for Remote Teammates (with 1P ViewModel disabled).

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`):** `0` paid POLYGON assets before `G3`. **NO CUSTOM SCRIPTS** under `Assets/ThirdParty/`. Preserve `.meta` GUIDs verbatim.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()` / `LateUpdate()`. Use `static readonly int` `Animator.StringToHash(...)` for every parameter; cache all `Renderer` arrays in `Awake()`.
- **Assembly Boundaries:** Zero `UnityEngine.Input.` calls; isolate NGO 2.x behind `#if LS_HAS_NGO`.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout feature branch `feat/s-char-03-3p-humanoid-ik`.
2. Run Bucket A baseline audits and confirm `PASS`:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Inspect imported 3P character and Mixamo Humanoid clips under `Assets/ThirdParty/` and `CoopPolygonThemeCatalog.asset`.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
Execute in strict order:
- **WP-01:** Create `PF_Survivor_3P_CC0.prefab` under `Assets/LastSignal/Prefabs/Characters/` and register in `CoopPolygonThemeCatalog.asset`.
- **WP-02:** Build `AC_Survivor_3P.controller` Base Layer (8-way locomotion, Sprint, Crouch, Downed, Reviving) and `CoopThirdPersonRigController.cs` with cached Animator hashes.
- **WP-03:** Build `Mask_UpperBody.mask` Upper-Body layer + 3P world weapon hand socket & Left-Hand `TwoBoneIKConstraint`.
- **WP-04:** Wire `MultiAimConstraint` for Spine/Head vertical Aim Pitch tracking.
- **WP-05:** Implement `CoopCharacterVisibilityController.cs` (`ShadowsOnly` for Local Owner vs. full 3P for Remote Teammates) integrated with `CoopViewModelRigController`.
- **WP-06:** Add `SChar03_ThirdPersonRigPlayModeTests.cs` validating visibility parity and `0 B/frame` GC; run all Bucket A audits post-implementation.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Provide: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, and (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if live Unity Editor is unavailable.
```