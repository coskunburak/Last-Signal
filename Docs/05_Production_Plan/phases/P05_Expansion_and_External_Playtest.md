---
doc_id: LS-PLAN-P05
phase_id: P05
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
sprints: S055–S064
days: D109–D128
paid_assets: "Included"
exit_gate: G5
---

# Phase `P05` — Arsenal Expansion, Secret Easter Egg, TR/EN & External Playtest (`S055–S064` · `D109–D128`)

> **Exit Gate:** **`G5`** · **Paid Assets:** `Included` · **Sprint Count:** `10` Micro-Sprints (`20` Engineering Days)
> **Phase Mission:** Expand arsenal with 6 additional firearms + 2nd Wonder Weapon (Acoustic Pulse Cannon), build Layer B Secret Hardcore Easter Egg (6-perk unlock), complete TR/EN localization, Steam Achievements & Cloud Sync, run 15-30 player external playtest, execute 2-hour Windows 4P continuous soak, and ship Public Steam Demo.

---

## 1. Phase Strategic Objectives & Architectural Position

Phase `P05` occupies a critical milestone in Project: Last Signal's **7-Phase, 72-Sprint, 3–6 Month** production architecture. Entering cleanly from **`P04`**, this phase delivers `10` tightly scoped 2-day engineering micro-sprints designed for high-velocity solo/core-team + AI-agent execution while maintaining strict zero-regression discipline across Unity `6000.5.0f1`, `URP 17.5.0`, New Input System (`activeInputHandler: 1`), and Pure C# Domain isolation (`noEngineReferences: true`).

```mermaid
flowchart LR
    In["Entry from P04"] --> Exec["Phase P05: 10 Micro-Sprints<br/>(S055–S064)"]
    Exec --> GateCheckGate {p_gate}<br/>0 Open S0 Defects?
    GateCheck -->|PASS| Out["Unlock P06"]
    GateCheck -->|BLOCKED| Fix["S0 Burn-Down & Re-Audit"]
    Fix --> GateCheck
```

---

## 2. Complete Phase Sprint Roster (`S055–S064`)

| Sprint | Title | Status | Traceability | Core Deliverable Focus |
|---|---|---|---|---|
| [S055](../sprints/S055_Arsenal_Expansion_Batch_A.md) | Arsenal Expansion Batch A (Vector-9PDW, Auto-12, AK-762) | `PLANNED` | `BL-CZ-WPN, REQ-GOV-002, REQ-ART-001` | Add 3 new production firearms to BalanceCatalog, CoopPolygonThemeCatalog, Supply Box/Wall Buy tables, and Armo... |
| [S056](../sprints/S056_Arsenal_Expansion_Batch_B.md) | Arsenal Expansion Batch B (Burst-BR3, Bolt-308, LMG-249) & Pool Tuning | `PLANNED` | `BL-CZ-WPN, REQ-GOV-002, REQ-VIS-003` | Add final 3 standard firearms (Burst-BR3 3-round burst, Bolt-308 3.2x headshot sniper with penetration, LMG-24... |
| [S057](../sprints/S057_Wonder_Weapon2_Acoustic_Pulse_Cannon.md) | Wonder Weapon 2 (Acoustic Pulse Cannon) Shockwave, Armor Shred & Quest Drop | `PLANNED` | `BL-CZ-WPN, REQ-CMB-002, REQ-PERF-003` | Implement the 2nd Wonder Weapon (wpn_acoustic_pulse: 185 dmg, 8/48 ammo, radial acoustic shockwave that shatte... |
| [S058](../sprints/S058_Secret_Hardcore_Easter_Egg_Layer_B.md) | Secret Hardcore Easter Egg (Frequency Clues, Ammo Mod Puzzle & 6-Perk Unlock) | `PLANNED` | `REQ-VIS-002, REQ-SAV-001, ADR-006` | Build Layer B unguided Secret Easter Egg across all 3 arenas: hidden shortwave frequency clues, Ammo Mod reson... |
| [S059](../sprints/S059_Localization_TR_EN_and_Font_Audit.md) | Full Turkish & English Localization (TR/EN), TMP Font Fallbacks & Subtitles | `PLANNED` | `REQ-UI-001, REQ-DAT-002` | Install Unity Localization, extract 100% of UI, HUD, station prompts, weapon/perk names, directional subtitles... |
| [S060](../sprints/S060_Steam_Achievements_Cloud_and_Presence.md) | Steam Achievements, Steam Cloud MetaProfileStore Sync & Rich Presence | `PLANNED` | `REQ-SAV-001, D-007` | Implement 20+ Steam Achievements (First Exfil, All 3 Maps Exfil, Wave 25 Endless, Master Crawler, Secret Easte... |
| [S061](../sprints/S061_Telemetry_CrashDump_and_Playtest_Build.md) | Playtest Telemetry, Crash Evidence Pipeline & Closed Beta Steam Depot | `PLANNED` | `REQ-GOV-001, REQ-QA-001` | Integrate opt-in anonymized playtest telemetry (wave deaths, door open times, weapon usage, Exfil rate, frame-... |
| [S062](../sprints/S062_External_15_30P_Closed_Playtest.md) | External 15-30 Player Closed Playtest Execution & Funnel Data Collection | `PLANNED` | `REQ-VIS-001, REQ-VIS-002, REQ-NET-001` | Run structured 5-7 day closed external playtest with 15-30 real players across 1P Solo and 2-4P Steam P2P sess... |
| [S063](../sprints/S063_Playtest_Bug_Triage_and_Balance_Iteration.md) | Playtest P0/P1 Bug Burn-Down, Weapon/Wave Balance Iteration & UX Polish | `PLANNED` | `REQ-GOV-002, REQ-QA-001, BL-CZ-*` | Resolve 100% of S0/S1 bugs uncovered during external playtest, apply data-driven BalanceCatalog refinements (w... |
| [S064](../sprints/S064_Two_Hour_Windows_Soak_and_G5_Demo.md) | 2-Hour Windows 4P Continuous Soak, Public Steam Demo & Gate G5 Sign-Off | `PLANNED` | `REQ-PERF-001, REQ-PERF-003, REQ-QA-001, D-007` | Execute mandatory 2-hour uninterrupted Windows DX11/DX12 4P Steam P2P soak test verifying p95 <= 16.67 ms and ... |

---

## 3. Phase Engineering Architecture & Technical Guardrails

1. **Asset-Free-First Compliance (`ADR-012`):** Synty POLYGON unlocked post-G3; all visual swaps execute cleanly via CoopPolygonThemeCatalog.asset with zero C# breakage.
2. **Domain & Assembly Hygiene (`REQ-ARC-001`):** `LastSignal.CoopZombies.Domain` remains 100% engine-free (`noEngineReferences: true`), passing `.NET 9` `CzDomainVerify` after every single sprint in `P05`.
3. **Zero-Allocation Hot Paths (`REQ-PERF-003`):** Every runtime feature added in `P05` enforces `0 B/frame` steady-state GC, `NonAlloc` physics queries, and FIFO object pools (`24` limbs, `64` decals).
4. **Honest Evidence Segregation (`REQ-GOV-001`):** Offline static/domain checks (Bucket A), Unity Editor EditMode/PlayMode (Bucket B), Unity 6 MPPM 4P (Bucket C), and Windows DX11/DX12 Standalone profiling (Bucket D) are logged separately in `Docs/06_Implementation_Records/`.

---

## 4. Gate `G5` Exit Criteria & Verification Matrix

| Gate Criterion | Verification Bucket | Quantitative Pass Threshold | Blocker Severity if Failed |
|---|---|---|---|
| **All `10` Phase Sprints Completed** | All Buckets | `100%` of `S055–S064` marked `COMPLETED` with handoff records | `S0` (Gate Blocked) |
| **Static Boundary & Input Audits** | Bucket A | `cz-s001` (`PASS`) + `cz-s002` (`PASS`) + `0` orphan `.meta` | `S0` (Gate Blocked) |
| **Pure C# Domain Test Suite** | Bucket A & B | `100% PASS` in `.NET 9` & Unity EditMode TestRunner | `S0` (Gate Blocked) |
| **Live Runtime / Multiplayer / Perf Proof** | Bucket B / C / D | Zero crashes, zero softlocks, zero double-spends, target FPS/bandwidth met | `S0` (Gate Blocked) |
| **Documentation & Balance Sync (`REQ-GOV-002`)** | Governance | `BalanceCatalog.cs`, `14_Balance_Catalog_BL_CZ.md` & Traceability 100% synced | `S1` (Must Resolve) |

---

## 5. Phase Risk Register & Contingency Plan

| Risk | Probability / Impact | Mitigation Built into `P05` |
|---|---|---|
| Sprint velocity slips on complex Unity/NGO/URP integration | Medium / Medium | 2-day micro-sprint granularity isolates blockers immediately; `11_Capacity_Reserve_Template.md` absorbs `15%` buffer. |
| Subtle regression in earlier phase functionality | Medium / High | Mandatory Bucket A + regression test execution at the end of every sprint (`WP-06`). |
| Unverified assumptions carried into Gate `G5` | Low / High | Gate `G5` requires a signed `07_Phase_Gate_Template.md` receipt with actual log transcripts (`REQ-GOV-001`). |

---

## 6. Phase Closure & Handoff to `P06`

Upon signing Gate `G5`:
1. Tag Git milestone `gate-g5-p05` on the verified commit.
2. Archive Gate `G5` receipt under `Docs/06_Implementation_Records/Gate_G5/`.
3. Update `00_MASTER_PLAN.md` and `01_SPRINT_INDEX.md` to activate `P06`.
---

## Deep Engineering Implementation Appendix (`P05_Expansion_and_External_Playtest`)

> **Scope:** Production-level engineering reference extending `05_Production_Plan/phases/P05_Expansion_and_External_Playtest.md` (`Phase Blueprint`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `P05_Expansion_and_External_Playtest` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `P05_Expansion_and_External_Playtest` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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
- **Master Architecture Constitution:** [01_Decisions_and_Scope.md](../../01_Governance_and_Vision/01_Decisions_and_Scope.md) (`ADR-001..012`, `D-001..D-008`)
- **Requirements Traceability:** [03_Requirements_Traceability.md](../../01_Governance_and_Vision/03_Requirements_Traceability.md) (`REQ-*` → Code → `S001–S072` → `G0–G6`)
- **Single Source of Balance Truth:** [14_Balance_Catalog_BL_CZ.md](../../02_Game_Design/14_Balance_Catalog_BL_CZ.md) (`BL-CZ-*` ↔ `BalanceCatalog.cs`)
- **72-Sprint Execution Plan:** [00_MASTER_PLAN.md](../00_MASTER_PLAN.md) & [01_SPRINT_INDEX.md](../01_SPRINT_INDEX.md)
- **Empirical Evidence Archive:** `06_Implementation_Records/` (`S001`, `S002`, `URP_Baseline` JSON audits)
---

### A.5 Detailed Production Execution Protocol & Gate Alignment (`G0` – `G6`)

To guarantee that `P05_Expansion_and_External_Playtest` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `P05_Expansion_and_External_Playtest`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `P05_Expansion_and_External_Playtest`:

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
