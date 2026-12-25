---
doc_id: LS-PLAN-SCHAR06
sprint_id: S-CHAR-06
project: Project Last Signal
version: 4.0.0
date: 2026-12-17
language: en
phase: P03
days: 2-3 Focused Engineering Days (~14-18 Net Hours)
status: PLANNED
paid_assets: "0 (Asset-Free-First — Synty POLYGON Starter Pack FREE in Assets/ThirdParty/)"
target_gate: G3
traceability: [REQ-VIS-001, REQ-CHAR-001, REQ-NET-001, REQ-PERF-001, REQ-PERF-003, REQ-GOV-001, ADR-001, ADR-002, ADR-008, ADR-012, D-001, D-002]
---

# `S-CHAR-06` — Full-Body 3D Character Representation, Dual-Rig FP/TP Split, Tactical Weapon Posture & Synty POLYGON Starter Pack Integration

> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` (`PC_RPAsset.asset`) · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`) · NGO 2.x (`#if LS_HAS_NGO`)
> **Upstream Dependencies:** `S-CHAR-01` (`WeaponSocketAuthoring`), `S-CHAR-04` (Quantized Animation Sync), `S-CHAR-05.1` (`HeadBobPivot`, `CoopProceduralViewModelAnimator`), `CoopPolygonThemeCatalog.asset` (`D-001`).

---

## 1. Executive Sprint Mission & Problem Diagnosis

### 1.1 Diagnosed Visual & Structural Defect
As observed in `CZ_Arena_AshCreek.unity` (Scene View), `CoopPlayer` currently renders **only floating First-Person ViewModel arms, a pistol, and a volumetric flashlight cone** with no 3D torso, head, legs, or grounded shadow. This breaks:
- **4P Co-op Presence:** Teammates cannot see a grounded, animated 3D operator aiming, crouching, reloading, or holding a weapon.
- **First-Person Immersion:** The local player casts no full-body shadow under emergency lights/moonlight and appears disembodied in Scene/Spectator/Death cameras.
- **Future POLYGON Migration (`D-001`):** Without a clean Humanoid full-body rig bound through `CoopPolygonThemeCatalog.asset`, upgrading later to paid `POLYGON - Apocalypse` / `Sidekick` characters would require painful rework.

### 1.2 AAA Co-op FPS Dual-Rig Architecture
`S-CHAR-06` establishes the production-grade **Dual-Rig Character Architecture** used by *Ready or Not*, *Killing Floor 2*, and *Left 4 Dead 2*:
1. **First-Person ViewModel Rig (`IsOwner` Camera Only):** Preserves all existing `S-CHAR-05.1` procedural sway, recoil, 5-stage Active Reload, `[V]` shove, and `HeadBobPivot`. Rendered with `ShadowCastingMode.Off` so it never casts floating-arm shadows.
2. **Full-Body 3D Synty Humanoid Rig (`ThirdPersonBodyRoot`):** Instantiated/resolved strictly via **`CoopPolygonThemeCatalog.asset`** pointing to the free **Synty POLYGON Starter Pack** character inside `Assets/ThirdParty/` (zero custom scripts inside `Assets/ThirdParty/`).
   - **Local Owner (`IsOwner == true` in FP):** Body renderers are set to `ShadowCastingMode.ShadowsOnly` (casting a crisp, grounded full-body shadow in dark corridors with **zero** camera clipping into the head/neck!), while automatically switching to `ShadowCastingMode.On` (fully visible) in **Scene View / Spectator / Downed / 3rd-Person Debug Toggle**.
   - **Remote Co-op Clients (`!IsOwner`):** Full 3D Synty character is **100% visible** (`ShadowCastingMode.On`) and FP ViewModel arms are disabled.
3. **Tactical Stance, Upper-Body Aim Pitch & Two-Handed Weapon IK:**
   - Drives 8-way planar locomotion (`Idle`, `Walk`, `Strafe`, `Sprint`, `Crouch`), turn-in-place root yaw alignment, and `Downed` posture.
   - Distributes camera aim pitch (`-65°..+65°`) smoothly across `Spine` (`30%`), `UpperChest` (`40%`), and `Head` (`30%`) in `LateUpdate()` so the 3D body aims up/down accurately.
   - Attaches a world-space weapon visual (`M9 Tact-9mm`, `M870 Pump`, `wpn_arc_disruptor`) to the character's `RightHand` weapon socket and drives Left-Hand support IK (`OnAnimatorIK` / `TwoBoneIK`) to the weapon's foregrip/support point so the character holds every weapon in a proper two-handed tactical stance.

---

## 2. Mathematical Model (`ThirdPersonPostureDomain.cs`)

All deterministic posture, locomotion blend, and aim-distribution math lives in `LastSignal.CoopZombies.Domain` (`"noEngineReferences": true`, `"references": []`, `CultureInfo.InvariantCulture`). Clamp `dt` to $[0.0, 0.05]$ seconds everywhere.

### 2.1 Planar Locomotion Blend (`moveX`, `moveY`)
Given world horizontal velocity $\vec{v}_{xz} = (v_x, v_z)$, character unit forward $\vec{f}$, unit right $\vec{r}$, and `maxSprintSpeed`:
$$m_{\text{fwd}} = \text{Clamp}\left(\frac{\vec{v}_{xz} \cdot \vec{f}}{\text{maxSprintSpeed}}, -1, 1\right), \qquad m_{\text{right}} = \text{Clamp}\left(\frac{\vec{v}_{xz} \cdot \vec{r}}{\text{maxSprintSpeed}}, -1, 1\right)$$
Smoothed exponentially via $\alpha = 1 - e^{-12.0 \cdot dt}$ to prevent snappy leg pops on rapid A/D strafing.

### 2.2 Upper-Body Aim Pitch Distribution
Given clamped aim pitch $\theta_p \in [-65^\circ, +65^\circ]$:
$$\theta_{\text{spine}} = 0.30 \cdot \theta_p, \qquad \theta_{\text{chest}} = 0.40 \cdot \theta_p, \qquad \theta_{\text{head}} = 0.30 \cdot \theta_p$$

### 2.3 Quantized Network Posture Payload (`4 bytes` Total)
For `#if LS_HAS_NGO` (`<= 80 KB/s` budget):
- `sbyte MoveXQuant` (`[-127..127]`)
- `sbyte MoveYQuant` (`[-127..127]`)
- `sbyte AimPitchQuant` (`[-65..+65]` deg)
- `byte StanceFlags` (`bit 0 = IsCrouching`, `bit 1 = IsSprinting`, `bit 2 = IsAds`, `bit 3 = IsReloading`, `bit 4 = IsDowned`)

---

## 3. File Ownership & Authoritative C# Contracts

| Layer | Target File Path | Action | Boundary Rule |
|---|---|---|---|
| **Domain** | `Assets/LastSignal/Scripts/CoopZombies/Domain/ThirdPersonPostureDomain.cs` | Create | `"noEngineReferences": true`, `"references": []` |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopThirdPersonBodyController.cs` | Create | Dual-rig visibility split, Synty Humanoid locomotion, aim pitch & world weapon socket |
| **Runtime** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopThirdPersonWeaponIkDriver.cs` | Create | Two-handed tactical grip IK (`OnAnimatorIK` / `LateUpdate` bone alignment, `0 B/frame` GC) |
| **Config** | `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset` | Wire | Reference free Synty POLYGON Starter Pack character prefab (`D-001`, zero hardcoded paths) |
| **Vendor** | `Assets/ThirdParty/` (Synty POLYGON Starter Pack) | **READ-ONLY** | **ZERO custom scripts** inside `Assets/ThirdParty/`; preserve `.meta` GUIDs; URP `17.5.0` material compatibility verified |
| **Tests** | `Tools/CzDomainVerify/ThirdPersonPostureDomainTests.cs`, `CoopThirdPersonBodyPlayModeTests.cs` | Create & Execute | `.NET 9` Domain + Unity PlayMode `0 B/frame` GC |

### Authoritative Pure C# Domain Contracts (`LastSignal.CoopZombies.Domain`)
```csharp
namespace LastSignal.CoopZombies.Domain
{
    [System.Flags]
    public enum ThirdPersonStanceFlags : byte
    {
        None        = 0,
        Crouching   = 1 << 0,
        Sprinting   = 1 << 1,
        AimingAds   = 1 << 2,
        Reloading   = 1 << 3,
        Downed      = 1 << 4
    }

    public readonly struct ThirdPersonPostureSnapshot
    {
        public readonly float SmoothedMoveX;      // [-1..1]
        public readonly float SmoothedMoveY;      // [-1..1]
        public readonly float CrouchWeight;       // [0..1]
        public readonly float SpinePitchDeg;      // 30% of aim pitch
        public readonly float UpperChestPitchDeg; // 40% of aim pitch
        public readonly float HeadPitchDeg;       // 30% of aim pitch
        public readonly float LeftHandIkWeight;   // 1.0 when holding rifle/pistol, 0.0 during mag-out reload
        public readonly ThirdPersonStanceFlags Flags;
    }

    public struct ThirdPersonPostureState
    {
        public float SmoothedMoveX;
        public float SmoothedMoveY;
        public float CrouchWeight;
        public float LeftHandIkWeight;

        public ThirdPersonPostureSnapshot Step(
            Float3 worldVelocityXZ,
            Float3 forwardUnit,
            Float3 rightUnit,
            float maxSprintSpeed,
            float aimPitchDeg,
            ThirdPersonStanceFlags flags,
            float dt);

        public void Reset();
    }
}
```

---

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

- **`WP-01` — Pure C# `ThirdPersonPostureDomain.cs`:** Implement `ThirdPersonPostureState`, `ThirdPersonPostureSnapshot`, 8-way locomotion smoothing, aim-pitch distribution (`30% / 40% / 30%`), `LeftHandIkWeight` dip during reload, and `4-byte` quantized pack/unpack helpers.
- **`WP-02` — Synty POLYGON Starter Pack URP Verification & `CoopPolygonThemeCatalog` Binding:** Verify the imported free Synty Starter Pack character prefab under `Assets/ThirdParty/` renders with `URP 17.5.0` (`0` pink shaders, valid Humanoid avatar) and bind it strictly through `CoopPolygonThemeCatalog.asset` (`D-001`, zero custom scripts in `Assets/ThirdParty/`).
- **`WP-03` — Dual-Rig Visibility & Grounded Shadow Controller (`CoopThirdPersonBodyController.cs`):**
  - Instantiate/parent the 3D Synty character cleanly under `CoopPlayer/ThirdPersonBodyRoot` at exact ground level (`localPosition.y = 0`, feet touching floor).
  - For `IsOwner`: set FP ViewModel `ShadowCastingMode.Off` and 3P Body `ShadowCastingMode.ShadowsOnly` (plus a clean Inspector/debug toggle `ShowFullBodyInLocalView` for 3rd-person inspection).
  - For `!IsOwner` (remote co-op teammates): disable FP ViewModel and set 3P Body `ShadowCastingMode.On`.
- **`WP-04` — Tactical Stance, Upper-Body Aim Pitch & Two-Handed Weapon Socket/IK (`CoopThirdPersonWeaponIkDriver.cs`):**
  - Attach a world-space weapon visual (`M9`, `M870`, `wpn_arc_disruptor`) to the Humanoid `RightHand` socket (swapping cleanly when the player switches weapons).
  - Apply `SpinePitchDeg`, `UpperChestPitchDeg`, and `HeadPitchDeg` in `LateUpdate()` (clamped `±65°`) and drive Left-Hand support IK smoothly to the weapon's foregrip/support point (blending `LeftHandIkWeight -> 0` cleanly during reload).
- **`WP-05` — `#if LS_HAS_NGO` 4-Byte Posture Sync & Clean Teardown:** Sync quantized posture (`4 bytes`) within `<= 80 KB/s`, reset cleanly on respawn/downed/`OnDisable()`.
- **`WP-06` — Automated `.NET 9` Domain Tests, PlayMode Zero-GC Tests & Bucket A Audits:** Verify aim-pitch math, quantization round-trip, `ShadowsOnly` vs `On` dual-rig split, `0 B/frame` GC, and `cz-s001` / `cz-s002` / `dotnet test`.