---
doc_id: LS-PLAN-SCHAR01
sprint_id: S-CHAR-01
project: Project Last Signal
version: 4.0.0
date: 2026-12-13
language: en
phase: P03
days: 2 Focused Engineering Days (~10-12 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — CC0 wrad-arms + com.unity.animation.rigging)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-ART-001, REQ-PERF-003, ADR-002, ADR-012, D-001]
---

# `S-CHAR-01` — 1P ViewModel Rig, URP Overlay Camera & Weapon Socket Two-Bone IK

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)
> **Prerequisites:** `com.unity.animation.rigging` installed via UPM · `wrad-arms` (CC0) imported under `Assets/ThirdParty/WradArms/`

---

## PART A — NORMATIVE SPRINT SPECIFICATION

### 1. Executive Sprint Mission
Eliminate the floating weapon prototype by establishing a production-grade **First-Person (1P) ViewModel Rig** rendered through a dedicated **URP 17.5.0 Overlay Camera** (zero wall-clipping), with `com.unity.animation.rigging` **Two-Bone IK** binding both hands and elbow hints to standardized weapon sockets (`RightHandGrip`, `LeftHandGrip`, `MagazinePivot`, `Muzzle`, `AdsPivot`) resolved via `CoopPolygonThemeCatalog.asset`.

### 2. Technical Architecture & File Ownership
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `WeaponSocketId.cs` (enum/contract) | Create | `"noEngineReferences": true`, `"references": []` |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `WeaponSocketAuthoring.cs`, `CoopViewModelRigController.cs`, `CoopViewModelCameraBinder.cs` | Implement / Wire | Zero `UnityEngine.Input.`, `#if LS_HAS_NGO` isolated |
| **Config & Prefabs** | `CoopPolygonThemeCatalog.asset`, `PF_ViewModel_Arms_CC0.prefab` | Update / Create | Zero hardcoded paths (`D-001`) |
| **Verification (`LastSignal.CoopZombies.Tests`)** | `SChar01_ViewModelRigPlayModeTests.cs` | Add / Execute | `0 B/frame` GC assertion + EditMode/PlayMode |
| **Vendor Assets (`Assets/ThirdParty/WradArms/`)** | Read-only CC0 FBX/Materials | **NO CUSTOM SCRIPTS** | Preserve `.meta` GUIDs verbatim |

### 3. Authoritative C# Contract
```csharp
// Namespace: LastSignal.CoopZombies.Runtime
public sealed class WeaponSocketAuthoring : MonoBehaviour
{
    public Transform RightHandGrip;
    public Transform LeftHandGrip;
    public Transform RightElbowHint;
    public Transform LeftElbowHint;
    public Transform MagazinePivot;
    public Transform MuzzlePivot;
    public Transform AdsPivot;
}

public sealed class CoopViewModelRigController : MonoBehaviour
{
    public void BindWeaponSockets(WeaponSocketAuthoring weaponSockets);
    public void SetViewModelVisible(bool visible);
}
```

### 4. Granular Work Packages (`WP-01` – `WP-06`)
- **`WP-01` — URP 17.5.0 Overlay Camera & `ViewModel` Layer Setup:** Configure dedicated `ViewModel` layer, exclude it from the Base Camera culling mask, and attach a child URP Overlay Camera (`Clear Depth`, tuned FOV `~60-65°`, near clip `0.01`) to the local player camera stack in `CZ_Arena_AshCreek.unity`.
- **`WP-02` — `WeaponSocketAuthoring` & `M9 Tact-9mm` Socket Binding:** Author `WeaponSocketAuthoring.cs` and attach exact grip, elbow hint, magazine, muzzle, and ADS transforms to `M9 Tact-9mm` and secondary weapon prefabs.
- **`WP-03` — `CoopPolygonThemeCatalog` 1P Arms Registration:** Wrap `wrad-arms` FBX into `PF_ViewModel_Arms_CC0.prefab` under `Assets/LastSignal/Prefabs/ViewModel/` (URP Lit/Simple Lit materials, `ViewModel` layer) and register it in `CoopPolygonThemeCatalog.asset` (`D-001`).
- **`WP-04` — Zero-GC Two-Bone IK Rigging:** Configure `RigBuilder` + `TwoBoneIKConstraint` (Left & Right Arm) on the 1P arms prefab. Wire `CoopViewModelRigController.BindWeaponSockets()` to snap IK targets/hints using cached `Transform` references (`Awake()`), with `0 B/frame` GC in `LateUpdate()`.
- **`WP-05` — 2-Slot Weapon Swap & Local-Only Visibility Guard:** Hook into `CoopWeaponLoadout` slot swap events so switching between Slot 1 and Slot 2 cleanly rebinds IK targets; ensure remote players (`#if LS_HAS_NGO` `!IsOwner`) disable the 1P ViewModel and Overlay Camera completely.
- **`WP-06` — Automated Verification & Bucket A/B Audits:** Author `SChar01_ViewModelRigPlayModeTests.cs` validating socket binding, slot swap rebinding, wall-clipping camera stack config, and `0 B/frame` steady-state GC.

### 5. Performance & Verification Budgets
- **Steady-State GC:** `0 B / frame` in `Update()` / `LateUpdate()`.
- **Draw Calls:** `<= 150` total scene budget; 1P arms use shared URP Lit/Simple Lit material (SRP Batcher compatible, `0` pink shaders).
- **Bucket A:** `cz-s001`, `cz-s002`, `.NET 9 CzDomainVerify` -> `100% PASS`.
- **Bucket B:** Unity `6000.5.0f1` EditMode + `SChar01_ViewModelRigPlayModeTests.cs` -> `0` errors, `0` warnings.

---

## PART B — PRODUCTION-LEVEL MASTER PROMPT (COPY-PASTE TO CODING AGENT)

```markdown
# ROLE & MISSION — PROJECT LAST SIGNAL (SPRINT S-CHAR-01)
You are a Principal Unity Rendering, Rigging & Systems Engineer executing **Sprint `S-CHAR-01` — 1P ViewModel Rig, URP Overlay Camera & Weapon Socket Two-Bone IK** for **Project Last Signal** (Phase `P03`, Target Gate `G3`).

Your mission is to replace the floating 1P weapon with a production-grade **First-Person ViewModel Rig** featuring:
1. Dedicated **URP 17.5.0 Overlay Camera** on a `ViewModel` layer (zero wall-clipping).
2. Standardized `WeaponSocketAuthoring` (`RightHandGrip`, `LeftHandGrip`, `RightElbowHint`, `LeftElbowHint`, `MagazinePivot`, `MuzzlePivot`, `AdsPivot`) on `M9 Tact-9mm` and secondary weapons.
3. CC0 1P arms (`Assets/ThirdParty/WradArms/`) wrapped in `PF_ViewModel_Arms_CC0.prefab` and resolved strictly via `CoopPolygonThemeCatalog.asset` (`D-001`).
4. `com.unity.animation.rigging` **Two-Bone IK** binding both hands to active weapon sockets with clean 2-slot weapon swap rebinding and `0 B/frame` steady-state GC.

# 1. NON-NEGOTIABLE GUARDRAILS
- **Engine:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · **New Input System ONLY** (`activeInputHandler: 1`).
- **Asset-Free-First (`ADR-012`):** `0` paid POLYGON assets before `G3`. **NO CUSTOM SCRIPTS** under `Assets/ThirdParty/`. Preserve all `.meta` GUIDs verbatim.
- **Assembly Boundaries:** `LastSignal.CoopZombies.Domain` is Pure C# (`noEngineReferences: true`). `LastSignal.CoopZombies.Runtime` has zero `UnityEngine.Input.` calls and isolates NGO 2.x behind `#if LS_HAS_NGO`.
- **Zero-Alloc Steady State (`REQ-PERF-003`):** `0 B/frame` GC in `Update()` / `LateUpdate()`. Cache all references in `Awake()`. No LINQ, no `GetComponent` in tick loops.
- **Teardown Safety:** Unsubscribe all weapon swap events in `OnDisable()` / `OnNetworkDespawn()`.

# 2. MANDATORY PRE-FLIGHT ENTRY AUDIT
1. Create/checkout feature branch `feat/s-char-01-1p-viewmodel-rig-ik`.
2. Run Bucket A baseline audits and confirm `PASS`:
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`
3. Verify `com.unity.animation.rigging` is present in `Packages/manifest.json` and inspect `Assets/ThirdParty/WradArms/`, `CoopPolygonThemeCatalog.asset`, and existing weapon prefabs.

# 3. SEQUENTIAL WORK PACKAGES (`WP-01` – `WP-06`)
Execute in strict order:
- **WP-01:** Set up `ViewModel` layer and URP Overlay Camera (`CoopViewModelCameraBinder.cs`) on the local player camera stack; ensure Base Camera excludes `ViewModel` layer.
- **WP-02:** Implement `WeaponSocketAuthoring.cs` and wire all 7 socket transforms on `M9 Tact-9mm` and existing weapon prefabs.
- **WP-03:** Create `PF_ViewModel_Arms_CC0.prefab` under `Assets/LastSignal/Prefabs/ViewModel/` using URP Lit/Simple Lit materials and register it in `CoopPolygonThemeCatalog.asset`.
- **WP-04:** Implement `CoopViewModelRigController.cs` driving `TwoBoneIKConstraint` (Left & Right Arm) via `BindWeaponSockets(WeaponSocketAuthoring)` with `0 B/frame` GC.
- **WP-05:** Wire 2-slot weapon swap events to dynamically rebind IK targets; ensure remote players (`#if LS_HAS_NGO` `!IsOwner`) disable the 1P ViewModel and Overlay Camera.
- **WP-06:** Add `SChar01_ViewModelRigPlayModeTests.cs` verifying socket binding, slot swap, and `0 B/frame` GC; run all Bucket A audits post-implementation.

# 4. OUTPUT & REPORTING FORMAT (`REQ-GOV-001`)
Provide: (1) Changed/Created file paths, (2) `WP-01`–`WP-06` checklist, (3) Bucket A exact CLI outputs, and (4) Bucket B marked `OWNER_VERIFICATION_REQUIRED` if live Unity Editor is unavailable (NEVER fabricate Test Runner results).
```