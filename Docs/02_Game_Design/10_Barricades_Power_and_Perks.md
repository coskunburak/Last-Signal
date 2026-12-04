---
doc_id: LS-DOC-14
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: IMPLEMENTED_DOMAIN_V4
implementation_status: IMPLEMENTED_DOMAIN_S002 / FULL_PERKS_S017 / NETWORKED_S027
traceability: [REQ-ECO-001, REQ-PRK-001, REQ-SUR-001, ADR-006]
target_sprints: [S002, S017, S027, S045, S058]
---

# Window Barricades, Facility Power Grid, Six Field Perks & Overclock Bench

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the window fortification economy (`0..6` planks, `+15 SP`, `150 SP/wave` cap), the Facility Power Grid state switch (`1500 SP`), exact mathematical effects of all 6 Field Perks (`REQ-PRK-001`), and the full Overclock Bench crafting matrix.

---

## 1. Window Barricades (`CoopBarricadeInteractable`)

- **Structure:** Every arena features `18–24` exterior zombie entry windows, each holding **`0` to `6` wooden/steel planks** (`MaxBarricadePlanks = 6`).
- **Zombie Breaching:** Zombies outside an active window stop at the exterior slot and rip `1` plank every **`1.80 s`** (`10.8 s` to breach a full `6/6` window). Zombies vault through only when `Planks == 0`.
- **Player Repair (`[F]`):** Holding `F` (`0.95 s/plank`, or `0.57 s` with `QuickHands`) nails `1` plank back into place and awards **`+15 SP`**, strictly capped at **`150 SP` per player per wave** (`REQ-ECO-001`) to prevent infinite 1-zombie wave-1 farming.
- **Carpenter Power-Up:** Instantly restores all arena windows to `6/6` planks and grants `+200 SP` to every living player.

---

## 2. Facility Power Grid (`CoopPowerGeneratorInteractable` — `1500 SP`)

Activating the Main Power Generator in Zone 3 is the defining mid-match turning point of every arena:
1. **Before Power (`powerOnline == false`):** Arena is lit solely by moonlight, emergency amber beacons (`#D99B26`), and player flashlights. All 6 Field Perk Machines, the Overclock Bench, Arena Traps, and Relay Nodes display `[REQUIRES FACILITY POWER]`.
2. **Activation (`1500 SP`, Idempotent Host Command):** Heavy turbine spin-up SFX plays globally; `CoopLightingController` sweeps on cold cyan floodlights (`#38BDF8`) across kiting courtyards; all Perk Machines, Overclock Bench, Traps, and Relay Step 2 unlock simultaneously.

---

## 3. Six Field Perks (`BalanceCatalog.cs` — `REQ-PRK-001`)

Players hold up to **`4` Perks** (`DefaultMaxPerkSlots = 4`) by default, expandable to **`6`** (`ExpandedMaxPerkSlots = 6`) by completing the Secret Easter Egg (`S058`). Duplicate purchases of an owned Perk are blocked.

| # | `PerkType` | Cost (`SP`) | Machine Glow | Exact Mathematical Modifier | Strategic Role |
|---:|---|---:|---|---|---|
| 1 | **`VanguardRig`** | `2500 SP` | Crimson `#EF4444` | `MaxHp: 100 → 175` (`+75%`) | Essential survivability against `Runner` & `SignalHusk` |
| 2 | **`QuickHands`** | `2000 SP` | Emerald `#22C55E` | `ReloadDuration × 0.60`, `SwapDuration × 0.60`, `BarricadeRepair × 0.60` | Massive DPS uptime for `M870`, `LMG-249`, `357` |
| 3 | **`FieldMedic`** | `1500 SP` | Sky Cyan `#38BDF8` | `ReviveDuration: 4.0s → 2.0s`, `HpRegenDelay: 4.5s → 3.0s` | Mandatory Co-op anchor & faster combat recovery |
| 4 | **`Overdrive`** | `2000 SP` | Amber `#F59E0B` | `MoveSpeed × 1.12`, `StaminaRegen × 1.40` | Elite kiting speed (`8.06 m/s` sprint) |
| 5 | **`HollowPoint`** | `2500 SP` | Gold `#EAB308` | `HeadshotMult += 0.25x` (`+25%` crit), `ArmorPenetration +35%` | Melts `ArmoredRiot` & `SignalHusk` nodules |
| 6 | **`DeadEye`** | `1500 SP` | Violet `#A855F7` | `AdsDuration × 0.70`, `HipfireSpread × 0.65`, weakpoint highlight | Precision snap-aiming for DMR/Revolver/Sniper |

---

## 4. Signal Overclock Bench Full Crafting Matrix (`CoopOverclockBenchInteractable`)

Requires `powerOnline == true`:

| Category | Item / Action | `SP` Cost | `Salvage` Cost | Notes |
|---|---|---:|---:|---|
| **Weapon Scaling** | Overclock Tier I (`1.75x` dmg, `+25%` ammo) | `2500` | `50` | Applies to active weapon slot |
| **Weapon Scaling** | Overclock Tier II (`2.50x` dmg, `+50%` ammo) | `5000` | `120` | Requires Tier I; adds `+1` penetration |
| **Weapon Scaling** | Overclock Tier III (`3.50x` dmg, `+75%` ammo) | `10000` | `250` | Requires Tier II; peak Endless scaling |
| **Ammo Mod** | `Incendiary` / `CryoSlow` / `ArcChain` / `ArmorShred` | `1500` | `60` | Replaces any prior Ammo Mod on active weapon |
| **Survivability** | Full Armor Plates (`100 AP`) | `0` | `50` | Refills armor to `100` |
| **Survivability** | Solo Self-Revive Charge (1P Solo only, max `3`) | `0` | `150` | `REQ-VIS-002` |
| **Equipment** | Refill Frag / Molotov (`2x`) | `0` | `50` | Replaces lethal slot |
| **Equipment** | Craft `Noise Decoy` (`2x`) | `0` | `75` | Replaces tactical slot |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum PerkType : byte
    {
        VanguardRig = 0, QuickHands = 1, FieldMedic = 2,
        Overdrive = 3, HollowPoint = 4, DeadEye = 5
    }

    public sealed partial class CoopEconomyEscrow
    {
        public TransactionStatus TryPurchasePerk(CommandId cmdId, int playerSlot, PerkType perk, bool powerOnline);
        public TransactionStatus TryRepairBarricade(CommandId cmdId, int playerSlot, int currentPlanks, out int awardedSp);
        public TransactionStatus TryPurchaseOverclock(CommandId cmdId, int playerSlot, OverclockTier targetTier, bool powerOnline);
        public TransactionStatus TryPurchaseAmmoMod(CommandId cmdId, int playerSlot, AmmoModType mod, bool powerOnline);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopEconomyEscrow.cs / BalanceCatalog.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopBarricadeInteractable / CoopPowerGeneratorInteractable / CoopPerkMachineInteractable` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Audio/ProductionAudio.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopEconomyEscrowTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Station & Perk State Sync
- `PowerOnline` (`NetworkVariable<bool>`), `BarricadePlanks` (packed byte array per window), and each player's `OwnedPerksBitmask` (`byte` — 6 bits for 6 Perks) replicate automatically to all clients and late-joiners (`D-003`).
- Perk purchase plays a `1.6 s` client-predicted drink/inject viewmodel animation while Host commits the `OwnedPerksBitmask` change.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-PRK-01` | `DefaultMaxPerkSlots / Expanded` | `4 / 6` | Expanded via Secret EE (`S058`) |
| `BL-CZ-PRK-02` | `PowerGeneratorCost` | `1500 SP` | One-time team unlock |
| `BL-CZ-PRK-03` | `MaxBarricadePlanks` | `6` | `0..6` state per window |
| `BL-CZ-PRK-04` | `PerkPrices` | `1500 / 2000 / 2500 SP` | Matches `BalanceCatalog.CreateDefaultV2` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player tries to buy a 5th Perk before unlocking `ExpandedMaxPerkSlots`** | Rejected with `TransactionStatus.PrerequisiteNotMet`; HUD shows `[PERK SLOTS FULL 4/4]`. |
| **Zombie finishes tearing last plank while player starts repairing** | Host serializes events: if zombie already began vault animation, repair waits `0.5 s` until vault clears window plane. |
| **Player buys `VanguardRig` while at `50/100 HP`** | `MaxHp` rises to `175` and current HP increases by `+75` (`125/175`) so purchase feels immediately rewarding. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Bottom-Center:** 4 (or 6) crisp low-poly Perk badges lit in their signature colors (`Crimson`, `Emerald`, `Cyan`, `Amber`, `Gold`, `Violet`). During Downed Perk Decay (`15s+`), the next Perk about to expire flashes urgently.
- **Audio:** Distinct machine jingle per Perk (`1.5 s` diegetic synth riff) + heavy industrial power-on breaker thud.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `PRK-T01` | Bucket A | `CoopEconomyEscrowTests`: Buy 5th Perk at default cap `4` | Rejected; SP unchanged |
| `PRK-T02` | Bucket A | `CoopEconomyEscrowTests`: Buy Perk with `powerOnline == false` | Rejected (`REQ-PRK-001`) |
| `PRK-T03` | Bucket B | PlayMode: Activate Generator (`1500 SP`) | `powerOnline == true`, cyan floodlights ignite, all 6 Perks unlock |
| `PRK-T04` | Bucket C | MPPM 4P: Player buys `QuickHands` & `VanguardRig` | Reload speed `0.60x` and `175 HP` verified on both Host and Client |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`10_Barricades_Power_and_Perks`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/10_Barricades_Power_and_Perks.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `10_Barricades_Power_and_Perks` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `10_Barricades_Power_and_Perks` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `10_Barricades_Power_and_Perks` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `10_Barricades_Power_and_Perks`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `10_Barricades_Power_and_Perks`:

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
