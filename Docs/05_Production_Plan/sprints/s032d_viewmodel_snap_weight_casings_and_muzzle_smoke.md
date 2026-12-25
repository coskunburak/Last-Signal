---
doc_id: LS-PLAN-S032D
sprint_id: S032D
project: Project Last Signal
version: 4.1.0
date: 2026-12-09
language: en
phase: P03 (Game-Feel Track)
days: D071-D072
status: PLANNED
paid_assets: "0 (URP Forward+ PointLight + Sonniss Mechanical/Brass Audio + PrimeTween $0)"
target_gate: G3
traceability: [REQ-COMBAT-002, REQ-VFX-002, REQ-PERF-001, ADR-008, ADR-012]
---

# `S032D` — ViewModel "Snap" Weight, Hot Casings, Bolt Blowback & Muzzle Smoke

> **Phase:** P03 — Black Ops Game-Feel Track (4 of 6) · **Timeline:** `D071–D072 (2 Focused Engineering Days / ~10–12 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** Sonniss GDC Mechanical/Casing Audio (`Assets/LastSignal/Audio/`) · PrimeTween (`com.kyrylokuzyk.primetween` UPM) · `URP 17.5.0 Forward+` Dynamic PointLight
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Replace toy-like linear weapon recovery with tactile *Call of Duty: Black Ops* ballistic weight: a `20–30 ms` high-velocity kickback impulse paired with a **2nd-order damped spring recovery**, visible **bolt/slide blowback**, hot **brass shell casings** spinning out of `EjectionPort` with metallic floor-bounce audio, lingering **muzzle heat-smoke wisps**, an unshadowed `URP Forward+` **muzzle flash `PointLight`**, and camera-synchronized weapon inertia roll on sprint start/stop and landing.

### 1.2 Root-Cause Diagnosis in Current Codebase
Direct code inspection of `CoopFirstPersonWeaponGrip.cs`, `CoopPlayerController.cs`, `CoopWeaponViewModelRig.cs`, and `CoopVfxPoolManager.cs` identified five feel gaps:
1. **Linear Recoil Recovery (`CoopFirstPersonWeaponGrip.cs:285-288`):** Using `Mathf.MoveTowards` makes every shot look like a mechanical piston sliding back at constant speed instead of a heavy spring settling into the shooter's shoulder.
2. **Over-Dampened Camera Punch (`CoopPlayerController.cs:2469`):** `_cameraPunchPitch` is multiplied down by `0.35f`, muting shotgun and rifle kick so high-caliber weapons feel identical to the starter pistol.
3. **Zero Muzzle Illumination:** Night/low-light arena combat (`CZ_Arena_AshCreek`) has no dynamic `PointLight` muzzle flash lighting up nearby walls and zombie faces on fire frames.
4. **Under-Utilized `EjectionPort` & Missing Muzzle Smoke:** `CoopWeaponViewModelRig.cs` already defines `MuzzleSocket` and `EjectionPort`, and `CoopVfxPoolManager` already pre-warms `MaxCasings`, but ejected casings lack camera-relative forward velocity inheritance, spin torque, and floor-tink audio, and there is no post-shot barrel smoke wisp.
5. **No Sprint/Land Weapon Inertia:** Starting or stopping sprint and landing from a jump lacks synchronized weapon weight dip and roll inertia.

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-COMBAT-002` (Weapon Tactile Feel), `REQ-VFX-002` (Zero-GC Pooled VFX), `REQ-PERF-001` (`0 B/frame` GC) |
| **Governing ADRs** | `ADR-008` (Modular Spring Solver in Pure C# Domain), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Viewmodel spring, muzzle smoke, and casing ejection are purely local 1P visual/audio polish; zero network overhead |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S032C` (Locational Zombie Reaction & Gore) · Next: `S032E` (Movement Flow, Slide & Camera Dynamics) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S032C Verified"] --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S032D: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["S032E: Movement Flow & Running Slide"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT` (`URP 17.5.0` Forward+ verified).
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] `PrimeTween.Runtime` linked in `LastSignal.CoopZombies.Runtime.asmdef`.
- [ ] Dedicated feature branch `feat/s032d-viewmodel-snap-casings-smoke`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `WeaponRecoilSpringDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []`, deterministic semi-implicit Euler spring |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopFirstPersonWeaponGrip.cs`, `CoopWeaponViewModelRig.cs`, `CoopPlayerController.cs` (Camera punch tuning), `CoopVfxPoolManager.cs` (Casing physics + muzzle smoke + `PointLight` flash), `CoopAudioCatalogAsset.cs` (Casing bounce clips) | Extend | Zero `Shader.Find`, `Layer 29` preserved for viewmodel, `ShadowCastingMode.Off`, `0 B/frame` GC |
| **Verification (`Tests`)** | `S032D_ViewModel_Spring_DomainTests.cs`, `S032D_ViewModel_Vfx_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine references
namespace LastSignal.CoopZombies.Domain
{
    public readonly struct WeaponSpringConfig
    {
        public readonly float Stiffness;          // e.g., 260f (snappy return)
        public readonly float Damping;            // e.g., 24f (slight crisp underdamp/settle)
        public readonly float KickBackZ;          // e.g., -0.045m Pistol, -0.085m Shotgun
        public readonly float KickPitchDegrees;   // e.g., 5.5° Pistol, 13.5° Shotgun
        public readonly float KickRollMaxDegrees; // e.g., +/- 2.4° randomized per shot
        public readonly float AdsScaleFactor;     // e.g., 0.45f (tighter kick in ADS so sights stay readable)
        public readonly float CameraPunchScale;   // e.g., 0.65f Pistol, 1.00f AR, 1.35f Shotgun

        public WeaponSpringConfig(
            float stiffness,
            float damping,
            float kickBackZ,
            float kickPitchDegrees,
            float kickRollMaxDegrees,
            float adsScaleFactor,
            float cameraPunchScale)
        {
            Stiffness = stiffness;
            Damping = damping;
            KickBackZ = kickBackZ;
            KickPitchDegrees = kickPitchDegrees;
            KickRollMaxDegrees = kickRollMaxDegrees;
            AdsScaleFactor = adsScaleFactor;
            CameraPunchScale = cameraPunchScale;
        }
    }

    /// <summary>
    /// 4-DOF zero-allocation damped harmonic oscillator for first-person weapon snap & settle.
    /// Tracks Z-kickback, Pitch, Yaw, and Roll with sub-step stability up to dt = 0.05s.
    /// </summary>
    public sealed class WeaponRecoilSpringDomain
    {
        public float PosZ { get; private set; }
        public float PitchDeg { get; private set; }
        public float YawDeg { get; private set; }
        public float RollDeg { get; private set; }

        private float _velZ, _velPitch, _velYaw, _velRoll;

        public void ApplyShotImpulse(in WeaponSpringConfig cfg, float adsAmount01, float signedJitterNeg1To1)
        {
            float scale = 1f - (1f - cfg.AdsScaleFactor) * adsAmount01;
            _velZ += cfg.KickBackZ * scale * 28f;
            _velPitch += cfg.KickPitchDegrees * scale * 22f;
            _velRoll += cfg.KickRollMaxDegrees * signedJitterNeg1To1 * scale * 18f;
            _velYaw += cfg.KickRollMaxDegrees * 0.45f * signedJitterNeg1To1 * scale * 14f;
        }

        public void Step(float dt, in WeaponSpringConfig cfg)
        {
            // Clamp dt to <= 0.033s or sub-step twice for unconditional numerical stability
            if (dt <= 0f) return;
            float clamped = dt > 0.05f ? 0.05f : dt;
            int steps = clamped > 0.02f ? 2 : 1;
            float h = clamped / steps;

            for (int i = 0; i < steps; i++)
            {
                StepAxis(ref PosZ, ref _velZ, cfg.Stiffness, cfg.Damping, h);
                StepAxis(ref PitchDeg, ref _velPitch, cfg.Stiffness, cfg.Damping, h);
                StepAxis(ref YawDeg, ref _velYaw, cfg.Stiffness, cfg.Damping, h);
                StepAxis(ref RollDeg, ref _velRoll, cfg.Stiffness, cfg.Damping, h);
            }
        }

        public void Reset()
        {
            PosZ = PitchDeg = YawDeg = RollDeg = 0f;
            _velZ = _velPitch = _velYaw = _velRoll = 0f;
        }

        private static void StepAxis(ref float x, ref float v, float k, float c, float h)
        {
            float a = -k * x - c * v;
            v += a * h;
            x += v * h;
        }
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **Unconditional Spring Stability:** Sub-stepping when `dt > 0.02s` guarantees the viewmodel spring NEVER explodes or oscillates to `NaN` even during a `15 FPS` hitch.
2. **URP Forward+ Muzzle Light Rule:** The muzzle `PointLight` MUST have `LightShadows.None` (zero shadow-map render pass!), `intensity` driven to `0` when inactive, and `enabled = false` once decay finishes so it consumes `0` GPU cluster cost outside the `45 ms` fire window.
3. **Layer 29 Viewmodel Isolation:** Bolt/slide child meshes stay on `Layer 29` (`FirstPersonViewmodel`), while ejected casings and muzzle smoke spawn on `Layer 2` (`Ignore Raycast`) in world space so they never clip through the viewmodel camera near-plane.

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `WeaponRecoilSpringDomain` & Per-Weapon Ballistic Profiles
- **Schedule Window:** Day 1 Morning (`D071`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Domain/WeaponRecoilSpringDomain.cs`
- **Concrete Implementation Steps:**
  1. Implement `WeaponRecoilSpringDomain` with 2-substep semi-implicit Euler integration and resting-epsilon snapping (`|x| < 1e-4 && |v| < 1e-4` -> `0`).
  2. Define tuned `WeaponSpringConfig` presets for all 7 weapons (Pistol crisp `280/26`, SMG tight high-RPM `320/30`, AR punchy `250/23`, Shotgun heavy kick `190/19`, DMR authoritative `220/21`, Wonder Weapon harmonic `240/22`).
  3. Add `ApplyLandingDip(float verticalImpactSpeed)` and `ApplySprintTransitionRoll(bool enteringSprint)` impulse helpers for camera-synchronized weapon inertia.
- **Definition of Done:** `.NET 9` tests confirm zero `NaN`/divergence across `dt = 0.004s .. 0.100s` and exact ADS dampening scale.

### `WP-02` — Replace Linear Recovery in `CoopFirstPersonWeaponGrip` & Tune Camera Punch
- **Schedule Window:** Day 1 Midday (`D071`)
- **Primary Target Surface:** `CoopFirstPersonWeaponGrip.cs`, `CoopPlayerController.cs`
- **Concrete Implementation Steps:**
  1. Replace linear `Mathf.MoveTowards` recoil recovery in `CoopFirstPersonWeaponGrip.cs:285-288` with `WeaponRecoilSpringDomain.Step(Time.deltaTime, activeConfig)`.
  2. Apply `PosZ` kickback and `(PitchDeg, YawDeg, RollDeg)` rotational kick additively on top of hip/ADS base pose so ADS sight alignment (`AdsSightAnchor`) stays rock-solid while visibly kicking into the shoulder.
  3. In `CoopPlayerController.cs:2469`, replace hardcoded `0.35f` camera punch dampening with per-weapon `activeConfig.CameraPunchScale` (`0.65f` Pistol -> `1.35f` Shotgun) + subtle `1.2°` FOV punch (`_cameraPunchFovKick`) that decays smoothly via PrimeTween/spring.
  4. Wire sprint start/stop and jump-landing events into `CoopFirstPersonWeaponGrip` for `±2.0°` weapon inertia roll and `-0.035m` landing weight dip.
- **Definition of Done:** Every weapon class feels mechanically distinct in both hipfire and ADS; sights return cleanly to center with zero floaty drift.

### `WP-03` — Optional Bolt / Slide Blowback Micro-Animation (`CoopWeaponViewModelRig`)
- **Schedule Window:** Day 1 Afternoon (`D071`)
- **Primary Target Surface:** `CoopWeaponViewModelRig.cs`, `CoopFirstPersonWeaponGrip.cs`
- **Concrete Implementation Steps:**
  1. Add optional `[SerializeField] public Transform BoltOrSlideTransform;` and `public Vector3 BoltBlowbackLocalOffset = new Vector3(0f, 0f, -0.045f);` to `CoopWeaponViewModelRig.cs` (caches initial local position in `Awake()`).
  2. On every shot, if `BoltOrSlideTransform != null`, run a zero-allocation `PrimeTween.Tween.LocalPosition` (or lightweight `55 ms` triangle wave: `18 ms` back -> `37 ms` slam forward) to visually cycle the slide/bolt.
  3. If the weapon prefab has no separate bolt child mesh, fail silently (`if (BoltOrSlideTransform == null) return;`) with zero errors.
- **Definition of Done:** Any weapon with a bolt/slide sub-mesh visibly cycles per shot; weapons without one remain unaffected.

### `WP-04` — Hot Brass Casing Ejection Physics & Sonniss Floor-Bounce Audio
- **Schedule Window:** Day 2 Morning (`D072`)
- **Primary Target Surface:** `CoopVfxPoolManager.cs`, `CoopAudioCatalogAsset.cs`, `CoopPriorityAudioDirector.cs`
- **Concrete Implementation Steps:**
  1. Upgrade casing spawn in `CoopVfxPoolManager.cs` using `EjectionPort.position` and camera-right/up basis:
     - Eject velocity: `right * (1.8..2.6 m/s) + up * (1.1..1.7 m/s) + forward * (-0.3..+0.4 m/s) + playerVelocity * 0.5f`.
     - Angular spin: `(380..720°/s)` tumble across 2 axes.
     - Color-code casing tint via existing `MaterialPropertyBlock`: brass for Pistol/SMG/AR, crimson hull for Shotgun (`12ga` shell).
  2. Estimate ground-impact time via a single `Physics.RaycastNonAlloc` downward from `EjectionPort` (or analytic `y <= groundY` check inside the pooled casing ticker — zero `Rigidbody` physics cost!).
  3. On first floor bounce (`~0.38–0.55 s` after shot), trigger a subtle, throttled (`max 1 per 90 ms`) Sonniss brass-casing-tink clip on `AmbienceFoley` (`Tier 5`, low volume `0.22f`, pitch jitter `±0.08`).
- **Definition of Done:** Hot brass shells arc cleanly across the lower-right viewport with crisp metallic floor tinks and `0 B/frame` GC.

### `WP-05` — Lingering Muzzle Heat-Smoke Wisp & URP Forward+ `PointLight` Flash
- **Schedule Window:** Day 2 Midday (`D072`)
- **Primary Target Surface:** `CoopVfxPoolManager.cs`, `CoopFirstPersonWeaponGrip.cs`
- **Concrete Implementation Steps:**
  1. Add a single pre-warmed unshadowed `PointLight` (`LightShadows.None`, `color = #FFBE6B`, `range = 5.5f`, `intensity = 0f`, `enabled = false`) attached to the local player's weapon rig / `MuzzleSocket`.
  2. On fire, snap `enabled = true`, `intensity = 3.2f` (Shotgun `4.5f`), and decay exponentially to `0f` over `45 ms` (`enabled = false` at `intensity < 0.05f`).
  3. Add a pooled `MuzzleSmoke` `ParticleSystem` emitter (`maxParticles = 24`, `ParticleSystem.Emit(1..2)` on fire, `0 B` GC) spawning soft rising grey-white wisps (`0.55–0.85 s` lifetime, subtle upward curl) at `MuzzleSocket` — intensifies slightly after `>= 5` rapid shots ("hot barrel" cue).
  4. Respect quality presets (`Low` disables muzzle smoke wisp, keeps muzzle `PointLight` flash).
- **Definition of Done:** Firing in dark corridors briefly illuminates walls and zombie faces; rapid fire leaves a readable barrel smoke trail with zero draw-call bloat.

### `WP-06` — Automated Unit & PlayMode Verification Suite
- **Schedule Window:** Day 2 Afternoon (`D072`)
- **Primary Target Surface:** `S032D_ViewModel_Spring_DomainTests.cs`, `S032D_ViewModel_Vfx_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` domain tests verifying spring stability at `dt = 0.008s`, `0.016s`, `0.050s`, settling within `< 0.45s`, ADS recoil scaling, and landing/sprint impulses.
  2. Write PlayMode tests verifying: muzzle `PointLight` disables cleanly after `0.06s`, `LightShadows.None` enforced, casing pool stays `<= MaxCasings`, and `0 B/frame` steady-state GC over 120 shots.
  3. Run Bucket A CLI checks and deliver exact Unity Test Runner filters to owner.
- **Definition of Done:** `100%` Bucket A pass; owner verifies Bucket B with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S032D` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Struct-based spring state, `ParticleSystem.Emit(int)`, analytic casing bounce (no `Rigidbody`/`Collider` per shell). |
| **Dynamic Lighting Cost** | **`<= 1` unshadowed `PointLight`** | `LightShadows.None`; `enabled = false` whenever inactive (`> 95%` of frames). |
| **VFX Pool Caps** | **Casings `<= MaxCasings`, Smoke `<= 24`** | Pre-warmed FIFO ring buffers; zero runtime `Instantiate`. |
| **Network Bandwidth** | **`+0 B/s` delta** | Strictly local 1P presentation; zero network traffic added. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S032D` |
|---:|---|---|
| 1 | **Spring Explosion During Editor/Frame Hitch (`dt = 0.25s`)** | Clamp `dt <= 0.05f` and sub-step twice inside `WeaponRecoilSpringDomain.Step()`. |
| 2 | **Muzzle `PointLight` Stuck On After Weapon Swap / Downed** | Force `intensity = 0f; enabled = false;` in `OnWeaponSwapped()` and `OnDisable()`. |
| 3 | **Casings Clipping Through ViewModel Near Clip Plane** | Spawn casings at `EjectionPort` offset `+0.06m` right on `Layer 2` (`Ignore Raycast`); never attach casings as children of weapon rig. |
| 4 | **Casing Floor-Tink Spam During Full-Auto SMG Dump** | Enforce `90 ms` minimum cooldown on casing-bounce audio so full-auto sounds natural and never steals voices. |
| 5 | **ADS Reticle Obscured by Muzzle Smoke** | Offset smoke emission `+0.08m` forward and cap alpha at `0.28` while `CurrentAdsAmount > 0.5f`. |

## 7. Multi-Bucket Verification Plan

### 7.1 Mandatory CLI Pre-Close & Post-Close Commands (Bucket A)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```

### 7.2 Concrete Sprint Verification Matrix
| Test ID | Bucket | Test Scenario | Pass Assertion |
|---|---|---|---|
| `S032D-T01` | **Bucket A** | Static audits + `.NET 9` `WeaponRecoilSpringDomain` stability tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S032D-T02` | **Bucket B** | Unity EditMode `S032D_ViewModel_Spring_DomainTests` | `0` compile errors/warnings, `100%` pass |
| `S032D-T03` | **Bucket B** | Unity PlayMode `S032D_ViewModel_Vfx_PlayModeTests` + `CoopVfxZeroAllocPlayModeTests` | Muzzle light auto-off, `LightShadows.None`, `0 B` GC |
| `S032D-T04` | **Manual Feel QA** | Live Play in `CZ_Arena_AshCreek` (Hipfire, ADS, Rapid-Fire, Jump-Land) | Snappy spring kick, hot brass + tink, warm muzzle flash + smoke |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| Excessive camera punch causing motion sickness on high-RPM weapons | Medium / Medium | Cap cumulative camera pitch kick and scale by `0.55x` while in ADS; expose intensity multiplier in profile. | Lower `CameraPunchScale` in `WeaponSpringConfig`. |
| Missing `EjectionPort` on a weapon prefab | Low / Low | Fall back to `MuzzleSocket` + local right offset `(0.06, 0.02, -0.18)` if `EjectionPort == null`. | Skip casing spawn cleanly without null exception. |
| Muzzle light flickering on low-end GPUs | Low / Low | Unshadowed Forward+ light has negligible cost; expose toggle in Graphics settings. | Disable muzzle light on Low preset. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed on `feat/s032d-viewmodel-snap-casings-smoke`.
- [ ] Linear `Mathf.MoveTowards` recoil recovery fully replaced by `WeaponRecoilSpringDomain`.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S032D`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Fire as CoopPlayerController (OnShotFired)
    participant Spring as WeaponRecoilSpringDomain
    participant Grip as CoopFirstPersonWeaponGrip
    participant Vfx as CoopVfxPoolManager
    participant Audio as CoopPriorityAudioDirector

    Fire->>Spring: ApplyShotImpulse(cfg, adsAmount, jitter)
    Fire->>Grip: TriggerBoltBlowback() + EnableMuzzleLight(45ms)
    Fire->>Vfx: SpawnEjectedCasing(EjectionPort, playerVel) + EmitMuzzleSmoke()
    Vfx-->>Audio: OnCasingFloorBounce (throttled 90ms) -> Sonniss Brass Tink
```

### 10.2 Per-Weapon Spring & Punch Calibration
| Weapon Class | Stiffness / Damping | KickBack Z (`m`) | Kick Pitch (`°`) | Camera Punch Scale | Casing Type |
|---|---|---|---|---|---|
| **Pistol** | `280 / 26` | `-0.045` | `5.5°` | `0.65` | Brass 9mm |
| **SMG** | `320 / 30` | `-0.038` | `4.2°` | `0.70` | Brass 9mm |
| **Assault Rifle** | `250 / 23` | `-0.060` | `7.0°` | `1.00` | Brass 5.56 |
| **Shotgun** | `190 / 19` | `-0.095` | `13.5°` | `1.35` | Red 12ga Hull |
| **DMR** | `220 / 21` | `-0.078` | `10.0°` | `1.15` | Brass 7.62 |

## 11. Ready-to-Drop Automated Test Blueprint (`S032D_ViewModel_Spring_DomainTests.cs`)

```csharp
using System;
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032D_ViewModel_Spring_DomainTests
    {
        private WeaponRecoilSpringDomain _spring;
        private WeaponSpringConfig _rifleCfg;

        [SetUp]
        public void SetUp()
        {
            _spring = new WeaponRecoilSpringDomain();
            _rifleCfg = new WeaponSpringConfig(250f, 23f, -0.060f, 7.0f, 2.2f, 0.45f, 1.0f);
        }

        [Test]
        public void ShotImpulse_KicksBackwardFastAndSettlesWithinHalfSecond()
        {
            _spring.ApplyShotImpulse(_rifleCfg, adsAmount01: 0f, signedJitterNeg1To1: 0.5f);

            // Step 30ms -> should reach strong negative Z kick
            _spring.Step(0.015f, _rifleCfg);
            _spring.Step(0.015f, _rifleCfg);
            Assert.Less(_spring.PosZ, -0.02f, "Weapon must kick backward sharply within 30ms.");

            // Step remaining 500ms -> should settle near 0
            for (int i = 0; i < 35; i++)
                _spring.Step(0.016f, _rifleCfg);

            Assert.Less(Math.Abs(_spring.PosZ), 0.002f, "Spring must settle cleanly within ~0.55s.");
            Assert.Less(Math.Abs(_spring.PitchDeg), 0.15f);
        }

        [Test]
        public void Spring_RemainsNumericallyStableUnderFrameHitch()
        {
            _spring.ApplyShotImpulse(_rifleCfg, 0f, -1f);
            for (int i = 0; i < 20; i++)
                _spring.Step(0.100f, _rifleCfg); // 10 FPS hitch

            Assert.IsFalse(float.IsNaN(_spring.PosZ));
            Assert.IsFalse(float.IsInfinity(_spring.PitchDeg));
            Assert.Less(Math.Abs(_spring.PitchDeg), 1.0f);
        }

        [Test]
        public void AdsMode_ScalesKickDownByAdsFactor()
        {
            var hipSpring = new WeaponRecoilSpringDomain();
            var adsSpring = new WeaponRecoilSpringDomain();

            hipSpring.ApplyShotImpulse(_rifleCfg, 0f, 1f);
            adsSpring.ApplyShotImpulse(_rifleCfg, 1f, 1f);

            hipSpring.Step(0.02f, _rifleCfg);
            adsSpring.Step(0.02f, _rifleCfg);

            Assert.Less(Math.Abs(adsSpring.PosZ), Math.Abs(hipSpring.PosZ) * 0.55f);
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S032D` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S032D_ViewModel_Spring_DomainTests`
   - PlayMode filter: `S032D_ViewModel_Vfx_PlayModeTests;CoopVfxZeroAllocPlayModeTests`
3. **Live Play Feel Check (`CZ_Arena_AshCreek`):**
   - Fire Pistol, AR, and Shotgun in hipfire and ADS — verify snappy spring return, visible hot brass arcing right + floor tink, dark-corridor muzzle light flash, and subtle rising barrel smoke after burst fire.
