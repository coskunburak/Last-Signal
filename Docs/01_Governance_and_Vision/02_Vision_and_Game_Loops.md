---
doc_id: LS-DOC-02
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: CONFIRMED
implementation_status: CORE_LOOP_PROTOTYPED_IN_S002 / HYBRID_BRIDGE_IN_S005_S018
traceability: [REQ-VIS-001, REQ-VIS-002, REQ-VIS-003, REQ-VIS-004, ADR-001, ADR-005, ADR-006]
---

# Product Vision, Competitive Positioning & Core Gameplay Loops

> **Elevator Pitch:** **Project: Last Signal** fuses the iconic round-based arena pacing of *Call of Duty: Black Ops Zombies* (zone doors, Wall Buys, `950 SP` Mystery Supply Box, Facility Power Grid, 6 Field Perks, Tier I–III Overclock) with **5-stage interruptible mechanical reloads**, **physical `OpenFracture` limb dismemberment and deliberate Crawler tactics**, **window barricade fortification**, and a **3-Step Guided Relay Quest culminating in Wave 15+ Exfil Siege or Endless Mode** — crafted in a stark **Cold Tactical Night Low-Poly POLYGON** aesthetic for **1–4 Player Co-op** and full **1P Solo**.

---

## 1. Strategic Market Positioning & Target Audience

### 1.1 Target Player Personas
1. **The Classic Round-Based Co-op Veteran (Primary — 50%):** Players with hundreds of hours in *Black Ops 1–3 Zombies*, *Sker Ritual*, and *Killing Floor 2*. They crave tight kiting ("training") physics, crisp head-pop audio feedback, clear economic trade-offs (door vs. perk vs. box), and high-skill clutch revives without AAA bloat or 150 GB installs.
2. **The Tactical Indie Squad (Secondary — 35%):** 2–4 friend groups on Steam looking for a `\$14.99–\$19.99` drop-in co-op session (`25–45 minutes`) that runs smoothly at `60+ FPS` on mid-range hardware (`RTX 3060` / laptops), requires zero external server setup, and offers a clear win condition (**Wave 15+ Exfil**) alongside high-wave bragging rights.
3. **The Solo High-Round Optimizer (Tertiary — 15%):** Solo players who demand `Esc` Pause support (`REQ-VIS-001`), fair Self-Revive mechanics, and 100% solo-completable Relay Quests and Secret Easter Eggs (`REQ-VIS-002`).

### 1.2 Competitive Differentiation Matrix

| Dimension | *CoD: Black Ops Zombies* | *Sker Ritual* | *Killing Floor 2* | **Project: Last Signal (v4.0)** |
|---|---|---|---|---|
| **Core Loop** | Round-based arenas, doors, perks, PaP, cryptic EE | 4P indie round-based + guided quest + hidden EE | Wave arena + trader pod between waves | **Classic round-based arena + Guided Relay Quest + Wave 15+ Exfil/Endless + Secret EE** |
| **Gunfeel & Reload** | Arcade fast reload | Arcade reload | High-detail tactical reload & gore | **5-Stage interruptible mechanical reload + `0.45 m` swarm grace + 4-tier hitmarkers** |
| **Dismemberment & Tactics** | Grenade crawlers | Basic gore | Visual gore, minimal crawler pacing | **Intentional `OpenFracture` leg severing (`45%` limb HP) → `0.85 m/s` Crawler pacing control** |
| **Atmosphere & Clarity** | Varied sci-fi/horror | Victorian fog horror | Dark industrial realism | **Cold Tactical Night Low-Poly POLYGON (`#252B2F` + `#D99B26` amber → `#38BDF8` Power cyan)** |
| **Install & Performance** | `100+ GB` AAA install | Mid-weight Unreal | `80+ GB` Unreal 3 | **Lightweight Unity 6 URP `17.5.0` (`<= 150` DC, `p95 <= 16.67 ms` @ 1080p High)** |

---

## 2. Five Immutable Product Pillars

1. **Weighty Tactical Gunfeel & Intentional Dismemberment (`S005–S014`):**
   Every bullet carries distinct physical and economic feedback. Headshots trigger crisp amber hitmarkers, `OpenFracture` head-pops, and `+100 SP`. Shooting legs past `45%` total HP threshold severs the limb without killing the zombie, converting it into a **`0.85 m/s` Crawler** so squads can deliberately slow the end of a wave to repair barricades, buy perks, or align a Relay node.
2. **Darkness-to-Power Contrast & Fortification (`S017`, `S033`):**
   Every match begins in oppressive Cold Tactical Night darkness illuminated only by emergency amber lights (`#D99B26`), muzzle flashes, and 4 player flashlight cones. Boarding exterior windows (`0–6` planks) buys precious breathing room. Activating the **Main Power Generator (`1500 SP`)** transforms the arena — snapping on cold cyan floodlights (`#38BDF8`), energizing all 6 Field Perk machines, enabling the magenta Overclock Bench (`#C044E5`), and arming map traps.
3. **Breathing Wave Rhythm & Escalating Threats (`WaveDirectorDomain`):**
   Waves never blur into monotonous noise. Intermissions allow tactical spending; Wave 3 introduces vaulting *Runners*; Wave 5 triggers a **Blackout Storm Wave** (flickering lights, fog, flanking *Stalkers*, ending with a guaranteed **Max Ammo** + `+100 Salvage`); Wave 7 introduces bullet-resistant *ArmoredRiot* units; Waves 10/15/20 unleash the **Signal Husk Boss** with `3.0x` back-nodule weakpoints.
4. **Co-op Interdependence & `45s` Revive Drama (`S026–S028`):**
   Squads pool map expansion (`Zone Doors`, `Power`), share **5 Power-Up Drops**, communicate mic-free via the **6-Way Tactical Ping Wheel**, and face high-stakes rescue sprints during the **`45s` Downed bleedout timer** — rescuing within the first **`15s` preserves 100% of Perks**, while every `10s` afterward strips one Perk (`REQ-SUR-001`).
5. **Dual-Path Climax: Exfil Victory or Endless Glory (`S031–S032`):**
   Players are never forced to end a run solely by dying. Completing the 3-step Guided Relay Quest unlocks the **Exfil Radio** at **Wave `15+`**, letting the squad choose between a high-intensity **`90s` Exfil Siege** for a clean Victory bonus or pushing into **Endless Mode** for leaderboard records and the Secret Hardcore Easter Egg (`S058`).

---

## 3. Nested Gameplay Loops & Emotional Pacing Curve

### 3.1 Micro Loop (`2–15 Seconds` — Moment-to-Moment Combat)
```mermaid
flowchart LR
    Kite["Kite & Gather Horde<br/>(4.6 m/s walk / 7.2 m/s sprint)"] --> Target["Prioritize Threat<br/>(Howler Scream / Runner / Leg for Crawler)"]
    Target --> Fire["Fire / Aim Weakpoint<br/>(4-Tier Hitmarker + +10 SP/hit)"]
    Fire --> Reload["Manage 5-Stage Reload<br/>(Interruptible via Sprint/Melee)"]
    Reload --> Shove["Quick-Melee Crowbar (V)<br/>if Surrounded (+130 SP kill)"]
    Shove --> Kite
```

### 3.2 Meso Loop (`2–5 Minutes` — Wave Economy & Spatial Expansion)
1. **Wave Combat:** Accumulate **Signal Points (`SP`)** from hits (`+10`), kills (`+60–500`), headshots (`+100`), and melee (`+130`), plus **Salvage** drops (`+10–75`).
2. **Wave Tail Control:** Leave 1–2 **Crawlers** alive at wave end to safely repair exterior window barricades (`+15 SP/plank`, `150 SP/wave` cap) and coordinate next purchases.
3. **Strategic Spending Decision:**
   - *Early (`W1–W4`):* Open first Zone Door (`750 SP`), acquire reliable Wall Buy (`357 Revolver 750 SP` or `Compact-45 1250 SP`), save for Facility Power (`1500 SP`).
   - *Mid (`W5–W10`):* Power On → secure core Field Perks (`VanguardRig 2500 SP`, `QuickHands 2000 SP`) → roll Mystery Supply Box (`950 SP`) or upgrade primary at Overclock Tier I (`2500 SP + 50 Salvage`).
   - *Late (`W11–W20+`):* Push Overclock Tier II (`5000 SP + 120 Salvage`) & Tier III (`10000 SP + 250 Salvage`), socket Signal Ammo Mods (`1500 SP + 60 Salvage`), replenish Armor Plates (`50 Salvage`), align Relay Nodes.

### 3.3 Macro Loop (`25–45 Minutes` — Full Match & Meta-Progression)
1. **Lobby & Armory Prep:** Choose Solo or 2–4P Steam P2P Lobby, select arena, equip unlocked cosmetic optics/camos (`MetaProfileStore`, zero P2W stats).
2. **Guided Relay Progression:** Power On → Defend 3 Relay Nodes (`20s` each, `+500 SP` squad bonus) → Unlock Exfil Radio at Wave `15+`.
3. **Climax Resolution:** Extract via `90s` Exfil Siege (`VictoryExfil`) or continue into `EndlessMode` (or unlock `ExpandedMaxPerkSlots = 6` via the Secret Easter Egg).
4. **Atomic Meta Settlement:** Flush Account XP, Weapon Mastery kills/headshots, Map Best Wave, Fastest Exfil, and Badges atomically to `MetaProfileStore` (including on Host Drop via `REQ-SAV-001`).

### 3.4 Wave 1 → Wave 30 Emotional & Economic Tension Curve

| Wave Band | Zombie HP $H(w)$ | Dominant Threats | Economic Focus | Target Emotional State |
|---|---:|---|---|---|
| **Waves `1–3`** | `100 – 190` | `Shambler`, `Runner` (W3) | Barricades, `750 SP` Door, `750–1250 SP` Wall Buy | Controlled tension, flashlight atmosphere, SP farming |
| **Waves `4–6`** | `235 – 325` | `Howler` (W5), **Blackout `Stalker` (W5)** | Facility Power (`1500 SP`), first Perks, Supply Box (`950 SP`) | First major spike; darkness/fog dread → relief on Power On + Max Ammo |
| **Waves `7–10`** | `370 – 511` | `ArmoredRiot` (W7), **`SignalHusk` Boss (W10)** | Overclock Tier I (`2500+50`), Ammo Mod (`1500+60`), Armor | Tactical target switching, teamwork under boss pressure |
| **Waves `11–15`** | `567 – 860` | Full 6-archetype mix + **Exfil Unlock (W15)** | Overclock Tier II (`5000+120`), 4 Perks, 3 Relay Nodes | Mastery peak; high-stakes choice between `90s` Exfil or Endless |
| **Waves `16–30+`** | `955 – 4120+` | Double `SignalHusk` (W20), high-speed hordes | Overclock Tier III (`10000+250`), Traps (`1000 SP`), Crawlers | Pure survival adrenaline, clutch revives, skill-ceiling showcase |

---

## 4. Complete Match State Machine (`WaveDirectorDomain.MatchPhase`)

```mermaid
stateDiagram-v2
    [*] --> Lobby: "Steam P2P / LocalLoopback"
    Lobby --> Intermission: "StartMatch() [BalanceCatalog Checksum OK]"
    Intermission --> Spawning: "BeginNextWave() [Wave % 5 != 0]"
    Intermission --> BlackoutWave: "BeginNextWave() [Wave % 5 == 0]"
    Spawning --> Active: "SpawnQueue Emptied (All Wave Zombies Spawned)"
    Active --> Intermission: "RemainingTotal == 0"
    BlackoutWave --> Intermission: "RemainingTotal == 0 [Grant Max Ammo + 100 Salvage]"
    Intermission --> ExfilSiege: "Wave >= 15 & Relay Complete & Squad Votes Exfil"
    Active --> ExfilSiege: "Exfil Triggered"
    ExfilSiege --> VictoryExfil: "90s Survived & Exfil Zone Cleared"
    Intermission --> EndlessMode: "Wave >= 15 & Squad Continues"
    EndlessMode --> Spawning: "Next Endless Wave"
    Active --> SquadWipe: "All Living Players Downed/Dead"
    BlackoutWave --> SquadWipe: "All Living Players Downed/Dead"
    ExfilSiege --> SquadWipe: "All Living Players Downed/Dead"
    EndlessMode --> SquadWipe: "All Living Players Downed/Dead"
    VictoryExfil --> [*]: "Atomic MetaProfileStore Commit"
    SquadWipe --> [*]: "Atomic MetaProfileStore Commit"
```

---

## 5. Solo & Co-op Parity Requirements (`REQ-VIS-001` – `REQ-VIS-004`)

| Req ID | Rule Statement | Architectural Enforcement | Verification Method |
|---|---|---|---|
| **`REQ-VIS-001`** | **True Solo Pause:** In 1P Solo (`LocalLoopbackTransportAdapter`), pressing `Esc` sets `Time.timeScale = 0`, suspends AI/timers, and pauses audio. In 2–4P Co-op, `Esc` opens the menu overlay without pausing simulation. | `CoopZombieMatchController.TogglePause()` inspects `IsSinglePlayerSession` | PlayMode (1P) + MPPM (2P) |
| **`REQ-VIS-002`** | **100% Solo Completable:** No zone door, generator, Relay node defense, or Easter Egg puzzle may require simultaneous multi-player standing plates or synchronized dual-switches. Solo starts with `1` Self-Revive (`+2` craftable at `150 Salvage`, max `3`). | Relay Quest Controller + `PlayerMatchLedger.SelfReviveCharges` | EditMode + Full 1P Wave 15 Exfil Run |
| **`REQ-VIS-003`** | **RNG Softlock Immunity:** Even if a player never rolls a Wonder Weapon from the `950 SP` Supply Box, deterministic Wall Buys (`AR-556`, `M870`, `MK14`) scaled via Overclock Tier I–III and Ammo Mods mathematically beat Wave 15 Exfil and Wave 25+ Endless. | `BalanceCatalog` DPS vs. $H(w)$ curves (`BL-CZ-WPN`) | Automated DPS Curve Audit (`S041`) |
| **`REQ-VIS-004`** | **Wave-Start Respawn:** Any player who bleeds out mid-wave enters Spectator mode and automatically respawns at the next `Intermission` with `M9 Tact-9mm` (`15/120`), `100 HP`, and `0` retained Perks. | `CoopZombieMatchController.RespawnSpectatorsOnIntermission()` | MPPM 4P Bleedout Test (`S028`) |

---

## 6. Deep Design Analysis: Match Flow, Edge Cases & Player Psychology

### 6.1 First-Three-Minutes Onboarding Experience (Zero-Tutorial Design)
Playtest KPI `KPI-ONB-01` requires 90%+ of first-time players in the `G5` External Playtest (`S062`) to understand movement, barricade repair, Wall Buys, and Zone Doors within **180 seconds** without reading a text manual:
1. **0:00–0:20 (Spawn Orientation):** Players spawn inside *Zone 0 (Start Outpost)* facing an illuminated emergency amber wall chalk outline (`357 Signal Revolver — 750 SP`), an open exterior window with `2/6` planks missing, and a locked Zone Door displaying a clear diegetic `[E] Open North Warehouse — 750 SP` beacon.
2. **0:20–1:00 (First Contact & Feedback Loop):** Wave 1 spawns `10` (1P) to `24` (4P) slow `Shamblers` (`1.8 m/s`, `100 HP`) outside the 4 exterior windows. Players hear wood splintering, repair a plank (`+15 SP` floating toast), fire `M9 Tact-9mm` (`+10 SP` hitmarker, `+100 SP` amber headshot pop), and experience the first 5-stage reload.
3. **1:00–3:00 (First Economic Decision):** By Wave 2 end, each player holds `~1,100–1,600 SP`. They immediately face the signature CoD Zombies trade-off: buy the `750 SP` Wall Weapon for safer headshots or pool `750 SP` to breach the Zone Door toward the Facility Power Generator.

### 6.2 Wave Intermission & Pacing State Rules
| Match Phase | Duration / Trigger | Allowed Player Actions | AI / Spawn Behavior | Lighting & Audio State |
|---|---|---|---|---|
| `Lobby` | Until all players Ready | Map select, Armory cosmetics, Invite/Code | None | Lobby ambient loop |
| `Intermission` | `12.0 s` countdown (`5.0 s` Wave 1) | Spend SP/Salvage, repair barricades, swap weapons, vote Exfil (`W15+`) | Zero spawns; spectators respawn (`REQ-VIS-004`) | Subtle wave-clear chime; floodlights steady |
| `Spawning` | Until `SpawnQueue.Count == 0` | Full combat + interactions | Spawns up to `C_active(p)` cap (`24..36`, max `40`) | Normal tactical night or Power-On cyan |
| `Active` | Until `AliveZombies == 0` | Full combat + Crawler pacing | Last 3 zombies trigger *Last-Three Sprint* (unless Crawler) | Combat intensity mix |
| `BlackoutWave` | Every 5th wave (`W5, W10, W15...`) | Full combat; flashlight critical | `Stalkers` + `Howlers` (+ `SignalHusk` on W10/15/20) | Floodlights dim/flicker; dense fog; storm audio |
| `ExfilSiege` | `90.0 s` timer + zone clear | Hold Exfil pad; traps & overclock active | Accelerated mixed wave + `SignalHusk` pressure | Green/Amber Exfil beacon (`#2EC770`); urgent siren |
| `EndlessMode` | Wave `16+` onward | Full combat + Secret EE (`S058`) | Exponential HP scaling (`1.11x` → `1.05x`, cap `5500`) | Cycles normal/Blackout every 5 waves |
| `VictoryExfil` | Match end screen | Review scoreboard, XP, Mastery, Return to Lobby | All AI despawned cleanly | Victory sting; atomic `MetaProfileStore` flush |
| `SquadWipe` | All players Downed/Dead | Review scoreboard, XP, Retry / Lobby | AI idle/despawn | Defeat sting; atomic `MetaProfileStore` flush |

### 6.3 Edge-Case Parity Matrix (Solo vs. 2–4P Co-op)

| Edge Case Scenario | 1P Solo Behavior | 2–4P Co-op Behavior | Governing Requirement |
|---|---|---|---|
| Player presses `Esc` mid-wave | Simulation freezes (`Time.timeScale = 0`), audio pauses, timers halt | Pause overlay opens; simulation, zombies, and timers continue live | `REQ-VIS-001` |
| Player hits `0 HP` | Auto-consumes `Self-Revive` charge (`4.0s` bar) if `> 0`; else immediate `SquadWipe` | Enters `45s` Downed state with `M9 Tact-9mm`; teammates revive (`4.0s` / `2.0s`) | `REQ-SUR-001`, `REQ-VIS-002` |
| Player holds last Crawler for > 5 min | Crawler remains alive unless `> 45 m` away (`RequeueStrandedZombie` keeps HP) | Same; prevents accidental softlock if Crawler falls out of bounds | `REQ-AI-003` |
| Relay Node `20s` defense active | Solo player defends 1 node at a time; progress pauses (does not reset) if stepped out briefly | Any squad member inside radius advances progress; multiple players speed up by `+15%` each | `REQ-VIS-002` |
| Exfil Radio vote at Wave `15+` | Single interact starts `90s` Exfil Siege immediately | Majority vote (`2/2`, `2/3`, `3/4`) within `15s` starts Exfil; ties default to Endless | `LS-DOC-16` |
| Client disconnects on Wave `8` | N/A | `WaveDirectorDomain.OnPlayerDisconnected` scales remaining queue; downed disconnect cancels wipe check | `REQ-NET-002` |
| Host crashes / closes app on Wave `14` | Local `MetaProfileStore` already commits on wave-clear checkpoints | Clients receive clean Host-Disconnect modal + `FlushHostDropProgress` saves all earned XP/Mastery | `REQ-NET-003`, `REQ-SAV-001` |

### 6.4 Session KPIs & Playtest Validation Targets
| Metric | Target Band (`G3` Internal) | Target Band (`G5` External 15–30P) | Measurement Source |
|---|---|---|---|
| Time to First Door Open | `2.0 – 4.0 min` | `2.5 – 4.5 min` | Telemetry Event `ZONE_DOOR_OPENED` |
| Time to Facility Power On | `6.0 – 10.0 min` | `7.0 – 12.0 min` | Telemetry Event `POWER_ONLINE` |
| Wave 15 Exfil Reach Rate (4P) | `>= 60%` of coordinated squads | `35% – 55%` of mixed-skill squads | Match Outcome Telemetry |
| Average Run Duration (to W15 Exfil) | `25 – 38 min` | `28 – 45 min` | Session Timer |
| Deliberate Crawler Usage Rate | `>= 1` per match by experienced players | `>= 30%` of squads discover/use by run 3 | `LIMB_SEVERED_CRAWLER` Event |
| P0/P1 Crash or Softlock Rate | `0` across 10 consecutive matches | `0` across 2-hour Windows 4P Soak | QA Gate `G3` & `G5` Logs |
---

## Deep Engineering Implementation Appendix (`02_Vision_and_Game_Loops`)

> **Scope:** Production-level engineering reference extending `01_Governance_and_Vision/02_Vision_and_Game_Loops.md` (`Governance & Vision`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `02_Vision_and_Game_Loops` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `02_Vision_and_Game_Loops` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `02_Vision_and_Game_Loops` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `02_Vision_and_Game_Loops`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `02_Vision_and_Game_Loops`:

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
