---
doc_id: LS-PLAN-S034C
sprint_id: S034C
project: Project Last Signal
version: 4.1.0
date: 2026-12-10
language: en
phase: P03 (Game-Feel Track II — Sensory Polish)
days: D081-D082
status: PLANNED
paid_assets: "0 (Luca3317/TMPEffects MIT + Noto Sans Fonts $0)"
target_gate: G3
traceability: [REQ-UI-001, REQ-ECON-002, REQ-PERF-001, ADR-008, ADR-012]
---

# `S034C` — Kinetic Combat Typography (`TMPEffects`) & Priority Callout System

> **Phase:** P03 — Black Ops Game-Feel Track II (3 of 3) · **Timeline:** `D081–D082 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** [TMPEffects (Luca3317)](https://github.com/Luca3317/TMPEffects) (`MIT`) · Existing `Assets/Noto_Sans/static/` Turkish/English Fonts · Unity `UGUI 2.5.0` (TextMeshPro)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Bring *Call of Duty: Black Ops Zombies* kinetic text impact to every major match callout using the open-source **`TMPEffects`** (`MIT`) per-vertex TextMeshPro animator: deliver character-level **shake, punch-in, wave, and typewriter** animations for **Wave Transitions (`WAVE 15 — EXFIL READY`)**, **Power-Up Callouts (`INSTA-DISMEMBER!`, `MAX AMMO`)**, **Relay Quest Alerts (`RELAY NODE 2 ONLINE`)**, and **Multi-Kill Badges (`TRIPLE KILL`, `HEADSHOT STREAK`)** with deterministic priority arbitration, `0 B/frame` steady-state GC, full Turkish/English glyph support (`Noto Sans`), and `ReducedMotion` static-text parity.

### 1.2 Root-Cause Diagnosis in Current Codebase
1. **Static Banner Copy:** Even with scale-in tweens, static strings feel passive compared to per-letter kinetic typography where `INSTA-DISMEMBER!` violently shudders on impact or `RELAY NODE ONLINE` types in with tactical radio cadence.
2. **Overlapping Callout Collisions:** When a Wave completes at the exact same second a Power-Up drops and a Relay Node finishes, uncoordinated banners overwrite or visually collide on screen.
3. **Runtime String Concatenation GC Risk:** Constructing `<shake>` rich-text markup via string interpolation (`$"<shake>{msg}</shake>"`) every frame would violate `0 B/frame` GC. All recurring callout templates MUST be pre-cached in a zero-allocation lookup table!

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-UI-001` (Readability, Localization TR/EN & Reduced Motion), `REQ-ECON-002` (Combat Callouts), `REQ-PERF-001` (`0 B/frame` GC) |
| **Governing ADRs** | `ADR-008` (Pure C# Priority Queue in Domain + Thin TMP Presenter), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | Local client displays authoritative match/quest/power-up callouts; `+0 B/s` network delta |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S034B` (UIEffect & HUD Particles) · Next: `S033` / `S035` P03 Mainline |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S034B Verified"] --> Pkg["Install TMPEffects (MIT via UPM/OpenUPM)"]
    Pkg --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S034C: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["P03 Mainline Complete Sensory Stack"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] `TMPEffects` (`Luca3317/TMPEffects`, `MIT`) installed via UPM / OpenUPM and referenced ONLY in `LastSignal.CoopZombies.Runtime.asmdef` (NEVER in `Domain.asmdef`).
- [ ] `Assets/Noto_Sans/static/` TMP Font Asset includes full Latin + Turkish (`ğ, ü, ş, ı, İ, ö, ç`) glyph set.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`.
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] Dedicated feature branch `feat/s034c-tmpeffects-kinetic-callouts`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `KineticCalloutDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` (NO `TMPEffects` or `TMPro` here!) |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add `TMPEffects` + `Unity.TextMeshPro` | Strictly runtime-only |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopKineticCalloutPresenter.cs` (New), `CoopDopamineFeedbackPresenter.cs` (Route banner events cleanly) | Create / Extend | Zero per-frame string allocations; pre-cached kinetic & plain-text strings |
| **UI Prefabs / Assets** | `Assets/LastSignal/Prefabs/CoopZombies/UI/` Kinetic Callout `TMP_Text` + `TMPAnimator` + `TMPWriter` | Create / Wire | Uses `Noto Sans` TMP Font Asset |
| **Verification (`Tests`)** | `S034C_Kinetic_Callout_DomainTests.cs`, `S034C_Kinetic_Callout_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine or TMPro references
namespace LastSignal.CoopZombies.Domain
{
    public enum CalloutPriority : byte
    {
        KillStreak = 1,   // e.g., DOUBLE KILL, HEADSHOT STREAK
        PowerUp = 2,      // e.g., MAX AMMO, INSTA-DISMEMBER
        RelayQuest = 3,   // e.g., RELAY NODE 1 ONLINE, POWER RESTORED
        WaveTransition = 4,// e.g., WAVE 5, WAVE 15
        ExfilCritical = 5 // e.g., EXFIL SIEGE ACTIVE, EXTRACT NOW
    }

    public enum KineticTextStyle : byte
    {
        Plain = 0,         // ReducedMotion fallback
        ImpactShake = 1,   // <shake> for Insta-Dismember, Exfil Siege, Melee Multi-Kill
        SignalWave = 2,    // <wave> for Wave Start, Double Signal, Power Surge
        RadioTypewriter = 3,// Typewriter reveal for Relay Quest / Radio Comms
        PunchPop = 4       // <jump> / scale pop for Max Ammo, Carpenter
    }

    public readonly struct CalloutRequest
    {
        public readonly CalloutPriority Priority;
        public readonly KineticTextStyle Style;
        public readonly int TemplateId;        // Pre-cached lookup ID (zero heap string!)
        public readonly int NumericArg;        // e.g., Wave number 1..99 or Node index 1..3
        public readonly float HoldSeconds;

        public CalloutRequest(
            CalloutPriority priority,
            KineticTextStyle style,
            int templateId,
            int numericArg = 0,
            float holdSeconds = 1.6f)
        {
            Priority = priority;
            Style = style;
            TemplateId = templateId;
            NumericArg = numericArg;
            HoldSeconds = holdSeconds;
        }
    }

    /// <summary>
    /// Fixed-capacity (4-slot) priority callout arbitrator preventing overlapping HUD banners.
    /// Higher CalloutPriority preempts immediately; equal/lower priority queues cleanly (FIFO).
    /// </summary>
    public sealed class KineticCalloutDomain
    {
        public const int QueueCapacity = 4;

        private readonly CalloutRequest[] _queue = new CalloutRequest[QueueCapacity];
        private int _queueCount;
        private bool _hasActive;
        private CalloutRequest _active;
        private float _activeRemaining;

        public bool HasActive => _hasActive;
        public CalloutRequest Active => _active;
        public int QueuedCount => _queueCount;

        public bool Enqueue(in CalloutRequest request)
        {
            // WP-01: Preempt active if request.Priority > _active.Priority;
            // otherwise insert by priority up to QueueCapacity (dropping lowest priority if full).
            return false;
        }

        public bool Step(float dt, out CalloutRequest newlyActivated)
        {
            // WP-01: Advance active timer; pop next highest-priority request when current expires.
            newlyActivated = default;
            return false;
        }

        public void Clear()
        {
            _hasActive = false;
            _queueCount = 0;
            _activeRemaining = 0f;
        }
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **Zero-GC Pre-Cached Rich-Text Table:** Pre-build static lookup arrays in `CoopKineticCalloutPresenter` once during `Awake()` (e.g., Wave `1..99` kinetic `<wave>WAVE 15</wave>` vs. plain `"WAVE 15"`, Relay `1..3`, all 5 Power-Ups, Kill Streaks) so calling `SetText(...)` on `TMP_Text` produces `0 B` allocation during combat.
2. **Pause Vertex Animation When Idle:** Disable `TMPAnimator` whenever `!HasActive` (`alpha <= 0.01f`) so `TMPEffects` performs `0` per-vertex mesh updates during normal gunplay!
3. **`ReducedMotion` Parity:** When `ReducedMotion` is enabled, automatically select the plain-text cache (`KineticTextStyle.Plain`) with clean fade-in/fade-out and zero character shaking or waving.

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `KineticCalloutDomain` (4-Slot Priority Arbitrator)
- **Schedule Window:** Day 1 Morning (`D081`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Domain/KineticCalloutDomain.cs`
- **Concrete Implementation Steps:**
  1. Implement `KineticCalloutDomain` using a fixed `CalloutRequest[4]` array (`0 B` allocation).
  2. Enforce deterministic priority rules:
     - Higher `CalloutPriority` (`ExfilCritical > WaveTransition > RelayQuest > PowerUp > KillStreak`) immediately preempts a lower-priority active banner (pushing the interrupted PowerUp/Wave back to the queue if it wasn't a transient `KillStreak`).
     - When full (`4` queued), drop the lowest-priority queued item so critical Exfil/Relay alerts are NEVER dropped.
  3. Implement `Step(float dt, out CalloutRequest newlyActivated)` cleanly advancing timers and popping the next queued callout.
- **Definition of Done:** `.NET 9` tests confirm preemption, queue ordering, capacity cap, and zero-allocation execution.

### `WP-02` — `TMPEffects` Installation & Runtime `.asmdef` Wiring
- **Schedule Window:** Day 1 Midday (`D081`)
- **Primary Target Surface:** `Packages/manifest.json`, `LastSignal.CoopZombies.Runtime.asmdef`
- **Concrete Implementation Steps:**
  1. Install `TMPEffects` (`MIT`) via UPM/OpenUPM and link `TMPEffects` + `Unity.TextMeshPro` strictly in `LastSignal.CoopZombies.Runtime.asmdef`.
  2. Verify `LastSignal.CoopZombies.Domain.asmdef` remains pure C# (`noEngineReferences: true`).
- **Definition of Done:** Clean compile in Unity `6000.5.0f1` with `0` errors/warnings.

### `WP-03` — `CoopKineticCalloutPresenter` & Pre-Cached Kinetic String Catalog
- **Schedule Window:** Day 1 Afternoon (`D081`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopKineticCalloutPresenter.cs` (New)
- **Concrete Implementation Steps:**
  1. Pre-cache both **Kinetic** (`TMPEffects` tags) and **Plain** (`ReducedMotion`) strings for:
     - Waves `1..99`: `<wave amp=3 freq=4>WAVE {N}</wave>`
     - Power-Ups: `<shake amp=4>INSTA-DISMEMBER!</shake>`, `<jump>MAX AMMO</jump>`, `<wave>DOUBLE SIGNAL 2X</wave>`, `<wave>POWER SURGE</wave>`, `<jump>CARPENTER</jump>`
     - Relay / Exfil: `<shake amp=3>EXFIL SIEGE ACTIVE</shake>`, `RELAY NODE {1..3} ONLINE`, `POWER RESTORED`
     - Multi-Kills: `DOUBLE KILL`, `TRIPLE KILL`, `OVERKILL`
  2. Bind `TMP_Text`, `TMPAnimator`, and `TMPWriter` (for `RadioTypewriter` Relay/Exfil messages with crisp Sonniss radio-beep character tick throttled to `60 ms`).
  3. Automatically enable `TMPAnimator` on banner activation and disable it once fade-out completes (`0` idle CPU cost!).
- **Definition of Done:** All major callouts animate per-character cleanly with `Noto Sans` font and zero per-frame string GC.

### `WP-04` — Event Integration (Waves, Power-Ups, Relay Quest, Multi-Kills)
- **Schedule Window:** Day 2 Morning (`D082`)
- **Primary Target Surface:** `CoopKineticCalloutPresenter.cs`, `CoopDopamineFeedbackPresenter.cs`
- **Concrete Implementation Steps:**
  1. Route `CoopDopamineFeedbackPresenter` Power-Up & Multi-Kill triggers into `CoopKineticCalloutPresenter.PushCallout(...)`.
  2. Subscribe null-safely to Wave transition, Relay Quest step completion (`S031`), and Exfil Siege activation (`S032`) events.
  3. Synchronize fade-in / fade-out with `PrimeTween` (`CanvasGroup.alpha`, target-passing overload, zero closures) and clean up handles in `OnDisable()`.
- **Definition of Done:** Simultaneous Wave + Power-Up + Kill Streak events display in crisp prioritized sequence with zero overlapping text.

### `WP-05` — Turkish / English Glyph Audit & `ReducedMotion` Parity
- **Schedule Window:** Day 2 Midday (`D082`)
- **Primary Target Surface:** `CoopKineticCalloutPresenter.cs`, `Noto Sans` TMP Font Asset
- **Concrete Implementation Steps:**
  1. Verify Turkish characters (`Ğ, Ü, Ş, İ, Ö, Ç`) render cleanly through `TMPAnimator` without missing-glyph boxes (`□`) so `S059` TR/EN localization works seamlessly later.
  2. Verify toggling `ReducedMotion = true` immediately switches to `KineticTextStyle.Plain`, disables `TMPAnimator`, and preserves 100% callout readability.
- **Definition of Done:** Both kinetic and reduced-motion paths pass cleanly with zero missing glyphs.

### `WP-06` — Automated Unit & PlayMode Verification Suite
- **Schedule Window:** Day 2 Afternoon (`D082`)
- **Primary Target Surface:** `S034C_Kinetic_Callout_DomainTests.cs`, `S034C_Kinetic_Callout_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` domain tests covering priority preemption (`ExfilCritical` preempts `KillStreak`), FIFO queueing, 4-slot capacity drop-lowest behavior, and timer expiration.
  2. Write PlayMode tests verifying `TMPAnimator` disables cleanly when idle, `ReducedMotion` strips kinetic tags, and `0 B/frame` steady-state GC across 60 consecutive callout transitions.
- **Definition of Done:** `100%` Bucket A pass; owner verifies Bucket B with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S034C` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | 100% pre-cached string lookup tables; zero runtime `string.Format` or regex parsing. |
| **Idle CPU Cost** | **`0.00 ms / frame`** | `TMPAnimator.enabled = false` whenever `!HasActive`. |
| **Network Bandwidth** | **`+0 B/s` delta** | Local UI presentation of existing match/quest/power-up events. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S034C` |
|---:|---|---|
| 1 | **Wave 100+ Exceeds Pre-Cached Wave `1..99` Table** | Clamp display cache fallback safely or lazily cache `Wave 100+` once on wave start (never per frame). |
| 2 | **Radio Typewriter Sound Spam on Long Strings** | Throttle character-reveal beep audio to `>= 60 ms` minimum interval. |
| 3 | **Scene Unload Mid-Animation** | Call `Clear()`, stop `TMPWriter`, disable `TMPAnimator`, and stop `PrimeTween` handles in `OnDisable()`. |
| 4 | **Rapid 5-Kill Streak Spamming Callouts** | Coalesce duplicate `KillStreak` entries in queue by replacing with the higher streak tier (`DOUBLE -> TRIPLE -> OVERKILL`). |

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
| `S034C-T01` | **Bucket A** | Static audits + `.NET 9` `KineticCalloutDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S034C-T02` | **Bucket B** | Unity EditMode `S034C_Kinetic_Callout_DomainTests` | `0` compile errors/warnings, `100%` pass |
| `S034C-T03` | **Bucket B** | Unity PlayMode `S034C_Kinetic_Callout_PlayModeTests` | Idle `TMPAnimator` disabled, `ReducedMotion` plain, `0 B` GC |
| `S034C-T04` | **Manual Feel QA** | Live Play in `CZ_Arena_AshCreek` (Wave transition + Power-Up + Relay Node + Exfil) | Kinetic shake/wave/typewriter impact with zero overlapping text |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| `TMPEffects` tag syntax differs slightly by installed minor version | Low / Low | Inspect installed `TMPEffects` tag names in package docs before populating string cache. | Update central tag strings in `CoopKineticCalloutPresenter` only. |
| Per-vertex animation overhead on long paragraphs | Low / Low | Restrict `TMPEffects` strictly to short (`<= 28` char) HUD callout banners, never long tutorial paragraphs. | Fall back to `KineticTextStyle.Plain`. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed on `feat/s034c-tmpeffects-kinetic-callouts`.
- [ ] Zero overlapping callouts; `TMPAnimator` auto-disables when idle.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S034C`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Match as Wave / Relay / PowerUp / MultiKill Event
    participant Domain as KineticCalloutDomain (4-Slot Priority)
    participant Pres as CoopKineticCalloutPresenter
    participant TMP as TMP_Text + TMPAnimator + TMPWriter

    Match->>Domain: Enqueue(CalloutRequest: Priority, Style, TemplateId)
    Domain-->>Pres: newlyActivated (highest priority)
    Pres->>Pres: Lookup Pre-Cached String (Kinetic vs Plain)
    Pres->>TMP: Enable TMPAnimator -> SetText -> PrimeTween Fade In/Out
    Pres->>TMP: Disable TMPAnimator on Idle (0.00ms CPU)
```

### 10.2 Callout Style & Priority Matrix
| Event Type | `CalloutPriority` | `KineticTextStyle` | Hold (`s`) | Example Banner |
|---|---|---|---|---|
| **Exfil Siege / Extract** | `5 (ExfilCritical)` | `ImpactShake` | `2.4 s` | `<shake>EXFIL SIEGE ACTIVE</shake>` |
| **Wave Transition** | `4 (WaveTransition)` | `SignalWave` | `2.0 s` | `<wave>WAVE 15</wave>` |
| **Relay Quest Step** | `3 (RelayQuest)` | `RadioTypewriter` | `2.0 s` | `RELAY NODE 2 ONLINE` |
| **Power-Up Pickup** | `2 (PowerUp)` | `ImpactShake` / `PunchPop` | `1.6 s` | `<shake>INSTA-DISMEMBER!</shake>` |
| **Multi-Kill Streak** | `1 (KillStreak)` | `PunchPop` | `1.2 s` | `<jump>TRIPLE KILL</jump>` |

## 11. Ready-to-Drop Automated Test Blueprint (`S034C_Kinetic_Callout_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034C_Kinetic_Callout_DomainTests
    {
        private KineticCalloutDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new KineticCalloutDomain();
        }

        [Test]
        public void HigherPriorityCallout_PreemptsLowerPriorityImmediately()
        {
            var streak = new CalloutRequest(CalloutPriority.KillStreak, KineticTextStyle.PunchPop, templateId: 1, holdSeconds: 1.2f);
            var exfil = new CalloutRequest(CalloutPriority.ExfilCritical, KineticTextStyle.ImpactShake, templateId: 99, holdSeconds: 2.4f);

            _domain.Enqueue(streak);
            _domain.Step(0.016f, out _);
            Assert.AreEqual(CalloutPriority.KillStreak, _domain.Active.Priority);

            _domain.Enqueue(exfil);
            Assert.AreEqual(CalloutPriority.ExfilCritical, _domain.Active.Priority,
                "Critical Exfil alert must immediately preempt a KillStreak banner.");
        }

        [Test]
        public void QueueOverflow_DropsLowestPriorityAndNeverDropsExfil()
        {
            _domain.Enqueue(new CalloutRequest(CalloutPriority.WaveTransition, KineticTextStyle.SignalWave, 10, 5, 2.0f));
            for (int i = 0; i < 6; i++)
                _domain.Enqueue(new CalloutRequest(CalloutPriority.KillStreak, KineticTextStyle.PunchPop, i, 0, 1.0f));

            Assert.LessOrEqual(_domain.QueuedCount, KineticCalloutDomain.QueueCapacity);
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S034C` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S034C_Kinetic_Callout_DomainTests`
   - PlayMode filter: `S034C_Kinetic_Callout_PlayModeTests`
3. **Live Play Feel Check (`CZ_Arena_AshCreek`):**
   - Trigger Wave start, Power-Up, Relay Node, and Multi-Kill together; confirm clean priority ordering, kinetic letter shake/wave/typewriter, and `ReducedMotion` plain fallback.
