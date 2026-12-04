---
doc_id: LS-DOC-13
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: MAP1_PROTOTYPE_S002_V4
implementation_status: MAP1_BASE_S002 / MAPS1_2_GRAYBOX_S039_S040 / POLYGON_ALL3_S047_S049
traceability: [REQ-MAP-001, REQ-VIS-002, REQ-ART-001, ADR-003]
target_sprints: [S002, S039, S040, S047, S048, S049, S052]
---

# Arena Map Topology, Spatial Engineering Laws & 3-Map Production Blueprints

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the mandatory spatial engineering laws (`REQ-MAP-001`) and full 6-zone topological blueprints for all three single-resident arenas: *Ash Creek Relay Station* (`140×140 m`), *Pine Ridge Logging Mill* (`150×150 m`), and *Blackwater Quarantine Clinic* (`130×130 m`), including `1u = 1m` `CoopPolygonThemeCatalog` swap anchors.

---

## 1. Non-Negotiable Spatial Engineering Laws (`REQ-MAP-001`)

Every arena is audited automatically by `CoopMapTopologyAuditEditorTool.cs` (`S039`) before Gate `G3` and `G4`:
1. **Zero Dead Ends:** Every unlockable zone MUST connect to at least **2 independent traversal paths** (or feature a purchasable `1000 SP` shortcut gate) so a squad is never mathematically trapped by a single doorway.
2. **Minimum Corridor & Doorway Width (`>= 4.5 m`):** Guarantees a player can juke past `Shamblers` and `ArmoredRiot` units using the `0.25 s` attack token (`REQ-AI-002`) without collision wedging.
3. **Primary Kiting ("Train") Courtyards (`10–14 m` diameter):** Every map includes at least two distinct `10–14 m` open rings with central sightline-breaking props so 4 players can split into 2+ independent trains on Waves `20+`.
4. **Interactable Density Standard:** `18–24` exterior barricaded windows, `4–6` Zone Doors (`750–2000 SP`), `1` Main Power Generator (`1500 SP`), `6` Field Perk Machines, `1` Overclock Bench, `3–4` Mystery Supply Box relocation anchors, `3` Relay Quest Nodes, `1` Exfil Radio, and `2–3` Powered Arena Traps (`1000 SP`, `18s` active, `45s` cooldown).
5. **`1u = 1m` Zero-Pivot Anchor Rule:** All graybox walls, doors, windows, and station pedestals in `S039–S040` are authored on a `1.0 m` metric grid with bottom-center pivots so `S047–S049` POLYGON prefab swaps preserve baked NavMesh and collider clearances with zero rework.

---

## 2. Map 1 — *Ash Creek Relay Station* (`CZ_Arena_AshCreek` · `140×140 m`)

**Theme:** Abandoned Pacific Northwest mountain communications outpost in wet night fog.
**Signature Trap:** High-Voltage Perimeter Electric Fence (`1000 SP`, `18s`, kills normal zombies on contact, stuns `SignalHusk`).

```mermaid
flowchart LR
    Z0["Zone 0: Start Outpost (4 Windows)<br/>M9 Spawn · 357 Revolver (750 SP)"] -->|"750 SP"| Z1["Zone 1: North Depot & Market<br/>Compact-45 (1250 SP) · VanguardRig"]
    Z0 -->|"750 SP"| Z2["Zone 2: South Gas & Garage<br/>M870 Pump (1500 SP) · QuickHands"]
    Z1 -->|"1250 SP"| Z3["Zone 3: Central Power Courtyard (14m Ring)<br/>Main Generator (1500 SP) · Overclock · HollowPoint"]
    Z2 -->|"1250 SP"| Z3
    Z3 -->|"1500 SP"| Z4["Zone 4: North Relay & Exfil Pad<br/>Exfil Radio · Electric Trap (1000 SP) · DeadEye"]
    Z4 -.->|"1000 SP Shortcut"| Z1
    Z3 -->|"1500 SP"| Z5["Zone 5: Sublevel Signal Bunker<br/>Supply Box Start · FieldMedic · AR-556 / MK14"]
    Z5 -.->|"1000 SP Shortcut"| Z2
```

- **Production Schedule:** `S002` Playable baseline → `S039` Full 6-zone graybox (`G3`) → `S047` Final POLYGON art + Occlusion Culling (`G4`).

---

## 3. Map 2 — *Pine Ridge Logging Mill* (`CZ_Arena_PineRidgeMill` · `150×150 m`)

**Theme:** Floodlit timber-processing mill beside a cold misty river gorge with elevated catwalks and log yards.
**Signature Trap:** Twin-Blade Sawmill Rip-Saw (`1000 SP`, `18s`, high-gore dismemberment lane across main hangar chokepoint).

| Zone | Area & Role | Key Stations & Wall Buys | Connections |
|---|---|---|---|
| **Zone 0** | Entry Gatehouse (`4` windows) | `357 Revolver` (`750 SP`), `Overdrive` (unpowered) | `750 SP` → Zone 1 / Zone 2 |
| **Zone 1** | Drying Hangar (`5` windows) | `Compact-45` (`1250 SP`), **Twin-Blade Sawmill Trap (`1000 SP`)** | `1250 SP` → Zone 3 |
| **Zone 2** | River Log Yard (`14 m` open kiting ring) | `M870 Pump` (`1500 SP`), `VanguardRig`, Supply Box Anchor 1 | `1250 SP` → Zone 3 |
| **Zone 3** | Boiler House & Turbine Yard | **Main Generator (`1500 SP`)**, **Overclock Bench**, `QuickHands` | `1500 SP` → Zone 4 / Zone 5 |
| **Zone 4** | Underground Drainage Tunnel | `AR-556` (`1750 SP`), `FieldMedic`, Shortcut to Zone 1 (`1000 SP`) | Loop back to Zone 1 |
| **Zone 5** | Watchtower Helipad & Relay Dish | **Exfil Radio**, `MK14 Scout` (`2000 SP`), `DeadEye` + `HollowPoint` | Loop back to Zone 2 (`1000 SP`) |

- **Production Schedule:** `S040` Full 6-zone graybox (`G3`) → `S048` Final POLYGON art + Sawmill VFX (`G4`).

---

## 4. Map 3 — *Blackwater Quarantine Clinic* (`CZ_Arena_BlackwaterClinic` · `130×130 m`)

**Theme:** Claustrophobic night-time field hospital, ambulance bay, underground morgue, and rooftop helipad extraction.
**Signature Trap:** Chemical Decontamination Mist Chamber (`1000 SP`, `20s`, heavy AoE slow + armor-shredding corrosive DoT).

| Zone | Area & Role | Key Stations & Wall Buys | Connections |
|---|---|---|---|
| **Zone 0** | Triage Reception (`4` windows) | `357 Revolver` (`750 SP`), `FieldMedic` | `750 SP` → Zone 1 / Zone 2 |
| **Zone 1** | East & West Clinic Wards | `Compact-45` (`1250 SP`), **Decon Mist Trap (`1000 SP`)**, `QuickHands` | `1250 SP` → Zone 3 |
| **Zone 2** | Ambulance Courtyard (`12 m` kiting ring) | `M870 Pump` (`1500 SP`), `VanguardRig`, Supply Box Anchor 1 | `1250 SP` → Zone 3 |
| **Zone 3** | Underground Morgue & Backup Power | **Main Generator (`1500 SP`)**, **Overclock Bench**, `HollowPoint` | `1500 SP` → Zone 4 / Zone 5 |
| **Zone 4** | Field Tent Infirmary (`12 m` secondary ring) | `AR-556` (`1750 SP`), `Overdrive`, Shortcut to Zone 1 (`1000 SP`) | Loop back to Zone 1 |
| **Zone 5** | Rooftop Helipad & Relay Tower | **Exfil Radio**, `MK14 Scout` (`2000 SP`), `DeadEye` | Dual staircase loop to Zone 2 |

- **Production Schedule:** `S049` Graybox-to-Final POLYGON layout + Occlusion Culling (`G4`).

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    [System.Serializable]
    public struct ArenaZoneDefinition
    {
        public int ZoneId;
        public string ZoneNameKey;
        public bool StartsUnlocked;
        public int[] ConnectedZoneIds;
        public UnityEngine.Transform[] ZombieSpawnNodes;
        public CoopBarricadeInteractable[] WindowBarricades;
    }

    public sealed class ArenaTopologyDescriptor : UnityEngine.MonoBehaviour
    {
        public string MapId; // "map_ash_creek", "map_pine_ridge", "map_blackwater"
        public ArenaZoneDefinition[] Zones;
        public UnityEngine.Transform[] SupplyBoxAnchors;
        public UnityEngine.Transform[] RelayNodeAnchors;
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `BalanceCatalog.cs (ZoneDoorSpecs)` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopPolygonThemeCatalog.cs / CoopSpawnNodeSelector.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `Unity NavMeshSurface + Occlusion Culling` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopMapTopologyAuditEditorTool.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Scene Loading & Zone Unlock Synchronization
- All 4 players load the exact same single-resident scene via `NetworkManager.SceneManager.LoadScene(sceneName, LoadSceneMode.Single)` before `Intermission` begins.
- `UnlockedZonesBitmask` (`uint`, supports up to 32 zones) replicates via `NetworkVariable<uint>`. When Host opens a Zone Door, clients disable the door blocker visual/collider and play the breach animation deterministically.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-MAP-01` | `MinCorridorWidth` | `4.5 m` | Audited automatically (`REQ-MAP-001`) |
| `BL-CZ-MAP-02` | `MinKitingRingDiameter` | `10.0 – 14.0 m` | Supports 2+ simultaneous squad trains |
| `BL-CZ-MAP-03` | `ArenaBoundsExtent` | `<= 160×160 m` | Matches `QuantizedPosition16` (`~4.9 mm` precision) |
| `BL-CZ-MAP-04` | `MaxStaticDrawCalls` | `<= 150 / frame` | Enforced via URP SRP Batcher + Occlusion Culling |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player jumps onto prop trying to break NavMesh** | All non-walkable props use smooth angled top colliders or ceiling clip planes; zombies retain `PathPartial` fallback. |
| **Zone Door opened while player stands inside doorframe** | Door opens outward/upward or disables collider immediately on unlock so players are never pushed out of bounds. |
| **Trap activated while teammate runs through** | Arena traps deal `0` damage to players (`D-005` Friendly Fire OFF) unless Hardcore mutator is active (`20` non-lethal warning shock). |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Zone Entry Toast:** Subtle top-center typography (`CENTRAL POWER COURTYARD`) fades in for `2.5 s` on zone transition, helping squads call out positions cleanly.
- **Acoustic Zones:** Reverb zones distinguish indoor concrete bunkers (`Sublevel`, `Morgue`) from open cold-night courtyards.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `MAP-T01` | Bucket B | Editor Audit: Run `CoopMapTopologyAuditEditorTool` on all 3 scenes | `0` dead-end zones; all corridors `>= 4.5 m`; `100%` NavMesh connectivity |
| `MAP-T02` | Bucket B | PlayMode: Walk perimeter and kite 24 zombies in `Zone 3` ring | Zero snagging on props; zero NavMesh off-link stalls |
| `MAP-T03` | Bucket D | Windows Profiler: Camera sweep across all 6 zones with 4 flashlights | `<= 150` draw calls; `p95 <= 16.67 ms` (`REQ-PERF-001`) |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`09_Arena_Maps_and_Topology`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/09_Arena_Maps_and_Topology.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `09_Arena_Maps_and_Topology` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `09_Arena_Maps_and_Topology` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `09_Arena_Maps_and_Topology` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `09_Arena_Maps_and_Topology`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `09_Arena_Maps_and_Topology`:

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
