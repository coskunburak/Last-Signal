---
doc_id: LS-PLAN-P01
phase_id: P01
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
sprints: S005–S018
days: D009–D036
paid_assets: "0 (Asset-Free)"
exit_gate: G1
---

# Phase `P01` — Hybrid Combat, 5-Stage Reload, Zombie AI & Arena Stations (`S005–S018` · `D009–D036`)

> **Exit Gate:** **`G1`** · **Paid Assets:** `0 (Asset-Free)` · **Sprint Count:** `14` Micro-Sprints (`28` Engineering Days)
> **Phase Mission:** Bridge all 91 modular LastSignal.Runtime scripts (WeaponController, 5-stage reload, MeleeAttackResolver, ProductionAudio, ZombieController, OpenFracture dismemberment) into Co-op Zombies, deliver all 6 infected archetypes, fair horde rules, 6 Field Perks, Overclock T1-T3, Supply Box, and 5 Power-Ups for full 1P Solo sign-off.

---

## 1. Phase Strategic Objectives & Architectural Position

Phase `P01` occupies a critical milestone in Project: Last Signal's **7-Phase, 72-Sprint, 3–6 Month** production architecture. Entering cleanly from **`P00`**, this phase delivers `14` tightly scoped 2-day engineering micro-sprints designed for high-velocity solo/core-team + AI-agent execution while maintaining strict zero-regression discipline across Unity `6000.5.0f1`, `URP 17.5.0`, New Input System (`activeInputHandler: 1`), and Pure C# Domain isolation (`noEngineReferences: true`).

```mermaid
flowchart LR
    In["Entry from P00"] --> Exec["Phase P01: 14 Micro-Sprints<br/>(S005–S018)"]
    Exec --> GateCheckGate {p_gate}<br/>0 Open S0 Defects?
    GateCheck -->|PASS| Out["Unlock P02"]
    GateCheck -->|BLOCKED| Fix["S0 Burn-Down & Re-Audit"]
    Fix --> GateCheck
```

---

## 2. Complete Phase Sprint Roster (`S005–S018`)

| Sprint | Title | Status | Traceability | Core Deliverable Focus |
|---|---|---|---|---|
| [S005](../sprints/S005_Hybrid_Combat_Bridge_Adapter.md) | Hybrid Combat Bridge (ICoopWeaponDriver & WeaponRuntimeAdapter) | `PLANNED` | `REQ-CMB-001, REQ-INP-001, ADR-008` | Connect CoopPlayerController and CoopWeaponLoadout to modular LastSignal.Runtime/Combat (WeaponController, Pla... |
| [S006](../sprints/S006_Five_Stage_Mechanical_Reload.md) | 5-Stage Interruptible Mechanical Reload & QuickHands Parity | `PLANNED` | `REQ-CMB-001, REQ-PRK-001, ADR-006` | Integrate WeaponRuntimeState 5-stage mechanical reload (ReserveLocked -> MagOut 25% -> MagIn 55% -> Chambered ... |
| [S007](../sprints/S007_Dual_Raycast_Swarm_Grace_and_Ballistics.md) | Dual-Raycast 0.45m Swarm Grace, Ballistics, Recoil & Spread Curves | `PLANNED` | `REQ-CMB-001, REQ-PERF-003` | Implement zero-alloc dual-raycast ballistics (0.0-0.45m eye-origin Swarm Grace + 0.45m-Range ballistic ray usi... |
| [S008](../sprints/S008_MRPoly_ViewModels_and_FirstPersonGrip.md) | MRPoly ViewModels, FirstPersonWeaponGrip & ADS/Sway/Kick Rigging | `PLANNED` | `ADR-004, REQ-ART-001, REQ-CMB-001` | Bind all 6 core MRPoly firearm prefabs and CrowbarLowPoly into CoopPolygonThemeCatalog.WeaponViewModels, integ... |
| [S009](../sprints/S009_Quick_Melee_Crowbar_and_Shove.md) | Quick-Melee (V / CrowbarLowPoly), MeleeAttackResolver & Stamina | `PLANNED` | `D-006, REQ-CMB-001, ADR-005` | Bridge MeleeAttackResolver, MeleeWeaponController, and MeleeWeaponPresenter with CrowbarLowPoly for instant V-... |
| [S010](../sprints/S010_Four_Tier_Hitmarkers_and_Feedback.md) | 4-Tier Dynamic Hitmarkers, Crosshair Bloom & Combat Feedback | `PLANNED` | `REQ-CMB-001, REQ-UI-001` | Implement the 4-tier visual and audio hitmarker system (White Body, Grey Armor Ricochet, Amber Headshot/Weakpo... |
| [S011](../sprints/S011_ProductionAudio_and_Priority_Voice_Bus.md) | ProductionAudio Bridge, WeaponAudioPresenter & Priority Voice Bus | `PLANNED` | `REQ-ART-003, REQ-PERF-003` | Connect Assets/ThirdParty/Audio (FreeWeaponSFX_v1.1, NOX, ZombieHorrorPackageFree, Horror_Music_Pack) into Pro... |
| [S012](../sprints/S012_Zero_Alloc_VFX_and_Casing_Pools.md) | Zero-Alloc CosmeticCasingPool, Muzzle Flash, Tracers & Blood VFX | `PLANNED` | `REQ-PERF-003, REQ-UI-001` | Pre-warm strict FIFO object pools for bullet casings (48), muzzle flashes/tracers (24), spark bursts (32), blo... |
| [S013](../sprints/S013_Hybrid_Zombie_AI_Bridge.md) | Hybrid Zombie AI Bridge (CoopZombieAgent <-> ZombieController & NavMesh) | `PLANNED` | `REQ-AI-001, ADR-008, REQ-PERF-003` | Bridge LastSignal.Runtime/AI (ZombieController, ZombieNavigation, ZombieHealth, ZombieAudioPresenter) and Zomb... |
| [S014](../sprints/S014_OpenFracture_Dismemberment_and_Crawlers.md) | OpenFracture Limb Dismemberment, Head-Pop & Deliberate Crawler Conversion | `PLANNED` | `REQ-CMB-002, REQ-UI-001, REQ-PERF-003` | Integrate ZombieDismemberment (OpenFracture) with per-zone hitboxes (Head, Arms, Legs), 45% leg-HP threshold c... |
| [S015](../sprints/S015_Six_Infected_Archetypes_Full_Suite.md) | Six Infected Archetypes (Shambler, Runner, Howler, ArmoredRiot, Stalker, SignalHusk) | `PLANNED` | `BL-CZ-AI, REQ-ART-003, REQ-AI-001` | Implement all 6 infected archetypes with distinct stats, animations, counterplay mechanics, and audio cues: Sh... |
| [S016](../sprints/S016_Fair_Horde_Rules_and_Noise_Decoy.md) | Fair Horde Arbitration (0.25s Attack Token, Stranded Re-Queue, 8m Guard, Noise Decoy) | `PLANNED` | `REQ-AI-002, REQ-AI-003, REQ-AI-004` | Implement ZombieAttackTokenArbitrator (0.25s per-player hit gate), >45m/12s stranded zombie HP-preserving re-q... |
| [S017](../sprints/S017_Arena_Stations_Perks_Overclock_and_Bleed.md) | Arena Stations: Barricades, Power Grid, 6 Field Perks, Overclock T1-T3, Ammo Mods & Armor/Bleed | `PLANNED` | `REQ-INT-001, REQ-ECO-001, REQ-PRK-001, REQ-SUR-001` | Complete all 1P interactive arena stations: Window Barricades (F, 150 SP/wave cap), Facility Power Generator (... |
| [S018](../sprints/S018_Supply_Box_PowerUps_and_G1_Signoff.md) | Mystery Supply Box Relocation, 5 Power-Up Pity Pool & Gate G1 1P Solo Sign-Off | `PLANNED` | `REQ-ECO-002, REQ-VIS-003, REQ-QA-001` | Implement Mystery Supply Box cycling/claim/relocation (5-8 uses), the 5 squad Power-Up orbs backed by a shuffl... |

---

## 3. Phase Engineering Architecture & Technical Guardrails

1. **Asset-Free-First Compliance (`ADR-012`):** STRICT ZERO PAID ASSETS — No Synty POLYGON packs may be purchased or referenced until Gate G3 passes.
2. **Domain & Assembly Hygiene (`REQ-ARC-001`):** `LastSignal.CoopZombies.Domain` remains 100% engine-free (`noEngineReferences: true`), passing `.NET 9` `CzDomainVerify` after every single sprint in `P01`.
3. **Zero-Allocation Hot Paths (`REQ-PERF-003`):** Every runtime feature added in `P01` enforces `0 B/frame` steady-state GC, `NonAlloc` physics queries, and FIFO object pools (`24` limbs, `64` decals).
4. **Honest Evidence Segregation (`REQ-GOV-001`):** Offline static/domain checks (Bucket A), Unity Editor EditMode/PlayMode (Bucket B), Unity 6 MPPM 4P (Bucket C), and Windows DX11/DX12 Standalone profiling (Bucket D) are logged separately in `Docs/06_Implementation_Records/`.

---

## 4. Gate `G1` Exit Criteria & Verification Matrix

| Gate Criterion | Verification Bucket | Quantitative Pass Threshold | Blocker Severity if Failed |
|---|---|---|---|
| **All `14` Phase Sprints Completed** | All Buckets | `100%` of `S005–S018` marked `COMPLETED` with handoff records | `S0` (Gate Blocked) |
| **Static Boundary & Input Audits** | Bucket A | `cz-s001` (`PASS`) + `cz-s002` (`PASS`) + `0` orphan `.meta` | `S0` (Gate Blocked) |
| **Pure C# Domain Test Suite** | Bucket A & B | `100% PASS` in `.NET 9` & Unity EditMode TestRunner | `S0` (Gate Blocked) |
| **Live Runtime / Multiplayer / Perf Proof** | Bucket B / C / D | Zero crashes, zero softlocks, zero double-spends, target FPS/bandwidth met | `S0` (Gate Blocked) |
| **Documentation & Balance Sync (`REQ-GOV-002`)** | Governance | `BalanceCatalog.cs`, `14_Balance_Catalog_BL_CZ.md` & Traceability 100% synced | `S1` (Must Resolve) |

---

## 5. Phase Risk Register & Contingency Plan

| Risk | Probability / Impact | Mitigation Built into `P01` |
|---|---|---|
| Sprint velocity slips on complex Unity/NGO/URP integration | Medium / Medium | 2-day micro-sprint granularity isolates blockers immediately; `11_Capacity_Reserve_Template.md` absorbs `15%` buffer. |
| Subtle regression in earlier phase functionality | Medium / High | Mandatory Bucket A + regression test execution at the end of every sprint (`WP-06`). |
| Unverified assumptions carried into Gate `G1` | Low / High | Gate `G1` requires a signed `07_Phase_Gate_Template.md` receipt with actual log transcripts (`REQ-GOV-001`). |

---

## 6. Phase Closure & Handoff to `P02`

Upon signing Gate `G1`:
1. Tag Git milestone `gate-g1-p01` on the verified commit.
2. Archive Gate `G1` receipt under `Docs/06_Implementation_Records/Gate_G1/`.
3. Update `00_MASTER_PLAN.md` and `01_SPRINT_INDEX.md` to activate `P02`.
---

## Deep Engineering Implementation Appendix (`P01_Combat_AI_and_Stations`)

> **Scope:** Production-level engineering reference extending `05_Production_Plan/phases/P01_Combat_AI_and_Stations.md` (`Phase Blueprint`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `P01_Combat_AI_and_Stations` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `P01_Combat_AI_and_Stations` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `P01_Combat_AI_and_Stations` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `P01_Combat_AI_and_Stations`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `P01_Combat_AI_and_Stations`:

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
