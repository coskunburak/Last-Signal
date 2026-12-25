---
doc_id: LS-PLAN-S034B
sprint_id: S034B
project: Project Last Signal
version: 4.1.0
date: 2026-12-10
language: en
phase: P03 (Game-Feel Track II — Sensory Polish)
days: D079-D080
status: PLANNED
paid_assets: "0 (mob-sakai UIEffect MIT + ParticleEffectForUGUI MIT $0)"
target_gate: G3
traceability: [REQ-UI-001, REQ-COMBAT-004, REQ-PERF-001, ADR-008, ADR-012]
---

# `S034B` — Visceral HUD Shaders (`UIEffect`) & Canvas Particles (`ParticleEffectForUGUI`)

> **Phase:** P03 — Black Ops Game-Feel Track II (2 of 3) · **Timeline:** `D079–D080 (2 Focused Engineering Days / ~10–12 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** [UIEffect (mob-sakai)](https://github.com/mob-sakai/uieffect) (`MIT`) · [ParticleEffectForUGUI (mob-sakai)](https://github.com/mob-sakai/ParticleEffectForUGUI) (`MIT`) · Unity `UGUI 2.5.0` & `URP 17.5.0`
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Elevate *Last Signal*'s UGUI HUD (`S034` Canvas layer) to AAA *Call of Duty: Black Ops Zombies* tactile polish using two zero-allocation, URP-native MIT packages (**`UIEffect`** + **`ParticleEffectForUGUI`**): drive GPU-accelerated **low-health blood-edge pulse/blur**, **Relay/Exfil radio signal glitch**, and **Power-Up banner dissolve glow** via `UIEffect`, paired with real pooled **`UIParticle`** bursts (gold sparks off the SP counter on headshot kills, electric cyan bursts on `MaxAmmo`, and rising embers behind the Wave 15 Exfil alert) at **`0 B/frame` steady-state GC**.

### 1.2 Root-Cause Diagnosis in Current Codebase
1. **Static Flat HUD Readouts:** Standard UGUI `Image`/`TMP_Text` widgets lack shader-level glow, dissolve transitions, and damage-state edge distortion, making Power-Ups and critical-health moments feel flat compared to modern shooters.
2. **No Native Particle Rendering Inside Screen-Space Overlay UGUI:** Standard Unity `ParticleSystem` objects do not render cleanly over Screen Space Overlay Canvas without extra cameras/RenderTextures. `ParticleEffectForUGUI` (`UIParticle`) solves this natively with `0` extra cameras, `0` RenderTextures, and `0 B` allocation.
3. **Shader Variant Bloat Risk:** Uncontrolled UI shader keywords can bloat build times; `UIEffect` v5 compiles strictly used shader variants when configured through a clean preset table.

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-UI-001` (HUD Readability & Accessibility), `REQ-COMBAT-004` (Combat Feedback), `REQ-PERF-001` (`<= 150` Draw Calls, `0 B/frame` GC) |
| **Governing ADRs** | `ADR-008` (Thin Presenter bound to `CoopDopamineFeedbackPresenter`), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Strictly local client Canvas presentation driven by existing player health, SP, Relay, and Power-Up events |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S034A` (Cinemachine 3D Impulse) · Next: `S034C` (TMPEffects Kinetic Typography) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S034A Verified"] --> Pkg["Install UIEffect & ParticleEffectForUGUI (UPM Git)"]
    Pkg --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S034B: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["S034C: TMPEffects Kinetic Typography"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] `Packages/manifest.json` includes:
  - `"com.coffee.ui-effect": "https://github.com/mob-sakai/UIEffect.git?path=Packages/src"`
  - `"com.coffee.ui-particle": "https://github.com/mob-sakai/ParticleEffectForUGUI.git"`
- [ ] Runtime `.asmdef` (`LastSignal.CoopZombies.Runtime.asmdef`) references `Coffee.UIEffect` and `Coffee.UIParticle` (NEVER in `Domain.asmdef`).
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`.
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] Dedicated feature branch `feat/s034b-uieffect-hud-particles`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `HudVisualJuiceDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` (NO `UIEffect`/`UIParticle` here!) |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add `Coffee.UIEffect`, `Coffee.UIParticle` | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopHudShaderAndParticlePresenter.cs` (New), `CoopDopamineFeedbackPresenter.cs` (Expose clean event hooks) | Create / Extend | Zero `string.Format`, `0 B/frame` GC, pre-warmed `ParticleSystem.Emit(int)` |
| **UI Prefabs / Presets** | `Assets/LastSignal/Prefabs/CoopZombies/UI/` HUD Canvas overlay (`LowHealthVignette`, `PowerUpBannerEffect`, `SpSparkUIParticle`, `ExfilEmberUIParticle`) | Create / Wire | Screen-Space Overlay; zero extra Cameras or RenderTextures |
| **Verification (`Tests`)** | `S034B_Hud_VisualJuice_DomainTests.cs`, `S034B_Hud_VisualJuice_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine references
namespace LastSignal.CoopZombies.Domain
{
    public readonly struct HudShaderFeedbackState
    {
        public readonly float LowHealthEdgeIntensity01; // 0 when HP > 35%, pulses 0.25..0.85 when HP <= 15%
        public readonly float LowHealthBlurFactor01;    // Subtle peripheral softness <= 0.35f
        public readonly float BannerDissolve01;         // 0 = fully revealed, 1 = dissolved out
        public readonly float RadioGlitchIntensity01;   // Short 0.25s interference on Relay/Exfil alert

        public HudShaderFeedbackState(
            float lowHealthEdgeIntensity01,
            float lowHealthBlurFactor01,
            float bannerDissolve01,
            float radioGlitchIntensity01)
        {
            LowHealthEdgeIntensity01 = lowHealthEdgeIntensity01;
            LowHealthBlurFactor01 = lowHealthBlurFactor01;
            BannerDissolve01 = bannerDissolve01;
            RadioGlitchIntensity01 = radioGlitchIntensity01;
        }
    }

    public enum HudParticleBurstKind : byte
    {
        SpHeadshotGoldSparks = 0, // 8-12 crisp gold sparks off SP counter
        PowerUpPickupBurst = 1,   // 16 color-matched sparks behind Power-Up icon
        WaveCompleteEmbers = 2,   // 20 rising warm embers behind Wave banner
        ExfilAlertPulse = 3       // 18 cyan/amber sparks on Exfil unlock
    }

    /// <summary>
    /// Deterministic HUD shader intensity curves and particle burst rate-limiting.
    /// </summary>
    public sealed class HudVisualJuiceDomain
    {
        public const float LowHealthStartRatio = 0.35f;
        public const float CriticalHealthRatio = 0.15f;
        public const float MinSpSparkIntervalSeconds = 0.12f;

        private float _lastSpSparkTime = -10f;
        private float _radioGlitchRemaining;

        public void TriggerRadioGlitch(float durationSeconds = 0.28f) =>
            _radioGlitchRemaining = durationSeconds > _radioGlitchRemaining ? durationSeconds : _radioGlitchRemaining;

        public bool TryConsumeSpSparkThrottle(float simTime)
        {
            if (simTime - _lastSpSparkTime < MinSpSparkIntervalSeconds) return false;
            _lastSpSparkTime = simTime;
            return true;
        }

        public HudShaderFeedbackState Step(
            float dt,
            float simTime,
            float healthRatio01,
            float bannerProgress01,
            bool reducedFlash)
        {
            // WP-01: Compute low-HP heartbeat pulse, blur cap, dissolve curve, and glitch decay
            return default;
        }
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **Zero Extra Cameras or RenderTextures:** All HUD particle effects MUST render through `Coffee.UIExtensions.UIParticle` directly inside the main UGUI Canvas.
2. **Minimal Draw-Call Footprint:** Cap active HUD `UIParticle` emitters to `<= 3` (`SpSparkEmitter` max `24`, `PowerUpBurstEmitter` max `24`, `WaveEmberEmitter` max `28`) sharing a single unlit URP soft-spark sprite atlas so total HUD draw-call overhead stays `<= 4` draw calls.
3. **Dirty-Check Shader Property Writes:** Only write `UIEffect` properties (`transitionRate`, `samplingIntensity`, `edgeIntensity`) when the delta exceeds `0.005f` so idle frames incur zero material/mesh dirty rebuilds.

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `HudVisualJuiceDomain` (Health Pulse, Dissolve & Throttle)
- **Schedule Window:** Day 1 Morning (`D079`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Domain/HudVisualJuiceDomain.cs`
- **Concrete Implementation Steps:**
  1. Implement smooth low-health curve: `0` when `healthRatio01 > 0.35f`; linear ramp `0 -> 0.50` down to `0.15f`; heartbeat pulse (`1.6 Hz` sine wave, `0.45..0.85`) below `0.15f`.
  2. Implement `ReducedFlash` clamp (caps pulse amplitude and disables rapid glitch flicker while keeping steady crimson low-HP border readable).
  3. Implement `MinSpSparkIntervalSeconds = 0.12f` throttle so rapid SMG headshots emit controlled spark bursts instead of saturating the SP counter.
- **Definition of Done:** `.NET 9` tests validate health thresholds, heartbeat bounds, glitch decay, and spark throttling.

### `WP-02` — UPM Installation & Runtime `.asmdef` Binding
- **Schedule Window:** Day 1 Midday (`D079`)
- **Primary Target Surface:** `Packages/manifest.json`, `LastSignal.CoopZombies.Runtime.asmdef`
- **Concrete Implementation Steps:**
  1. Add `com.coffee.ui-effect` and `com.coffee.ui-particle` to `Packages/manifest.json` and link `Coffee.UIEffect` + `Coffee.UIParticle` strictly in `LastSignal.CoopZombies.Runtime.asmdef`.
  2. Verify `cz-s001` & `cz-s002` pass with zero legacy input or Domain contamination.
- **Definition of Done:** Clean compile in Unity `6000.5.0f1` URP `17.5.0` with `0` errors/warnings.

### `WP-03` — `UIEffect` Shader Presets (Low-HP Edge, Power-Up Dissolve, Radio Glitch)
- **Schedule Window:** Day 1 Afternoon (`D079`)
- **Primary Target Surface:** `CoopHudShaderAndParticlePresenter.cs` (New), HUD Canvas UI elements
- **Concrete Implementation Steps:**
  1. Configure `UIEffect` on the **Low-Health Peripheral Vignette** `Image`: soft red edge tint + subtle blur (`<= 0.35f`) driven exclusively when `healthRatio01 <= 0.35f` (component disabled when `healthRatio01 > 0.35f` for `0` GPU cost at full health!).
  2. Configure `UIEffect` on the **Power-Up Banner** container: smooth `TransitionFilter` (Dissolve / Shiny Sweep) on pickup (`0 -> 1` in `160 ms` reveal, dissolve out over `250 ms` on expire) driven via zero-alloc `PrimeTween` target overloads.
  3. Configure `UIEffect` on the **Relay / Exfil Radio Objective Banner**: short `280 ms` chromatic/tone interference pulse when a new Relay step or Wave 15 Exfil activates.
- **Definition of Done:** All 3 shader effects run smoothly in URP with zero pink shaders and auto-disable when idle.

### `WP-04` — `ParticleEffectForUGUI` Pooled HUD Sparks & Embers (`0 B/frame` GC)
- **Schedule Window:** Day 2 Morning (`D080`)
- **Primary Target Surface:** `CoopHudShaderAndParticlePresenter.cs`
- **Concrete Implementation Steps:**
  1. Attach `UIParticle` (`scale = 100f`, `meshSharing = Auto`) to 3 pre-warmed, `playOnAwake = false`, `loop = false` child `ParticleSystem` emitters inside the HUD Canvas:
     - **`SpSparkEmitter` (`maxParticles = 24`):** Emits `8–10` crisp gold sparks (`0.35 s` lifetime) anchored at the SP counter on headshot/melee kills (throttled `120 ms`).
     - **`PowerUpBurstEmitter` (`maxParticles = 24`):** Emits `16` color-matched radial sparks (`MaxAmmo` Cyan, `InstaDismember` Crimson, `DoubleSignal` Gold, `PowerSurge` Violet, `Carpenter` Amber) behind the active Power-Up banner on pickup.
     - **`WaveEmberEmitter` (`maxParticles = 28`):** Emits `18–20` warm rising embers (`0.95 s` lifetime) behind the Wave transition / Exfil Ready banner.
  2. Use strictly cached `ParticleSystem.EmitParams` + `Emit(count)` for `0 B/frame` steady-state GC.
- **Definition of Done:** Sparks and embers burst cleanly inside the UGUI Canvas with zero extra cameras and `0 B` heap allocation.

### `WP-05` — Quality Preset & `CoopDopamineFeedbackPresenter` Event Integration
- **Schedule Window:** Day 2 Midday (`D080`)
- **Primary Target Surface:** `CoopHudShaderAndParticlePresenter.cs`, `CoopDopamineFeedbackPresenter.cs`
- **Concrete Implementation Steps:**
  1. Wire `CoopHudShaderAndParticlePresenter` cleanly to `CoopDopamineFeedbackPresenter` events (`OnKillSpAwarded`, `OnPowerUpActivated`, `OnWaveBannerShown`) and player health ratio.
  2. On `Low` graphics preset, disable `UIParticle` bursts while keeping `UIEffect` low-HP vignette active so gameplay danger clarity never degrades.
  3. Cleanly stop all `PrimeTween` handles and call `Clear()` on all 3 `ParticleSystem` emitters in `OnDisable()`.
- **Definition of Done:** Zero dangling event subscriptions or leaked particle bursts across match restarts.

### `WP-06` — Automated Unit & PlayMode Verification Suite
- **Schedule Window:** Day 2 Afternoon (`D080`)
- **Primary Target Surface:** `S034B_Hud_VisualJuice_DomainTests.cs`, `S034B_Hud_VisualJuice_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` domain tests validating low-HP thresholds (`> 0.35` -> `0`, `<= 0.15` -> heartbeat pulse), `ReducedFlash` cap, glitch decay, and `120 ms` SP spark throttle.
  2. Write PlayMode tests asserting `UIParticle` emitters respect `maxParticles <= 28`, `UIEffect` disables when at `100%` HP, and `0 B/frame` steady-state GC across 120 frames of simulated HUD events.
- **Definition of Done:** `100%` Bucket A pass; owner verifies Bucket B with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S034B` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Cached `EmitParams`, dirty-check threshold `0.005f` on `UIEffect`, zero per-frame allocations. |
| **HUD Draw Calls** | **`<= +4` Draw Calls peak** | Shared spark sprite atlas; emitters idle (`0` draw calls) between bursts; `UIEffect` disabled at full HP. |
| **Extra Cameras / RTs** | **`0`** | Native `UIParticle` mesh rendering inside Screen Space Overlay Canvas. |
| **Network Bandwidth** | **`+0 B/s` delta** | Driven strictly by local replicated player/match state. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S034B` |
|---:|---|---|
| 1 | **Canvas Scaling Distortion on Ultrawide (`21:9`) or `4K`** | Anchor `UIParticle` emitters directly as children of their target `RectTransform` (`SpCounter`, `PowerUpBanner`) using `CanvasScaler` reference resolution (`1920x1080`). |
| 2 | **Rapid Multi-Kill Flooding SP Counter With 200 Particles** | `120 ms` domain throttle + hard `maxParticles = 24` cap keeps SP counter legible. |
| 3 | **Player Heals Above `35%` HP While Pulse Active** | Smoothly decay intensity to `0` over `180 ms`, then disable `UIEffect` vignette component. |
| 4 | **Photosensitive / Reduced Flash User** | Clamp blur/vignette pulse and suppress radio glitch flicker when `ReducedFlash` is enabled. |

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
| `S034B-T01` | **Bucket A** | Static audits + `.NET 9` `HudVisualJuiceDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S034B-T02` | **Bucket B** | Unity EditMode `S034B_Hud_VisualJuice_DomainTests` | `0` compile errors/warnings, `100%` pass |
| `S034B-T03` | **Bucket B** | Unity PlayMode `S034B_Hud_VisualJuice_PlayModeTests` | `maxParticles <= 28`, idle disabled, `0 B` GC |
| `S034B-T04` | **Manual Feel QA** | Live Play in `CZ_Arena_AshCreek` (Take damage `< 15%`, Headshot kill, MaxAmmo pickup) | Crisp gold SP sparks, glowing Power-Up dissolve, visceral low-HP edge |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| `UIEffect` shader variant stripping in Windows Standalone | Medium / Medium | Keep `UIEffect` preset assets referenced by scene/prefab and verify in `S054` standalone build. | Fall back to standard UGUI `CanvasGroup.alpha` fade. |
| `UIParticle` scale mismatch on different DPI monitors | Low / Low | Use `UIParticle.autoScalingMode = UIParticle.AutoScalingMode.UIParticle` matched to `CanvasScaler`. | Adjust single `scale` multiplier on presenter prefab. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed on `feat/s034b-uieffect-hud-particles`.
- [ ] `UIEffect` + `ParticleEffectForUGUI` working cleanly in URP `17.5.0` with zero pink shaders.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S034B`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Dopamine as CoopDopamineFeedbackPresenter
    participant Domain as HudVisualJuiceDomain (Pure C#)
    participant Pres as CoopHudShaderAndParticlePresenter
    participant Shader as UIEffect (URP Shader)
    participant Pfx as UIParticle (UGUI Canvas)

    Dopamine->>Pres: OnHeadshotKillSp(+115) / OnPowerUpActivated(MaxAmmo)
    Pres->>Domain: TryConsumeSpSparkThrottle(simTime) / Step(hpRatio)
    Domain-->>Pres: HudShaderFeedbackState + allowSpark
    Pres->>Shader: Update LowHP Edge / Banner Dissolve (dirty-checked)
    Pres->>Pfx: Emit(SpSparkEmitter, 10) / Emit(PowerUpBurstEmitter, 16)
```

### 10.2 HUD Effect & Particle Budget Table
| HUD Element | Package Used | Peak Particles / Filter | Trigger Condition |
|---|---|---|---|
| **Low-Health Vignette** | `UIEffect` | Soft Crimson Edge + `<= 0.35` Blur | `HP <= 35%` (Pulses `<= 15%`) |
| **Power-Up Banner** | `UIEffect` + `UIParticle` | Dissolve Sweep + `16` Color Sparks | `PowerUpActivated` |
| **SP Counter** | `UIParticle` | `8–10` Gold Sparks (`120 ms` throttle) | Headshot / Melee Kill |
| **Wave / Exfil Banner** | `UIEffect` + `UIParticle` | `280 ms` Radio Glitch + `18` Embers | Wave Transition / Exfil Unlock |

## 11. Ready-to-Drop Automated Test Blueprint (`S034B_Hud_VisualJuice_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034B_Hud_VisualJuice_DomainTests
    {
        private HudVisualJuiceDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new HudVisualJuiceDomain();
        }

        [Test]
        public void LowHealthCurve_IsZeroAbove35Percent_AndActiveBelow15Percent()
        {
            var healthy = _domain.Step(0.016f, 1.0f, healthRatio01: 0.80f, bannerProgress01: 0f, reducedFlash: false);
            var critical = _domain.Step(0.016f, 1.0f, healthRatio01: 0.10f, bannerProgress01: 0f, reducedFlash: false);

            Assert.AreEqual(0f, healthy.LowHealthEdgeIntensity01);
            Assert.Greater(critical.LowHealthEdgeIntensity01, 0.35f);
            Assert.LessOrEqual(critical.LowHealthBlurFactor01, 0.35f);
        }

        [Test]
        public void SpSparkThrottle_BlocksSpamWithin120ms()
        {
            Assert.IsTrue(_domain.TryConsumeSpSparkThrottle(1.00f));
            Assert.IsFalse(_domain.TryConsumeSpSparkThrottle(1.05f));
            Assert.IsTrue(_domain.TryConsumeSpSparkThrottle(1.15f));
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S034B` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S034B_Hud_VisualJuice_DomainTests`
   - PlayMode filter: `S034B_Hud_VisualJuice_PlayModeTests`
3. **Live Play Feel Check (`CZ_Arena_AshCreek`):**
   - Trigger headshot kills, Power-Up pickups, and low health (`< 15%`); verify gold sparks, dissolve sweep, and zero draw-call or GC spikes.
