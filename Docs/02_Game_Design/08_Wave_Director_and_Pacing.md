---
doc_id: LS-DOC-12
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: IMPLEMENTED_DOMAIN_V4
implementation_status: IMPLEMENTED_DOMAIN_S001 / EVENTS_S016_S033 / DISCONNECT_S029
traceability: [REQ-AI-003, REQ-NET-002, REQ-VIS-004, REQ-PERF-003]
target_sprints: [S001, S016, S029, S032, S033]
---

# Wave Director Mathematics, Scaling Curves, Special Waves & Disconnect Adaptation

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the deterministic Pure C# `WaveDirectorDomain` formulas for zombie counts $N(w, p)$, active caps $C_{\text{active}}(p) \le 40$, piecewise HP curves $H(w)$, Last-Three Sprint acceleration, Blackout & Boss wave composition, and mid-wave client disconnect queue scaling (`REQ-NET-002`).

---

## 1. Deterministic Scaling Formulas (`WaveDirectorDomain.cs` — `BL-CZ-WAVE`)

Every match across Solo (`1P`) and Co-op (`2–4P`) uses exact closed-form formulas in Pure C# (`noEngineReferences: true`):

### 1.1 Total Zombies Per Wave $N(w, p)$
$$N(w, p) = \operatorname{round}\Big(\big(6 + 4w + 0.35 \cdot w^{1.45}\big) \cdot \big(1 + 0.45(p - 1)\big)\Big)$$
Where $w \ge 1$ is the current wave index and $p \in \{1, 2, 3, 4\}$ is the active connected player count at wave start.

### 1.2 Simultaneous Active Zombie Cap $C_{\text{active}}(p)$
$$C_{\text{active}}(p) = \min\big(24 + 4(p - 1), \; 40\big)$$
- `1P`: `24` active · `2P`: `28` active · `3P`: `32` active · `4P`: `36` active · Hard Engine Cap `MaxActiveCap = 40` (reserves `4` slots for Exfil Siege / Boss adds without breaching the `531B` snapshot or `2.5 ms` Host AI CPU budgets).

### 1.3 Piecewise Zombie Base Health Curve $H(w)$
- **Early Linear Ramp (Waves `1–9`):**
  $$H(w) = 100 + 45(w - 1)$$
- **Mid Exponential Ramp (Waves `10–30`):**
  $$H(w) = \operatorname{round}\big(H(w - 1) \times 1.11\big), \quad H(10) = 511$$
- **Late Endless Ramp (Waves `31+`):**
  $$H(w) = \min\Big(\operatorname{round}\big(H(w - 1) \times 1.05\big), \; 5500\Big)$$
  *(Hard HP ceiling of `5500` ensures Overclock Tier III + HollowPoint + Traps remain tactically rewarding past Wave 40 rather than devolving into infinite bullet sponges.)*

---

## 2. Archetype Composition & Special Wave Schedule

| Wave Milestone | Archetype Mix | Special Director Event |
|---|---|---|
| **Waves `1–2`** | `100% Shambler` | Clean onboarding; slow `1.8 m/s` pace. |
| **Waves `3–4`** | `75% Shambler`, `25% Runner` | Vaulting *Runners* break static holding positions. |
| **Wave `5` (and every `5n`)** | **`65% Stalker`, `35% Howler`** | **Blackout Storm Wave:** Floodlights flicker/dim, fog intensifies; clearing grants squad **Max Ammo + `+100 Salvage`**. |
| **Waves `6–9`** | `45% Shambler`, `25% Runner`, `15% Howler`, `15% ArmoredRiot` (`W7+`) | Full tactical target-priority triad. |
| **Wave `10`** | Mixed + **`1× SignalHusk` Boss** | Blackout + First Boss encounter (`100%` `+75 Salvage`). |
| **Wave `15`** | Mixed + **`1× SignalHusk` Boss** | Blackout + **`CanStartExfil = true`** (if Relay Steps 1–2 complete). |
| **Wave `20+`** | Mixed + **`2× SignalHusk` Boss** (every `5n`) | Peak endless pressure; spawns accelerate (`0.45 s` min interval). |

---

## 3. Pacing Modulators & Disconnect Resilience (`REQ-NET-002`)

1. **Spawn Cadence Curve:** Interval between individual spawns tightens from `1.80 s` (Wave 1) down to `0.45 s` (Wave 20+), modulated by active zone count.
2. **Last-Three Acceleration:** When `RemainingTotal <= 3` and `SpawnQueue.Count == 0`, surviving standing `Shamblers` accelerate to `3.6 m/s` so wave endings never drag across a `140 m` arena. **Crucial Exception:** Deliberately severed **Crawlers (`0.85 m/s`)** are **EXEMPT** from Last-Three Sprint so players retain full wave-tail pacing control!
3. **Mid-Wave Client Disconnect Scaling (`REQ-NET-002`):** When a player drops (`p_old → p_new`), `WaveDirectorDomain.OnPlayerDisconnected(p_new)` computes the ratio $r = \frac{1 + 0.45(p_{\text{new}} - 1)}{1 + 0.45(p_{\text{old}} - 1)}$ and trims **pending unspawned** zombies in `SpawnQueue` proportionally (never despawning zombies currently in combat right in front of players). If `SpawnQueue` empties and `AliveCount == 0`, wave completes immediately with zero softlock.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum MatchPhase : byte
    {
        Lobby, Intermission, Spawning, Active,
        BlackoutWave, ExfilSiege, EndlessMode,
        VictoryExfil, SquadWipe
    }

    public sealed class WaveDirectorDomain
    {
        public const int MaxActiveCap = 40;
        public int CurrentWave { get; private set; }
        public MatchPhase Phase { get; private set; }
        public int ActiveCount { get; private set; }
        public int PendingQueueCount { get; private set; }
        public bool CanStartExfil => CurrentWave >= 15;

        public static int ComputeWaveTotalZombies(int wave, int playerCount);
        public static int ComputeActiveCap(int playerCount);
        public static int ComputeBaseZombieHealth(int wave);
        public void BeginNextWave(int activePlayerCount);
        public void RequeueStrandedZombie(ushort entityId, int remainingHp, ZombieArchetype archetype);
        public void OnPlayerDisconnected(int remainingPlayerCount);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `WaveDirectorDomain.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopWaveSpawnDirector.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Noise/GameplayNoiseSystem.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `WaveDirectorDomainTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Wave State Replication
- `CurrentWave`, `MatchPhase`, `RemainingTotal` (`ActiveCount + PendingQueueCount`), and `IntermissionSecondsRemaining` replicate via Host-owned `NetworkVariable`s.
- All wave transitions fire a single reliable `WaveTransitionRpc(wave, isBlackout, isExfil)` triggering synchronized HUD banners, lighting state transitions (`CoopLightingController`), and audio stings across all 4 clients.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-WAV-01` | `IntermissionDuration` | `12.0 s` (`5.0 s` W1) | Allows perk/ammo/door spending |
| `BL-CZ-WAV-02` | `SpawnIntervalRange` | `1.80 s → 0.45 s` | Scales linearly W1→W20 |
| `BL-CZ-WAV-03` | `MaxActiveCap` | `40` | Hard CPU/netcode ceiling |
| `BL-CZ-WAV-04` | `HpCeilingWave31Plus` | `5500 HP` | Prevents infinite bullet-sponge scaling |
| `BL-CZ-WAV-05` | `LastThreeSprintThreshold` | `<= 3 remaining` | Exempts deliberate Crawlers |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player disconnects during `Intermission`** | Next wave calculates $N(w, p_{\text{new}})$ cleanly with updated player count. |
| **3 of 4 clients disconnect simultaneously on Wave 12** | `OnPlayerDisconnected` trims `SpawnQueue` to Solo scale; match continues smoothly to wave end without softlock. |
| **Stranded zombie re-queued when `SpawnQueue` is empty** | Re-enters `Active` spawn slot immediately with preserved HP; does not prematurely trigger `Intermission`. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Top-Left:** Minimalist wave numeral (`WAVE 05` in crimson/cyan for Blackout), compact skull counter showing `RemainingTotal`, and subtle `EXFIL AVAILABLE` badge at Wave `15+`.
- **Audio:** Iconic cold-synth round-start horn; deep power-down thrum entering Blackout Wave; dramatic choir/radio sting on `SignalHusk` spawn.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `WAV-T01` | Bucket A | `WaveDirectorDomainTests`: Verify $N(w,p)$, $H(w)$, $C_{\text{active}}(p)$ W1–W40 | Exact match to `14_Balance_Catalog_BL_CZ.md`; cap never `> 40` |
| `WAV-T02` | Bucket A | `WaveDirectorDomainTests`: Drop 4P→1P mid-Wave 10 | Pending queue shrinks proportionally; `RemainingTotal` never negative |
| `WAV-T03` | Bucket B | PlayMode: Leave 1 Crawler + 2 Shamblers at end of Wave 4 | 2 Shamblers sprint (`3.6 m/s`); Crawler stays `0.85 m/s` |
| `WAV-T04` | Bucket C | MPPM 4P: Clear Wave 5 Blackout | All 4 clients receive Max Ammo + `+100 Salvage` + lights restore |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`08_Wave_Director_and_Pacing`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/08_Wave_Director_and_Pacing.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `08_Wave_Director_and_Pacing` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `08_Wave_Director_and_Pacing` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

```csharp
// Standard zero-allocation profiling & telemetry instrumentation pattern
using Unity.Profiling;

namespace LastSignal.CoopZombies.Runtime.Diagnostics
{
    public static class CoopProfilerMarkers
    {
        public static readonly ProfilerMarker HostTick         = new("LastSignal.Host.Tick30Hz");
        public static readonly ProfilerMarker SnapshotEncode   = new("LastSignal.Net.SnapshotEncode531B");
        public static readonly ProfilerMarker LagCompRewind    = new("LastSignal.Net.LagCompRewind200ms");
        public static readonly ProfilerMarker ZombieAiBucket   = new("LastSignal.AI.TimeSlicedBucket");
        public static readonly ProfilerMarker BallisticsQuery  = new("LastSignal.Combat.DualRaycastNonAlloc");
        public static readonly ProfilerMarker HudDirtyRefresh  = new("LastSignal.UI.HudDirtyRefresh");
    }
}
```

### A.3 Cross-Platform & Multiplayer Edge-Case Resilience Checklist

| Edge Case Category | Scenario Trigger | Required Production Behavior | Verification Bucket |
|---|---|---|---|
| **Locale & Culture** | Turkish OS (`tr-TR`) client joins English (`en-US`) Host | `BalanceCatalog.ComputeChecksum()` and JSON serialization use `CultureInfo.InvariantCulture` — zero comma/dot mismatch. | Bucket A & C |
| **Late-Join (`D-003`)** | 4th player joins via Steam Invite on Wave `2` | `NetworkVariable`s immediately replicate open Zone Doors, `PowerOnline`, Barricade plank counts, and active Relay progress. | Bucket C (`S027`/`S029`) |
| **Host Disconnect (`REQ-NET-003`)** | Host process terminates mid-Wave `14` | Clients display clear Host-Disconnect modal and atomically flush earned XP & Weapon Mastery via `MetaProfileStore.FlushHostDropProgress`. | Bucket C (`S029`) |
| **Client Disconnect (`REQ-NET-002`)** | 2 clients drop mid-Wave `11` | `WaveDirectorDomain.OnPlayerDisconnected` scales pending spawn queue proportionally; held Supply Box / Revive locks release cleanly. | Bucket A & C |
| **Input Focus Loss** | Alt-Tab or Steam Overlay opens while holding Fire/Sprint | `PlayerInputReader` clears all active hold states on `OnApplicationFocus(false)`; zero stuck weapons or runaway movement. | Bucket B & D |
| **Accessibility Parity (`REQ-UI-001`)** | `Reduced Gore = ON` + `Deuteranopia` palette + `Low` quality | Flesh/blood decals hidden, `0.85 m/s` Crawlers 100% preserved, 4-tier hitmarkers & `15–30 m` silhouettes remain crisp. | Bucket B & D (`S051`) |
| **Save Corruption (`REQ-SAV-001`)** | Power loss truncates `profile.json` mid-write | `MetaProfileStore` detects SHA-256 mismatch on boot, restores `profile.json.bak` transparently, and logs recovery event. | Bucket A (`MetaProfileStoreTests`) |

### A.4 Operational Sign-Off & Cross-Document Links
- **Master Architecture Constitution:** [01_Decisions_and_Scope.md](../01_Governance_and_Vision/01_Decisions_and_Scope.md) (`ADR-001..012`, `D-001..D-008`)
- **Requirements Traceability:** [03_Requirements_Traceability.md](../01_Governance_and_Vision/03_Requirements_Traceability.md) (`REQ-*` → Code → `S001–S072` → `G0–G6`)
- **Single Source of Balance Truth:** [14_Balance_Catalog_BL_CZ.md](../02_Game_Design/14_Balance_Catalog_BL_CZ.md) (`BL-CZ-*` ↔ `BalanceCatalog.cs`)
- **72-Sprint Execution Plan:** [00_MASTER_PLAN.md](../05_Production_Plan/00_MASTER_PLAN.md) & [01_SPRINT_INDEX.md](../05_Production_Plan/01_SPRINT_INDEX.md)
- **Empirical Evidence Archive:** `06_Implementation_Records/` (`S001`, `S002`, `URP_Baseline` JSON audits)
---

### A.5 Detailed Production Execution Protocol & Gate Alignment (`G0` – `G6`)

To guarantee that `08_Wave_Director_and_Pacing` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `08_Wave_Director_and_Pacing`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `08_Wave_Director_and_Pacing`:

```bash
# Step 1: Verify Pure C# Domain isolation, zero ThirdParty scripts, zero orphan .meta
python3 Tools/cz-s001-verify.py static-audit

# Step 2: Verify New Input System ONLY (activeInputHandler: 1) and URP 17.5.0 pipeline lock
python3 Tools/cz-s002-verify.py static-audit

# Step 3: Execute headless .NET 9 Pure C# Domain verification suite (fast CI feedback)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo

# Step 4: Verify no unformatted placeholders or broken relative links in Docs/
# (Executed automatically by Docs Package QA verifier before archiving)
```

### A.7 Authoritative Change History & Document Control

| Version | Date | Author / Role | Summary of Production Upgrade |
|---|---|---|---|
| `v3.0.0` | `2026-12-02` | Core Team | Initial v3.0 Low-Poly POLYGON Co-op Zombies baseline (`12` coarse sprints, `20–70` line summary docs). |
| `v4.0.0` | `2026-12-02` | Production Architecture Upgrade | Expanded to exhaustive `300+` line engineering specifications, Unity 6 URP `17.5.0` Forward+/GPU Resident Drawer/NGO `2.x` blueprints, and **72 Production-Level Micro-Sprints (`S001–S072`)**. |
