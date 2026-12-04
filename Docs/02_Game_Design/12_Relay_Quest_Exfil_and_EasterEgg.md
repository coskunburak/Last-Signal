---
doc_id: LS-DOC-16
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: CONFIRMED_DESIGN_V4
implementation_status: GUIDED_RELAY_EXFIL_S031_S032 / SECRET_EE_S058
traceability: [REQ-VIS-002, REQ-SAV-001, ADR-006]
target_sprints: [S031, S032, S058]
---

# Two-Tier Quest Architecture: Guided Relay Quest, Wave 15+ Exfil Siege & Secret Easter Egg

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies Layer A (the 100% solo-completable 3-Step Guided Relay Quest leading to Wave 15+ `90s` Exfil Siege or Endless Mode in `S031–S032`) and Layer B (the unguided Secret Hardcore Easter Egg in `S058` unlocking `ExpandedMaxPerkSlots = 6` and permanent `MetaProfileStore` badges).

---

## 1. Layer A — Guided Tactical Main Quest (`S031–S032` · `REQ-VIS-002`)

Every arena features a clean, HUD-guided 3-step objective chain completable in **1P Solo** or **2–4P Co-op** without ever requiring simultaneous multi-player switches:

```mermaid
flowchart LR
    S1["Step 1: Restore Facility Power<br/>(Open Zone Doors -> Activate Generator 1500 SP)"] --> S2["Step 2: Align 3 Signal Relay Nodes<br/>(Defend each node 20s -> +500 SP & +25 Salvage/node)"]
    S2 --> S3{"Step 3: Reach Wave 15+<br/>Interact with Exfil Radio"}
    S3 -->|"Vote Exfil"| Exfil["90s Exfil Siege<br/>(Clear Zone + SignalHusk -> VictoryExfil)"]
    S3 -->|"Continue"| Endless["Endless Mode<br/>(Wave 16+ High-Round Records & Secret EE)"]
```

### 1.1 Relay Node Defense Rules (`Step 2`)
- **Activation:** Any player interacts (`E`) with one of the 3 powered Relay Nodes located in distinct outer zones.
- **Defense Ring (`8.0 m` radius):** Progress fills from `0% → 100%` over **`20.0 s`** while at least 1 living player stands inside the ring (`+15%` fill rate per additional teammate inside).
- **Solo Fairness (`REQ-VIS-002`):** Stepping outside the ring briefly to kite a `Runner` or dodge a `SignalHusk` **pauses** progress rather than resetting it (`0%` decay for `8.0 s`, gentle `-3%/s` decay thereafter).
- **Reward:** Each locked node broadcasts a cyan sky-beam, plays a radio confirmation, and awards **`+500 SP` + `+25 Salvage`** to the entire squad.

### 1.2 Wave `15+` Exfil Siege (`Step 3` — `S032`)
- **Trigger:** Once all 3 Relay Nodes are aligned AND `CurrentWave >= 15`, `CoopExfilRadioInteractable` activates with a pulsing `#2EC770` beacon.
- **Squad Vote (`2–4P`):** Initiating Exfil opens a non-blocking `15 s` vote banner (`F1/Y` Accept, `F2/N` Decline). Majority wins (`1P` starts immediately).
- **`90 s` Extraction Siege:**
  - Countdown starts at `90.0 s`; Exfil pad perimeter illuminates green.
  - Accelerated mixed horde spawns + `1× SignalHusk` Boss (at `60 s` remaining).
  - Victory triggers when `Timer == 0` AND all remaining zombies inside the Exfil pad (`15 m`) are eliminated (with a `15 s` overtime grace to finish stragglers).
  - **Victory Bonus:** `+50%` Account XP multiplier + `Fastest Exfil` Map Record commit to `MetaProfileStore`.

---

## 2. Layer B — Secret Hardcore Easter Egg (`S058`)

Designed for veteran *CoD Zombies* puzzle hunters with **zero HUD waypoint guidance**:
1. **Clue Discovery:** After Power On, 3 hidden shortwave radios emit distinct Morse/frequency tones matching color-coded junction boxes across the arena.
2. **Ammo Mod Resonance Puzzle:** Players must shoot the 3 junction boxes in ascending frequency order using matching **Signal Ammo Mods** (`CryoSlow`, `ArcChain`, `Incendiary`) — 100% doable solo by swapping mods at the Overclock Bench (`REQ-VIS-002`).
3. **Signal Husk Overload Encounter:** Solving the sequence triggers an optional lockdown wave against an empowered **Overloaded Signal Husk** with 3 shield phases.
4. **Permanent & Match Rewards:**
   - **In-Match:** Unlocks **`ExpandedMaxPerkSlots = 6`** immediately for all squad members + drops a free **Wonder Weapon** (`Arc-Relay Disruptor` or `Acoustic Pulse Cannon`).
   - **Meta (`MetaProfileStore`):** Permanently unlocks the arena's **Master Signal Badge** and exclusive cosmetic weapon camo.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum RelayQuestStage : byte
    {
        AwaitPower = 0,
        AlignNodes = 1,      // 0..3 nodes aligned
        AwaitWave15 = 2,
        ExfilUnlocked = 3,
        ExfilInProgress = 4,
        ExfilCompleted = 5
    }

    public sealed class CoopRelayQuestDomain
    {
        public RelayQuestStage Stage { get; private set; }
        public byte AlignedNodesBitmask { get; private set; } // Bits 0..2
        public float ExfilRemainingSeconds { get; private set; }
        public bool SecretEasterEggCompleted { get; private set; }

        public void OnPowerActivated();
        public bool TryCompleteRelayNode(int nodeIndex);
        public bool CanTriggerExfil(int currentWave);
        public void TickExfilTimer(float deltaSeconds, int remainingExfilZombies);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopRelayQuestDomain.cs / WaveDirectorDomain.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopRelayQuestController.cs / CoopExfilSiegeController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Audio/ProductionAudio.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopRelayAndExfilSoloPlayModeTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Quest & Vote Replication
- `RelayQuestStage`, `AlignedNodesBitmask`, active node `DefenseProgress01`, and `ExfilRemainingSeconds` replicate via Host `NetworkVariable`s so late-joiners and reconnecting HUDs always match Host truth.
- Exfil vote tallies run strictly on Host (`SubmitExfilVoteServerRpc(bool accept)`).

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-QST-01` | `RelayNodeCount / DefenseTime` | `3 nodes / 20.0 s` | `8.0 m` ring; `+15%`/extra player |
| `BL-CZ-QST-02` | `RelayNodeReward` | `+500 SP / +25 Salvage` | Squad-wide per node |
| `BL-CZ-QST-03` | `ExfilMinWave / SiegeDuration` | `Wave 15 / 90.0 s` | Plus `15 s` straggler clear grace |
| `BL-CZ-QST-04` | `ExfilXpMultiplier` | `1.50x` | Rewarded in `MetaProfileStore` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player fails `90 s` Exfil timer (`15 s` overtime expires with zombies alive)** | Exfil chopper/signal aborts cleanly; squad is NOT wiped — match shifts to `EndlessMode` and Exfil Radio re-arms at Wave `20`. |
| **Only 1 player alive during Exfil Siege** | Victory still triggers if the lone survivor clears the pad; dead spectators share Victory XP. |
| **Exfil Vote tied (`1` Yes, `1` No in 2P, or `2` vs `2` in 4P)** | Tie defaults to **Continue Endless** (`60 s` cooldown before re-voting) so players aren't forced out of a high-round run. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Top-Left:** Concise 1-line objective tracker (`[OBJECTIVE] Align Signal Relays (1/3)`), hidden automatically during Secret EE steps.
- **VFX:** Each aligned Relay fires a crisp `#38BDF8` beam toward the central dish; Exfil Pad deploys pulsing `#2EC770` perimeter flares.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `QST-T01` | Bucket A | `CoopRelayQuestDomainTests`: Trigger Exfil at Wave `14` vs `15` | Blocked at W14; allowed at W15 after 3 nodes aligned |
| `QST-T02` | Bucket B | PlayMode (1P Solo): Complete Power → 3 Nodes → Wave 15 Exfil | `VictoryExfil` reached solo (`REQ-VIS-002`); `1.5x` XP saved |
| `QST-T03` | Bucket C | MPPM 4P: Vote `3 Yes / 1 No` on Exfil Radio | `90s` Exfil Siege starts synced across all 4 clients |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`12_Relay_Quest_Exfil_and_EasterEgg`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/12_Relay_Quest_Exfil_and_EasterEgg.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `12_Relay_Quest_Exfil_and_EasterEgg` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `12_Relay_Quest_Exfil_and_EasterEgg` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `12_Relay_Quest_Exfil_and_EasterEgg` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `12_Relay_Quest_Exfil_and_EasterEgg`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `12_Relay_Quest_Exfil_and_EasterEgg`:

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
