---
doc_id: LS-DOC-07
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: IMPLEMENTED_DOMAIN_V4
implementation_status: IMPLEMENTED_DOMAIN_S002 / MELEE_S009 / EQUIPMENT_S017
traceability: [ADR-005, D-006, REQ-VIS-002, REQ-VIS-003, REQ-DAT-001]
target_sprints: [S002, S005, S009, S016, S017, S038]
---

# Classic 2-Slot Weapon Loadout, Melee & Tactical Equipment Architecture

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the fixed tactical slot model (`CoopWeaponLoadoutDomain`), weapon replacement and ammo-refill rules, dedicated `CrowbarLowPoly` melee slot, Tactical/Lethal equipment economy, shared Relay quest items, and cosmetic-only Armory customization.

---

## 1. Fixed Tactical Slot Model (`ADR-005`)

To sustain relentless round-based combat pacing, players NEVER open a grid inventory or manage carry weight. Every player spawns with an identical, deterministic slot structure managed by Pure C# `CoopWeaponLoadout`:

| Slot Category | Capacity | Starting Item (`D-006`) | Replacement / Refill Rule |
|---|---|---|---|
| **Primary / Secondary Firearms (`Slot 0` & `Slot 1`)** | `MaxWeaponSlots = 2` | `Slot 0`: `wpn_m9_9mm` (`15/120`); `Slot 1`: Empty | If `Slot 1` is empty, new weapon fills `Slot 1` and becomes active. If both slots are full, new weapon replaces `ActiveSlotIndex`. Buying an already-owned weapon refills magazine + reserve (`RefillFullAmmo`). |
| **Dedicated Melee Slot** | `1` Fixed | `CrowbarLowPoly` | Always available via Quick-Melee (`V`); never consumes a firearm slot; melee kills award `+130 SP`. |
| **Lethal Equipment Slot** | `Max 2` charges | `2x` Frag Grenade | Replenished via Max Ammo drop or Overclock Bench (`50 Salvage` for Frag or Molotov). |
| **Tactical Equipment Slot** | `Max 2` charges | `0` (`1` on craft) | **Noise Decoy** (`18 m` radius, `6s` zombie lure via `GameplayNoiseSystem`, `75 Salvage`). |
| **Field Perk Slots** | `4` Base (`6` Expanded) | `0` | Acquired at powered Perk Machines; expanded to `6` via Secret Easter Egg (`S058`). |
| **Shared Squad Quest Items** | Team-wide flags | `0` | Relay calibration fuses/keys are team-shared; never lost if carrier bleeds out (`REQ-VIS-002`). |

### 1.1 Weapon Acquisition Decision Flow
```mermaid
flowchart TD
    Buy["Player Acquires Weapon W<br/>(Wall Buy or Supply Box)"] --> Owned{"Already Owns W<br/>in Slot 0 or Slot 1?"}
    Owned -->|Yes| Refill["RefillFullAmmo(slot)<br/>(Preserve Overclock Tier & Ammo Mod)"]
    Owned -->|No| Empty{"Is Slot 1 Empty?"}
    Empty -->|Yes| Fill1["Assign Slot 1 = W<br/>Set ActiveSlotIndex = 1"]
    Empty -->|No| Replace["Replace ActiveSlotIndex with W<br/>(Reset Overclock=Tier0, AmmoMod=None)"]
```

---

## 2. Tactical & Lethal Equipment Specifications (`S016–S017`)

| Equipment | Slot | Cost (`Salvage`) | Max Carry | Gameplay Effect & Counters |
|---|---|---:|---:|---|
| **Frag Grenade** | Lethal | `50` | `2` | `3.0s` cookable fuse, `5.5 m` blast radius (`260` center damage), high leg-dismemberment impulse (reliable **Crawler** generator). |
| **Molotov Cocktail** | Lethal | `50` | `2` | Shatters on impact into `4.0 m` fire pool lasting `7.0s` (`45 DPS` + burn DoT), ideal for sealing breached windows or bottlenecks. |
| **Noise Decoy** | Tactical | `75` | `2` | Emits `GameplayNoiseEvent` (`18 m` radius, `6.0s` duration); pulls all non-Boss zombies away from downed teammates or Relay nodes (`REQ-AI-001`), detonates for `120` AoE damage at `6.0s`. |

---

## 3. Armory Cosmetics & Zero-P2W Rule (`ADR-007`)

Players customize optic reticles, low-poly weapon camos, and charm tags in the Lobby **Armory** backed by `MetaProfileStore` (`WeaponMastery`).
- **Strictly Cosmetic:** Armory selections alter visual materials/optics ONLY — zero damage, fire rate, reload speed, or ammo capacity bonuses.
- **Persistent ID Binding (`REQ-DAT-001`):** Preferences bind to immutable string `WeaponId` (e.g., `wpn_ar556_carbine`) and apply automatically whenever that weapon is purchased from a Wall Buy or rolled from the Mystery Supply Box.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum EquipOutcome : byte
    {
        EquippedIntoEmptySlot,
        ReplacedActiveSlot,
        RefilledExistingWeapon,
        RejectedInvalidWeapon
    }

    public sealed class WeaponSlotState
    {
        public string WeaponId { get; set; }
        public int MagAmmo { get; set; }
        public int ReserveAmmo { get; set; }
        public OverclockTier Overclock { get; set; }
        public AmmoModType AmmoMod { get; set; }
        public byte ReloadStage { get; set; } // 0..4 preserved across sprint/melee interrupts
    }

    public sealed class CoopWeaponLoadout
    {
        public const int MaxWeaponSlots = 2;
        public int ActiveSlotIndex { get; private set; }
        public WeaponSlotState[] Slots { get; } = new WeaponSlotState[MaxWeaponSlots];
        public EquipOutcome EquipOrBuyWeapon(WeaponSpec spec);
        public void GrantMaxAmmo(BalanceCatalog catalog);
        public float GetEffectiveDamage(BalanceCatalog catalog, bool isHeadshot, bool hasHollowPoint);
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `CoopWeaponLoadoutDomain.cs / CoopWeaponLoadout` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPlayerController.cs / WeaponRuntimeAdapter.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Combat/PlayerCombatController.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopWeaponLoadoutTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Loadout Replication & Anti-Desync
- **Slot State Authority:** Host owns canonical `CoopWeaponLoadout` per `MatchPlayerId` (`0..3`).
- **Weapon Swap (`1`/`2`/`Q`):** Client predicts swap animation immediately (`0.38s`, `0.23s` with `QuickHands`) and transmits `SwitchWeaponSlotCmd(slotIndex)`. Host validates slot is non-empty and replicates active `WeaponId` + `OverclockTier` byte to remote clients for 3P weapon mesh rendering.
- **Max Ammo Sync:** When any player touches a `Max Ammo` orb, Host invokes `GrantMaxAmmo()` on all living players' `CoopWeaponLoadout` instances and pushes a single `SquadAmmoRefillRpc` so HUD counters snap to full simultaneously.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-LDT-01` | `MaxWeaponSlots` | `2` | Hard constant (`ADR-005`) |
| `BL-CZ-LDT-02` | `WeaponSwapDuration` | `0.38 s` | `0.23 s` with `QuickHands` (`0.60x`) |
| `BL-CZ-LDT-03` | `FragDamage / Radius / Fuse` | `260 / 5.5 m / 3.0 s` | Scales `+10%` per 5 waves to stay viable |
| `BL-CZ-LDT-04` | `MolotovDps / Duration / Radius` | `45/s / 7.0 s / 4.0 m` | Does not damage teammates (`D-005`) |
| `BL-CZ-LDT-05` | `NoiseDecoyRadius / Duration` | `18.0 m / 6.0 s` | Ignored by `SignalHusk` Boss |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player buys same Wall Weapon that is currently Overclock Tier II** | Triggers `RefilledExistingWeapon` — preserves `Tier II` and `AmmoMod`; never downgrades weapon to Tier 0. |
| **Player enters Downed state with two heavy rifles** | Temporarily stows Slot 0/1 and equips fallback `M9 Tact-9mm` (`15/45` downed reserve); restores original Slot 0/1 upon revive. |
| **Player throws Noise Decoy outside NavMesh bounds** | `NavMesh.SamplePosition` clamps lure target within `3.0 m`; if unreachable, decoy still detonates without stranding zombies. |
| **Rapid scroll-wheel spam between Slot 0 and Slot 1** | Input debounced (`0.12s`); swap animation cancels cleanly without corrupting `ActiveSlotIndex` or reload stage. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Weapon Panel (Bottom-Right):** Active weapon name, Overclock badge (`T1/T2/T3` magenta glow), Ammo Mod icon (`Flame/Snowflake/Bolt/ShieldBreak`), large `Mag / Reserve` numerals, secondary stowed weapon silhouette, and compact Frag/Decoy counters.
- **Audio:** Distinct draw/holster Foley per weapon class; metallic pin-pull + beep cadence on `Noise Decoy` that accelerates during final `1.5s`.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `LDT-T01` | Bucket A | `CoopWeaponLoadoutTests`: Buy 2nd weapon, then 3rd weapon | 2nd fills Slot 1; 3rd replaces active slot; `MaxWeaponSlots == 2` |
| `LDT-T02` | Bucket A | `CoopWeaponLoadoutTests`: Buy already-owned Overclock T2 weapon | Ammo refilled to `1.5x` T2 cap; Overclock T2 & AmmoMod preserved |
| `LDT-T03` | Bucket B | PlayMode: Throw `Noise Decoy` near 10 `Shamblers` + 1 `SignalHusk` | All 10 `Shamblers` divert for `6.0s`; `SignalHusk` ignores decoy |
| `LDT-T04` | Bucket C | MPPM 4P: Player swaps weapon while downed & revived | Downed uses `M9`; revived restores exact Slot 0/1 + ammo counts |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`03_Weapon_Loadout_and_Equipment`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/03_Weapon_Loadout_and_Equipment.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `03_Weapon_Loadout_and_Equipment` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `03_Weapon_Loadout_and_Equipment` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `03_Weapon_Loadout_and_Equipment` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `03_Weapon_Loadout_and_Equipment`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `03_Weapon_Loadout_and_Equipment`:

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
