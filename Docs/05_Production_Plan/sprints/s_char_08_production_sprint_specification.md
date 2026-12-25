---
doc_id: LS-PLAN-SCHAR08
sprint_id: S-CHAR-08
project: Project Last Signal
version: 4.0.0
date: 2026-12-17
language: en
phase: P03
days: 3 Focused Engineering Days (~18-24 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Synty POLYGON Starter Pack FREE in Assets/ThirdParty/)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-CHAR-001, REQ-COMBAT-001, REQ-NET-001, REQ-PERF-001, REQ-PERF-002, REQ-PERF-003, REQ-UI-001, REQ-GOV-001, ADR-001, ADR-002, ADR-008, ADR-012, D-001, D-002]
---

# `S-CHAR-08` — Unified Synty 1P ViewModel Rig (Blender Extraction + `Animation Rigging` 4-Socket IK) & 3P Tactical Grip Micro-Calibration

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · `com.unity.animation.rigging` · Blender `4.5.3 LTS` (`/Applications/Blender.app/Contents/MacOS/Blender`) · Pure C# Domain (`noEngineReferences: true`) · NGO 2.x (`#if LS_HAS_NGO`)
> **Upstream Dependencies:** `S-CHAR-07` / `S-CHAR-07.3` (`CoopTacticalAnimationRigDriver`, `CoopWeaponSocketProfile`, `CoopDualRigVisibilityController`, `CoopDualRigFlashlightRouter`, `CoopCameraStackConfigurator`), `S-CHAR-05.1` (`HeadBobPivot`, `CoopProceduralViewModelAnimator`), `CoopPolygonThemeCatalog.asset` (`D-001`).

---

## 1. Executive Sprint Mission & Visual Consistency Diagnosis

### 1.1 Current State & Remaining Visual Gaps
Following `S-CHAR-07.3`, the 3D Synty operator now stands upright with zero Console errors, horizontal barrel/flashlight alignment, and working `5`-key Dual-Rig isolation. However, two production-level gaps remain before the character and weapon presentation reaches *Black Ops 6* / *Killing Floor 2* visual cohesion:
1. **1P vs. 3P Visual Disconnect:** In First-Person (`LocalFirstPerson`), the player still sees legacy flesh-toned procedural arms that do **not** match the low-poly Synty `POLYGON - Starter Pack` aesthetic seen in 3P/Co-op and do **not** use the canonical 4-socket `Animation Rigging` IK pipeline. Waiting for paid POLYGON packs would NOT fix this, because Synty packs ship 3D full-body characters and static weapons—never ready-made FPS ViewModel arm rigs or reload animations.
2. **3P Hand-to-Grip Bunching & Elbow Polish (Observed in 17:33 QA Screenshots):**
   - On `M9 Tact-9mm`, the blocky Synty right and left hands sit slightly high/bunched around the rear slide/beavertail, partially swallowing the pistol silhouette.
   - Elbows sit slightly wide/stiff; tucking `RightElbowHint` / `LeftElbowHint` slightly inward and downward and refining `Grip_R` / `Grip_L` palm offsets yields a crisp, unmistakable tactical silhouette across `M9`, `M870`, and `wpn_arc_disruptor`.

### 1.2 Strategic Sprint Mission (`S-CHAR-08`)
Unify **1st-Person (1P)** and **3rd-Person (3P)** character presentation under a single **Synty-Native Dual-Rig + 4-Socket `Animation Rigging` Architecture** (`0 B/frame` GC, `0` paid assets pre-`G3`, zero-code future POLYGON/Sidekick swap via `D-001`):
1. **Blender `4.5.3 LTS` Headless 1P Synty Arms Extraction (`Tools/Blender/build_synty_fp_arms.py`):**
   - Reads `Assets/ThirdParty/Synty/PolygonStarter/Models/Characters.fbx` strictly **read-only**.
   - Extracts ONLY the left & right arm chains (`Clavicle_L/R`, `Shoulder_L/R`, `Elbow_L/R`, `Hand_L/R` + finger hierarchy) and their skinned arm/hand mesh triangles, cleanly capped at the deltoid/shoulder seam, facing `+Z` forward, `+Y` up, `Scale (1,1,1)`.
   - Exports `Assets/LastSignal/Art/ViewModels/VM_SyntyArms_Starter.fbx` so 1P hands and 3P hands share the **exact same low-poly silhouette, proportions, and URP material pipeline**.
2. **1P `com.unity.animation.rigging` 4-Socket Driver (`CoopFirstPersonAnimationRigDriver.cs`):**
   - Retires legacy flesh-toned procedural FP arms completely.
   - Mounts `VM_SyntyArms_Starter` under `HeadBobPivot / ViewModelRoot` on `FP_ViewModel` layer (`ShadowCastingMode.Off`, rendered exclusively by `ViewModelCamera` Overlay).
   - Drives `RightHand_IK` -> `ActiveFpWeapon.Grip_R` and `LeftHand_IK` -> `ActiveFpWeapon.Grip_L` via `TwoBoneIKConstraint` with camera-safe `RightElbowHint` / `LeftElbowHint` (kept strictly outside the near-clip frustum).
   - Preserves **100%** of `S-CHAR-05.1` procedural weapon feel: weapon sway, recoil kick, ADS sight-line alignment, `[V]` shove, and **5-Stage Active Reload** (where `LeftHand_IK` smoothly detaches from `Grip_L` during `MagOut` / `MagIn` and re-locks on `Chamber`/`Ready`).
3. **3P Tactical Grip & Silhouette Micro-Calibration:**
   - Refines `Grip_R` / `Grip_L` palm-to-weapon offsets so the `M9` slide/barrel clears the top of the Synty hands cleanly (zero swallowed pistol look) and `M870` / `wpn_arc_disruptor` exhibit crisp shoulder-pocket + forend holds.
   - Tucks 3P `RightElbowHint` / `LeftElbowHint` to a natural athletic combat stance.
4. **Zero-Code Future POLYGON Swap (`CoopPolygonThemeCatalog.asset`, `D-001`):**
   - Registers `FirstPersonArmsPrefab` (`VM_SyntyArms_Starter`), `ThirdPersonBodyPrefab` (`PF_Survivor_3P_Starter`), and 1P/3P weapon prefabs inside `CoopPolygonThemeCatalog.asset`. Upgrading to `POLYGON - Apocalypse` or `Sidekick` post-`G3` requires **zero C# edits**.

---

## 2. Mathematical Model & Kinematics (`FirstPersonViewModelRigDomain.cs`)

All deterministic 1P weapon-pivot pose, ADS interpolation, reload left-hand detachment, and 3P grip-offset math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture`). Clamp `dt` to $[0.0, 0.05]$ seconds everywhere.

### 2.1 1P Weapon-Pivot Hip-Fire vs. ADS Alignment
For each weapon class (`Pistol = 0`, `Shotgun = 1`, `ArcDisruptor = 2`), define canonical `ViewModelCamera`-local weapon pivot anchors:
- **Hip-Fire Anchor $\vec{P}_{\text{hip}}$:**
  - `M9 Tact-9mm`: $(+0.14, -0.15, +0.38)\text{ m}$
  - `M870 Pump`: $(+0.16, -0.17, +0.34)\text{ m}$
  - `wpn_arc_disruptor`: $(+0.17, -0.18, +0.36)\text{ m}$
- **ADS Anchor $\vec{P}_{\text{ads}}$:** Centers iron-sight / optic axis directly onto `ViewModelCamera` $(0, y_{\text{sight}}, z_{\text{ads}})$:
  - `M9 Tact-9mm`: $(0.00, -0.085, +0.32)\text{ m}$
  - `M870 Pump`: $(0.00, -0.095, +0.28)\text{ m}$
  - `wpn_arc_disruptor`: $(0.00, -0.100, +0.30)\text{ m}$
- **Smooth Blend:** Exponential critically damped transition $\alpha_{\text{ads}} = 1 - e^{-16.0 \cdot dt}$ so ADS snaps cleanly without overshoot.

### 2.2 5-Stage Active Reload Left-Hand IK Detachment Curve
During 5-Stage Active Reload (`Ready -> Lock -> MagOut -> MagIn -> Chamber`):
- `Ready`: `LeftHandIkWeight = 1.0`, `WeaponReloadTiltDeg = 0°`.
- `Lock` / `MagOut` / `MagIn`: `LeftHandIkWeight` ramps smoothly to `0.0` over `0.10s` (`LeftHand` drops cleanly to magazine-well/pouch offset), while weapon rolls slightly inward (`+18° Z`, `+12° X`) so the player clearly sees the reload silhouette.
- `Chamber`: `LeftHandIkWeight` ramps back to `1.0` over `0.12s` as the support hand returns to `Grip_L`.

### 2.3 3P Grip & Elbow Micro-Calibration Offsets
To eliminate hand bunching on the `M9` slide while keeping both hands physically locked to the weapon:
- `M9` `Grip_R` palm-seat offset: shifted `-0.018m Y` (lower onto the grip tang) and `-0.015m Z` (back behind the trigger guard) so the entire slide and barrel sit cleanly **above** the blocky Synty hand geometry.
- `M9` `Grip_L` support wrap offset: `(-0.022, -0.026, +0.012)\text{ m}` relative to `Grip_R` (wrapped cleanly under/around the right hand without clipping the slide).
- Tucked 3P Elbow Hints (character-local): `RightElbowHint = (+0.26, 1.02, +0.08)\text{ m}`, `LeftElbowHint = (-0.24, 1.02, +0.14)\text{ m}`.

---

## 3. Authoritative Dual-Rig Visibility & URP Camera Stack Contract

| Presentation Mode | `FP_ViewModel` (`VM_SyntyArms_Starter` + `FP_Weapon`) | `TP_FullBody` (`PF_Survivor_3P_Starter` + `TP_Weapon`) | Active `SpotLight` & Volumetric Cone |
| :--- | :--- | :--- | :--- |
| **`LocalFirstPerson`** | **ACTIVE** · Layer `FP_ViewModel` · `Shadows = Off` · Rendered ONLY by `ViewModelCamera` (`Overlay`, `nearClip = 0.03f`) | **ACTIVE** · Layer `TP_LocalBody` · `Shadows = ShadowsOnly` (excluded from `MainCamera` & `ViewModelCamera`) | `SpotLight` + `FpVolumetricCone` (`FP_ViewModel`) at **`ActiveFpWeapon.FlashlightSocket`** |
| **`LocalThirdPersonDebug`** (`5` Key / Inspector) | **INACTIVE** (`SetActive(false)`) | **ACTIVE** · Layer `Default` · `Shadows = On` | `SpotLight` + `TpVolumetricCone` (`Default`) at **`ActiveTpWeapon.FlashlightSocket`** |
| **`RemoteThirdPerson`** (`!IsOwner`) | **INACTIVE** (`SetActive(false)`) | **ACTIVE** · Layer `Default` · `Shadows = On` | `SpotLight` + `TpVolumetricCone` (`Default`) at **`ActiveTpWeapon.FlashlightSocket`** |
| **`DeadOrSpectating`** | **INACTIVE** (`SetActive(false)`) | **ACTIVE** (ragdoll/downed) · Layer `Default` · `Shadows = On` | **OFF** |

---

## 4. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Blender Tooling** | `Tools/Blender/build_synty_fp_arms.py` | Create & Execute | Reads `Assets/ThirdParty/Synty/PolygonStarter/Models/Characters.fbx` **read-only**; exports `Assets/LastSignal/Art/ViewModels/VM_SyntyArms_Starter.fbx` |
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/FirstPersonViewModelRigDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFirstPersonAnimationRigDriver.cs` | Create | Drives 1P `VM_SyntyArms_Starter` `RigBuilder` + `RightHand_IK`/`LeftHand_IK` -> `ActiveFpWeapon.Grip_R`/`Grip_L` (`0 B/frame` GC) |
| **Runtime** | `CoopTacticalAnimationRigDriver.cs`, `CoopWeaponSocketProfile.cs` | Calibrate | Apply 3P `M9` lower palm-seat offset, tucked elbow hints, and unified `M9`/`M870`/`wpn_arc_disruptor` socket profiles |
| **Runtime** | `CoopPlayerController.cs`, `CoopDualRigVisibilityController.cs` | Wire | Swap legacy flesh FP arms to catalog-resolved `VM_SyntyArms_Starter`; sync weapon swaps & reload IK weight |
| **Config** | `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset` | Extend | Add `FirstPersonArmsPrefab` slot (`D-001` zero-code future POLYGON swap) |
| **Editor** | `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopFirstPersonRigEditorUtility.cs` | Create | Auto-configure `VM_SyntyArms_Starter.fbx` importer, build `PF_VM_SyntyArms_Starter.prefab`, audit 1P/3P sockets |
| **Vendor** | `Assets/ThirdParty/` | **READ-ONLY** | **ZERO custom scripts or edits** inside `Assets/ThirdParty/` |
| **Tests** | `Tools/CzDomainVerify/FirstPersonViewModelRigDomainTests.cs`, `CoopUnifiedDualRigPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + Unity PlayMode `0 B/frame` GC, 1P & 3P hand-to-grip distance assertions |

---

## 5. Granular Engineering Work Packages (`WP-01` – `WP-07`)

- **`WP-01` — Blender `4.5.3 LTS` Headless 1P Synty Arms Extraction (`Tools/Blender/build_synty_fp_arms.py`):**
  - Import `Assets/ThirdParty/Synty/PolygonStarter/Models/Characters.fbx` read-only.
  - Isolate left/right arm & hand mesh polygons (weighted to `Clavicle_L/R`, `Shoulder_L/R`, `Elbow_L/R`, `Hand_L/R` and finger bones) and prune head/torso/leg geometry cleanly.
  - Normalize armature origin to shoulder-center `(0, 0, 0)`, facing `+Z` forward, `+Y` up, `Scale = (1,1,1)`, and export `Assets/LastSignal/Art/ViewModels/VM_SyntyArms_Starter.fbx`.
  - Execute live via `/Applications/Blender.app/Contents/MacOS/Blender --background --python Tools/Blender/build_synty_fp_arms.py --python-exit-code 1` and verify file size & clean exit `0`.
- **`WP-02` — Pure C# `FirstPersonViewModelRigDomain.cs`:**
  - Implement Hip-Fire <-> ADS anchor interpolation, 5-stage Active Reload `LeftHandIkWeight` detachment & weapon roll tilt, and recoil/sway additive offset composition (`dt <= 0.05f`, zero NaN).
- **`WP-03` — `CoopPolygonThemeCatalog` 1P Arms Slot & Editor Importer/Prefab Builder (`CoopFirstPersonRigEditorUtility.cs`):**
  - Configure `VM_SyntyArms_Starter.fbx` importer cleanly (`URP 17.5.0` material, `0` pink shaders), build `Assets/LastSignal/Prefabs/ViewModels/PF_VM_SyntyArms_Starter.prefab`, and bind it into `CoopPolygonThemeCatalog.asset`.
- **`WP-04` — 1P `com.unity.animation.rigging` Driver (`CoopFirstPersonAnimationRigDriver.cs`):**
  - Replace legacy flesh-toned FP arms with `PF_VM_SyntyArms_Starter` on `FP_ViewModel` layer (`ShadowCastingMode.Off`).
  - Configure `RigBuilder` + `TwoBoneIKConstraint` (`RightHand_IK` -> `ActiveFpWeapon.Grip_R`, `LeftHand_IK` -> `ActiveFpWeapon.Grip_L`, with anatomical bind-pose hand rotation offsets identical to `S-CHAR-07.3`).
  - Update IK targets in **`Update()`** (before `RigBuilder` evaluates) with `0 B/frame` GC; call `RigBuilder.Build()` ONLY on spawn or weapon swap.
  - Wire `S-CHAR-05.1` procedural sway, recoil, ADS, `[V]` shove, and 5-stage Active Reload cleanly.
- **`WP-05` — 3P Tactical Grip & Elbow Micro-Calibration (`CoopTacticalAnimationRigDriver.cs`, `CoopWeaponSocketProfile.cs`):**
  - Lower `M9` `Grip_R` palm seat (`-0.018m Y`, `-0.015m Z`) and refine `Grip_L` wrap so the pistol slide/barrel stands out crisply above the Synty hands (fixing the 17:33 hand-bunching look).
  - Tuck 3P `RightElbowHint` / `LeftElbowHint` inward/downward for a clean athletic stance across `M9`, `M870`, and `wpn_arc_disruptor`.
- **`WP-06` — Full Dual-Rig Weapon Swap & `#if LS_HAS_NGO` Parity:**
  - Confirm cycling `M9 -> M870 -> wpn_arc_disruptor` simultaneously updates both 1P and 3P `Grip_R`/`Grip_L`/`FlashlightSocket` bindings, preserves `FP_ViewModel` vs. `TP_LocalBody` layers, and keeps `<= 1` active `SpotLight` per player.
- **`WP-07` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A Audits:**
  - Verify 1P & 3P hand-to-grip distances (`< 0.08m`), horizontal barrel/flashlight alignment, ADS centering, Active Reload `LeftHandIkWeight -> 0`, `0` Console errors, `0 B/frame` GC, and Bucket A `100% PASS`.

---

## 6. Multi-Bucket Verification Matrix (`REQ-GOV-001`)

| Test ID | Bucket | Scenario | Pass Assertion |
|---|---|---|---|
| `SCHAR08-T01` | **Bucket A** | Blender CLI extraction + `cz-s001`, `cz-s002`, `.NET 9` `CzDomainVerify` | Exit `0`, `VM_SyntyArms_Starter.fbx` created, `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed |
| `SCHAR08-T02` | **Bucket B** | Unity `6000.5.0f1` Compile + PlayMode `CoopUnifiedDualRigPlayModeTests` | `0` Console errors, 1P & 3P `RightHand`/`LeftHand` within `< 0.08m` of `Grip_R`/`Grip_L`, `0 B/frame` GC |
| `SCHAR08-T03` | **Bucket B** | Live Game View (`LocalFirstPerson`) + `5` Key (`LocalThirdPersonDebug`) | 1P shows Synty low-poly arms matching 3P; ADS centers sights; Reload detaches left hand cleanly; 3P `M9` slide clears hands with tucked elbows |
| `SCHAR08-T04` | **Bucket C** | Unity 6 MPPM 4P (`120 ms` RTT, `2%` loss) | Local sees 1P Synty arms; remote teammates see grounded 3P Synty operator (`<= 80 KB/s`) |
| `SCHAR08-T05` | **Bucket D** | Windows DX11/DX12 Standalone Profiler (deferred `S054`/`S064` per `ADR-012`) | `p95 <= 16.67 ms`, `<= 150` Draw Calls, `0` pink shaders |