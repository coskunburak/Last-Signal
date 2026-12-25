---
doc_id: LS-PLAN-S034A
sprint_id: S034A
project: Project Last Signal
version: 4.1.0
date: 2026-12-10
language: en
phase: P03 (Game-Feel Track II — Sensory Polish)
days: D077-D078
status: PLANNED
paid_assets: "0 (Unity Official Cinemachine 3.x Impulse System $0)"
target_gate: G3
traceability: [REQ-COMBAT-004, REQ-MOV-001, REQ-PERF-001, ADR-002, ADR-008, ADR-012]
---

# `S034A` — Cinemachine 3D Spatial Impulse & Distance-Attenuated Camera Trauma

> **Phase:** P03 — Black Ops Game-Feel Track II (1 of 3) · **Timeline:** `D077–D078 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** Unity Official `com.unity.cinemachine` (Cinemachine 3.x `Unity.Cinemachine` Impulse System via Unity Registry)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Deliver true *Call of Duty: Black Ops* **3D world-space camera shockwaves** using Unity 6's official **Cinemachine 3.x Impulse System** (`Unity.Cinemachine`) without replacing or fighting *Last Signal*'s custom FPS camera rig: every Frag Grenade explosion, Signal Husk roar, Howler scream, Molotov ignition, nearby zombie heavy swipe, and Exfil air-drop arrival broadcasts a distance-attenuated 6D physical impulse that shakes the player camera proportionally to proximity and direction while preserving `0 B/frame` steady-state GC and `CameraMotionScale` accessibility.

### 1.2 Root-Cause Diagnosis in Current Codebase
With `S032D` (weapon spring recoil) and `S032E` (`CoopCameraDynamicsPresenter` FOV/strafe roll) in place, local 1P gunplay feels snappy, but **world events lack physical spatial weight**:
1. **Flat Explosion & Boss Feedback:** A grenade detonating `3 m` away feels identical to one detonating `28 m` away because there is no 3D distance-attenuated 6D shockwave pipeline.
2. **FPS Camera Ownership Conflict Risk:** Dropping a full `CinemachineBrain` takeover onto `_playerCamera` would fight `CoopPlayerController`'s direct mouse-look and `CoopCameraDynamicsPresenter`'s single-writer FOV/roll. Instead, sampling `CinemachineImpulseManager.Instance.GetImpulseAt(...)` directly inside `CoopCameraDynamicsPresenter` gives 100% native Cinemachine 6D impulse curves with **zero** camera-controller takeover or latency!
3. **Unclamped Trauma Stacking:** Simultaneous grenade + Howler scream + zombie hit could nauseate players if total 6D trauma displacement/rotation is not smoothly soft-clamped.

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-COMBAT-004` (Combat Feedback), `REQ-MOV-001` (Camera Kinetics), `REQ-PERF-001` (`0 B/frame` GC) |
| **Governing ADRs** | `ADR-002` (New Input), `ADR-008` (Modular Decomposition — Zero God-Object Bloat), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Local client camera samples world-space impulses from local & replicated explosions/roars; `+0 B/s` network delta |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S032F` (Dopamine Score & Power-Ups) · Next: `S034B` (UIEffect & HUD Particles) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S032F Verified"] --> Pkg["Install com.unity.cinemachine (Unity Registry)"]
    Pkg --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S034A: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["S034B: UIEffect & ParticleEffectForUGUI"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] `com.unity.cinemachine` installed in `Packages/manifest.json` (Unity 6 Cinemachine 3.x).
- [ ] `"Unity.Cinemachine"` added ONLY to `LastSignal.CoopZombies.Runtime.asmdef` (NEVER to `LastSignal.CoopZombies.Domain.asmdef`).
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`.
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] Dedicated feature branch `feat/s034a-cinemachine-3d-impulse`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `SpatialTraumaImpulseDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` (NO `Unity.Cinemachine` here!) |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add `"Unity.Cinemachine"` | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopSpatialCameraImpulseDirector.cs` (New), `CoopCameraDynamicsPresenter.cs` (Sample additive 6D impulse offset), `CoopVfxPoolManager.cs` (Trigger impulse on explosion), `CoopZombieAgent.cs` (Minimal 1-line hook on Howler/Boss roar & heavy hit) | Create / Extend | Zero `CinemachineBrain` takeover; `0 B/frame` GC; `CoopZombieAgent` net growth `<= +15 LOC` |
| **Verification (`Tests`)** | `S034A_Spatial_Impulse_DomainTests.cs`, `S034A_Spatial_Impulse_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine or Cinemachine references
namespace LastSignal.CoopZombies.Domain
{
    public enum SpatialImpulseKind : byte
    {
        FragExplosion = 0,     // MaxRadius 28m, sharp rumble + upward pop
        MolotovIgnition = 1,   // MaxRadius 12m, short low thump
        SignalHuskRoar = 2,    // MaxRadius 32m, deep 0.65s sub-rumble
        HowlerScream = 3,      // MaxRadius 24m, high-frequency 0.45s rattle
        ZombieHeavyHit = 4,    // MaxRadius 4m, directional roll/pitch jolt
        ExfilArrivalRumble = 5 // MaxRadius 50m, sustained helicopter/extraction bass vibration
    }

    public readonly struct SpatialImpulseSpec
    {
        public readonly SpatialImpulseKind Kind;
        public readonly float BaseAmplitude;
        public readonly float MaxRadiusMeters;
        public readonly float DurationSeconds;
        public readonly float MinIntervalSeconds; // per-kind anti-spam throttle

        public SpatialImpulseSpec(
            SpatialImpulseKind kind,
            float baseAmplitude,
            float maxRadiusMeters,
            float durationSeconds,
            float minIntervalSeconds)
        {
            Kind = kind;
            BaseAmplitude = baseAmplitude;
            MaxRadiusMeters = maxRadiusMeters;
            DurationSeconds = durationSeconds;
            MinIntervalSeconds = minIntervalSeconds;
        }
    }

    /// <summary>
    /// Deterministic distance falloff, per-kind throttle, and soft-clamp safety math
    /// for 3D world-space camera shockwaves.
    /// </summary>
    public sealed class SpatialTraumaImpulseDomain
    {
        public const float MaxPositionOffsetMeters = 0.085f;
        public const float MaxRotationDegrees = 4.5f;

        private readonly float[] _lastTriggerTimes = new float[6];

        public SpatialTraumaImpulseDomain()
        {
            Reset();
        }

        public static SpatialImpulseSpec GetSpec(SpatialImpulseKind kind)
        {
            // WP-01: Return tuned per-event impulse radii, amplitudes, durations, and throttles
            return default;
        }

        public float ComputeAttenuatedGain(
            SpatialImpulseKind kind,
            float distanceMeters,
            float cameraMotionScale01,
            float adsAmount01,
            float simTime)
        {
            // WP-01: Enforce throttle, inverse-quadratic distance falloff, ADS 0.55x stability scale,
            // and accessibility CameraMotionScale (0..1)
            return 0f;
        }

        public static float SoftClamp(float value, float limit)
        {
            if (limit <= 0f) return 0f;
            float abs = value < 0f ? -value : value;
            if (abs <= limit * 0.7f) return value;
            // Smooth tanh-style saturation approaching limit
            float excess = abs - limit * 0.7f;
            float range = limit * 0.3f;
            float clamped = limit * 0.7f + range * (excess / (excess + range));
            return value < 0f ? -clamped : clamped;
        }

        public void Reset()
        {
            for (int i = 0; i < _lastTriggerTimes.Length; i++)
                _lastTriggerTimes[i] = -100f;
        }
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **Zero `CinemachineBrain` Takeover:** Do NOT attach `CinemachineBrain` to `_playerCamera`. Instead, `CoopSpatialCameraImpulseDirector` broadcasts impulses via pre-warmed `CinemachineImpulseSource` definitions and `CoopCameraDynamicsPresenter` reads the combined 6D shockwave via `CinemachineImpulseManager.Instance.GetImpulseAt(cameraPos, true, channelMask, out Vector3 impulsePos, out Quaternion impulseRot)` once per frame, soft-clamping and applying it additively to `_visualCameraRoot`.
2. **ADS Aim Integrity:** While `CurrentAdsAmount > 0.5f`, attenuate spatial trauma by `0.55x` so explosions feel intense without ripping the player's reticle completely off a zombie's head.
3. **Accessibility First:** When `CameraMotionScale == 0f` (Reduced Motion), `ComputeAttenuatedGain(...)` returns `0f` cleanly so zero screen shake occurs while audio/VFX cues remain 100% intact.

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `SpatialTraumaImpulseDomain` & Event Specs
- **Schedule Window:** Day 1 Morning (`D077`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Domain/SpatialTraumaImpulseDomain.cs`
- **Concrete Implementation Steps:**
  1. Implement `GetSpec(SpatialImpulseKind)` for all 6 world events:
     - `FragExplosion`: Amplitude `1.00`, Radius `28m`, Duration `0.42s`, Throttle `0.10s`.
     - `MolotovIgnition`: Amplitude `0.45`, Radius `12m`, Duration `0.24s`, Throttle `0.15s`.
     - `SignalHuskRoar`: Amplitude `0.85`, Radius `32m`, Duration `0.65s`, Throttle `0.50s`.
     - `HowlerScream`: Amplitude `0.55`, Radius `24m`, Duration `0.45s`, Throttle `0.35s`.
     - `ZombieHeavyHit`: Amplitude `0.65`, Radius `4m`, Duration `0.18s`, Throttle `0.12s`.
     - `ExfilArrivalRumble`: Amplitude `0.50`, Radius `50m`, Duration `0.85s`, Throttle `0.40s`.
  2. Implement smooth quadratic distance falloff `(1 - d/R)^2`, ADS `0.55x` damping, `CameraMotionScale` clamp, and `SoftClamp` (`MaxPositionOffsetMeters = 0.085f`, `MaxRotationDegrees = 4.5f`).
- **Definition of Done:** `.NET 9` tests verify exact falloff at `0m`, `R/2`, `>= R`, anti-spam throttle, ADS scaling, and `SoftClamp` bounds.

### `WP-02` — Cinemachine 3.x Package & `.asmdef` Wiring
- **Schedule Window:** Day 1 Midday (`D077`)
- **Primary Target Surface:** `Packages/manifest.json`, `LastSignal.CoopZombies.Runtime.asmdef`
- **Concrete Implementation Steps:**
  1. Verify `com.unity.cinemachine` is present in `Packages/manifest.json` and add `"Unity.Cinemachine"` to `LastSignal.CoopZombies.Runtime.asmdef` ONLY.
  2. Confirm `LastSignal.CoopZombies.Domain.asmdef` stays `"noEngineReferences": true`, `"references": []`.
- **Definition of Done:** Compiles with `0` errors/warnings using `using Unity.Cinemachine;` (Cinemachine 3.x namespace).

### `WP-03` — `CoopSpatialCameraImpulseDirector` (Pre-Warmed 6D Impulse Profiles)
- **Schedule Window:** Day 1 Afternoon (`D077`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopSpatialCameraImpulseDirector.cs` (New)
- **Concrete Implementation Steps:**
  1. Create a lightweight scene/session director managing `6` pre-warmed `CinemachineImpulseDefinition` profiles (one per `SpatialImpulseKind`, using `Explosion`, `Rumble`, `Bump`, and `Recoil` built-in Cinemachine 3.x shapes — zero runtime `ScriptableObject` or `new` allocations!).
  2. Expose `TriggerWorldImpulse(SpatialImpulseKind kind, Vector3 worldPos, Vector3 optionalDirection)` which queries `SpatialTraumaImpulseDomain`, scales velocity by attenuated gain, and invokes `definition.CreateEvent(worldPos, velocity)` directly into `CinemachineImpulseManager.Instance`.
  3. Clear active impulses cleanly on `OnDisable()` / match reset via `CinemachineImpulseManager.Instance.Clear()`.
- **Definition of Done:** Zero runtime GameObject instantiation per explosion; `0 B/frame` steady-state GC.

### `WP-04` — Additive 6D Sampling in `CoopCameraDynamicsPresenter`
- **Schedule Window:** Day 2 Morning (`D078`)
- **Primary Target Surface:** `CoopCameraDynamicsPresenter.cs`
- **Concrete Implementation Steps:**
  1. In `CoopCameraDynamicsPresenter.LateUpdate()`, sample `CinemachineImpulseManager.Instance.GetImpulseAt(camPos, true, ~0, out Vector3 rawPos, out Quaternion rawRot)` (zero allocations).
  2. Soft-clamp `rawPos` to `MaxPositionOffsetMeters` (`0.085m`) and Euler angles of `rawRot` to `MaxRotationDegrees` (`4.5°`), scaled by `CameraMotionScale` and ADS attenuation.
  3. Layer the clamped position and rotation offset cleanly onto `_visualCameraRoot` alongside `S032E` strafe roll/headbob and `S032D` recoil punch without touching `_playerCamera.fieldOfView` or mouse-look yaw/pitch.
- **Definition of Done:** Explosions and boss roars shake the camera organically from any distance with zero drift or mouse-look interference.

### `WP-05` — Wire World Event Triggers (Explosions, Boss/Howler Roars, Exfil, Heavy Hits)
- **Schedule Window:** Day 2 Midday (`D078`)
- **Primary Target Surface:** `CoopVfxPoolManager.cs`, `CoopZombieAgent.cs` (`<= +15 LOC`), `CoopExfilSiegeController.cs` (if present)
- **Concrete Implementation Steps:**
  1. Hook `CoopVfxPoolManager` explosion spawn -> `CoopSpatialCameraImpulseDirector.TriggerWorldImpulse(FragExplosion / MolotovIgnition, pos)`.
  2. Hook `CoopZombieAgent` Howler scream / Signal Husk roar -> `TriggerWorldImpulse(HowlerScream / SignalHuskRoar, transform.position)`.
  3. Hook player damage intake on heavy melee hit -> `TriggerWorldImpulse(ZombieHeavyHit, hitPos, hitDir)` for visceral directional camera jolt.
  4. All hooks MUST be null-safe (`CoopSpatialCameraImpulseDirector.TryTrigger(...)`) so unit tests or scenes without the director never throw `NullReferenceException`.
- **Definition of Done:** Every major combat world event produces distinct, distance-accurate physical camera feedback.

### `WP-06` — Automated Unit & PlayMode Verification Suite
- **Schedule Window:** Day 2 Afternoon (`D078`)
- **Primary Target Surface:** `S034A_Spatial_Impulse_DomainTests.cs`, `S034A_Spatial_Impulse_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` domain tests covering distance falloff (`0m`, `50%`, `100%`, `> 100%`), per-kind throttle, ADS `0.55x` attenuation, `CameraMotionScale = 0` mute, and `SoftClamp` hard ceiling.
  2. Write PlayMode tests verifying `TriggerWorldImpulse` moves `_visualCameraRoot` near origin, attenuates to `0` beyond `MaxRadiusMeters`, clears cleanly on `OnDisable()`, and allocates `0 B/frame` steady-state GC.
- **Definition of Done:** `100%` Bucket A pass; owner verifies Bucket B with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S034A` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Pre-warmed `CinemachineImpulseDefinition[6]`; zero per-shot `GameObject` spawns or `new` arrays. |
| **CPU Overhead** | **`<= 0.08 ms / frame`** | Single `GetImpulseAt()` call per frame on local camera; early-out when `CameraMotionScale <= 0f`. |
| **Network Bandwidth** | **`+0 B/s` delta** | Triggered locally from existing explosion/roar/damage events. |
| **Comfort Ceiling** | **`<= 0.085m` pos / `<= 4.5°` rot** | Enforced via `SpatialTraumaImpulseDomain.SoftClamp(...)`. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S034A` |
|---:|---|---|
| 1 | **4 Simultaneous Grenades Cause Violent Camera Flip** | `SoftClamp` saturates combined position at `0.085m` and rotation at `4.5°`; per-kind `0.10s` throttle prevents same-frame stacking. |
| 2 | **Residual Shake Persists Across Scene Reload / Respawn** | Call `CinemachineImpulseManager.Instance.Clear()` in `OnDisable()` and match reset. |
| 3 | **Missing Director in Isolated Test Scenes** | `TryTrigger(...)` checks static/cached instance for null and returns cleanly without throwing. |
| 4 | **Cinemachine 2.x vs 3.x Namespace Mismatch** | Use strictly `using Unity.Cinemachine;` (Unity 6 Cinemachine 3.x API). |
| 5 | **Motion-Sensitive Player Disables Camera Shake** | `CameraMotionScale = 0f` skips impulse application completely while keeping explosion audio/VFX intact. |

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
| `S034A-T01` | **Bucket A** | Static audits + `.NET 9` `SpatialTraumaImpulseDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S034A-T02` | **Bucket B** | Unity EditMode `S034A_Spatial_Impulse_DomainTests` | `0` compile errors/warnings, `100%` pass |
| `S034A-T03` | **Bucket B** | Unity PlayMode `S034A_Spatial_Impulse_PlayModeTests` | Distance falloff verified, clamp enforced, `0 B` GC |
| `S034A-T04` | **Manual Feel QA** | Throw Frag at `4m` vs `24m`, trigger Howler/Boss roar in `CZ_Arena_AshCreek` | Heavy near-field shockwave, subtle distant rumble, zero mouse-look drift |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| `Cinemachine` package version API drift in Unity `6000.5.0f1` | Low / Medium | Verify exact installed `com.unity.cinemachine` version in `Packages/manifest.json` before coding. | Wrap `CreateEvent` / `GetImpulseAt` in a single adapter class (`CoopSpatialCameraImpulseDirector`). |
| Double-counting shake with existing explosion camera punch | Medium / Low | Route explosion shake exclusively through `CoopSpatialCameraImpulseDirector` instead of duplicate manual punch. | Toggle `UseSpatialImpulse` flag on director. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed on `feat/s034a-cinemachine-3d-impulse`.
- [ ] Zero `CinemachineBrain` takeover; mouse-look and `S032E` FOV remain 100% crisp.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S034A`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant World as Explosion / Boss Roar / Heavy Hit
    participant Dir as CoopSpatialCameraImpulseDirector
    participant Domain as SpatialTraumaImpulseDomain
    participant CM as CinemachineImpulseManager (Unity 6)
    participant Cam as CoopCameraDynamicsPresenter

    World->>Dir: TryTrigger(FragExplosion, worldPos)
    Dir->>Domain: ComputeAttenuatedGain(kind, dist, motionScale, ads, simTime)
    Domain-->>Dir: gain (0..1)
    Dir->>CM: CreateEvent(worldPos, velocity * gain)
    Cam->>CM: GetImpulseAt(camPos) -> SoftClamp -> Additive _visualCameraRoot
```

### 10.2 World Impulse Calibration Table
| `SpatialImpulseKind` | Base Amplitude | Max Radius (`m`) | Duration (`s`) | Cinemachine Shape |
|---|---|---|---|---|
| **FragExplosion** | `1.00` | `28 m` | `0.42 s` | `Explosion` |
| **MolotovIgnition** | `0.45` | `12 m` | `0.24 s` | `Bump` |
| **SignalHuskRoar** | `0.85` | `32 m` | `0.65 s` | `Rumble` |
| **HowlerScream** | `0.55` | `24 m` | `0.45 s` | `Rumble` (High Freq) |
| **ZombieHeavyHit** | `0.65` | `4 m` | `0.18 s` | `Recoil` |
| **ExfilArrivalRumble** | `0.50` | `50 m` | `0.85 s` | `Rumble` |

## 11. Ready-to-Drop Automated Test Blueprint (`S034A_Spatial_Impulse_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034A_Spatial_Impulse_DomainTests
    {
        private SpatialTraumaImpulseDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new SpatialTraumaImpulseDomain();
        }

        [Test]
        public void DistanceFalloff_IsStrongNearAndZeroBeyondMaxRadius()
        {
            float nearGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 2f, 1f, 0f, 1.0f);
            _domain.Reset();
            float midGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 14f, 1f, 0f, 1.0f);
            _domain.Reset();
            float farGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 30f, 1f, 0f, 1.0f);

            Assert.Greater(nearGain, midGain);
            Assert.Greater(midGain, 0f);
            Assert.AreEqual(0f, farGain);
        }

        [Test]
        public void ReducedMotionZero_MutesAllCameraTrauma()
        {
            float gain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 1f, cameraMotionScale01: 0f, adsAmount01: 0f, simTime: 1.0f);
            Assert.AreEqual(0f, gain);
        }

        [Test]
        public void SoftClamp_NeverExceedsComfortCeiling()
        {
            float clamped = SpatialTraumaImpulseDomain.SoftClamp(100f, SpatialTraumaImpulseDomain.MaxRotationDegrees);
            Assert.LessOrEqual(clamped, SpatialTraumaImpulseDomain.MaxRotationDegrees);
            Assert.Greater(clamped, SpatialTraumaImpulseDomain.MaxRotationDegrees * 0.8f);
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S034A` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S034A_Spatial_Impulse_DomainTests`
   - PlayMode filter: `S034A_Spatial_Impulse_PlayModeTests`
3. **Live Play Feel Check (`CZ_Arena_AshCreek`):**
   - Detonate grenades at close (`4m`), mid (`14m`), and far (`28m+`) range; verify distance-scaled 6D shockwave and zero camera drift.
