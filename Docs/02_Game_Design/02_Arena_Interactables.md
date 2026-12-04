---
doc_id: LS-DOC-06
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: PROTOTYPED_S002_V4
implementation_status: PROTOTYPED_S002 / FULL_STATIONS_S017 / NETWORKED_S027
traceability: [REQ-INT-001, REQ-ECO-001, REQ-PRK-001, REQ-SUR-001, ADR-008]
target_sprints: [S002, S017, S026, S027, S028]
---

# Arena Interactables, Conflict Priority Arbitration & Station Contracts

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies all 9 interactive arena stations, the deterministic Prompt=Authority equivalence rule (`REQ-INT-001`), interaction conflict priority hierarchy (`Revive > Power-Up > Barricade > Station`), and idempotent Host RPC validation.

---

## 1. Prompt = Authority Equivalence & Priority Arbitration (`REQ-INT-001`)

A classic multiplayer frustration is seeing `[E] Buy Perk` on the HUD only for the server to silently reject the press due to range or line-of-sight mismatch. Project: Last Signal enforces **1:1 Prompt-to-Authority Parity**:
- Both the client's `CoopInteractionSensor` and the Host's `ValidateInteraction()` call the **same pure geometry & eligibility predicates** (`MaxInteractDistance = 2.65 m`, `ReviveDistance = 2.50 m`, `ViewConeDot >= 0.75`, unobstructed LOS raycast on `Environment` layer).
- If a station is ineligible (e.g., `powerOnline == false` or `SP < cost`), the HUD STILL renders a clear disabled reason prompt (`[REQUIRES FACILITY POWER]` or `[NEED 1500 SP]`) so players never wonder if `[E]` is broken.

### 1.1 Deterministic Conflict Priority Stack
When multiple interactables overlap within `2.65 m` of the player's camera cone, `CoopInteractionSensor` sorts candidates strictly by **Priority Tier** first, then smallest angle to crosshair:

```mermaid
flowchart TD
    Scan["OverlapSphereNonAlloc (2.65m)"] --> P1{"Tier 1: Downed Teammate<br/>within 2.5m? (Hold E)"}
    P1 -->|Yes| SelRevive["Lock Target: REVIVE<br/>(Blocks Barricade & Stations)"]
    P1 -->|No| P2{"Tier 2: Power-Up Orb<br/>within pickup radius?"}
    P2 -->|Yes| SelPU["Auto-Collect Power-Up"]
    P2 -->|No| P3{"Tier 3: Window Barricade<br/>missing planks? (Hold F)"}
    P3 -->|Yes| SelBar["Allow [F] Repair Parallel<br/>with [E] Station"]
    P3 -->|No| P4["Tier 4: Highest Dot-Product Station<br/>(Door / WallBuy / Box / Power / Perk / Overclock / Radio / Trap)"]
```

**Dedicated Key Separation:** Binding Barricade Repair to **`F`** (with `E` fallback only when no other station is in focus) guarantees a player never accidentally starts boarding a window while trying to revive a downed teammate or buy a Wall Weapon next to a window.

---

## 2. Complete Specification of All 9 Arena Interactables

| # | Component (`CoopInteractables.cs`) | Input & Hold Time | Cost / Prerequisite | Authoritative State Mutation |
|---:|---|---|---|---|
| 1 | **`CoopZoneDoorInteractable`** | Tap `E` (`0.0s`) | `750 / 1000 / 1250 / 1500 / 2000 SP` | Disables door blocker/NavMeshObstacle, unlocks target `ZoneId`, activates exterior window spawn nodes in new zone. |
| 2 | **`CoopWallBuyInteractable`** | Tap `E` (`0.0s`) | Full weapon price (`750–2000 SP`) or `50%` ammo refill (`50%` if Overclocked: `1500/2500/4000 SP`) | Calls `CoopWeaponLoadout.EquipOrBuyWeapon`; refills full reserve + mag if already owned. |
| 3 | **`CoopSupplyBoxInteractable`** | Tap `E` (`0.0s`) | `950 SP`; box state == `Idle` | Locks box to roller for `3.5s` cycle + `8.0s` claim window; `CoopSupplyBoxService.TryRollBox` excludes owned 2 slots, `12%` Wonder weight; relocates after `5–8` uses. |
| 4 | **`CoopBarricadeInteractable`** | Hold `F` (`0.95s/plank`, `0.57s` w/ `QuickHands`) | `Planks < 6` | Increments plank `0..6`; awards `+15 SP` up to `BarricadeWaveSpCap = 150 SP/wave` (`REQ-ECO-001`). |
| 5 | **`CoopPowerGeneratorInteractable`** | Tap `E` (`0.0s`) | `1500 SP`; `powerOnline == false` | Flips global `powerOnline = true`; enables all 6 Perks, Overclock Bench, Traps, Relay Step 2, and cyan floodlights. |
| 6 | **`CoopPerkMachineInteractable`** | Tap `E` (`0.0s`) | `1500–2500 SP`; `powerOnline == true`; `!HasPerk`; `Perks.Count < MaxPerkSlots` | Grants `PerkType` (`VanguardRig`, `QuickHands`, `FieldMedic`, `Overdrive`, `HollowPoint`, `DeadEye`); plays `1.6s` drink/inject animation. |
| 7 | **`CoopOverclockBenchInteractable`** | Tap `E` (Opens quick radial/tab UI) | `powerOnline == true`; `SP + Salvage` | Upgrades active weapon `Tier I/II/III`, sockets `AmmoModType`, replenishes Armor (`50 Salvage`), Tactical/Lethal (`50 Salvage`), or Solo Self-Revive (`150 Salvage`). |
| 8 | **`CoopExfilRadioInteractable`** | Tap `E` (`0.0s`) | Relay Steps 1–2 Complete & `CurrentWave >= 15` | Initiates Squad Exfil Vote (`15s`); majority starts `90s` `ExfilSiege`; otherwise continues `EndlessMode`. |
| 9 | **`Downed Teammate Revive`** | Hold `E` (`4.0s`, `2.0s` w/ `FieldMedic`) | Target `IsDowned == true`, distance `<= 2.5 m` | Restores target to `100 HP` (or `175` w/ `VanguardRig`), `1.5s` invulnerability, awards reviver `+150 SP`. |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public enum InteractPriority : byte
    {
        ReviveTeammate = 100,
        PowerUpOrb     = 90,
        Barricade      = 60,
        ArenaStation   = 50
    }

    public readonly struct InteractPromptState
    {
        public readonly bool IsVisible;
        public readonly bool CanExecute;
        public readonly InteractPriority Priority;
        public readonly int StationNetworkId;
        public readonly int CostSp;
        public readonly int CostSalvage;
        public readonly string LocalizationKey; // Zero-alloc key lookup
    }

    public interface ICoopInteractable
    {
        int StationId { get; }
        InteractPriority Priority { get; }
        float MaxRangeMeters { get; }
        InteractPromptState EvaluateForPlayer(int playerSlot, in PlayerMatchSnapshot state, bool powerOnline);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopEconomyEscrow / CoopSupplyBoxService` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopInteractables.cs / CoopInteractionSensor.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Interaction/` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopInteractablePriorityTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Idempotent Station RPC & Race-Condition Protection (`S026–S027`)
1. **Simultaneous Click Race (e.g., 2 Players Buy Same Zone Door or Roll Same Supply Box):**
   - Both clients send `StationInteractCmd(CommandId, StationId, ActionSubType)` to Host.
   - Host processes commands sequentially on the main simulation thread.
   - First command succeeds: `CoopEconomyEscrow.SpendSignalPoints` deducts `SP`, flips `Door.IsOpen = true` (or `SupplyBox.State = Rolling`), and broadcasts `StationStateChangedRpc`.
   - Second command arrives 1 tick later: `Door.IsOpen` is already `true` → Host returns `TransactionStatus.InvalidState`, deducts **`0 SP`**, and plays a subtle denied tick on the second client.
2. **Duplicate Packet Retransmission:** If the same `CommandId(PlayerSlot, Sequence)` arrives twice due to transport retry, `CoopEconomyEscrow` returns `TransactionStatus.DuplicateCommand` with zero double charge.
3. **Late-Join Sync (`D-003`):** All persistent station states (`ZoneDoorsOpenedBitmask`, `PowerOnline`, `BarricadePlanks[24]`, `ActiveSupplyBoxAnchorIndex`) replicate via `NetworkVariable` so Wave 2–3 late-joiners immediately see exact arena state.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Governing Rule |
|---|---|---:|---|
| `BL-CZ-INT-01` | `StationInteractRange` | `2.65 m` | Identical on Client sensor and Host validator |
| `BL-CZ-INT-02` | `ReviveInteractRange` | `2.50 m` | Allows slight strafing around downed body |
| `BL-CZ-INT-03` | `SupplyBoxRollDuration` | `3.50 s` | Visual weapon cycle before claimable |
| `BL-CZ-INT-04` | `SupplyBoxClaimWindow` | `8.00 s` | Unclaimed weapon sinks back into box |
| `BL-CZ-INT-05` | `SupplyBoxRelocateRange` | `5–8 rolls` | Moves to another unlocked zone anchor; refunds `950 SP` on move trigger |
| `BL-CZ-INT-06` | `BarricadeRepairTime` | `0.95 s / plank` | `0.57 s` with `QuickHands` (`0.60x`) |
| `BL-CZ-INT-07` | `ArenaTrapCost / Active / Cooldown` | `1000 SP / 18s / 45s` | Requires `powerOnline == true` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Resolution |
|---|---|
| **Player downed directly next to a broken window** | Tier 1 (`ReviveTeammate`, `E`) strictly overrides Tier 3 (`Barricade`, `F`); teammates never board planks instead of reviving. |
| **Supply Box roller disconnects mid-roll** | Box immediately transitions from `Rolling/Claimable` back to `Idle` on `OnPlayerDisconnected`; zero permanent lock. |
| **Player walks out of range while holding Revive (`E`)** | Progress pauses for `0.25s` grace; if distance `> 2.75 m` or line-of-sight broken, revive cancels cleanly and target bleedout resumes. |
| **Overclock Bench opened while attacked by zombie** | Receiving damage closes the compact Overclock overlay only if player presses `Esc` or moves `> 3.0 m` away; player can still move/cancel instantaneously with zero input trap. |
| **Door opened while zombie is outside its zone** | NavMeshObstacle carves cleanly; newly unlocked zone's spawn nodes enter `CoopSpawnNodeSelector` active pool on next spawn tick. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Diegetic Affordances:** Every station emits a distinct Cold Night accent glow (Wall Buy = amber chalk `#D99B26`; Power On = cyan `#38BDF8`; Overclock = magenta `#C044E5`; Exfil = green `#2EC770`).
- **Audio Cues (`ProductionAudio`):** Cash-register/signal-chime on purchase, metallic lock-clank on door breach, heavy diesel turbine spin-up on Power Generator activation, wooden hammer thud on barricade planks, unmistakable sci-fi jingle on Mystery Supply Box roll.
- **HUD Prompt:** Centered lower-middle compact pill showing `Kenney Input Prompt` icon + action verb + exact `SP`/`Salvage` cost (red text when insufficient funds).

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `INT-T01` | Bucket A | `CoopEconomyEscrowTests`: Submit identical `CommandId` twice | First `Success`, second `DuplicateCommand`; SP deducted once |
| `INT-T02` | Bucket B | PlayMode: Place Downed dummy next to `0/6` Barricade | Sensor selects `ReviveTeammate` (`E`) 100% of frames |
| `INT-T03` | Bucket B | PlayMode: Attempt Perk purchase with `powerOnline == false` | Rejected; HUD displays `[REQUIRES FACILITY POWER]` |
| `INT-T04` | Bucket C | MPPM 4P: 4 clients press `E` on same `750 SP` Zone Door on same tick | Exactly 1 client charged `750 SP`; door opens for all 4 |
| `INT-T05` | Bucket C | MPPM 4P: Roller disconnects while Supply Box is cycling | Box returns to `Idle` within `0.5s`; other players can roll |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`02_Arena_Interactables`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/02_Arena_Interactables.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `02_Arena_Interactables` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `02_Arena_Interactables` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `02_Arena_Interactables` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `02_Arena_Interactables`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `02_Arena_Interactables`:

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
