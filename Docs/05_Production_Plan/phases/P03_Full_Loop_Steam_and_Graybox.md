---
doc_id: LS-PLAN-P03
phase_id: P03
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
sprints: S031–S042
days: D061–D084
paid_assets: "0 (Asset-Free — POLYGON Unlock Gate)"
exit_gate: G3
---

# Phase `P03` — Guided Relay Quest, Exfil, Steam P2P, UI & Asset-Free Master (`S031–S042` · `D061–D084`)

> **Exit Gate:** **`G3`** · **Paid Assets:** `0 (Asset-Free — POLYGON Unlock Gate)` · **Sprint Count:** `12` Micro-Sprints (`24` Engineering Days)
> **Phase Mission:** Complete the entire 1-4P match loop with zero paid POLYGON packs: 3-Step Guided Relay Quest, Wave 15+ 90s Exfil Siege & Endless, Dynamic Night/Blackout Lighting, Production HUD, 6-Way Ping Wheel, Steamworks P2P Lobby & Checksum Handshake, MetaProfileStore runtime, Maps 1-2 full 6-zone graybox, Arc-Relay Disruptor, and pass Gate G3 to unlock POLYGON purchase.

---

## 1. Phase Strategic Objectives & Architectural Position

Phase `P03` occupies a critical milestone in Project: Last Signal's **7-Phase, 72-Sprint, 3–6 Month** production architecture. Entering cleanly from **`P02`**, this phase delivers `12` tightly scoped 2-day engineering micro-sprints designed for high-velocity solo/core-team + AI-agent execution while maintaining strict zero-regression discipline across Unity `6000.5.0f1`, `URP 17.5.0`, New Input System (`activeInputHandler: 1`), and Pure C# Domain isolation (`noEngineReferences: true`).

```mermaid
flowchart LR
    In["Entry from P02"] --> Exec["Phase P03: 12 Micro-Sprints<br/>(S031–S042)"]
    Exec --> GateCheckGate {p_gate}<br/>0 Open S0 Defects?
    GateCheck -->|PASS| Out["Unlock P04"]
    GateCheck -->|BLOCKED| Fix["S0 Burn-Down & Re-Audit"]
    Fix --> GateCheck
```

---

## 2. Complete Phase Sprint Roster (`S031–S042`)

| Sprint | Title | Status | Traceability | Core Deliverable Focus |
|---|---|---|---|---|
| [S031](../sprints/S031_Guided_Relay_Quest_State_Machine.md) | Guided 3-Step Relay Quest State Machine (Power -> 3x 20s Node Defenses) | `PLANNED` | `REQ-VIS-002, ADR-006` | Implement Pure C# CoopRelayQuestDomain and networked CoopRelayNodeInteractable for the 100% solo-completable 3... |
| [S032](../sprints/S032_Wave15_Exfil_Siege_and_Endless.md) | Wave 15+ 90s Exfil Siege, Squad Vote, Endless Mode & Victory/Wipe Flow | `PLANNED` | `REQ-VIS-002, REQ-SAV-001, ADR-006` | Implement CoopExfilRadioInteractable unlocking at Wave 15+ post-Relay, 15s squad majority vote (instant in 1P)... |
| [S033](../sprints/S033_Dynamic_Night_and_Blackout_Lighting.md) | Dynamic Cold Night Atmosphere, Power-On Floodlights & Blackout Storm Controller | `PLANNED` | `REQ-ENV-001, REQ-ART-002, ADR-002` | Build CoopLightingController driving smooth URP 17.5.0 lighting, fog, and MaterialPropertyBlock emissive trans... |
| [S034](../sprints/S034_Production_UGUI_HUD_and_Scoreboard.md) | Production UGUI/TMP Co-op HUD, Squad Cards, Timers & Tab Scoreboard | `PLANNED` | `REQ-UI-001, REQ-VIS-001, REQ-PERF-003` | Upgrade CoopZombiesHud from prototype to clean, zero-alloc production UGUI/TMP HUD featuring Wave/Objective he... |
| [S035](../sprints/S035_Six_Way_Tactical_Ping_Wheel.md) | 6-Way Tactical Ping Wheel (Middle Click), World Markers & Audio Callouts | `PLANNED` | `D-008, REQ-UI-001, REQ-ART-003` | Implement mandatory mic-free squad communication: context-smart tap ping + 6-slice radial Ping Wheel (Need Hel... |
| [S036](../sprints/S036_Steamworks_P2P_Transport_and_Lobby.md) | Steamworks SDK, Steam Networking Sockets P2P Relay & Lobby Invites | `PLANNED` | `ADR-001, D-002, REQ-NET-001` | Integrate Steamworks SDK + Steam Networking Sockets NGO Transport adapter for zero-port-forward NAT traversal,... |
| [S037](../sprints/S037_Main_Menu_Lobby_UI_and_Settings.md) | Main Menu, Solo/Co-op Lobby Room, Checksum Handshake & Settings Menu | `PLANNED` | `REQ-VIS-001, REQ-DAT-002, REQ-UI-001` | Build CZ_MainMenu_Lobby.unity with Play Solo, Host/Join Co-op Lobby, Map Selector, Ready-Up toggles, Hardcore ... |
| [S038](../sprints/S038_MetaProfileStore_Armory_and_Accessibility.md) | MetaProfileStore Runtime Integration, Armory Cosmetics & Accessibility Suite | `PLANNED` | `REQ-SAV-001, REQ-DAT-001, REQ-UI-001, ADR-007` | Bind Pure C# MetaProfileStore to live match XP, Weapon Mastery kills/headshots, Map Records, cosmetic-only Arm... |
| [S039](../sprints/S039_Map1_AshCreek_Full_Graybox_and_NavMesh.md) | Map 1 (Ash Creek Relay Station) Full 6-Zone Graybox, NavMesh & POLYGON Anchors | `PLANNED` | `REQ-MAP-001, ADR-003, REQ-ART-001` | Expand CZ_Arena_AshCreek.unity into the complete 140x140m 6-zone kiting arena (Start Outpost, North Depot, Sou... |
| [S040](../sprints/S040_Map2_PineRidgeMill_Full_Graybox.md) | Map 2 (Pine Ridge Logging Mill) Full 6-Zone Graybox, Sawmill Trap & NavMesh | `PLANNED` | `REQ-MAP-001, ADR-003` | Author the complete 150x150m 6-zone graybox for CZ_Arena_PineRidgeMill.unity (Gatehouse, Drying Hangar, 14m Ri... |
| [S041](../sprints/S041_Wonder_Weapon1_and_Balance_Pass.md) | Wonder Weapon 1 (Arc-Relay Disruptor) Chain-Arc Combat & BL-CZ W1-W25 Balance | `PLANNED` | `REQ-VIS-003, REQ-GOV-002, BL-CZ-WPN` | Implement Wonder Weapon 1 (wpn_arc_disruptor: 140 base dmg, 4-target cyan chain-arc, 1.2s stun, Overclock T1-T... |
| [S042](../sprints/S042_Internal_4P_Full_Match_and_G3_Signoff.md) | Internal 4P Full-Match Playtest & Gate G3 Asset-Free Master Sign-Off (POLYGON Unlock) | `PLANNED` | `ADR-012, REQ-QA-001, REQ-VIS-001, REQ-VIS-002` | Conduct rigorous internal 1P Solo & 4P Steam P2P full-match playtests (Wave 1 -> Power -> 3 Relays -> Wave 15+... |

---

## 3. Phase Engineering Architecture & Technical Guardrails

1. **Asset-Free-First Compliance (`ADR-012`):** STRICT ZERO PAID ASSETS — No Synty POLYGON packs may be purchased or referenced until Gate G3 passes.
2. **Domain & Assembly Hygiene (`REQ-ARC-001`):** `LastSignal.CoopZombies.Domain` remains 100% engine-free (`noEngineReferences: true`), passing `.NET 9` `CzDomainVerify` after every single sprint in `P03`.
3. **Zero-Allocation Hot Paths (`REQ-PERF-003`):** Every runtime feature added in `P03` enforces `0 B/frame` steady-state GC, `NonAlloc` physics queries, and FIFO object pools (`24` limbs, `64` decals).
4. **Honest Evidence Segregation (`REQ-GOV-001`):** Offline static/domain checks (Bucket A), Unity Editor EditMode/PlayMode (Bucket B), Unity 6 MPPM 4P (Bucket C), and Windows DX11/DX12 Standalone profiling (Bucket D) are logged separately in `Docs/06_Implementation_Records/`.

---

## 4. Gate `G3` Exit Criteria & Verification Matrix

| Gate Criterion | Verification Bucket | Quantitative Pass Threshold | Blocker Severity if Failed |
|---|---|---|---|
| **All `12` Phase Sprints Completed** | All Buckets | `100%` of `S031–S042` marked `COMPLETED` with handoff records | `S0` (Gate Blocked) |
| **Static Boundary & Input Audits** | Bucket A | `cz-s001` (`PASS`) + `cz-s002` (`PASS`) + `0` orphan `.meta` | `S0` (Gate Blocked) |
| **Pure C# Domain Test Suite** | Bucket A & B | `100% PASS` in `.NET 9` & Unity EditMode TestRunner | `S0` (Gate Blocked) |
| **Live Runtime / Multiplayer / Perf Proof** | Bucket B / C / D | Zero crashes, zero softlocks, zero double-spends, target FPS/bandwidth met | `S0` (Gate Blocked) |
| **Documentation & Balance Sync (`REQ-GOV-002`)** | Governance | `BalanceCatalog.cs`, `14_Balance_Catalog_BL_CZ.md` & Traceability 100% synced | `S1` (Must Resolve) |

---

## 5. Phase Risk Register & Contingency Plan

| Risk | Probability / Impact | Mitigation Built into `P03` |
|---|---|---|
| Sprint velocity slips on complex Unity/NGO/URP integration | Medium / Medium | 2-day micro-sprint granularity isolates blockers immediately; `11_Capacity_Reserve_Template.md` absorbs `15%` buffer. |
| Subtle regression in earlier phase functionality | Medium / High | Mandatory Bucket A + regression test execution at the end of every sprint (`WP-06`). |
| Unverified assumptions carried into Gate `G3` | Low / High | Gate `G3` requires a signed `07_Phase_Gate_Template.md` receipt with actual log transcripts (`REQ-GOV-001`). |

---

## 6. Phase Closure & Handoff to `P04`

Upon signing Gate `G3`:
1. Tag Git milestone `gate-g3-p03` on the verified commit.
2. Archive Gate `G3` receipt under `Docs/06_Implementation_Records/Gate_G3/`.
3. Update `00_MASTER_PLAN.md` and `01_SPRINT_INDEX.md` to activate `P04`.
---

## Deep Engineering Implementation Appendix (`P03_Full_Loop_Steam_and_Graybox`)

> **Scope:** Production-level engineering reference extending `05_Production_Plan/phases/P03_Full_Loop_Steam_and_Graybox.md` (`Phase Blueprint`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `P03_Full_Loop_Steam_and_Graybox` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `P03_Full_Loop_Steam_and_Graybox` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `P03_Full_Loop_Steam_and_Graybox` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `P03_Full_Loop_Steam_and_Graybox`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `P03_Full_Loop_Steam_and_Graybox`:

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
