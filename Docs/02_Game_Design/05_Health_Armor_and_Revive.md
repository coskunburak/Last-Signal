---
doc_id: LS-DOC-09
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: IMPLEMENTED_DOMAIN_V4
implementation_status: IMPLEMENTED_DOMAIN_S001 / BLEED_ARMOR_S017 / NETWORKED_REVIVE_S028
traceability: [REQ-SUR-001, REQ-VIS-002, REQ-VIS-004, ADR-009]
target_sprints: [S001, S017, S028]
---

# Health Regeneration, Armor Plates, Tactical Bleeding & 45s Downed/Revive System

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the three-layer combat survivability stack (HP + 50% melee-absorbing Armor Plates + Tactical Bleeding), the 45-second Downed bleedout state with 15s grace + 10s Perk Decay (`REQ-SUR-001`), Solo Self-Revive parity (`REQ-VIS-002`), and Spectator-to-Intermission respawn (`REQ-VIS-004`).

---

## 1. Three-Layer Combat Survivability Stack

| Layer | Range / Capacity | Mitigation & Recovery Mechanics |
|---|---|---|
| **1. Health (`HP`)** | Base `100 HP` (`175 HP` with `VanguardRig`) | Auto-regenerates at **`20 HP/s`** after **`4.5 s`** without taking damage (`3.0 s` with `FieldMedic`), provided player is not actively Bleeding. |
| **2. Armor Plates (`AP`)** | `0 – 100 AP` (Displayed as 2 plates × `50 AP`) | While `AP > 0`, absorbs **`50%`** of all incoming zombie melee damage (`DamageToHP = Raw * 0.5`, `DamageToAP = Raw * 0.5`) AND blocks **Tactical Bleeding** procs. Replenished via zombie plate drops (`+25 AP`) or Overclock Bench (`50 Salvage` for full `100 AP`). |
| **3. Tactical Bleeding (`S017`)** | Binary debuff (`-2 HP/s`) | Triggered only when `AP == 0` by `Runner` (`15%`), `Stalker` (`20%`), `ArmoredRiot` (`10%`), `Howler` (`5%`), or `SignalHusk` (`25%`). Halts natural HP regeneration until closed via `[H]` Bandage (`1.5 s` hold, infinite bandages, slows walk to `0.5x`). |

### 1.1 Exact Damage Resolution Formula
For an incoming attack with raw damage $D_{\text{raw}}$:
$$\text{If } AP > 0: \quad D_{\text{ap}} = \min\big(AP, \; 0.5 \cdot D_{\text{raw}}\big), \quad D_{\text{hp}} = D_{\text{raw}} - D_{\text{ap}}$$
$$\text{If } AP = 0: \quad D_{\text{hp}} = D_{\text{raw}}, \quad P(\text{Bleed}) = P_{\text{archetype}}$$

---

## 2. `45s` Downed State, Perk Decay & Revive Timeline (`REQ-SUR-001`)

```mermaid
gantt
    title 45-Second Downed Bleedout & Perk Decay Timeline
    dateFormat X
    axisFormat %Ss
    section Bleedout
    Grace Window (0 Perks Lost) :active, 0, 15
    Perk Decay #1 (-1 Perk at 15s) :crit, 15, 25
    Perk Decay #2 (-1 Perk at 25s) :crit, 25, 35
    Perk Decay #3 (-1 Perk at 35s) :crit, 35, 45
    section Bleedout End
    Death -> Spectator until Next Wave :milestone, 45, 45
```

1. **Entering Downed State (`HP <= 0`):**
   - Player collapses to crawl stance (`1.1 m/s`), automatically switches to fallback `M9 Tact-9mm` (`15/45` reserve), and starts a **`45.0 s`** bleedout timer.
   - Tactical Bleeding clears automatically upon entering Downed.
2. **Gradual Perk Decay (`PlayerMatchLedger.AdvanceDownedDecay`):**
   - **`0 s – 14.9 s` (Grace Period):** `0` Perks lost — creates intense co-op rescue urgency!
   - **`15.0 s`, `25.0 s`, `35.0 s`:** Loses `1` Perk (LIFO order, newest first) every **`10.0 s`** after grace expires (`DownedGraceBeforeDecaySeconds = 15f`, `DownedPerkDecayIntervalSeconds = 10f`).
3. **Teammate Revive (`E` Hold):**
   - Standard duration **`4.0 s`**; **`2.0 s`** if reviver owns `FieldMedic` (`0.5x`).
   - While being actively revived, the downed player's bleedout timer **pauses** (prevents bleeding out at `98%` revive progress).
   - Completion grants revived player full HP, `0 AP`, **`1.5 s` post-revive invulnerability** (zombies briefly de-aggro), and awards reviver **`+150 SP`**.
4. **Solo Self-Revive (`REQ-VIS-002`):**
   - In 1P Solo, player starts with **`1` Self-Revive** charge and can craft up to `2` additional charges at the Overclock Bench (`150 Salvage` each; max `3` total per match).
   - When `HP == 0` in Solo, player drops to Downed, zombies disperse `6 m` for `5s`, and player holds `E` for `4.0 s` to self-revive (retaining Perks within the `15s` grace window).
5. **Bleedout → Spectator → Next-Wave Respawn (`REQ-VIS-004`):**
   - If `45.0 s` expires, player dies, loses remaining Perks, and enters free-orbit/teammate Spectator Camera.
   - When the surviving squad clears the active wave (`Intermission`), all dead players respawn at the nearest active zone spawn with `M9 Tact-9mm` (`15/120`), `100 HP`, `0 AP`, and `500 SP` floor (never losing earned SP above `500`).
   - If ALL living players are simultaneously Downed/Dead (with `0` active Solo Self-Revives), match transitions immediately to `SquadWipe`.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public enum PlayerVitalState : byte { Alive, Downed, DeadSpectator }

    public sealed partial class PlayerMatchLedger
    {
        public PlayerVitalState VitalState { get; private set; }
        public float CurrentHp { get; private set; }
        public float MaxHp => HasPerk(PerkType.VanguardRig) ? 175f : 100f;
        public float CurrentArmor { get; private set; }
        public bool IsBleeding { get; private set; }
        public float DownedElapsedSeconds { get; private set; }
        public int SelfReviveCharges { get; private set; }

        public int AdvanceDownedDecay(float deltaSeconds, bool isBeingRevived);
        public void ApplyZombieHit(float rawDamage, float bleedChance, System.Random rng);
        public void CompleteRevive();
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `PlayerMatchLedger.cs (CoopEconomyEscrow.cs)` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPlayerHealthController.cs / CoopReviveController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Audio/ProductionAudio.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopEconomyEscrowTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Authoritative Vitals & Revive Sync (`S028`)
- **Host Authority:** Only Host applies damage, armor mitigation, bleed rolls, downed timers, and Perk decay.
- **State Replication:** `PlayerVitalState`, quantized `HP` (`0–255`), `AP` (`0–100`), `IsBleeding` flag, `DownedRemainingSeconds`, and `ReviveProgress01` sync via `NetworkVariable` + `CoopSnapshotCodec` player flags byte (`Bit0:Downed`, `Bit1:Bleeding`, `Bit2:BeingRevived`).
- **Multi-Reviver Arbitration:** If two teammates hold `E` on the same downed player, Host accepts the first reviver (or speeds up by `1.25x` max) and awards `+150 SP` to the primary reviver without double-paying.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-SUR-01` | `BaseMaxHp / VanguardRigMaxHp` | `100 / 175 HP` | `VanguardRig` costs `2500 SP` |
| `BL-CZ-SUR-02` | `HpRegenDelay / FieldMedicDelay` | `4.5 s / 3.0 s` | Rate `20 HP/s` |
| `BL-CZ-SUR-03` | `ArmorMax / MeleeMitigation` | `100 AP / 50%` | Blocks bleed procs while `AP > 0` |
| `BL-CZ-SUR-04` | `BleedDps / BandageDuration` | `-2 HP/s / 1.5 s` | Hold `[H]` to stop bleeding |
| `BL-CZ-SUR-05` | `DownedBleedoutDuration` | `45.0 s` | Pauses while actively revived |
| `BL-CZ-SUR-06` | `DownedGrace / DecayInterval` | `15.0 s / 10.0 s` | `0` Perks lost in first `15s` (`REQ-SUR-001`) |
| `BL-CZ-SUR-07` | `ReviveDuration / FieldMedic` | `4.0 s / 2.0 s` | `+150 SP` reward + `1.5s` invuln |
| `BL-CZ-SUR-08` | `SoloSelfReviveStart / Max / Cost` | `1 / 3 / 150 Salvage` | Solo parity (`REQ-VIS-002`) |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Last alive player gets downed while reviving another downed player** | Both players are now Downed simultaneously → immediate `SquadWipe` (no deadlock waiting 45s). |
| **Downed player disconnects before bleeding out** | Host removes slot from active squad; re-evaluates `SquadWipe` against remaining connected players (`REQ-NET-002`). |
| **Player loses `VanguardRig` during Perk Decay, then gets revived** | Revived player returns with `100/100 HP` (correctly clamped to new `MaxHp` without `VanguardRig`). |
| **Player takes damage at `0.1s` before Bandage finishes** | Bandage does NOT reset on non-lethal damage, allowing clutch mid-kite bandaging, unless player releases `[H]` or sprints. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **HUD Vitals (Bottom-Left):** Clean HP bar (white → red `< 35%`), cyan 2-segment Armor bar above HP, pulsing crimson bleed drop icon with `[H] Bandage` hint, and Squad Member cards showing teammate HP, SP, and urgent pulsing `45s` Downed rings + world-space directional indicator.
- **Audio:** Muffled low-pass heartbeat when `< 30% HP` or Downed; crisp medical injector hiss on revive completion; armor plate crack audio when `AP` hits `0`.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `SUR-T01` | Bucket A | `CoopEconomyEscrowTests`: Advance Downed `14.9s`, `15.1s`, `25.1s`, `35.1s` | Perks lost: `0`, `1`, `2`, `3` (`REQ-SUR-001`) |
| `SUR-T02` | Bucket A | `CoopEconomyEscrowTests`: Hit with `40` raw damage at `50 AP` | `HP` reduced by `20`, `AP` reduced by `20`, `IsBleeding == false` |
| `SUR-T03` | Bucket B | PlayMode (1P Solo): Reach `0 HP` with `1` Self-Revive | Zombies disperse; `4.0s` self-revive succeeds; `0` charges left |
| `SUR-T04` | Bucket C | MPPM 4P: Revive downed teammate at `43.0s` elapsed | Bleedout pauses during `4.0s` revive; teammate lives; reviver gets `+150 SP` |
| `SUR-T05` | Bucket C | MPPM 4P: Let 1 player bleed out; clear wave | Dead player spectates, then respawns on `Intermission` with `M9 Tact-9mm` |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`05_Health_Armor_and_Revive`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/05_Health_Armor_and_Revive.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `05_Health_Armor_and_Revive` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `05_Health_Armor_and_Revive` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `05_Health_Armor_and_Revive` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `05_Health_Armor_and_Revive`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `05_Health_Armor_and_Revive`:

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
