---
doc_id: LS-PLAN-S032F
sprint_id: S032F
project: Project Last Signal
version: 4.1.0
date: 2026-12-09
language: en
phase: P03 (Game-Feel Track)
days: D075-D076
status: PLANNED
paid_assets: "0 (Sonniss UI/Power-Up Stinger Audio + PrimeTween UPM $0)"
target_gate: G3
traceability: [REQ-ECON-002, REQ-UI-001, REQ-AUDIO-002, ADR-008, ADR-012]
---

# `S032F` — Dopamine Loop: Live Score Stream, Rolling SP Counter & Power-Up Rhythm

> **Phase:** P03 — Black Ops Game-Feel Track (6 of 6) · **Timeline:** `D075–D076 (2 Focused Engineering Days / ~10–12 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** Sonniss GDC UI/Register/Power-Up Stinger Audio (`Assets/LastSignal/Audio/`) · PrimeTween (`com.kyrylokuzyk.primetween` UPM)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Complete the addictive *Call of Duty: Black Ops Zombies* dopamine rhythm: every bullet hit streams an immediate **`+10`** toast, every kill pops **`+100`** (body) / **`+115`** (headshot) / **`+130`** (melee) in a staggered gold/crimson floating stream synced with a **rolling SP counter + mechanical cash-register tick**, and picking up any Power-Up (`MaxAmmo`, `InstaDismember`, `DoubleSignal`, `PowerSurge`, `Carpenter`) fires a **`220 ms` color-coded screen-edge vignette flash**, punchy **bass-drop / stinger audio**, animated HUD buff badge with `< 5 s` expiry pulse, and instant magazine-refill snap on `MaxAmmo`.

### 1.2 Root-Cause Diagnosis in Current Codebase
Inspection of `CoopHitmarkerPresenter.cs`, `CoopPowerUpManager.cs`, `CoopEconomyEscrow.cs`, and `CoopZombiesHud.cs` shows why killing and looting currently lack the signature Zombies flow:
1. **Plain, Flat SP Toasts (`CoopHitmarkerPresenter.cs:215-270`):** `FloatingSpToastBuffer` renders plain `"+{delta} SP"` labels with no distinction between hit (`+10`), headshot kill (`+115`), melee kill (`+130`), or `DoubleSignal` (`x2` gold flare), and no PrimeTween arc/scale punch.
2. **Instant Silent SP Jump:** The player's SP counter snaps instantly to the new integer with zero rolling-digit cadence and zero subtle register-tick audio.
3. **Under-Celebrated Power-Up Pickups (`CoopPowerUpManager.cs`):** `PowerUpActivated` and `PowerUpExpired` events already fire cleanly for all 5 Power-Ups (`DoubleSignal`, `InstaDismember`, `PowerSurge`, `MaxAmmo`, `Carpenter`), but picking up `MaxAmmo` or `InstaDismember` lacks a visceral screen-edge flash, bass-drop audio stinger, or urgent `< 5.0 s` buff-expiry blink.

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-ECON-002` (Signal Point Feedback), `REQ-UI-001` (Colorblind & Readability Parity), `REQ-AUDIO-002` (Priority Audio Bus) |
| **Governing ADRs** | `ADR-008` (Zero God-Object Bloat — dedicated `CoopDopamineFeedbackPresenter.cs`), `ADR-012` (`$0` Budget) |
| **Multiplayer & Solo Parity** | All SP visuals read authoritative `CoopEconomyEscrow` deltas; Power-Up flashes trigger on all clients via `PowerUpActivated` |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S032E` (Movement Flow & Running Slide) · Next: `S033` (Dynamic Night/Blackout Lighting) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S032E Verified"] --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S032F: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["P03 S033: Dynamic Night Lighting"]
```

### 2.1 Mandatory Entry Criteria Checklist
- [ ] `PrimeTween.Runtime` linked in `LastSignal.CoopZombies.Runtime.asmdef`.
- [ ] Sonniss UI tick + Power-Up bass-drop/stinger `.wav` clips curated under `Assets/LastSignal/Audio/CombatFeedback/`.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`.
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `100% PASS`.
- [ ] Dedicated feature branch `feat/s032f-dopamine-score-powerup-rhythm`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `ScoreStreamFeedbackDomain.cs` (New), `PowerUpFeedbackDomain.cs` (New) | Create | `"noEngineReferences": true`, `"references": []` |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopDopamineFeedbackPresenter.cs` (New), `CoopHitmarkerPresenter.cs` (Rich toast styling), `CoopZombiesHud.cs` (Minimal delegate to rolling SP & vignette flash), `CoopAudioCatalogAsset.cs` (SP tick + Power-Up stingers) | Create / Extend | Keep `CoopZombiesHud.cs` net growth `<= +30 LOC`; zero `string.Format` in `Update()`; `0 B/frame` GC |
| **Verification (`Tests`)** | `S032F_Dopamine_Score_PowerUp_DomainTests.cs`, `S032F_Dopamine_Score_PowerUp_PlayModeTests.cs` | Create | Automated NUnit assertions |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine references
namespace LastSignal.CoopZombies.Domain
{
    public enum ScoreEventKind : byte
    {
        BulletHit = 0,       // +10 SP (White/Silver compact)
        BodyKill = 1,        // +100 SP (Warm Gold)
        HeadshotKill = 2,    // +115 SP (Bright Gold + Crit tag)
        MeleeKill = 3,       // +130 SP (Amber/Crimson heavy pop)
        ObjectiveBonus = 4,  // +500 SP (Cyan banner pop)
        Spend = 5            // -Cost SP (Soft Red downward drop)
    }

    public readonly struct PowerUpVisualSpec
    {
        public readonly PowerUpType Type;
        public readonly string BannerTitle;
        public readonly float FlashR, FlashG, FlashB, FlashMaxAlpha;
        public readonly float FlashDurationSeconds;
        public readonly bool IsTimedBuff;
        public readonly float LowTimeBlinkThresholdSeconds; // 5.0f s

        public PowerUpVisualSpec(
            PowerUpType type,
            string bannerTitle,
            float r, float g, float b, float maxAlpha,
            float flashDurationSeconds,
            bool isTimedBuff,
            float lowTimeBlinkThresholdSeconds = 5.0f)
        {
            Type = type;
            BannerTitle = bannerTitle;
            FlashR = r; FlashG = g; FlashB = b; FlashMaxAlpha = maxAlpha;
            FlashDurationSeconds = flashDurationSeconds;
            IsTimedBuff = isTimedBuff;
            LowTimeBlinkThresholdSeconds = lowTimeBlinkThresholdSeconds;
        }
    }

    /// <summary>
    /// Deterministic rolling SP counter interpolator + register-tick audio throttle.
    /// Guarantees DisplayedSp catches up smoothly within <= 0.35s without laggy backlog.
    /// </summary>
    public sealed class ScoreStreamFeedbackDomain
    {
        public const float MinTickAudioIntervalSeconds = 0.055f; // crisp rapid register ticks, never buzz
        public const float CatchupRatePerSecond = 14.0f;

        public int AuthoritativeSp { get; private set; }
        public int DisplayedSp { get; private set; }
        private float _displayedFloat;
        private float _lastTickSoundTime = -10f;

        public void SyncImmediate(int sp)
        {
            AuthoritativeSp = sp;
            DisplayedSp = sp;
            _displayedFloat = sp;
        }

        public void SetAuthoritativeSp(int newSp) => AuthoritativeSp = newSp;

        /// <summary>
        /// Advances rolling display counter; returns true on frames where a subtle SP tick sound should play.
        /// </summary>
        public bool Step(float dt, float simTime)
        {
            if (DisplayedSp == AuthoritativeSp) return false;
            float diff = AuthoritativeSp - _displayedFloat;
            float step = diff * (1f - (float)System.Math.Exp(-CatchupRatePerSecond * dt));
            if (System.Math.Abs(diff) < 1.5f)
                _displayedFloat = AuthoritativeSp;
            else
                _displayedFloat += step;

            int nextInt = (int)System.Math.Round(_displayedFloat);
            bool changed = nextInt != DisplayedSp;
            DisplayedSp = nextInt;

            if (changed && AuthoritativeSp > DisplayedSp - 1 && (simTime - _lastTickSoundTime) >= MinTickAudioIntervalSeconds)
            {
                _lastTickSoundTime = simTime;
                return true;
            }
            return false;
        }
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **Zero-GC Integer & Label Formatting:** Never call `DisplayedSp.ToString()` or `$"+{delta}"` inside `Update()`/`OnGUI()` every frame. Maintain a pre-allocated `char[16]` / cached string updated ONLY when `DisplayedSp` actually changes, and reuse pre-cached `SpToastLabels` dictionary (`+10`, `+20`, `+100`, `+115`, `+130`, `+200`, `+230`, `+260`, `+500`, `+1000`).
2. **Non-Blocking Screen-Edge Vignette:** Power-Up screen flashes MUST render as a soft radial/edge vignette (`FlashMaxAlpha <= 0.32f`, center 100% clear) over `220 ms` so the player's crosshair and target sightline are NEVER blinded mid-wave.
3. **UGUI-Ready Architecture (`S034` Forward Compatibility):** `CoopDopamineFeedbackPresenter` exposes clean state properties (`DisplayedSpText`, `ActiveVignetteColor`, `ActiveBannerText`, `ActiveBannerAlpha`, `BuffBlinkAlpha`) so `CoopZombiesHud` renders it immediately today (`OnGUI`) and `S034` UGUI/TMP HUD can bind to the exact same presenter with zero rewrite!

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `ScoreStreamFeedbackDomain` & `PowerUpFeedbackDomain`
- **Schedule Window:** Day 1 Morning (`D075`)
- **Primary Target Surface:** `ScoreStreamFeedbackDomain.cs`, `PowerUpFeedbackDomain.cs`
- **Concrete Implementation Steps:**
  1. Implement `ScoreStreamFeedbackDomain` with exponential rolling catch-up (`<= 0.35 s` settle even on `+1000 SP` surge) and `55 ms` audio tick throttle.
  2. Implement `PowerUpFeedbackDomain.GetSpec(PowerUpType)` mapping all 5 *Last Signal* Power-Ups:
     - `MaxAmmo`: `"MAX AMMO"` · Electric Cyan `(0.18, 0.86, 1.00, 0.28)` · Instant.
     - `InstaDismember`: `"INSTA-DISMEMBER"` · Crimson `(0.95, 0.16, 0.18, 0.30)` · Timed `20s`.
     - `DoubleSignal`: `"DOUBLE SIGNAL (2X)"` · Rich Gold `(1.00, 0.78, 0.16, 0.28)` · Timed `30s`.
     - `PowerSurge`: `"POWER SURGE"` · Magenta/Violet `(0.76, 0.30, 0.96, 0.28)` · Timed `20s`.
     - `Carpenter`: `"CARPENTER"` · Warm Amber `(1.00, 0.58, 0.18, 0.26)` · Instant.
  3. Implement `ComputeLowTimeBlinkAlpha(float remainingSeconds, float simTime)` returning a clean `4 Hz` -> `8 Hz` urgency pulse during the final `5.0 s` before a timed Power-Up expires.
- **Definition of Done:** `.NET 9` tests confirm rolling counter convergence, `55 ms` tick throttle, and all 5 Power-Up specs.

### `WP-02` — Black Ops Staggered Floating Score Stream (`CoopHitmarkerPresenter`)
- **Schedule Window:** Day 1 Midday (`D075`)
- **Primary Target Surface:** `CoopHitmarkerPresenter.cs`
- **Concrete Implementation Steps:**
  1. Extend `FloatingSpToastBuffer` entries with `ScoreEventKind` and `bool isDoubleSignal` so each toast renders with distinct hierarchy:
     - `BulletHit` (`+10` / `+20`): Compact `14pt` white-silver, fast `0.55 s` upward-right drift.
     - `BodyKill` (`+100` / `+200`): Bold `18pt` warm gold, `1.25x -> 1.0x` scale pop, `0.85 s` drift.
     - `HeadshotKill` (`+115` / `+230`): Bold `20pt` bright gold with crisp subtle drop shadow, `1.40x -> 1.0x` pop.
     - `MeleeKill` (`+130` / `+260`): Bold `20pt` amber-red punch pop.
  2. Stagger horizontal X-jitter (`-14px .. +18px` deterministic pattern) so rapid SMG `+10` hits cascade upward like a fountain instead of stacking unreadably on the exact same pixel.
  3. Pre-populate `SpToastLabels` with all standard + `DoubleSignal` (`2x`) deltas and negative spend values (`-250`, `-500`, `-750`, `-1000`, `-1500`, `-2500`) for guaranteed `0 B/frame` GC.
- **Definition of Done:** Rapid automatic fire + kills produce a super-clean, readable Treyarch score fountain next to the SP counter.

### `WP-03` — Rolling SP Counter & Sonniss Register-Tick Audio (`CoopDopamineFeedbackPresenter`)
- **Schedule Window:** Day 1 Afternoon (`D075`)
- **Primary Target Surface:** `CoopDopamineFeedbackPresenter.cs` (New), `CoopAudioCatalogAsset.cs`, `CoopZombiesHud.cs`
- **Concrete Implementation Steps:**
  1. Create `CoopDopamineFeedbackPresenter : MonoBehaviour` subscribing to local player SP balance changes and `CoopPowerUpManager.PowerUpActivated` / `PowerUpExpired`.
  2. Drive `ScoreStreamFeedbackDomain.Step(Time.deltaTime, Time.time)` and trigger a subtle PrimeTween scale bounce (`1.0 -> 1.14 -> 1.0`, `90 ms`) on the SP readout whenever a kill bonus (`>= +100`) arrives.
  3. Curate `2–3` crisp Sonniss mechanical UI/register click clips into `Assets/LastSignal/Audio/CombatFeedback/UI/` (`Decompress On Load`, `Force To Mono`) and play on `CombatFeedback` (`Tier 2`, low non-intrusive volume `0.28f`, subtle upward pitch lift `+0.02` during rapid earn streaks).
  4. Bind `CoopZombiesHud.cs` to read `DisplayedSpText` and `SpCounterScale` from `CoopDopamineFeedbackPresenter`.
- **Definition of Done:** Earning SP visibly rolls the counter with a tactile, non-fatiguing register tick and `0 B/frame` GC.

### `WP-04` — Power-Up Screen-Edge Vignette Flash, Bass-Drop Stinger & Banner
- **Schedule Window:** Day 2 Morning (`D076`)
- **Primary Target Surface:** `CoopDopamineFeedbackPresenter.cs`, `CoopAudioCatalogAsset.cs`, `CoopPriorityAudioDirector.cs`
- **Concrete Implementation Steps:**
  1. On `CoopPowerUpManager.PowerUpActivated(PowerUpType type, double expiresAt)`:
     - Fire a zero-allocation `PrimeTween.Tween.Custom` screen-edge vignette pulse (`0 -> FlashMaxAlpha` in `45 ms` `Ease.OutQuad`, hold `60 ms`, fade to `0` over `180 ms`).
     - Pop a clean upper-center/lower-center Power-Up title banner (`"MAX AMMO"`, `"INSTA-DISMEMBER"`, `"DOUBLE SIGNAL (2X)"`) with `1.35 -> 1.0` scale-in (`120 ms`), `1.4 s` hold, and `250 ms` fade-out.
     - Play curated Sonniss Power-Up bass-drop + metallic chime/stinger on `StationsVo` (`Tier 4`, `spatialBlend = 0f`) with a brief `-4 dB` ambience dip (`180 ms`) so the pickup commands the whole arena's tempo.
  2. On `MaxAmmo` pickup, additionally trigger a crisp mechanical magazine-rack/reload-snap cue on the local weapon so the player feels their gun immediately brimming with fresh ammo.
- **Definition of Done:** Every Power-Up pickup delivers an unmistakable visual + audio tempo surge without obstructing aim.

### `WP-05` — Timed Buff Expiry Pulse & Reduced-Flash Accessibility Parity
- **Schedule Window:** Day 2 Midday (`D076`)
- **Primary Target Surface:** `CoopDopamineFeedbackPresenter.cs`, `CoopZombiesHud.cs`
- **Concrete Implementation Steps:**
  1. Render active timed buff badges (`DoubleSignal`, `InstaDismember`, `PowerSurge`) with remaining countdown (`0 B` cached second strings `"30s" .. "1s"`) and `ComputeLowTimeBlinkAlpha(...)` urgency pulse under `5.0 s`.
  2. Play a subtle low-energy power-down tone on `CoopPowerUpManager.PowerUpExpired` so the player immediately knows `InstaDismember` or `DoubleSignal` ended without staring at the HUD.
  3. Respect accessibility preferences: `ReducedFlash` clamps `FlashMaxAlpha` to `0.10f` and keeps banner + audio cues 100% intact.
- **Definition of Done:** Timed buffs communicate their start, active rhythm, final 5-second warning, and expiration cleanly by both eye and ear.

### `WP-06` — Automated Unit & PlayMode Verification Suite + Full 6-Sprint Feel Audit
- **Schedule Window:** Day 2 Afternoon (`D076`)
- **Primary Target Surface:** `S032F_Dopamine_Score_PowerUp_DomainTests.cs`, `S032F_Dopamine_Score_PowerUp_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write `.NET 9` domain tests covering: rolling SP catch-up convergence, `55 ms` audio tick throttle, all 5 `PowerUpVisualSpec` definitions, and `< 5.0 s` expiry blink wave.
  2. Write PlayMode tests verifying: `PowerUpActivated` triggers vignette flash & auto-clears to `0`, `OnDisable()` stops all PrimeTween handles cleanly, and `0 B/frame` steady-state GC during rapid `+10/+115` score streams + Power-Up activation.
  3. Run full Bucket A CLI suite across all 6 game-feel sprints (`S032A–S032F`) and hand off the final verification matrix to owner.
- **Definition of Done:** `100%` Bucket A pass; owner verifies Bucket B across `S032A–S032F` with `0` console errors.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S032F` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Pre-cached SP toast strings, pre-cached `"0s".."60s"` buff strings, PrimeTween target overloads, zero `string.Format` in `Update()`/`OnGUI()`. |
| **Audio Voice Budget** | **`<= 68` total voices** | `55 ms` SP tick throttle prevents voice starvation during shotgun/SMG sprays. |
| **Visual Clarity** | **`FlashMaxAlpha <= 0.32f` (center 0% alpha)** | Screen-edge vignette never washes out crosshair or zombie silhouettes. |
| **Network Bandwidth** | **`+0 B/s` delta** | Consumes existing `CoopEconomyEscrow` & `CoopPowerUpManager` replicated events. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S032F` |
|---:|---|---|
| 1 | **Simultaneous Pickup of 2 Power-Ups (e.g., `MaxAmmo` + `DoubleSignal`)** | Stop previous vignette/banner PrimeTween cleanly and transition to newest Power-Up; keep both buff badges visible side-by-side. |
| 2 | **Rapid SP Spend (Mystery Box / Perk Buy) Triggering Earn Tick** | `ScoreStreamFeedbackDomain.Step()` only plays upward register tick when `AuthoritativeSp` increased; spending plays existing purchase audio only. |
| 3 | **Toast Buffer Overflow During Grenade 15-Kill Blast** | Fixed-capacity `FloatingSpToastBuffer` FIFO-recycles oldest `+10` hit toast while prioritizing kill/objective toasts. |
| 4 | **Scene Reset / Match Restart Mid-Power-Up Flash** | Unsubscribe `PowerUpActivated`/`PowerUpExpired` and stop all PrimeTween handles in `OnDisable()`. |
| 5 | **Photosensitivity / Reduced Flash Mode** | Clamp `FlashMaxAlpha <= 0.10f` and slow blink frequency when `ReducedFlash` is enabled. |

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
| `S032F-T01` | **Bucket A** | Static audits + `.NET 9` `ScoreStreamFeedbackDomain` & `PowerUpFeedbackDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S032F-T02` | **Bucket B** | Unity EditMode `S032F_Dopamine_Score_PowerUp_DomainTests` + `S018` regression | `0` compile errors/warnings, `100%` pass |
| `S032F-T03` | **Bucket B** | Unity PlayMode `S032F_Dopamine_Score_PowerUp_PlayModeTests` + `CoopSupplyBoxAndPowerUpsPlayModeTests` | Vignette auto-clears, SP rolls cleanly, `0 B` GC |
| `S032F-T04` | **Manual Feel QA** | Full 10-Wave 1P Solo Run in `CZ_Arena_AshCreek` (`S032A–S032F` combined) | Complete Black Ops feel loop: chirp, snap, flinch, slide, score fountain, power-up surge |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| Register-tick audio feels annoying during prolonged SMG waves | Medium / Medium | Keep volume subtle (`0.28f`), throttle to `55 ms`, and use soft dry mechanical tick from Sonniss. | Lower `SpTickGain` in `CoopAudioCatalogAsset` or mute tick on `+10` hits while keeping on kills. |
| `OnGUI` vignette texture allocation leak | Low / High | Generate single `64x64` radial-edge alpha `Texture2D` once in `Awake()` and destroy in `OnDestroy()`. | Fall back to 4 solid edge bars using existing `_solidTex`. |
| Coupling tightly to `OnGUI` before `S034` UGUI migration | Low / Medium | Isolate all state & tweening in `CoopDopamineFeedbackPresenter`; `CoopZombiesHud` is purely a thin view. | Swap `CoopZombiesHud` binding to UGUI Canvas in `S034` with zero presenter changes. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed on `feat/s032f-dopamine-score-powerup-rhythm`.
- [ ] All 6 Black Ops Game-Feel Sprints (`S032A`–`S032F`) pass Bucket A CLI audits and `.NET 9` tests (`100%`).
- [ ] Owner confirms Bucket B EditMode & PlayMode tests pass with `0` console errors.
- [ ] Ready to resume P03 mainline at **`S033` (Dynamic Night/Blackout Lighting)**.

## 10. Unity Editor, Inspector & Scene Configuration Blueprint (`S032F`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Econ as CoopEconomyEscrow / Match
    participant Pwr as CoopPowerUpManager
    participant Pres as CoopDopamineFeedbackPresenter
    participant Hud as CoopZombiesHud / Hitmarker
    participant Audio as CoopPriorityAudioDirector

    Econ->>Pres: OnSpAwarded(+115 HeadshotKill, DoubleSignal)
    Pres->>Hud: PushFloatingToast(+230, Gold) + RollCounter()
    Pres->>Audio: PlaySpRegisterTick (55ms throttled)
    Pwr->>Pres: OnPowerUpActivated(MaxAmmo)
    Pres->>Hud: PrimeTween EdgeVignette(Cyan, 220ms) + Banner("MAX AMMO")
    Pres->>Audio: PlayPowerUpStinger + MagRackSnap
```

### 10.2 Power-Up Sensory Signature Matrix
| `PowerUpType` | Banner Text | Edge Flash Color | Duration | Audio Signature |
|---|---|---|---|---|
| **MaxAmmo** | `MAX AMMO` | Electric Cyan (`#2EDBFF`) | Instant | Bass drop + crisp magazine-rack snap |
| **InstaDismember** | `INSTA-DISMEMBER` | Crimson (`#F2292E`) | `20 s` | Dark sub-boom + blade/bone metallic ring |
| **DoubleSignal** | `DOUBLE SIGNAL (2X)` | Rich Gold (`#FFC729`) | `30 s` | Rising harmonic chime + coin/register swell |
| **PowerSurge** | `POWER SURGE` | Electric Violet (`#C24DF5`) | `20 s` | Arc-capacitor charge + deep hum |
| **Carpenter** | `CARPENTER` | Warm Amber (`#FF942E`) | Instant | Heavy wood-hammer triple thud |

## 11. Ready-to-Drop Automated Test Blueprint (`S032F_Dopamine_Score_PowerUp_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032F_Dopamine_Score_PowerUp_DomainTests
    {
        private ScoreStreamFeedbackDomain _score;

        [SetUp]
        public void SetUp()
        {
            _score = new ScoreStreamFeedbackDomain();
            _score.SyncImmediate(500);
        }

        [Test]
        public void RollingCounter_ConvergesSmoothlyAndThrottlesTickAudio()
        {
            _score.SetAuthoritativeSp(1500);

            int tickCount = 0;
            float simTime = 1.0f;
            for (int i = 0; i < 30; i++) // 0.48s at 60 FPS
            {
                simTime += 0.016f;
                if (_score.Step(0.016f, simTime))
                    tickCount++;
            }

            Assert.AreEqual(1500, _score.DisplayedSp, "Rolling counter must converge to authoritative SP within 0.5s.");
            Assert.Greater(tickCount, 2);
            Assert.LessOrEqual(tickCount, 10, "55ms audio throttle must prevent buzz-spam.");
        }

        [Test]
        public void PowerUpFeedbackDomain_DefinesSafeEdgeAlphaForAllFiveTypes()
        {
            var types = new[]
            {
                PowerUpType.MaxAmmo,
                PowerUpType.InstaDismember,
                PowerUpType.DoubleSignal,
                PowerUpType.PowerSurge,
                PowerUpType.Carpenter
            };

            foreach (var t in types)
            {
                var spec = PowerUpFeedbackDomain.GetSpec(t);
                Assert.IsNotEmpty(spec.BannerTitle);
                Assert.LessOrEqual(spec.FlashMaxAlpha, 0.32f, $"Flash alpha for {t} must not blind crosshair.");
            }
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S032F` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT`
   - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT`
   - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> `0 Failed`
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - EditMode filter: `S032F_Dopamine_Score_PowerUp_DomainTests;S018_Supply_Box_PowerUps_and_G1_Signoff_VerificationTests`
   - PlayMode filter: `S032F_Dopamine_Score_PowerUp_PlayModeTests;CoopSupplyBoxAndPowerUpsPlayModeTests`
3. **Full Track Feel Check (`CZ_Arena_AshCreek`):**
   - Spray a zombie train: confirm staggered `+10` stream, golden `+115` headshot pop, rolling SP counter with register tick, and `MaxAmmo` / `InstaDismember` / `DoubleSignal` edge-flash + stinger + `< 5 s` expiry blink.
