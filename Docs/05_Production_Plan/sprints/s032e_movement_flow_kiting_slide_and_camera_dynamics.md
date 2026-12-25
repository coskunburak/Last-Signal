---
doc_id: LS-PLAN-S032E
sprint_id: S032E
project: Project Last Signal
version: 4.1.0
date: 2026-12-09
language: en
phase: P03 (Game-Feel Track)
days: D073-D074
status: PLANNED
paid_assets: "0 (Imported Running Slide Anim + Sonniss Slide Foley + PrimeTween $0)"
target_gate: G3
traceability: [REQ-MOV-001, REQ-CTRL-002, REQ-PERF-001, ADR-002, ADR-008, ADR-012]
---

# `S032E` — Movement Flow: Running Slide, Kiting Glide & Camera Dynamics

> **Phase:** P03 — Black Ops Game-Feel Track (5 of 6) · **Timeline:** `D073–D074 (2 Focused Engineering Days / ~10–12 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** Newly Imported **Running Slide** Animation (`Assets/LastSignal/Animations/CoopPlayer/` or `Assets/ThirdParty/Animation/`) · Sonniss GDC Slide/Cloth/Gravel Audio · PrimeTween (`com.kyrylokuzyk.primetween` UPM)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Elevate zombie-training ("kiting") into fluid *Call of Duty: Black Ops Cold War / BO6* motion: wire a responsive **Running Slide** (`Sprint + Crouch` -> `1.38x` burst with friction decay, `0.72 m` low camera dip, tactical weapon cant, 3P Running Slide animation clip, and Jump/Sprint slide-cancel), dynamic **FOV kinetics** (`+6°` Sprint, `+9°` Slide, smooth ADS focus), **`1.5–2.0°` strafe camera roll**, footstep-synced micro-headbob, and **beveled corner-glide** so players never snag on crates or doorway frames while weaving around a 30-zombie train.

### 1.2 Root-Cause Diagnosis in Current Codebase
Inspection of `CoopPlayerController.cs` (2,619 LOC) reveals four movement-feel limitations:
1. **Binary Crouch Only (`CoopPlayerController.cs:338-360`):** Pressing Crouch while sprinting immediately drops the player into slow crouching speed (`CrouchingColliderHeight = 1.15f`, `CrouchingEyeHeightMeters = 1.05f`) instead of launching a momentum-preserving tactical slide.
2. **Flat Camera Kinetics:** `_baseFovDegrees = 90f` only reacts to ADS zoom (`ActiveAdsZoomMultiplier`), lacking speed-proportional sprint/slide FOV expansion and strafe roll tilt.
3. **Corner Snagging While Kiting:** Standard `CharacterController` collisions against sharp 90° crate/pillar corners can abruptly zero horizontal velocity during tight zombie trains.
4. **God-Object Risk (`CoopPlayerController.cs`):** All slide physics curves, cooldowns, and camera dynamic offsets MUST live in a Pure C# `TacticalMovementDomain.cs` + dedicated `CoopCameraDynamicsPresenter.cs` component rather than bloating `CoopPlayerController.cs`.

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-MOV-001` (Fluid FPS Locomotion & Kiting), `REQ-CTRL-002` (Zero-Friction Controls), `REQ-PERF-001` (`0 B/frame` GC) |
| **Governing ADRs** | `ADR-002` (New Input System ONLY), `ADR-008` (Modular Decomposition), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Slide state bit fits cleanly into existing `CoopMovementInputFlags` / movement state without exceeding `531 B` snapshot cap |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S032D` (ViewModel Snap Weight & Casings) · Next: `S032F` (Dopamine Loop: Score Stream & Power-Up Rhythm) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S032D Verified"] --> Anim["Verify Running Slide Anim & Sonniss Slide Foley"]
    Anim --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S032E: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["S032F: Dopamine Score Stream & Power-Ups"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] **Running Slide** animation `.fbx`/`.anim` is present in the project (Humanoid rig, Root Transform Position Y baked into pose, Loop Time = OFF).
- [ ] Sonniss slide/cloth/gravel scrape `.wav` clips curated under `Assets/LastSignal/Audio/CombatFeedback/` (or `Audio/CoopZombies/`).
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`.
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] Dedicated feature branch `feat/s032e-movement-flow-slide-camera`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `TacticalMovementDomain.cs` (New), `CameraDynamicsDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopCameraDynamicsPresenter.cs` (New), `CoopPlayerController.cs` (Slide execution + corner-glide hook), `CoopFirstPersonWeaponGrip.cs` (Slide cant `-22°` roll), `CoopAudioCatalogAsset.cs` (Slide foley clips) | Create / Extend | Keep `CoopPlayerController` net growth `<= +55 LOC`; zero `UnityEngine.Input.`; `0 B/frame` GC |
| **Animator Assets** | `Assets/LastSignal/Animations/CoopPlayer/` Player Animator Controller (`IsSliding` bool -> Running Slide state) | Extend | Preserve existing locomotion transitions; zero broken clips |
| **Verification (`Tests`)** | `S032E_Movement_Slide_DomainTests.cs`, `S032E_Movement_Slide_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine references
namespace LastSignal.CoopZombies.Domain
{
    public readonly struct SlideStateSnapshot
    {
        public readonly bool IsSliding;
        public readonly float NormalizedProgress01; // 0 -> 1 over SlideDurationSeconds
        public readonly float SpeedMultiplier;      // 1.38x -> 0.55x ease-out curve
        public readonly float TargetEyeHeightMeters;// 0.72m during slide
        public readonly float TargetColliderHeight; // 0.95m during slide
        public readonly float WeaponCantRollDegrees;// -22f° Black Ops tactical slide cant

        public SlideStateSnapshot(
            bool isSliding,
            float normalizedProgress01,
            float speedMultiplier,
            float targetEyeHeightMeters,
            float targetColliderHeight,
            float weaponCantRollDegrees)
        {
            IsSliding = isSliding;
            NormalizedProgress01 = normalizedProgress01;
            SpeedMultiplier = speedMultiplier;
            TargetEyeHeightMeters = targetEyeHeightMeters;
            TargetColliderHeight = targetColliderHeight;
            WeaponCantRollDegrees = weaponCantRollDegrees;
        }
    }

    /// <summary>
    /// Deterministic Black Ops Running Slide state machine with cooldown,
    /// slope awareness, and Jump/Sprint slide-cancel support.
    /// </summary>
    public sealed class TacticalMovementDomain
    {
        public const float MinSprintDurationBeforeSlide = 0.22f; // prevents stationary crouch-spam
        public const float SlideDurationSeconds = 0.68f;
        public const float SlideCooldownSeconds = 0.55f;         // prevents infinite slide-boost macro
        public const float InitialSpeedMultiplier = 1.38f;
        public const float EndSpeedMultiplier = 0.55f;
        public const float SlideEyeHeightMeters = 0.72f;
        public const float SlideColliderHeight = 0.95f;

        private float _continuousSprintTime;
        private float _slideElapsed;
        private float _cooldownRemaining;
        public bool IsSliding { get; private set; }

        public bool TryStartSlide(bool isGrounded, bool isSprinting, float horizontalSpeedRatio01)
        {
            if (IsSliding || !isGrounded || !isSprinting) return false;
            if (_cooldownRemaining > 0f) return false;
            if (_continuousSprintTime < MinSprintDurationBeforeSlide || horizontalSpeedRatio01 < 0.75f) return false;

            IsSliding = true;
            _slideElapsed = 0f;
            return true;
        }

        public void CancelSlide()
        {
            if (!IsSliding) return;
            IsSliding = false;
            _cooldownRemaining = SlideCooldownSeconds;
        }

        public SlideStateSnapshot Step(float dt, bool isGrounded, bool isSprinting)
        {
            // WP-01: Update sprint timer, cooldown, and quadratic ease-out slide speed curve
            return default;
        }

        public void Reset()
        {
            IsSliding = false;
            _continuousSprintTime = 0f;
            _slideElapsed = 0f;
            _cooldownRemaining = 0f;
        }
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **Anti-Ceiling-Clip Stand-Up Check:** Before exiting Slide (or Crouch) back to `StandingColliderHeight`, `CoopPlayerController` MUST execute a single `Physics.SphereCastNonAlloc` upward (`radius = 0.32m`, `Environment` mask). If obstructed, transition smoothly into `IsCrouching = true` instead of clipping the player's head into geometry.
2. **Slide-Cancel Feel Without Speed-Exploit:** Jumping or tapping Sprint after `>= 0.25 s` of sliding cleanly cancels the slide into standing/jump momentum, while `SlideCooldownSeconds = 0.55f` prevents infinite bunny-hop macro loops.
3. **Preserve Existing `0.45 m` Swarm Grace:** Do NOT tighten or regress the existing `0.45 m` zombie swarm pass-through grace; ensure sliding maintains full `0.45 m` grace so players can pull off clutch last-millisecond kiting escapes.

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `TacticalMovementDomain` & `CameraDynamicsDomain`
- **Schedule Window:** Day 1 Morning (`D073`)
- **Primary Target Surface:** `TacticalMovementDomain.cs`, `CameraDynamicsDomain.cs`
- **Concrete Implementation Steps:**
  1. Implement `TacticalMovementDomain` with exact sprint-threshold (`0.22 s`), quadratic ease-out slide velocity (`1.38x -> 0.55x` over `0.68 s`), cooldown (`0.55 s`), and `CancelSlide()`.
  2. Implement `CameraDynamicsDomain` computing 3 smooth target channels (all zero-allocation floats):
     - **Dynamic FOV Offset:** `0°` idle/walk, `+6.0°` Sprint, `+9.0°` Slide, blended cleanly toward `BaseFov * AdsZoomMultiplier` when ADS (`CurrentAdsAmount`).
     - **Strafe Camera Roll:** `-1.8° * lateralInput` (moving right tilts camera subtly right `1.8°`, moving left tilts left, scaled to `0.35x` during ADS so aiming stays level).
     - **Slide Camera Roll:** `+2.8°` tactical roll during slide + `-0.33m` eye dip (`1.05m -> 0.72m`).
  3. Add accessibility clamp (`CameraMotionScale` `0.0..1.0`, default `1.0`) so motion-sensitive players can reduce roll/bob cleanly.
- **Definition of Done:** `.NET 9` tests validate slide entry/exit, cooldown gating, FOV targets, and ADS roll suppression.

### `WP-02` — Running Slide Execution & 3P Animator Integration
- **Schedule Window:** Day 1 Midday (`D073`)
- **Primary Target Surface:** `CoopPlayerController.cs`, `Assets/LastSignal/Animations/CoopPlayer/` Animator Controller
- **Concrete Implementation Steps:**
  1. In `CoopPlayerController`, route `Sprint + Crouch Pressed` through `TacticalMovementDomain.TryStartSlide(...)`:
     - Lock slide direction vector to the player's horizontal forward/move vector on entry (allowing `±18°` slight steering influence during slide for kiting control).
     - Allow **Hipfire & ADS firing while sliding** (iconic *Black Ops* slide-shooting!).
     - Lower `CharacterController.height` to `0.95f` and center `Y` to `0.475f` during slide; perform `SphereCastNonAlloc` headroom check on exit before restoring standing height.
  2. Wire the newly imported **Running Slide** animation into the Player `AnimatorController` via cached `Animator.StringToHash("IsSliding")`:
     - Transition `Sprint/Locomotion -> RunningSlide` (`0.08 s` fast crossfade, `Has Exit Time = false`).
     - Transition `RunningSlide -> Crouch/Locomotion` (`0.14 s` smooth crossfade on `!IsSliding`).
  3. Trigger `CoopFirstPersonWeaponGrip` tactical slide cant (`-22°` roll, `-0.04m` Y offset) smoothly when `IsSliding && CurrentAdsAmount < 0.25f`.
- **Definition of Done:** Running Slide plays cleanly in both 1P (camera dip + weapon cant + slide-shooting) and 3P/shadow (Running Slide clip), with zero ceiling clipping.

### `WP-03` — `CoopCameraDynamicsPresenter` (Dynamic FOV, Strafe Roll & Headbob)
- **Schedule Window:** Day 1 Afternoon (`D073`)
- **Primary Target Surface:** `CoopCameraDynamicsPresenter.cs` (New), `CoopPlayerController.cs`
- **Concrete Implementation Steps:**
  1. Create `CoopCameraDynamicsPresenter : MonoBehaviour` that reads `CoopPlayerController` locomotion state (`HorizontalSpeed`, `LateralInput`, `IsSprinting`, `IsSliding`, `CurrentAdsAmount`, `IsGrounded`).
  2. Apply damped-spring FOV interpolation (`_playerCamera.fieldOfView`, `6–10°/s` snappy response) combining `BaseFovDegrees`, `CameraDynamicsDomain` sprint/slide offset, ADS zoom, and `S032D` shot FOV kick without conflicting overrides.
  3. Apply additive camera roll (`StrafeRoll + SlideRoll + CameraPunchRoll`) and subtle figure-8 headbob (`±0.018m` walk, `±0.032m` sprint, `0m` during slide, `0.2x` during ADS) onto `_visualCameraRoot`.
  4. Ensure landing from a jump triggers a crisp `110 ms` camera weight dip (`-0.06m` to `-0.12m` scaled by fall speed) via PrimeTween or spring, synced with `CoopFootstepAudioPresenter` landing thud.
- **Definition of Done:** Movement feels alive and grounded with zero camera jitter or fighting between ADS, recoil punch, and movement roll.

### `WP-04` — Kiting Corner-Glide Assist & Swarm-Grace Synergy
- **Schedule Window:** Day 2 Morning (`D074`)
- **Primary Target Surface:** `CoopPlayerController.cs`
- **Concrete Implementation Steps:**
  1. Add a lightweight, zero-allocation **Corner-Glide Deflection** inside `CoopPlayerController` horizontal move step: when `CharacterController.Move` hits a lateral obstacle (`normal.y < 0.25f`) at a shallow grazing angle (`dot(moveDir, -hitNormal) < 0.65f`), project remaining horizontal displacement cleanly along `Vector3.ProjectOnPlane(moveDir, hitNormal)` so the player glides smoothly past crate/wall corners while kiting.
  2. Verify `0.45 m` zombie swarm pass-through grace remains active during both Sprint and Running Slide so players can slip past closing zombie gaps without getting body-blocked unfairly.
- **Definition of Done:** Running and sliding diagonally past arena pillars/crates glides smoothly without dead-stopping.

### `WP-05` — Sonniss Slide-Scrape Foley & Surface-Aware Audio
- **Schedule Window:** Day 2 Midday (`D074`)
- **Primary Target Surface:** `CoopAudioCatalogAsset.cs`, `CoopFootstepAudioPresenter.cs`, `CoopPriorityAudioDirector.cs`
- **Concrete Implementation Steps:**
  1. Curate `2–3` Sonniss gravel/concrete/cloth slide-scrape clips into `Assets/LastSignal/Audio/CombatFeedback/Movement/` (`Decompress On Load`, `Force To Mono`).
  2. Add `SlideStartClips` and `SlideLoopOrScrapeClips` to `CoopAudioCatalogAsset.cs`.
  3. Trigger slide foley on `TryStartSlide` (pitch varied `±0.05`, routed to `AmbienceFoley` / `WeaponsPlayer` non-spatial local layer) and fade out cleanly over `60 ms` if the player slide-cancels early.
- **Definition of Done:** Every slide has crisp tactile ground-scrape audio that cuts cleanly on slide-cancel.

### `WP-06` — Automated Unit & PlayMode Verification Suite
- **Schedule Window:** Day 2 Afternoon (`D074`)
- **Primary Target Surface:** `S032E_Movement_Slide_DomainTests.cs`, `S032E_Movement_Slide_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` domain tests validating: minimum sprint duration before slide (`0.22 s`), speed curve (`1.38x -> 0.55x`), `0.55 s` cooldown anti-spam, `CancelSlide()`, FOV expansion targets, and ADS roll attenuation.
  2. Write PlayMode tests verifying: `CharacterController` height lowers to `0.95m` during slide and restores cleanly on exit, low-ceiling obstruction forces crouch instead of clipping, `0 B/frame` GC during continuous sprint-slide-cancel cycles.
  3. Run Bucket A CLI checks and hand off exact Unity Test Runner filters to owner.
- **Definition of Done:** `100%` Bucket A pass; owner verifies Bucket B with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S032E` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | `SphereCastNonAlloc`, cached `Animator.StringToHash`, zero per-frame allocations in `CoopCameraDynamicsPresenter`. |
| **God-Object Discipline** | **`CoopPlayerController` net delta `<= +55 LOC`** | Keep slide math in `TacticalMovementDomain` and camera FOV/roll/bob in `CoopCameraDynamicsPresenter`. |
| **Network Bandwidth** | **`<= +1 bit` (inside existing flags byte)** | Pack `IsSliding` into existing `CoopMovementInputFlags` / player state byte (`+0 B` packet growth). |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S032E` |
|---:|---|---|
| 1 | **Infinite Slide-Cancel Speed Macro** | Enforce `SlideCooldownSeconds = 0.55f` and `MinSprintDurationBeforeSlide = 0.22f` in `TacticalMovementDomain`. |
| 2 | **Sliding Under Low Cover & Clipping Through Ceiling on Exit** | Upward `SphereCastNonAlloc` checks `StandingColliderHeight` clearance; if blocked, exit into `IsCrouching = true`. |
| 3 | **Sliding Off a Ledge into Mid-Air** | If `!isGrounded` for `> 0.12 s` during slide, cancel slide cleanly into airborne state so gravity behaves normally. |
| 4 | **FOV Conflict Between ADS, Sprint, and Recoil Kick** | Single authoritative writer (`CoopCameraDynamicsPresenter`) owns `_playerCamera.fieldOfView` every frame. |
| 5 | **Motion Sickness from Strafe Roll / Bob** | Expose `CameraMotionScale` (`0..1`) setting so roll and bob can be dialed down or muted without affecting slide gameplay. |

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
| `S032E-T01` | **Bucket A** | Static audits + `.NET 9` `TacticalMovementDomain` & `CameraDynamicsDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S032E-T02` | **Bucket B** | Unity EditMode `S032E_Movement_Slide_DomainTests` | `0` compile errors/warnings, `100%` pass |
| `S032E-T03` | **Bucket B** | Unity PlayMode `S032E_Movement_Slide_PlayModeTests` | Collider height `0.95m`, headroom check works, `0 B` GC |
| `S032E-T04` | **Manual Feel QA** | Live Play in `CZ_Arena_AshCreek` (Sprint -> Slide -> Shoot -> Jump Cancel + Kiting 20 zombies) | Silky corner glide, responsive slide-cancel, clean FOV/roll feel |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| Imported Running Slide clip has root-motion drift or wrong yaw offset | Medium / Medium | Configure FBX Rig = Humanoid, Bake Into Pose = ON for Root Transform Position (Y & XZ) and Rotation. | Toggle `ApplyRootMotion = false` (already standard on `CharacterController`). |
| Corner-glide accidentally slides player up steep props | Low / Medium | Restrict glide deflection strictly to near-vertical walls (`normal.y < 0.25f`). | Disable corner-glide helper flag. |
| ADS zoom jitter during slide-to-stand transition | Low / Low | Smooth FOV via critically damped `Mathf.SmoothDamp` inside `CoopCameraDynamicsPresenter`. | Lock ADS FOV priority over slide FOV offset. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed on `feat/s032e-movement-flow-slide-camera`.
- [ ] Running Slide animation wired cleanly into Player Animator with baked root transform.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S032E`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Input as InputSystem (Sprint + Crouch)
    participant Move as TacticalMovementDomain (Pure C#)
    participant Player as CoopPlayerController
    participant Cam as CoopCameraDynamicsPresenter
    participant Grip as CoopFirstPersonWeaponGrip

    Input->>Player: Crouch Pressed while Sprinting
    Player->>Move: TryStartSlide(grounded, sprinting, speedRatio)
    Move-->>Player: SlideStateSnapshot (1.38x speed, 0.95m height, -22° cant)
    Player->>Player: Lower CharacterController + Set Animator IsSliding=true
    Player->>Cam: Update FOV (+9°), EyeHeight (0.72m), Roll (+2.8°)
    Player->>Grip: ApplySlideCant(-22°)
```

### 10.2 Movement & Camera Dynamics Calibration Table
| State | Speed Multiplier | FOV Delta (`°`) | Camera Roll (`°`) | Eye Height (`m`) | Weapon Cant (`°`) |
|---|---|---|---|---|---|
| **Walk / Strafe** | `1.00x` | `0.0°` | `±1.8°` (lateral) | `1.60 m` | `0°` |
| **Sprint** | `SprintMultiplier` | `+6.0°` | `±2.0°` | `1.60 m` | `-10°` |
| **Running Slide** | `1.38x -> 0.55x` | `+9.0°` | `+2.8°` | `0.72 m` | `-22°` |
| **Crouch** | `0.55x` | `-2.0°` | `±0.9°` | `1.05 m` | `0°` |
| **ADS (Any)** | `0.60x` | `Base * AdsZoom` | `±0.5°` (damped) | Current | `0°` |

## 11. Ready-to-Drop Automated Test Blueprint (`S032E_Movement_Slide_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032E_Movement_Slide_DomainTests
    {
        private TacticalMovementDomain _move;

        [SetUp]
        public void SetUp()
        {
            _move = new TacticalMovementDomain();
        }

        [Test]
        public void Slide_RequiresMinimumSprintTime_ThenDecaysFromBurstToEndSpeed()
        {
            // Too early (< 0.22s sprint)
            _move.Step(0.10f, isGrounded: true, isSprinting: true);
            Assert.IsFalse(_move.TryStartSlide(true, true, 0.9f));

            // Sufficient sprint momentum
            _move.Step(0.15f, isGrounded: true, isSprinting: true);
            Assert.IsTrue(_move.TryStartSlide(true, true, 0.95f));

            var startSnap = _move.Step(0.02f, true, false);
            Assert.IsTrue(startSnap.IsSliding);
            Assert.Greater(startSnap.SpeedMultiplier, 1.25f);

            var lateSnap = _move.Step(0.55f, true, false);
            Assert.Less(lateSnap.SpeedMultiplier, 0.85f);
        }

        [Test]
        public void SlideCancel_EnforcesCooldownAntiSpam()
        {
            _move.Step(0.30f, true, true);
            Assert.IsTrue(_move.TryStartSlide(true, true, 1.0f));

            _move.CancelSlide();
            Assert.IsFalse(_move.IsSliding);

            // Immediate re-slide blocked by 0.55s cooldown
            _move.Step(0.25f, true, true);
            Assert.IsFalse(_move.TryStartSlide(true, true, 1.0f));

            // Allowed after cooldown clears
            _move.Step(0.40f, true, true);
            Assert.IsTrue(_move.TryStartSlide(true, true, 1.0f));
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S032E` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S032E_Movement_Slide_DomainTests`
   - PlayMode filter: `S032E_Movement_Slide_PlayModeTests`
3. **Live Play Feel Check (`CZ_Arena_AshCreek`):**
   - Sprint -> Crouch to trigger Running Slide; test hipfire/ADS mid-slide, jump slide-cancel, and sliding under any low obstacle.
   - Train 15+ zombies around arena pillars/crates — verify corner-glide prevents snagging and `0.45 m` swarm grace stays crisp.
