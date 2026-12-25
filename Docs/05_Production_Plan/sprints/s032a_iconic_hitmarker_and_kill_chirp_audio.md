---
doc_id: LS-PLAN-S032A
sprint_id: S032A
project: Project Last Signal
version: 4.1.0
date: 2026-12-09
language: en
phase: P03 (Game-Feel Track)
days: D065-D066
status: PLANNED
paid_assets: "0 (Sonniss GDC Royalty-Free Audio + PrimeTween UPM $0)"
target_gate: G3
traceability: [REQ-COMBAT-004, REQ-AUDIO-002, REQ-UI-001, ADR-002, ADR-008, ADR-012]
---

# `S032A` — Iconic Hitmarker & "Kill Chirp" Audio Signature

> **Phase:** P03 — Black Ops Game-Feel Track (1 of 6) · **Timeline:** `D065–D066 (2 Focused Engineering Days / ~10 Net Hours)` · **Target Gate:** **`G3`**
> **Third-Party Stack (`$0`):** Sonniss GDC Audio Pack (`Assets/LastSignal/Audio/`) · PrimeTween (`com.kyrylokuzyk.primetween` UPM)
> **Engine Baseline:** Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Pure C# Domain (`noEngineReferences: true`)

## 1. Executive Sprint Mission & Architectural Context

### 1.1 Sprint Mission Statement
Deliver an unmistakable Treyarch / *Call of Duty: Black Ops* (Cold War / BO6) hit-confirmation and kill-signature loop where every hit registers through a crisp, dry mechanical tick, every headshot snaps with a high-frequency bone/helmet crack, and every kill cuts cleanly above 40 screaming zombies via a non-spatial high-priority **"Kill Chirp / Crunch"** plus transient mixer ducking and PrimeTween-driven 2-stage hitmarker punch.

### 1.2 Root-Cause Diagnosis in Current Codebase
Inspection of `CoopWeaponAudioPresenter.cs`, `CoopPriorityAudioDirector.cs`, `CoopAudioCatalogAsset.cs`, and `CoopHitmarkerPresenter.cs` reveals four exact feel bottlenecks:
1. **Flat Audio Variation:** Single hitmarker playback currently uses minimal pitch variance (`0.02f`) and lacks a dedicated layered **Kill Chirp** transient separate from the body/headshot tick.
2. **Insufficient Mix Cut-Through:** Under 40-zombie vocal saturation + automatic gunfire, `CombatFeedback` (`AudioPriorityTier.CombatFeedback = 2`) competes with `WeaponsPlayer` (`Tier 3`) and `AmbienceFoley` (`Tier 5`) without a short `50–80 ms` transient ducking window on kill confirmation.
3. **Static Hitmarker Scale:** `CoopHitmarkerPresenter.cs` tracks `HitmarkerScale` linearly without an elastic overshoot curve, double-ring kill flare, or headshot-vs-body visual separation.
4. **No Multi-Kill / Rapid-Hit Pitch Escalation:** Consecutive hits within a `250 ms` burst sound identical instead of subtly rising in pitch (`+1.5%` per hit, capped at `+12%`) and culminating in a decisive kill chirp.

### 1.3 Traceability & Normative Scope
| Governance / Requirement Dimension | Binding Reference |
|---|---|
| **Linked Requirements** | `REQ-COMBAT-004` (Combat Feedback), `REQ-AUDIO-002` (Priority Voice Bus), `REQ-UI-001` (Colorblind Parity) |
| **Governing ADRs** | `ADR-002` (New Input), `ADR-008` (Modular Hybrid & No God-Object Bloat), `ADR-012` (`$0` Budget Before `G3`) |
| **Multiplayer & Solo Parity** | 1P Solo LocalLoopback authoritative first; non-spatial feedback triggers strictly on local shooter client confirmation |
| **Primary Verification Buckets** | Bucket A (Static Audit + `.NET 9` Domain) + Bucket B (Unity EditMode & PlayMode) |
| **Track Sequence** | Previous: `S032` (Wave 15 Exfil Siege) · Next: `S032B` (Zero-Friction Input Buffering & Cancel) |

## 2. Upstream Prerequisites, Dependency Graph & Entry Criteria

```mermaid
flowchart LR
    Prev["S032 Completed Locally"] --> Assets["Verify Sonniss WAVs & PrimeTween UPM"]
    Assets --> Entry["Entry Audit: cz-s001 + cz-s002 + .NET 9"]
    Entry --> Core["S032A: WP-01 to WP-06"]
    Core --> Verify["Bucket A + Bucket B Tests"]
    Verify --> Next["S032B: Input Buffering & Cancel"]
```

### 2.1 Mandatory Entry Criteria Checklist
Before starting `WP-01`, the executing engineer or coding agent MUST verify:
- [ ] `Packages/manifest.json` includes `"com.kyrylokuzyk.primetween": "1.5.3"` with `scopedRegistries` pointing to `https://registry.npmjs.org/` for `com.kyrylokuzyk`.
- [ ] Sonniss GDC audio `.wav` assets are imported inside `Assets/LastSignal/Audio/` (non-destructive; no scripts placed inside `Assets/ThirdParty/`).
- [ ] `python3 Tools/cz-s001-verify.py static-audit` returns `PASS_STATIC_AUDIT`.
- [ ] `python3 Tools/cz-s002-verify.py static-audit` returns `PASS_S002_STATIC_AUDIT`.
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` passes `100%`.
- [ ] Working on dedicated feature branch `feat/s032a-hitmarker-kill-chirp`.

## 3. Technical Architecture, File Ownership & C# Contract

### 3.1 Exact File & Assembly Touchpoint Matrix
| Architectural Layer | Target Files / Assets | Mutation Type | Boundary Rule |
|---|---|---|---|
| **Pure C# Domain (`LastSignal.CoopZombies.Domain`)** | `CombatFeedbackAudioDomain.cs` (New), `AudioBusPriorityConfig.cs` (Extend) | Create / Extend | `"noEngineReferences": true`, `"references": []` (NO `PrimeTween` here!) |
| **Runtime Assembly Def** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef` | Add `"PrimeTween.Runtime"` | Strictly runtime-only; keep `Domain` clean |
| **Co-op Runtime (`LastSignal.CoopZombies.Runtime`)** | `CoopAudioCatalogAsset.cs`, `CoopPriorityAudioDirector.cs`, `CoopWeaponAudioPresenter.cs`, `CoopHitmarkerPresenter.cs` | Extend | Zero `UnityEngine.Input.`, `0 B/frame` GC, pre-allocated sources |
| **Co-op Bridge (`LastSignal.CoopZombies.Bridge`)** | `CoopCombatAudioBridge.cs` | Wire new kill-chirp & headshot crack events | Thin adapter only; zero gameplay logic |
| **Audio Assets (`Assets/LastSignal/Audio/`)** | `Audio/CombatFeedback/` curated Sonniss `.wav` clips + `Audio/Mixers/` exposed ducking params | Curate & Bind | Force Mono, Decompress On Load, PCM/ADPCM for `< 0.5s` SFX |
| **Verification (`Tests`)** | `S032A_Hitmarker_KillChirp_DomainTests.cs`, `S032A_Hitmarker_KillChirp_PlayModeTests.cs` | Create | Automated NUnit assertions (user executes Unity Test Runner) |

### 3.2 Authoritative C# Interface & Data Contract

```csharp
// Namespace: LastSignal.CoopZombies.Domain
// Pure C# — ZERO UnityEngine references
namespace LastSignal.CoopZombies.Domain
{
    public enum HitConfirmLayer : byte
    {
        None = 0,
        BodyTick = 1,
        ArmorClank = 2,
        HeadshotCrack = 3,
        KillChirpStandard = 4,
        KillChirpHeadshot = 5,
        MultiKillAccent = 6
    }

    public readonly struct HitAudioDispatchPlan
    {
        public readonly HitConfirmLayer PrimaryLayer;
        public readonly HitConfirmLayer SecondaryLayer; // e.g., HeadshotCrack + KillChirpHeadshot
        public readonly float PrimaryPitch;
        public readonly float SecondaryPitch;
        public readonly float PrimaryVolume;
        public readonly float SecondaryVolume;
        public readonly float DuckWeaponsDb;     // e.g., -3.5f dB on kill
        public readonly float DuckAmbienceDb;    // e.g., -7.0f dB on kill
        public readonly float DuckHoldSeconds;   // e.g., 0.075f s

        public HitAudioDispatchPlan(
            HitConfirmLayer primaryLayer,
            HitConfirmLayer secondaryLayer,
            float primaryPitch,
            float secondaryPitch,
            float primaryVolume,
            float secondaryVolume,
            float duckWeaponsDb,
            float duckAmbienceDb,
            float duckHoldSeconds)
        {
            PrimaryLayer = primaryLayer;
            SecondaryLayer = secondaryLayer;
            PrimaryPitch = primaryPitch;
            SecondaryPitch = secondaryPitch;
            PrimaryVolume = primaryVolume;
            SecondaryVolume = secondaryVolume;
            DuckWeaponsDb = duckWeaponsDb;
            DuckAmbienceDb = duckAmbienceDb;
            DuckHoldSeconds = duckHoldSeconds;
        }
    }

    /// <summary>
    /// Deterministic hit/kill audio layering, streak pitch-escalation, and anti-spam throttle.
    /// </summary>
    public sealed class CombatFeedbackAudioDomain
    {
        public const float RapidHitWindowSeconds = 0.28f;
        public const float PitchStepPerHit = 0.015f;
        public const float MaxStreakPitchBonus = 0.12f;
        public const float MinTickIntervalSeconds = 0.032f; // prevents shotgun pellet stacking ear-clip
        public const float KillChirpMinIntervalSeconds = 0.055f;

        private float _lastHitTime = -10f;
        private float _lastKillTime = -10f;
        private int _rapidHitCount;
        private int _multiKillCount;

        public HitAudioDispatchPlan EvaluateHit(
            float simTime,
            bool isHeadshot,
            bool isArmor,
            bool isKill,
            uint deterministicSeed)
        {
            // Implementation in WP-01:
            // 1. Update rapid-hit streak if (simTime - _lastHitTime) <= RapidHitWindowSeconds
            // 2. Throttle redundant pellet ticks within MinTickIntervalSeconds (unless isKill)
            // 3. Layer BodyTick/ArmorClank/HeadshotCrack + KillChirpStandard/KillChirpHeadshot
            // 4. Compute deterministic micro-jitter +/- 0.03f + streak bonus
            // 5. Return transient ducking parameters on kill frames
            return default;
        }
    }
}
```

### 3.3 Assembly & Data-Flow Invariants
1. **Strict Zero-Allocation Hot Path:** `CoopHitmarkerPresenter` and `CoopWeaponAudioPresenter` MUST NOT allocate strings, closures, or `new WaitForSeconds` during fire/hit events. When using **PrimeTween**, always pass explicit target state to avoid lambda closure captures (e.g., `Tween.Custom(this, startVal, endVal, duration, (target, val) => target.SetScale(val))`).
2. **Non-Spatial Priority Override:** Every `CombatFeedback` hit/kill cue MUST play with `spatialBlend = 0f`, `bypassEffects = false`, `bypassReverbZones = true`, `priority = 16` (higher than `WeaponsPlayer` and `AmbienceFoley`, right below `ThreatCritical = 0`).
3. **Shotgun Pellet Coalescing:** A 8-pellet shotgun blast hitting 1 zombie in the same tick MUST coalesce into 1 crisp tick + 1 kill chirp (never 8 stacked `PlayOneShot` calls causing `+18 dB` clipping).

## 4. Granular Engineering Work Packages (`WP-01` – `WP-06`)

### `WP-01` — Pure C# `CombatFeedbackAudioDomain` & Priority Config Extension
- **Schedule Window:** Day 1 Morning (`D065`)
- **Primary Target Surface:** `Assets/LastSignal/Scripts/CoopZombies/Domain/CombatFeedbackAudioDomain.cs`, `AudioBusPriorityConfig.cs`
- **Concrete Implementation Steps:**
  1. Create `CombatFeedbackAudioDomain.cs` in `LastSignal.CoopZombies.Domain` with zero `UnityEngine` imports.
  2. Implement deterministic hash jitter (`deterministicSeed`) returning `[-0.03f, +0.03f]` pitch offset without `System.Random` heap state.
  3. Implement rapid-hit streak escalation (`+1.5%` per consecutive hit within `280 ms`, clamped to `+12%`) and multi-kill tracking (`1.2s` window; `>= 2` kills triggers `MultiKillAccent`).
  4. Implement shotgun/burst anti-clip coalescing (`MinTickIntervalSeconds = 0.032f` for non-kill ticks; kills always bypass non-kill throttle while enforcing `KillChirpMinIntervalSeconds = 0.055f`).
  5. Add `KillDuckWeaponsDb = -3.5f`, `KillDuckAmbienceDb = -7.0f`, `KillDuckAttackSeconds = 0.010f`, `KillDuckReleaseSeconds = 0.140f` constants to `AudioBusPriorityConfig`.
- **Definition of Done:** `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj` passes with 100% coverage of streak escalation, coalescing, and headshot-kill dual-layering.

### `WP-02` — Sonniss GDC Audio Curation, Import Preset & `CoopAudioCatalogAsset` Wiring
- **Schedule Window:** Day 1 Midday (`D065`)
- **Primary Target Surface:** `Assets/LastSignal/Audio/CombatFeedback/`, `CoopAudioCatalogAsset.cs`
- **Concrete Implementation Steps:**
  1. Curate 4 distinct transient sets from the imported Sonniss GDC library into `Assets/LastSignal/Audio/CombatFeedback/`:
     - `BodyTick` (3–4 ultra-short `35–65 ms` dry mechanical/woody ticks, high-passed `> 600 Hz`).
     - `ArmorClank` (2–3 metallic `60–110 ms` ricochet/clink transients).
     - `HeadshotCrack` (3–4 crisp `80–140 ms` bone/ceramic/helmet crunch layers with `2–6 kHz` presence).
     - `KillChirp` (3–4 signature `120–220 ms` Treyarch-style punchy chirp/bass-thump confirmation clips) + `HeadshotKillChirp` (3–4 squelch + bright chime/crunch combos).
  2. Configure Unity `AudioImporter` settings for every clip in `Audio/CombatFeedback/`: **Force To Mono = ON**, **Load Type = Decompress On Load**, **Compression Format = PCM** (or **ADPCM** if clip `> 0.3s`), **Normalize = ON**.
  3. Extend `CoopAudioCatalogAsset.cs` with serialized arrays: `KillChirpStandardClips`, `KillChirpHeadshotClips`, `MultiKillAccentClips`, and per-layer gain trims (`BodyTickGain = 0.85f`, `HeadshotCrackGain = 1.0f`, `KillChirpGain = 1.15f`).
  4. Preserve backward compatibility with existing `HitBodyClips`, `HitArmorClips`, `HitCriticalClips`, `HitKillClips` so `S011` verification tests remain green.
- **Definition of Done:** All clips assigned in `CoopAudioCatalog.asset`, zero missing references, zero streaming overhead on short combat transients.

### `WP-03` — Dedicated Non-Spatial Combat Feedback Voices & Transient Kill Ducking
- **Schedule Window:** Day 1 Afternoon (`D065`)
- **Primary Target Surface:** `CoopPriorityAudioDirector.cs`, `CoopWeaponAudioPresenter.cs`, `CoopCombatAudioBridge.cs`
- **Concrete Implementation Steps:**
  1. Reserve `4` dedicated non-spatial (`spatialBlend = 0f`, `bypassReverbZones = true`, `priority = 16`) `AudioSource` slots inside `CoopPriorityAudioDirector` (within the existing 68-voice budget, zero extra allocations) exclusively for `CombatFeedback` dual-layer playback (`PrimaryLayer` + `SecondaryLayer`).
  2. Add `PlayCombatFeedbackPlan(in HitAudioDispatchPlan plan, uint seed)` to `CoopPriorityAudioDirector`: plays `PrimaryLayer` immediately and layers `SecondaryLayer` (e.g., `KillChirpHeadshot` `12 ms` delayed via `PlayScheduled` or instant layered voice so transients do not phase-cancel).
  3. Implement fast-attack (`10 ms`), smooth-release (`140 ms`) transient ducking envelope inside `CoopPriorityAudioDirector.Update()` that temporarily dips `WeaponsPlayer` (`-3.5 dB`) and `AmbienceFoley` (`-7.0 dB`) whenever a kill chirp fires, without overriding `ThreatCritical` (`Tier 1`).
  4. Wire `CoopWeaponAudioPresenter` and `CoopCombatAudioBridge` to route every local shooter hit/kill through `CombatFeedbackAudioDomain.EvaluateHit(...)` -> `PlayCombatFeedbackPlan(...)`.
- **Definition of Done:** Under 40-zombie stress + full-auto fire, kill chirp is audibly clear with zero clipping and `0 B/frame` GC.

### `WP-04` — PrimeTween Assembly Wiring & 2-Stage Geometric Hitmarker Punch
- **Schedule Window:** Day 2 Morning (`D066`)
- **Primary Target Surface:** `LastSignal.CoopZombies.Runtime.asmdef`, `CoopHitmarkerPresenter.cs`
- **Concrete Implementation Steps:**
  1. Add `"PrimeTween.Runtime"` to `references` in `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef`. Confirm `LastSignal.CoopZombies.Domain.asmdef` remains `references: []`.
  2. Upgrade `CoopHitmarkerPresenter.cs` to drive hitmarker animation with zero-allocation `PrimeTween.Tween.Custom` (stopping any previous active tween handle cleanly via `_scaleTween.Stop()`):
     - **Body Hit:** White `X`, `1.0 -> 1.28 -> 1.0` scale punch over `95 ms` (`Ease.OutBack`), fade out `60 ms`.
     - **Armor Hit:** Amber/Blue shield-accented `X` with inner tick, `1.0 -> 1.22 -> 1.0` over `110 ms`.
     - **Headshot (Non-Kill):** Gold/Yellow sharper `X` with `45°` accent ticks, `1.0 -> 1.42 -> 1.0` over `130 ms`.
     - **Kill Confirm (Standard / Headshot):** Crimson (or colorblind-mapped high-contrast) **Double-X** expanding ring (`1.0 -> 1.65 -> 1.15`, `180 ms` hold + `90 ms` crisp fade) + optional `18°` subtle micro-kick on headshot kill.
  3. Ensure `ColorblindPaletteMode` (`Default`, `Protanopia`, `Deuteranopia`, `Tritanopia`) preserves distinct luminance + shape (Single-X vs. Double-X + outer ticks) so colorblind players read kills without relying on hue alone.
- **Definition of Done:** Zero allocations verified; kill hitmarker is visually unmistakable in peripheral vision.

### `WP-05` — Multi-Kill Audio Cadence & Zero-Clipping Limiter Validation
- **Schedule Window:** Day 2 Midday (`D066`)
- **Primary Target Surface:** `CoopPriorityAudioDirector.cs`, `Assets/LastSignal/Audio/Mixers/`
- **Concrete Implementation Steps:**
  1. Verify Master / `CombatFeedback` AudioMixer group has a soft safety limiter / ceiling (`-1.0 dB` true-peak headroom) so rapid explosive/shotgun multi-kills never distort.
  2. Wire `MultiKillAccent` (`>= 2` kills within `1.2s`, e.g., grenade or penetration collateral) to play a subtle low-mid confirmation swell (`+0.04` pitch per kill up to 5 kills) layered beneath the kill chirp.
  3. Ensure `OnDisable()` / scene unload stops all active `PrimeTween` handles (`_scaleTween.Stop()`, `_alphaTween.Stop()`) and resets `CombatFeedbackAudioDomain` state cleanly.
- **Definition of Done:** Grenade clearing 8 zombies produces 1 unified heavy kill-chirp + multi-kill accent with zero ear-piercing audio spikes.

### `WP-06` — Automated Unit & PlayMode Verification Suite + Documentation Sync
- **Schedule Window:** Day 2 Afternoon (`D066`)
- **Primary Target Surface:** `S032A_Hitmarker_KillChirp_DomainTests.cs`, `S032A_Hitmarker_KillChirp_PlayModeTests.cs`
- **Concrete Implementation Steps:**
  1. Write pure C# domain tests covering: body vs. headshot vs. kill layering, shotgun `32 ms` coalescing, rapid-hit pitch ramp cap (`+12%`), multi-kill accent threshold, and deterministic seed repeatability.
  2. Write PlayMode tests asserting `CoopPriorityAudioDirector` plays non-spatial (`spatialBlend == 0f`) voices on `CombatFeedback` tier, engages ducking on kill, and produces `0 B/frame` steady-state GC over 120 frames of continuous hitmarker triggers.
  3. Run Bucket A CLI audits locally; provide exact Unity Test Runner filter commands to the owner for Bucket B verification.
- **Definition of Done:** All Bucket A checks pass `100%`; owner runs Bucket B and confirms zero console errors/warnings.

## 5. Performance, Memory, Network & Rendering Budgets

| Budget Dimension | Hard Production Ceiling | Enforcement Rule for `S032A` |
|---|---|---|
| **Steady-State GC Allocations** | **`0 B / frame`** | Use `PrimeTween` target-passing overloads (zero closure allocations); zero `string.Format`; zero `new AudioClip[]` at runtime. |
| **Audio Voice Budget** | **`<= 68` total voices** | Reuse `4` pre-warmed non-spatial slots inside `CoopPriorityAudioDirector`; zero dynamic `AddComponent<AudioSource>()`. |
| **Audio Latency** | **`<= 16 ms` trigger-to-ear** | All `CombatFeedback` clips set to `Decompress On Load` + `PCM`; zero streaming disk reads. |
| **Network Bandwidth** | **`+0 B/s` delta** | Hit/kill audio and hitmarker visuals derive from existing hit/kill confirmation events; zero new RPCs or snapshot bytes. |
| **Colorblind Accessibility** | **100% Shape + Luminance Parity** | Double-X kill shape + distinct tick geometry readable even in monochrome. |

## 6. Edge Cases, Failure Modes & Anti-Exploit Safeguards

| # | Edge Case / Failure Mode | Deterministic Mitigation Required in `S032A` |
|---:|---|---|
| 1 | **Shotgun / Explosive Multi-Pellet Clipping** | `CombatFeedbackAudioDomain` coalesces non-kill hits within `32 ms` and kill chirps within `55 ms`; mixer safety ceiling at `-1.0 dB`. |
| 2 | **Missing or Unassigned Sonniss Clip in Catalog** | Fall back cleanly to existing `HitKillClips` / `HitCriticalClips` without throwing `NullReferenceException`; log single editor warning. |
| 3 | **Scene Unload / Domain Reload Mid-Tween** | Stop all `PrimeTween.Tween` handles in `CoopHitmarkerPresenter.OnDisable()` and `OnDestroy()`. |
| 4 | **Rapid Hit-Then-Kill Same Frame** | Kill layer ALWAYS takes precedence over non-kill body throttle so the final lethal bullet never gets swallowed by the `32 ms` cooldown. |
| 5 | **AudioListener Paused or Volume Muted** | Respect `AudioPreferences` master/SFX sliders; never bypass user mute settings. |

## 7. Multi-Bucket Verification Plan

### 7.1 Mandatory CLI Pre-Close & Post-Close Commands (Bucket A)
```bash
# 1. Architecture boundary, ThirdParty immutability & orphan .meta audit
python3 Tools/cz-s001-verify.py static-audit

# 2. New Input System (activeInputHandler: 1) & URP 17.5.0 lock audit
python3 Tools/cz-s002-verify.py static-audit

# 3. Pure C# Domain headless test suite (.NET 9)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```

### 7.2 Concrete Sprint Verification Matrix
| Test ID | Bucket | Test Scenario | Pass Assertion |
|---|---|---|---|
| `S032A-T01` | **Bucket A** | `cz-s001`, `cz-s002`, `.NET 9` `CombatFeedbackAudioDomain` tests | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `0` failed tests |
| `S032A-T02` | **Bucket B** | Unity EditMode `S032A_Hitmarker_KillChirp_DomainTests` + `S010` + `S011` regression | `0` compile errors/warnings, `100%` pass |
| `S032A-T03` | **Bucket B** | Unity PlayMode `S032A_Hitmarker_KillChirp_PlayModeTests` | Non-spatial `spatialBlend == 0f`, kill ducking active, `0 B` GC |
| `S032A-T04` | **Manual Feel QA** | Live Play in `CZ_Arena_AshCreek` Wave 5+ (1P Solo) | Eyes-closed kill confirmation audible over horde; crisp headshot pop |

## 8. Risk Register, Mitigation & Rollback Protocol

| Risk Description | Likelihood / Impact | Proactive Mitigation | Clean Rollback Strategy |
|---|---|---|---|
| `PrimeTween` accidentally referenced in `Domain.asmdef` | Low / High | Enforce `cz-s001-verify.py` after every WP; keep `PrimeTween.Runtime` strictly in `Runtime.asmdef`. | Revert `.asmdef` change and re-run Bucket A. |
| Overly loud Kill Chirp causing ear fatigue over 30-min sessions | Medium / Medium | Expose `KillChirpGain` (`0.5..1.5`) in `CoopAudioCatalogAsset`; cap mixer peak at `-1.0 dB` and keep clip length `<= 220 ms`. | Tune gain trim in ScriptableObject without code change. |
| `PlayScheduled` jitter on variable frame rates | Low / Low | Clamp scheduled offset to `<= 0.012s` or fire layered `AudioSource` directly on same frame if `dt > 0.05s`. | Switch to dual immediate `Play()` on separate voices. |

## 9. Sprint Exit Criteria & Owner Handoff Checklist
- [ ] `WP-01` through `WP-06` committed cleanly on `feat/s032a-hitmarker-kill-chirp`.
- [ ] Sonniss GDC clips curated in `Assets/LastSignal/Audio/CombatFeedback/` with `Decompress On Load` + `Force To Mono`.
- [ ] `PrimeTween.Runtime` linked only in `LastSignal.CoopZombies.Runtime.asmdef`.
- [ ] Bucket A audits + `.NET 9` tests report `100% PASS`.
- [ ] Owner confirms Bucket B EditMode/PlayMode tests (`S010`, `S011`, `S032A`) pass with `0` console errors.

## 10. Unity Editor, Inspector & Audio Configuration Blueprint (`S032A`)

### 10.1 Runtime Sequence & Authority Flow
```mermaid
sequenceDiagram
    autonumber
    participant Shot as CoopPlayerController (Local Fire)
    participant Bridge as CoopCombatAudioBridge
    participant Domain as CombatFeedbackAudioDomain (Pure C#)
    participant Audio as CoopPriorityAudioDirector
    participant Hud as CoopHitmarkerPresenter (PrimeTween)

    Shot->>Bridge: OnLocalHitConfirmed(isHead, isArmor, isKill)
    Bridge->>Domain: EvaluateHit(simTime, isHead, isArmor, isKill, seed)
    Domain-->>Bridge: HitAudioDispatchPlan (Layers, Pitch, DuckDb)
    Bridge->>Audio: PlayCombatFeedbackPlan(plan) [spatialBlend = 0]
    Audio->>Audio: Duck Weapons (-3.5dB) & Ambience (-7dB) for 75ms
    Shot->>Hud: ShowHitmarker(tier, isKill) -> PrimeTween Punch
```

### 10.2 Recommended Sonniss GDC Clip Import & Mixer Settings
| Setting Target | Exact Value | Rationale |
|---|---|---|
| **AudioClip Load Type** | `Decompress On Load` | Zero decode latency on hit frame |
| **AudioClip Compression** | `PCM` (`< 0.25s`), `ADPCM` (`0.25–0.5s`) | Preserves crisp high-frequency transient snap |
| **Force To Mono** | `Enabled` | Halves RAM; non-spatial 2D feedback centers cleanly |
| **CombatFeedback Voice Priority** | `Unity Priority = 16` | Never stolen by gunfire (`64`) or zombie groans (`128`) |
| **Kill Ducking Envelope** | `Attack 10ms / Hold 75ms / Release 140ms` | Creates Black Ops "pocket" without noticeable pumping |

## 11. Ready-to-Drop Automated Test Blueprint (`S032A_Hitmarker_KillChirp_DomainTests.cs`)

```csharp
using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032A_Hitmarker_KillChirp_DomainTests
    {
        private CombatFeedbackAudioDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new CombatFeedbackAudioDomain();
        }

        [Test]
        public void HeadshotKill_DispatchesDualLayerCrackAndChirpWithDucking()
        {
            var plan = _domain.EvaluateHit(
                simTime: 10.0f,
                isHeadshot: true,
                isArmor: false,
                isKill: true,
                deterministicSeed: 42u);

            Assert.AreEqual(HitConfirmLayer.HeadshotCrack, plan.PrimaryLayer);
            Assert.AreEqual(HitConfirmLayer.KillChirpHeadshot, plan.SecondaryLayer);
            Assert.Less(plan.DuckWeaponsDb, 0f, "Kill chirp must duck weapon bus briefly.");
            Assert.Less(plan.DuckAmbienceDb, -4f, "Kill chirp must carve headroom out of ambience.");
        }

        [Test]
        public void ShotgunPelletBurst_CoalescesNonKillTicksWithin32ms()
        {
            var first = _domain.EvaluateHit(1.000f, false, false, false, 1u);
            var second = _domain.EvaluateHit(1.010f, false, false, false, 2u);

            Assert.AreEqual(HitConfirmLayer.BodyTick, first.PrimaryLayer);
            Assert.AreEqual(HitConfirmLayer.None, second.PrimaryLayer,
                "Redundant pellet hits within 32ms must coalesce to prevent clipping.");
        }

        [Test]
        public void KillShot_NeverSwallowedByNonKillThrottle()
        {
            _domain.EvaluateHit(1.000f, false, false, false, 1u);
            var lethal = _domain.EvaluateHit(1.005f, false, false, true, 2u);

            Assert.AreEqual(HitConfirmLayer.KillChirpStandard, lethal.SecondaryLayer,
                "Lethal hit must always fire Kill Chirp even within 32ms of a prior pellet.");
        }

        [Test]
        public void RapidHits_EscalatePitchAndClampAtMaxBonus()
        {
            float firstPitch = _domain.EvaluateHit(1.00f, false, false, false, 7u).PrimaryPitch;
            float laterPitch = firstPitch;
            for (int i = 1; i <= 12; i++)
            {
                laterPitch = _domain.EvaluateHit(1.00f + i * 0.08f, false, false, false, 7u).PrimaryPitch;
            }

            Assert.Greater(laterPitch, firstPitch);
            Assert.LessOrEqual(laterPitch - firstPitch, CombatFeedbackAudioDomain.MaxStreakPitchBonus + 0.065f);
        }
    }
}
```

## 12. Step-by-Step Owner Verification Runbook (`S032A` Sign-Off)

1. **Bucket A (Offline CLI — `< 10s`):**
   - Run `python3 Tools/cz-s001-verify.py static-audit` -> confirm `PASS_STATIC_AUDIT`.
   - Run `python3 Tools/cz-s002-verify.py static-audit` -> confirm `PASS_S002_STATIC_AUDIT`.
   - Run `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` -> confirm `0 Failed`.
2. **Bucket B (Unity Editor Test Runner — User Runs Locally):**
   - Open Unity `6000.5.0f1`, wait for domain reload, confirm `0` red errors and `0` warnings in `LastSignal.*`.
   - EditMode filter: `S032A_Hitmarker_KillChirp_DomainTests;S010_Four_Tier_Hitmarkers_and_Feedback_VerificationTests;S011_ProductionAudio_and_Priority_Voice_Bus_VerificationTests`.
   - PlayMode filter: `S032A_Hitmarker_KillChirp_PlayModeTests;CoopHitmarkerPlayModeTests;CoopAudioPriorityPlayModeTests`.
3. **Live Play Feel Check (`CZ_Arena_AshCreek`):**
   - Test Pistol, Assault Rifle, and Shotgun against body, armored vest, and headshots.
   - Confirm: shotgun kills never clip, headshot kills produce unmistakable crack + chirp, Double-X kill hitmarker snaps cleanly with PrimeTween.
