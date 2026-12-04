---
doc_id: LS-DOC-08
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: IMPLEMENTED_DOMAIN_V4
implementation_status: IMPLEMENTED_DOMAIN_S001 / POWERUPS_S018 / NETWORKED_S026
traceability: [REQ-ECO-001, REQ-ECO-002, REQ-VIS-003, REQ-VIS-004, ADR-011]
target_sprints: [S001, S002, S017, S018, S026, S041]
---

# Dual-Currency Arena Economy (SP + Salvage), Supply Box & Power-Up Pity Pool

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Defines the Host-authoritative dual-currency economy (`Signal Points` + `Salvage`), idempotent `CoopEconomyEscrow` transaction rules, `950 SP` Mystery Supply Box RNG, and the 5 squad-wide Power-Up orbs governed by a shuffle-bag pity pool (`REQ-ECO-002`).

---

## 1. Dual-Currency Economic Design (`SP` vs. `Salvage`)

Separating **Signal Points (`SP`)** from **Salvage** eliminates the late-game inflation problem where a single currency trivializes either map doors or weapon upgrades:
- **Signal Points (`SP`):** Earned constantly through combat precision (`+10` hit, `+100` headshot, `+130` melee) and teamwork (`+150` revive, `+15` barricade plank). Spent on spatial progression (**Zone Doors**, **Facility Power**), **Wall Buys**, **Mystery Supply Box (`950 SP`)**, **6 Field Perks**, and **Arena Traps (`1000 SP`)**.
- **Salvage:** Dropped physically by slain zombies (`20%–100%` chance based on archetype) and awarded on Blackout clears (`+100`). Spent exclusively at the **Overclock Bench** on weapon scaling (**Overclock T1–T3**), **Signal Ammo Mods (`60`)**, **Armor Plates (`50`)**, **Tactical/Lethal gear (`50–75`)**, and **Solo Self-Revive (`150`)**.

### 1.1 Earning & Spending Ledger (`BL-CZ-ECO`)
| Action | `SP` Delta (`2x` w/ Double Signal) | `Salvage` Delta | Authority / Cap Rule |
|---|---:|---:|---|
| Bullet Hit (Non-Lethal) | `+10 SP` | `0` | `CoopEconomyEscrow.AwardSignalPoints` |
| Body Kill (`Shambler / Runner / Stalker / Howler / ArmoredRiot`) | `+60 / +70 / +80 / +90 / +110 SP` | `20%–50%` (`+10..+20`) | Archetype table (`BalanceCatalog`) |
| Critical Headshot Kill | `+100 SP` (`+40` over Shambler base) | Archetype drop | `HeadshotKill` enum |
| Melee Kill (`CrowbarLowPoly`) | `+130 SP` | Archetype drop | Rewards high-risk early-wave SP farming |
| `SignalHusk` Boss Kill | `+500 SP` (Killer) + `+200 SP` (Assist) | `100%` (`+75` squad) | Shared boss reward |
| Window Barricade Repair | `+15 SP / plank` | `0` | Hard cap `150 SP / player / wave` (`REQ-ECO-001`) |
| Revive Downed Teammate | `+150 SP` | `0` | Awarded on completion (`S028`) |
| Blackout Wave Clear (`W5, 10, 15...`) | `0` | `+100 Salvage` (Squad) | Plus automatic squad-wide **Max Ammo** |
| Relay Node Defense (`20s` × 3) | `+500 SP` (Squad per node) | `+25 Salvage` (Squad) | Awarded on node lock (`S031`) |

---

## 2. Mystery Supply Drop Box (`950 SP` — `CoopSupplyBoxService`)

1. **Idempotent Charge:** Deducts `950 SP` via `CoopEconomyEscrow.SpendSignalPoints(cmdId, slot, 950)`.
2. **Duplicate Exclusion:** Any `WeaponId` currently held in the roller's `Slot 0` or `Slot 1` is stripped from the roll table.
3. **Wonder Weapon Weighting:** **`12%` (`WonderWeaponWeight = 0.12f`)** probability to roll **`wpn_arc_disruptor` (`Arc-Relay Disruptor`)** (and `Acoustic Pulse Cannon` in `S057`). Remaining `88%` distributes uniformly across unowned standard weapons.
4. **Relocation ("Teddy/Signal Shift"):** After `5–8` rolls at one anchor, the next roll triggers relocation: refunds `950 SP`, launches an amber/cyan beacon flare, and activates a different unlocked zone's Supply Box anchor after `4.0s`.

---

## 3. Five Squad-Wide Power-Up Orbs & Shuffle-Bag Pity Pool (`REQ-ECO-002`)

| Power-Up Orb | Color / Beacon | Duration | Squad-Wide Effect |
|---|---|---|---|
| **1. `MaxAmmo`** | Electric Blue | Instant | Calls `GrantMaxAmmo()` on all living players (fills both mag + reserve + Lethal/Tactical charges). |
| **2. `DoubleSignal`** | Gold Amber | `30.0 s` | Multiplies all `SP` gains by `2.0x` (stacks with headshots, melee, revives, barricades up to cap). |
| **3. `InstaDismember`** | Crimson Red | `20.0 s` | Any bullet or melee hit instantly kills & dismembers non-Boss zombies (`SignalHusk` takes `2.5x` bonus instead). |
| **4. `Carpenter`** | Emerald Green | Instant | Repairs all arena window barricades to `6/6` planks and awards `+200 SP` to every living player. |
| **5. `PowerSurge`** | Violet Cyan | `20.0 s` | All powered arena traps cost `0 SP` with `0s` cooldown; stamina regen `+100%`. |

### 3.1 Anti-Drought & Anti-Repeat Bag Algorithm (`REQ-ECO-002`)
- **Drop Cadence:** Maximum `4` Power-Up drops per wave (scales to `6` on Wave `15+`). Base drop chance per kill is `3.5%`, escalating by `+0.8%` per kill since last drop (pity ramp guarantees a drop within `~30–40` kills).
- **Shuffle Bag:** All 5 Power-Up types are placed in a shuffled 5-item bag. Each drop pops the next item; when empty, the bag refills and reshuffles, ensuring the first item of the new bag is never identical to the last item of the previous bag. **Result:** Mathematically impossible to get 3+ identical drops in a row or go 20+ minutes without `MaxAmmo`.
- **Orb Lifetime:** `30.0 s` on ground; blinks rapidly during the final `6.0 s` before despawning.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum TransactionStatus : byte
    {
        Success,
        InsufficientFunds,
        DuplicateCommand,
        PrerequisiteNotMet,
        InvalidState
    }

    public enum PowerUpType : byte
    {
        MaxAmmo,
        DoubleSignal,
        InstaDismember,
        Carpenter,
        PowerSurge
    }

    public sealed class CoopPowerUpDropPool
    {
        private readonly System.Random _rng;
        private readonly System.Collections.Generic.List<PowerUpType> _bag = new(5);
        private PowerUpType? _lastDropped;
        private int _killsSinceLastDrop;
        private int _dropsThisWave;

        public bool TryRollDrop(int currentWave, out PowerUpType droppedType);
        public void ResetWaveCounter();
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopEconomyEscrow.cs / CoopPowerUpDropPool.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPowerUpPickup.cs / CoopSupplyBoxInteractable.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Audio/ProductionAudio.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopEconomyEscrowTests.cs / CoopPowerUpPityPoolTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Host-Authoritative Economy & Pickup Sync
- **Zero Client Trust:** Clients NEVER compute or submit their own `SP` or `Salvage` totals. Host updates `PlayerMatchLedger` and replicates deltas via reliable RPC + periodic ledger reconciliation on wave transition.
- **Power-Up Pickup:** Host runs sphere trigger overlap (`1.35 m` pickup radius) for all living players. First player touching the orb consumes it; Host broadcasts `PowerUpActivatedRpc(PowerUpType, serverEndTick)` so all 4 clients synchronize countdown timers identically even at `150 ms` ping.
- **Salvage Pickups:** Physical low-poly Salvage crates auto-magnetize within `2.5 m` and are **per-player or shared** (configurable; default **Shared `+Salvage` to squad** on boss/Blackout, **Individual pickup** on regular drops to encourage active kiting movement).

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-ECO-01` | `StartingSignalPoints` | `500 SP` | Immediate ammo/economy cushion |
| `BL-CZ-ECO-02` | `BarricadePlankSp / WaveCap` | `+15 SP / 150 SP` | Max 10 rewarded planks per wave (`REQ-ECO-001`) |
| `BL-CZ-ECO-03` | `SupplyBoxCost / WonderWeight` | `950 SP / 0.12` | `12%` Wonder Weapon weight |
| `BL-CZ-ECO-04` | `PowerUpBaseChance / PityStep` | `3.5% / +0.8%/kill` | Guaranteed drop rhythm (`REQ-ECO-002`) |
| `BL-CZ-ECO-05` | `PowerUpOrbLifetime` | `30.0 s` | Final `6.0 s` rapid blink |
| `BL-CZ-ECO-06` | `DoubleSignal / InstaDismember / PowerSurge` | `30s / 20s / 20s` | Refreshing active timer resets to full duration |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Power-Up spawns outside playable perimeter (e.g., zombie shot through window)** | Spawn position clamps to nearest interior NavMesh point within `2.5 m`, or suppresses drop if zombie died outside window boundary (`!zombie.HasEnteredArena`). |
| **Two players touch `DoubleSignal` orb simultaneously** | Host consumes orb once (`_isConsumed = true`), triggers single `30s` buff; never double-spawns effects. |
| **Player picks up `DoubleSignal` while already active** | Extends timer back to full `30.0 s` (does not stack to `4x SP`). |
| **Player disconnects with `12,000 SP`** | Currency is individual (`PlayerMatchLedger`), never transferred to prevent disconnect-farming exploits; wave count scales down via `REQ-NET-002`. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Power-Up Visuals:** Spinning translucent low-poly orb with vertical light pillar (`1.8 m`) visible across dark courtyards.
- **Audio Announcer:** Crisp tactical radio voice/chime per Power-Up (`Max Ammo`, `Double Signal`, `Insta-Dismember`, `Carpenter`, `Power Surge`).
- **HUD Timers:** Bottom-center glowing icons with radial countdown sweep; blinks in final `5s`.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `ECO-T01` | Bucket A | `CoopEconomyEscrowTests`: Repair 15 planks in Wave 1 | First 10 planks award `+15 SP` (`150 SP`); planks 11–15 award `0 SP` |
| `ECO-T02` | Bucket A | `CoopPowerUpPityPoolTests`: Simulate 10,000 drops | Max consecutive identical drops `<= 1`; each type within `19%–21%` |
| `ECO-T03` | Bucket B | PlayMode: Kill zombie outside window before crossing threshold | Zero unreachable Power-Ups spawned outside arena |
| `ECO-T04` | Bucket C | MPPM 4P: Activate `MaxAmmo` & `DoubleSignal` at `120 ms` ping | All 4 clients refill ammo and display synchronized `30s` timer |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`04_Arena_Economy_and_PowerUps`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/04_Arena_Economy_and_PowerUps.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `04_Arena_Economy_and_PowerUps` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `04_Arena_Economy_and_PowerUps` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `04_Arena_Economy_and_PowerUps` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `04_Arena_Economy_and_PowerUps`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `04_Arena_Economy_and_PowerUps`:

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
