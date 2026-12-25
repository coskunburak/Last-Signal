---
doc_id: LS-PLAN-SCHAR07
sprint_id: S-CHAR-07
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

# `S-CHAR-07` — Dual-Rig Crash Recovery, Blender-to-Unity Humanoid Tactical Poses, `com.unity.animation.rigging` Two-Handed IK & Canonical 4-Socket Weapon Standard

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · `com.unity.animation.rigging` · Pure C# Domain (`noEngineReferences: true`) · NGO 2.x (`#if LS_HAS_NGO`)
> **Upstream Dependencies:** `S-CHAR-06` / `S-CHAR-06.1` (`CoopDualRigVisibilityController`, `CoopDualRigFlashlightRouter`, `CoopCameraStackConfigurator`), `S-FEEL-04` (Flashlight Flicker), `S-CHAR-05.1` (`HeadBobPivot`, `CoopProceduralViewModelAnimator`), `CoopPolygonThemeCatalog.asset` (`D-001`).

---

## 1. Executive Sprint Mission & Forensic Root-Cause Analysis

### 1.1 Exact Production Crash Trace & Cascading Failure
Live PlayMode testing in `CZ_Arena_AshCreek.unity` exposed a hard runtime exception that aborted player initialization mid-flight:

```text
MissingComponentException: There is no 'MeshFilter' attached to the "FpVolumetricCone" game object,
but a script is trying to access it.
  at UnityEngine.MeshFilter.get_sharedMesh ()
  at LastSignal.CoopZombies.Runtime.CoopDualRigFlashlightRouter.EnsureConeMeshRenderer (...)
     (Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs:271)
  at LastSignal.CoopZombies.Runtime.CoopDualRigFlashlightRouter.UpdateWeaponSockets (...) (:125)
  at LastSignal.CoopZombies.Runtime.CoopDualRigFlashlightRouter.Configure (...) (:106)
  at LastSignal.CoopZombies.Runtime.CoopPlayerController.EnsureDualRigIsolationSystems () (:3150)
  at LastSignal.CoopZombies.Runtime.CoopPlayerController.EnsureThirdPersonSurvivorRig () (:3094)
  at LastSignal.CoopZombies.Runtime.CoopPlayerController.Initialize (...) (:899)
  at LastSignal.CoopZombies.Runtime.CoopZombieMatchController.Start () (:302)
```

**Why this single exception broke the entire character:**
1. `EnsureConeMeshRenderer` assumed `FpVolumetricCone` already possessed a `MeshFilter` and immediately read `mf.sharedMesh` without `TryGetComponent` / `AddComponent<MeshFilter>()`.
2. Throwing out of `CoopPlayerController.Initialize()` aborted:
   - URP `17.5.0` `MainCamera` + `ViewModelCamera` (Overlay) stack registration -> **1st-person arms & `M9` disappeared completely in Game View**.
   - `CoopDualRigVisibilityController` layer/shadow enforcement -> **flesh FP arms remained visible clipping out of the Synty 3D torso (4-armed character)**.
   - 3D weapon socket mounting -> **Synty character stood empty-handed while the flashlight cone floated detached in front of the helmet**.
3. **Structural Root Cause (Beyond the Crash):** Attempting to pose a Humanoid Synty character's shoulders, elbows, and wrists using ad-hoc C# `LateUpdate` Euler offsets inevitably produces stiff, hunched, empty-handed stances.

### 1.2 Strategic Sprint Mission (`S-CHAR-07`)
Permanently replace ad-hoc bone hacks with an **AAA Co-op FPS Character & Weapon Pipeline** (`0 B/frame` GC, `0` paid assets pre-`G3`, zero-code future POLYGON swap via `D-001`):
1. **Crash-Proof Initialization & Solo/NGO Ownership Lock:** Eliminate `MissingComponentException` in `CoopDualRigFlashlightRouter.cs:271` and harden `CoopPlayerController.Initialize()` so partial sub-system failures never abort camera stack or weapon visibility. Lock Solo ownership deterministically (`!isNetworkListening || IsOwner`).
2. **Blender (`bpy`) Headless / Humanoid Tactical Pose Pipeline:** Author anatomically accurate tactical poses (`Pistol HighReady`, `Pistol ADS`, `LongGun HighReady`, `LongGun ADS`, `Crouch Base`) via a reproducible headless Python script (`Tools/Blender/build_tactical_poses_and_weapons.py`) targeting the read-only Synty Humanoid skeleton (with an automatic Unity Editor Humanoid muscle-curve fallback generator if headless Blender is absent on a build machine).
3. **Production `com.unity.animation.rigging` Rig (`RigBuilder`):** Retire manual C# arm/shoulder Euler overrides and drive the 3D Synty character via:
   - `Animator` (`BaseLocomotion` Layer 0 + `UpperBodyWeapon` Layer 1 with `AvatarMask`).
   - `MultiAimConstraint` chain (`Spine 25%`, `Chest 40%`, `Head 35%`) tracking a smooth `AimTarget`.
   - `WeaponAimPivot` + `RightHand_IK` (`TwoBoneIKConstraint`) locking the active 3D weapon cleanly into the right hand along the sightline.
   - `LeftHand_IK` (`TwoBoneIKConstraint` with `LeftElbowHint`) dynamically bound to the active 3D weapon's `Grip_L` socket on weapon equip/swap (blending smoothly to `0` during reload).
4. **Canonical 4-Socket Weapon Standard (`CoopWeaponSocketProfile`):** Every 1P and 3P weapon (`M9 Tact-9mm`, `M870 Pump`, `wpn_arc_disruptor`) exposes `Grip_R`, `Grip_L`, `Muzzle`, and `FlashlightSocket` (`+Z` barrel forward, `+Y` top rail up, `Scale = (1,1,1)`).
5. **Single-Source Dual-Socket Flashlight & URP Overlay Isolation:** Strictly `1` active URP `SpotLight` per player, cleanly switching between `ActiveFpWeapon.FlashlightSocket` (`LocalFirstPerson`) and `ActiveTpWeapon.FlashlightSocket` (`LocalThirdPersonDebug` / `RemoteThirdPerson`), preserving `S-FEEL-04` flicker.

---

## 2. Mathematical Model & Kinematics (`TacticalRigKinematicsDomain.cs`)

All deterministic aim-target, pivot-offset, IK-weight, and layer-policy math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture`). Clamp `dt` to $[0.0, 0.05]$ seconds everywhere.

### 2.1 `AimTarget` World Position & Clamped Pitch
Given shoulder pivot position $\vec{S}$, unit planar forward $\vec{f}$, clamped camera pitch $\theta_p \in [-70^\circ, +70^\circ]$, and lookahead distance $L = 10.0\text{ m}$:
$$\vec{d}_{\text{aim}} = \cos(\theta_p)\cdot \vec{f} + \sin(\theta_p)\cdot (0, 1, 0), \qquad \vec{P}_{\text{aim}} = \vec{S} + L \cdot \vec{d}_{\text{aim}}$$
- `MultiAimConstraint` weights: `Spine = 0.25`, `Chest = 0.40`, `Head = 0.35` (sum $= 1.00$).

### 2.2 `WeaponAimPivot` Smooth Stance Interpolation (`HighReady` <-> `ADS` <-> `Crouch`)
For each `WeaponGripStyle` (`Pistol = 0`, `LongGun = 1`):
- **Standing High-Ready Offset (relative to `Chest` / Shoulder anchor):**
  - `Pistol`: $(+0.13, +0.04, +0.44)\text{ m}$ (sternum/upper-chest isosceles convergence).
  - `LongGun` (`M870`, `wpn_arc_disruptor`): $(+0.16, +0.06, +0.34)\text{ m}$ (seated firmly in right shoulder pocket).
- **ADS Offset:** Shifts smoothly inward toward eye-line $(+0.02, +0.11, +0.40)\text{ m}$ (`Pistol`) / $(+0.04, +0.12, +0.32)\text{ m}$ (`LongGun`) via critically damped exponential smoothing $\alpha = 1 - e^{-14.0 \cdot dt}$.

### 2.3 Left-Hand Support IK Weight (`LeftHandIkWeight`)
- `1.0` during normal aiming, walking, sprinting (long gun), or crouching.
- Smoothly ramps to `0.0` over `0.12s` when `IsReloading == true`, `IsMeleeShoving == true`, or `IsDowned == true` so the left hand detaches cleanly from `Grip_L` during magazine swap without stretching the arm.

---

## 3. Authoritative Visibility, Layer, Shadow & Flashlight Truth Matrix

| Presentation Mode | `FP_ViewModel` Root | `FP_ViewModel` Layer & Shadows | `TP_FullBody` + `TP_Weapon` | `TP_FullBody` + `TP_Weapon` Layer & Shadows | Active `SpotLight` & Volumetric Cone |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **`LocalFirstPerson`** *(Solo / Owner)* | **ACTIVE** | `FP_ViewModel`<br/>`Shadows = Off` | **ACTIVE** *(shadows only)* | `TP_LocalBody`<br/>`Shadows = ShadowsOnly` | `SpotLight` + `FpVolumetricCone` (`FP_ViewModel`) at **`ActiveFpWeapon.FlashlightSocket`**. `TpVolumetricCone` **OFF**. |
| **`LocalThirdPersonDebug`** *(`F5` QA)* | **INACTIVE** *(hard off)* | `FP_ViewModel`<br/>`Shadows = Off` | **ACTIVE** *(fully visible)* | `Default`<br/>`Shadows = On` | `SpotLight` + `TpVolumetricCone` (`Default`) at **`ActiveTpWeapon.FlashlightSocket`**. `FpVolumetricCone` **OFF**. |
| **`RemoteThirdPerson`** *(`!IsOwner`)* | **INACTIVE** *(hard off)* | N/A | **ACTIVE** *(fully visible)* | `Default`<br/>`Shadows = On` | `SpotLight` + `TpVolumetricCone` (`Default`) at **`ActiveTpWeapon.FlashlightSocket`**. `FpVolumetricCone` **OFF**. |
| **`DeadOrSpectating`** | **INACTIVE** *(hard off)* | N/A | **ACTIVE** *(ragdoll/downed)* | `Default`<br/>`Shadows = On` | **OFF** (never floating in mid-air). |

### URP `17.5.0` Camera Stack Invariant
- **`MainCamera` (`CameraRenderType.Base`):** `cullingMask` excludes BOTH `FP_ViewModel` and `TP_LocalBody`.
- **`ViewModelCamera` (`CameraRenderType.Overlay`):** `cullingMask = (1 << fpLayer)` ONLY, `nearClipPlane = 0.03f`, registered exactly once in `MainCamera`'s `UniversalAdditionalCameraData.cameraStack`.

---

## 4. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Blender Tooling** | `Tools/Blender/build_tactical_poses_and_weapons.py` | Create | Headless `bpy` script reading Synty FBX read-only; exports to `Assets/LastSignal/Art/Animations/Tactical3P/` |
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/TacticalRigKinematicsDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopDualRigFlashlightRouter.cs` | Fix & Harden | Fix `:271` `MissingComponentException` (`TryGetComponent`/`AddComponent<MeshFilter>`), shared procedural cone mesh, single SpotLight |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponSocketProfile.cs` | Create | Canonical `Grip_R`, `Grip_L`, `Muzzle`, `FlashlightSocket` + `WeaponGripStyle` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopTacticalAnimationRigDriver.cs` | Create | Drives `RigBuilder`, `MultiAimConstraint`, `WeaponAimPivot`, `RightHand_IK`, `LeftHand_IK` (`0 B/frame` GC) |
| **Runtime** | `CoopDualRigVisibilityController.cs`, `CoopCameraStackConfigurator.cs`, `CoopPlayerController.cs` | Fix & Wire | Solo ownership lock, exception-safe init, dynamic weapon-swap layer/IK rebind |
| **Editor** | `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopTacticalRigEditorUtility.cs` | Create | Humanoid muscle-curve fallback clip generator, `TagManager.asset` layer provisioner, socket & rig auditor |
| **Vendor** | `Assets/ThirdParty/` (Synty `POLYGON - Starter Pack`) | **READ-ONLY** | **ZERO custom scripts** inside `Assets/ThirdParty/`; preserve `.meta` GUIDs |
| **Tests** | `Tools/CzDomainVerify/TacticalRigKinematicsDomainTests.cs`, `CoopTacticalRigPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + PlayMode zero-exception, `0 B/frame` GC, visual-rig assertions |

---

## 5. Granular Engineering Work Packages (`WP-01` – `WP-07`)

- **`WP-01` — Crash Recovery (`CoopDualRigFlashlightRouter.cs:271`) & Bulletproof Solo/NGO Init:** Fix `EnsureConeMeshRenderer` (`TryGetComponent`/`AddComponent<MeshFilter>`, shared procedural cone mesh), lock Solo ownership (`!isNetworkListening || IsOwner`), and restore 1P weapon visibility in Game View with `0` Console exceptions.
- **`WP-02` — Pure C# `TacticalRigKinematicsDomain.cs`:** Implement `WeaponGripStyle`, `AimTarget` solver, `WeaponAimPivot` HighReady/ADS/Crouch offsets, `LeftHandIkWeight` reload/melee/downed blend, and Solo/NGO ownership + visibility truth matrix.
- **`WP-03` — Blender `bpy` Headless Pose Script & Unity Humanoid Fallback Generator:** Author `Tools/Blender/build_tactical_poses_and_weapons.py` (executes via `blender --background --python` if Blender CLI is installed) + Unity Editor Humanoid muscle-curve generator (`Last Signal/Character Rig/Generate Humanoid Tactical Clips`) producing `Anim_TP_Pistol_HighReady`, `Anim_TP_Pistol_ADS`, `Anim_TP_LongGun_HighReady`, `Anim_TP_LongGun_ADS`, and `Anim_TP_Crouch_Base` under `Assets/LastSignal/Art/Animations/Tactical3P/`.
- **`WP-04` — Canonical 4-Socket Weapon Standard (`CoopWeaponSocketProfile.cs`):** Attach/validate `Grip_R`, `Grip_L`, `Muzzle`, and `FlashlightSocket` across `M9 Tact-9mm`, `M870 Pump`, and `wpn_arc_disruptor` (both 1P and 3P catalog prefabs via `CoopPolygonThemeCatalog.asset`).
- **`WP-05` — Production `com.unity.animation.rigging` Driver (`CoopTacticalAnimationRigDriver.cs`):** Retire manual C# arm/shoulder Euler overrides; build `AC_CoopPlayer_3P.controller` (`BaseLocomotion` + `UpperBodyWeapon` with `AvatarMask`) + `RigBuilder` (`MultiAimConstraint` on Spine/Chest/Head, `WeaponAimPivot` + `RightHand_IK`, `LeftHand_IK` bound to active weapon's `Grip_L` + `LeftElbowHint`). Call `RigBuilder.Build()` ONLY on spawn/weapon-swap (`0 B/frame` GC).
- **`WP-06` — Single-Source Flashlight Routing, `F5` 3P Orbit QA & `#if LS_HAS_NGO` Parity:** Route the single URP `SpotLight` + active volumetric cone cleanly to `ActiveFpWeapon.FlashlightSocket` vs. `ActiveTpWeapon.FlashlightSocket` (preserving `S-FEEL-04` flicker), add PlayMode `F5` (`#if UNITY_EDITOR || DEVELOPMENT_BUILD`) 3P orbit inspection toggle, and verify clean `OnDisable()`/`OnNetworkDespawn()` teardown.
- **`WP-07` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A Audits:** Verify `0` Console exceptions, exact URP camera masks, `0` extra arms in 3P, active 3D weapon bound to hand, flashlight cone `< 0.05m` from `FlashlightSocket`, `0 B/frame` GC, and `cz-s001` / `cz-s002` / `dotnet test` `100% PASS`.

---

## 6. Multi-Bucket Verification Matrix (`REQ-GOV-001`)

| Test ID | Bucket | Scenario | Pass Assertion |
|---|---|---|---|
| `SCHAR07-T01` | **Bucket A** | `cz-s001`, `cz-s002`, `.NET 9` `CzDomainVerify` | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed |
| `SCHAR07-T02` | **Bucket B** | Unity `6000.5.0f1` Compile + PlayMode `CoopTacticalRigPlayModeTests` | `0` Console errors, `0` `MissingComponentException`, `0 B/frame` GC |
| `SCHAR07-T03` | **Bucket B** | Live Game View (`LocalFirstPerson`) + `F5` (`LocalThirdPersonDebug`) | 1P `M9`/`M870` visible & crisp; `F5` shows single Synty body holding 3D weapon with two hands & flashlight emerging directly from weapon rail |
| `SCHAR07-T04` | **Bucket C** | Unity 6 MPPM 4P (`120 ms` RTT, `2%` loss) | Remote teammates render grounded 3D Synty operator with synced weapon, aim pitch, and flashlight cone (`<= 80 KB/s`) |
| `SCHAR07-T05` | **Bucket D** | Windows DX11/DX12 Standalone Profiler (deferred `S054`/`S064` per `ADR-012`) | `p95 <= 16.67 ms`, `<= 150` Draw Calls, `0` pink shaders |