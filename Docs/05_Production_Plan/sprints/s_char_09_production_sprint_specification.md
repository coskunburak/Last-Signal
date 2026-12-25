---
doc_id: LS-PLAN-SCHAR09
sprint_id: S-CHAR-09
project: Project Last Signal
version: 4.0.0
date: 2026-12-17
language: en
phase: P03
days: 2-3 Focused Engineering Days (~14-18 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Synty POLYGON Starter Pack FREE in Assets/ThirdParty/)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-CHAR-001, REQ-COMBAT-001, REQ-NET-001, REQ-PERF-001, REQ-PERF-002, REQ-PERF-003, REQ-UI-001, REQ-GOV-001, ADR-001, ADR-002, ADR-008, ADR-012, D-001, D-002]
---

# `S-CHAR-09` — All-Weapons Production 1P & 3P Grip Calibration, Zero-Clipping Synty Hand Clearance, ADS Sight Alignment & Live QA Weapon Cycler

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · `com.unity.animation.rigging` · Blender `4.5.3 LTS` (`/Applications/Blender.app/Contents/MacOS/Blender`) · Pure C# Domain (`noEngineReferences: true`) · NGO 2.x (`#if LS_HAS_NGO`)
> **Upstream Dependencies:** `S-CHAR-08.1` (`VM_SyntyArms_Starter.fbx`, `PF_SyntyArms_1P_Starter.prefab`, `CoopFirstPersonAnimationRigDriver`, `CoopTacticalAnimationRigDriver`, `CoopWeaponSocketProfile`, `CoopDualRigVisibilityController`, `CoopDualRigFlashlightRouter`), `CoopPolygonThemeCatalog.asset` (`D-001`).

---

## 1. Executive Sprint Mission & Forensic Visual Diagnosis

### 1.1 Current State & Diagnosed Clipping Defects (18:14–18:15 Live QA)
`S-CHAR-08.1` achieved major milestones: `0` Console errors, legacy flesh-toned arms purged, 1P now renders `VM_SyntyArms_Starter` POLYGON arms, and 3P stands upright with level barrel/flashlight alignment. However, live 1P Game View inspection (`18.15.11`, `18.15.17`) exposed critical **hand-to-weapon clipping and framing defects**:
1. **Synty Hand Clipping Through Pistol Slide & Trigger Guard (1P):** Because Synty low-poly hands have chunky palm/mitten geometry (`~0.09–0.11m` wide), seating `Grip_R` and `Grip_L` too high/forward pushes blue hand polygons directly through the left side of the `M9` slide and across the trigger guard, while the pistol grip protrudes downward out of the palm.
2. **One-Size-Fits-All Socket Offsets Fail Across Weapon Classes:** `M9 Tact-9mm` (pistol), `M870 Pump` (pump shotgun), `wpn_arc_disruptor` (heavy energy rifle), and `Crowbar` (melee) have fundamentally different grip angles, stock lengths, forend distances, and sight heights. Without **per-weapon 1P and 3P grip profiles**, fixing one weapon breaks the others.
3. **1P Framing, ADS Sight Picture & Reload Ergonomics:** In 1P hip-fire, the weapon sits slightly too close to the camera bottom-right, magnifying hand bulk. In ADS, iron sights / top rail must center cleanly at `(0, 0)` with zero hand mesh obstructing the sight picture.
4. **Fast All-Weapon QA Missing:** Verifying every weapon's 1P and 3P grip currently requires earning SP or switching scenes; developers need an instant dev-only weapon cycler (`6` key / Inspector) alongside `5` (`1P <-> 3P`) to inspect every weapon in seconds.

### 1.2 Strategic Sprint Mission (`S-CHAR-09`)
Deliver **production-level, zero-clipping 1P and 3P weapon grips across EVERY weapon in the game** (`M9 Tact-9mm`, `M870 Pump`, `wpn_arc_disruptor`, `Crowbar`/Melee, and any additional catalog weapons), while keeping `0 B/frame` GC and `D-001` zero-code future POLYGON/Sidekick compatibility:
1. **Data-Driven Per-Weapon Grip Catalog (`WeaponGripCalibrationDomain.cs` + `CoopWeaponGripCatalog.asset`):** Author distinct, mathematically validated 1P and 3P grip/socket/elbow/ADS profiles for every weapon ID.
2. **Zero-Clipping Synty Palm Clearance:** Seat `Grip_R` and `Grip_L` strictly below the slide/receiver clearance plane with anatomical palm-wrap offsets so zero blue hand geometry penetrates slides, receivers, barrels, or trigger guards in 1P or 3P.
3. **Crisp 1P Framing, ADS Sight Centering & 5-Stage Active Reload:** Calibrate hip-fire framing, iron-sight ADS alignment, walk-bob/recoil coupling (via `FP_UnifiedMotionPivot`), and clean `LeftHand_IK` detachment during `MagOut`/`MagIn` and `[V]` melee shove.
4. **Instant All-Weapon Dev QA Harness (`5` = 1P/3P, `6` = Cycle All Weapons) + PlayMode Clearance Assertions:** Prove mathematically via automated PlayMode tests that **every weapon** passes hand-to-grip lock, slide-clearance, horizontal barrel/flashlight alignment, and `0 B/frame` GC.

---

## 2. Mathematical Model & Per-Weapon Calibration (`WeaponGripCalibrationDomain.cs`)

All deterministic per-weapon offset interpolation, clearance validation, ADS centering, and reload IK weight math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture`). Clamp `dt` to $[0.0, 0.05]$ seconds everywhere.

### 2.1 Slide/Receiver Clearance Invariant (Zero-Clipping Rule)
For any firearm with local `Muzzle` height $y_{\text{muzzle}}$ and grip root `Grip_R` height $y_{\text{gripR}}$:
- **Right Hand Palm Clearance:** $y_{\text{gripR}} \le y_{\text{muzzle}} - 0.045\text{ m}$ (keeps the top of the chunky Synty palm strictly beneath the slide/receiver).
- **Left Hand Support Clearance:**
  - *Pistol (`M9`):* `Grip_L` sits wrapped cleanly beneath/around `Grip_R` at local offset `(-0.018, -0.024, +0.010) m` relative to `Grip_R` so it NEVER crosses above the trigger guard or through the left side of the slide.
  - *Long Gun (`M870`, `wpn_arc_disruptor`):* `Grip_L` sits forward along the forend/handguard (`+Z` $\in [0.24, 0.34]\text{ m}$, $y_{\text{gripL}} \le y_{\text{muzzle}} - 0.040\text{ m}$).
  - *Melee (`Crowbar`):* `LeftHandIkWeight = 0.0` (single-handed power grip; left arm tucked cleanly out of 1P frustum).

### 2.2 Canonical Per-Weapon 1P Hip-Fire & ADS Anchors (`ViewModelCamera` Local Space)

| Weapon ID | Class | 1P Hip-Fire Anchor $(x, y, z)\text{ m}$ | 1P ADS Anchor $(x, y, z)\text{ m}$ | `LeftHand_IK` Active? |
| :--- | :--- | :---: | :---: | :---: |
| `m9_tact_9mm` | `Pistol` | `(+0.16, -0.17, +0.44)` | `(0.00, -0.095, +0.34)` | YES (`Grip_L` wrap) |
| `m870_pump` | `Shotgun` | `(+0.18, -0.19, +0.40)` | `(0.00, -0.105, +0.30)` | YES (`Grip_L` forend) |
| `wpn_arc_disruptor` | `LongGun` | `(+0.19, -0.20, +0.42)` | `(0.00, -0.110, +0.32)` | YES (`Grip_L` handguard) |
| `crowbar` | `Melee` | `(+0.22, -0.22, +0.46)` | N/A | NO (`weight = 0.0`) |

### 2.3 Canonical 1P & 3P Elbow Hints
- **1P `FP_UnifiedMotionPivot` Local Space** (keeps forearms framing the bottom corners without clipping camera near-plane):
  - `RightElbowHint`: `(+0.38, -0.34, +0.08) m`
  - `LeftElbowHint`: `(-0.36, -0.34, +0.12) m`
- **3P Character Local Space** (tucked athletic combat stance):
  - `RightElbowHint`: `(+0.28, 1.04, +0.10) m`
  - `LeftElbowHint`: `(-0.26, 1.04, +0.16) m`

---

## 3. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/WeaponGripCalibrationDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Config** | `Assets/LastSignal/Config/CoopWeaponGripCatalog.asset` | Create | ScriptableObject storing per-weapon 1P/3P `Grip_R`, `Grip_L`, `Hip`, `ADS`, and `ElbowHint` profiles |
| **Runtime** | `CoopWeaponSocketProfile.cs`, `CoopFirstPersonAnimationRigDriver.cs`, `CoopTacticalAnimationRigDriver.cs` | Calibrate & Wire | Apply per-weapon profiles atomically on equip/swap (`0 B/frame` GC) |
| **Runtime** | `CoopPlayerController.cs` | Extend | Add `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD` `6` key (`Digit6`) all-weapon QA cycler + Inspector trigger |
| **Editor** | `CoopTacticalRigEditorUtility.cs` | Extend | `Last Signal/Character Rig/Run Full S-CHAR-09 All-Weapon Grip Setup & Audit` + live PlayMode offset saver |
| **Vendor** | `Assets/ThirdParty/` | **READ-ONLY** | **ZERO scripts or edits** inside `Assets/ThirdParty/` |
| **Tests** | `Tools/CzDomainVerify/WeaponGripCalibrationDomainTests.cs`, `CoopAllWeaponsGripPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + PlayMode all-weapon clearance, grip lock & `0 B/frame` GC |

---

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

- **`WP-01` — Pure C# `WeaponGripCalibrationDomain.cs` & `CoopWeaponGripCatalog.asset`:**
  - Define immutable per-weapon calibration profiles (`WeaponGripProfileData`) for `M9 Tact-9mm`, `M870 Pump`, `wpn_arc_disruptor`, `Crowbar`, and safe default fallback.
  - Implement deterministic clearance validation (`IsHandBelowSlideClearance`), Hip-to-ADS exponential blend, and reload/melee `LeftHandIkWeight` curve (`dt <= 0.05f`, zero NaN).
- **`WP-02` — Fix 1P Synty Hand-Through-Slide Clipping & Framing Across All Weapons:**
  - Calibrate `CoopWeaponSocketProfile` `Grip_R` and `Grip_L` on EVERY 1P weapon prefab (`M9`, `M870`, `wpn_arc_disruptor`, `Crowbar`) so the chunky Synty palms wrap the grip tang and forend cleanly **below** the slide/receiver plane (`0` blue polygons penetrating the slide or trigger guard).
  - Pull 1P hip-fire weapon anchor slightly forward (`+0.40–0.44m Z`) and lower (`-0.17–0.20m Y`) for crisp *Black Ops 6* / *Killing Floor 2* framing.
  - Verify `FP_UnifiedMotionPivot` moves BOTH `PF_SyntyArms_1P_Starter` and `FP_WeaponMount` together during walk bob, sway, and recoil (`0` hand-weapon drift).
- **`WP-03` — Calibrate 3P Grips & Stance Across All Weapons (`M9`, `M870`, `wpn_arc_disruptor`, `Crowbar`):**
  - Apply matching per-weapon 3P `Grip_R`, `Grip_L`, `WeaponAimPivot` height/reach, and tucked elbow hints so `M870` and `wpn_arc_disruptor` seat firmly in the right shoulder pocket with left hand on the forend, and `M9` holds level in a clean two-handed high-ready stance.
  - Verify `CoopDualRigFlashlightRouter` aligns `FpVolumetricCone` (1P) and `TpVolumetricCone` (3P) strictly to each weapon's `FlashlightSocket` `+Z` axis.
- **`WP-04` — Dev-Only All-Weapon QA Cycler (`6` Key) & Live Inspector Calibration Utility:**
  - Under `#if UNITY_EDITOR || DEVELOPMENT_BUILD` (New Input System `Keyboard.current.digit6Key`), allow cycling through ALL catalog weapons (`M9 -> M870 -> wpn_arc_disruptor -> Crowbar`) at any time in PlayMode, paired with `5` (`1P <-> 3P`).
  - Add `Last Signal/Character Rig/Run Full S-CHAR-09 All-Weapon Grip Setup & Audit` to auto-populate `CoopWeaponGripCatalog.asset`, update all 1P/3P weapon prefab sockets, and log a per-weapon clearance audit table.
- **`WP-05` — `#if LS_HAS_NGO` Parity & Clean Teardown:**
  - Confirm weapon swaps replicate cleanly to remote co-op clients, updating 3P weapon mesh, `Grip_L` IK target, and `FlashlightSocket` with `0 B/frame` GC and `<= 80 KB/s`.
- **`WP-06` — Automated `.NET 9` Domain Tests, All-Weapon PlayMode Tests & Bucket A Audits:**
  - Assert every weapon in both 1P and 3P satisfies hand-to-grip distance, **slide-clearance** (hand palm strictly below `Muzzle`/slide top), horizontal barrel/flashlight alignment, `0` legacy flesh renderers, `0` Console errors, `0 B/frame` GC, and Bucket A `100% PASS`.