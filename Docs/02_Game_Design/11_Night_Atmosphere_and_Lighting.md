---
doc_id: LS-DOC-15
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: LOCKED_NIGHT_PALETTE_V4
implementation_status: PALETTE_LOCKED_S002 / BLACKOUT_CONTROLLER_S033 / FINAL_URP_LIGHTING_S050
traceability: [REQ-ENV-001, REQ-ART-002, REQ-PERF-001, ADR-002]
target_sprints: [S002, S033, S050, S051, S052]
---

# Cold Tactical Night Atmosphere, Dynamic Lighting Phases & URP 17.5.0 Shadow Budgets

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the four dynamic lighting states (Power-Off Darkness, Power-On Cyan Floodlights, Blackout Storm Flicker, Exfil Green/Amber Beacon), the Cold Tactical Night hex palette (`REQ-ART-002`), 4-flashlight URP `17.5.0` Forward+ shadow budgets, and cross-quality readability guarantees (`REQ-ENV-001`).

---

## 1. Four Dynamic Lighting & Atmosphere States

Every arena runs in **Cold Tactical Night** — bright daytime or neon arcade lighting is forbidden (`REQ-ART-002`). Lighting responds dynamically to gameplay milestones via `CoopLightingController.cs`:

| State | Trigger | Ambient / Fog | Key Lights Active | Tactical Readability Goal |
|---|---|---|---|---|
| **1. Power-Off Darkness** | Match Start (`powerOnline == false`) | Deep slate `#252B2F`, exponential fog `0.018` | Moon directional (`#38BDF8` tint, `0.35` int), emergency amber beacons (`#D99B26`), **4 Player Flashlights** | Oppressive claustrophobia; flashlights carve clear `24 m` cones through corridors. |
| **2. Power-On Floodlights** | Generator Activated (`1500 SP`) | Lifted cold slate, fog eases to `0.012` | Arena overhead cyan floodlights (`#38BDF8`), Perk emissives, magenta Overclock (`#C044E5`) | Dramatic visual payoff; `10–14 m` kiting rings become crisply legible. |
| **3. Blackout Storm (`W5n`)** | `CurrentWave % 5 == 0` | Dense storm fog (`0.032`), desaturated vignette | Overhead floodlights dim to `15%` with electrical flicker; **`Stalker` cyan eye glints** pop | High-tension flanking ambush; flashlights become vital again. |
| **4. Exfil Siege (`W15+`)** | `MatchPhase.ExfilSiege` | Stormy haze (`0.020`) | Pulsing **Exfil Green (`#2EC770`)** + Amber warning strobe at Exfil Pad | Unmistakable visual beacon guiding all 4 teammates to extraction. |

---

## 2. URP `17.5.0` Forward+ & 4-Flashlight Shadow Budget (`REQ-PERF-001`)

With 4 players shining dynamic spotlights simultaneously alongside 40 zombies, naive shadow settings can destroy GPU frame time. Project: Last Signal leverages **Unity 6 URP `17.5.0` Forward+** rendering:
- **Forward+ Light Culling:** Eliminates the legacy 8-additional-lights-per-object cap cleanly across large courtyards.
- **Shadow Allocation Rules:**
  - **Moon Directional Light:** `1` shadow cascade (`Low/Med`) or `2` cascades (`High/Ultra`), `Max Distance = 55 m`.
  - **Local Player Flashlight:** Real-time Spot Light (`Range = 28 m`, `SpotAngle = 52°`, `Soft Shadows = 512px` atlas slice).
  - **Remote Teammate Flashlights (`3×`):** Real-time Spot Lights (`Range = 24 m`) with **Shadow Casting OFF on Low/Med** and **256px Hard Shadows on High/Ultra**, paired with a lightweight volumetric cone mesh so teammates' aim directions remain clearly readable from across the courtyard.
  - **Station & Floodlights:** Baked Lightmaps + Light Probes for static geometry; runtime emission color/intensity swap via `MaterialPropertyBlock` (`0` material instancing overhead).

---

## 3. Cross-Quality Readability Invariant (`REQ-ENV-001`)

Lowering graphics settings (`Ultra → High → Medium → Low`) may scale shadow resolution, bloom quality, and rain/ash particle density, **NEVER**:
- Flashlight range (`28 m` local) or brightness falloff.
- Zombie silhouette rim readability or *Howler*/*Stalker*/*SignalHusk* emissive weakpoint visibility at `15–30 m`.
- Emergency amber Wall Buy / Zone Door / Exfil beacon legibility.

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public enum ArenaLightingState : byte
    {
        PowerOffNight,
        PowerOnFloodlights,
        BlackoutStorm,
        ExfilSiege
    }

    public sealed class CoopLightingController : UnityEngine.MonoBehaviour
    {
        public void SetLightingState(ArenaLightingState targetState, float transitionSeconds = 1.25f);
        public void SetPlayerFlashlightEnabled(int playerSlot, bool enabled);
        public void ApplyQualityPreset(int qualityLevel); // Enforces REQ-ENV-001 invariant
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `WaveDirectorDomain.MatchPhase` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopLightingController.cs / CoopPolygonThemeCatalog.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Rendering/RenderPipelineAdapter.cs` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `UrpLightingParityAuditTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Lighting & Flashlight Replication
- `ArenaLightingState` derives deterministically from replicated `PowerOnline` + `WaveDirectorDomain.MatchPhase` — zero extra bandwidth needed.
- Player Flashlight toggle (`L`) packs into `CoopSnapshotCodec` player `flags` byte (`Bit3:FlashlightOn`) so teammates immediately see each other's beams turn on/off.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-ENV-01` | `LocalFlashlightRange / Angle` | `28 m / 52°` | Constant across all quality presets (`REQ-ENV-001`) |
| `BL-CZ-ENV-02` | `FogDensity (Off / On / Blackout)` | `0.018 / 0.012 / 0.032` | Linear/Exp2 URP Volume override |
| `BL-CZ-ENV-03` | `ShadowMaxDistance` | `55 m` | Keeps URP shadow pass under `1.5 ms` |
| `BL-CZ-ENV-04` | `VolumeUpdateMode` | `Via Scripting` | Avoids per-frame URP Volume stack polling |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Power turned ON during a Wave 5 Blackout** | Generator activates (`powerOnline = true`), perks unlock immediately, floodlights flicker at Blackout `15%` until Blackout ends, then surge to `100%`. |
| **4 players shine flashlights on same wall** | URP ACES Tonemapping clamps specular blowout; zero white-screen blinding. |
| **Player toggles Flashlight off to save FPS** | Toggle is purely atmospheric/tactical; zero frame-rate penalty when all 4 flashlights are ON. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Atmospheric Audio:** Cold wind & distant generator hum (Power-Off) → steady electrical transformer buzz (Power-On) → heavy rain/thunder cracks (Blackout).
- **Post-Processing:** URP Volume with subtle ACES Tonemapping, restrained Bloom (threshold `1.15` so only cyan/amber/magenta emissives glow), and `0` aggressive chromatic aberration or motion blur by default.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `ENV-T01` | Bucket A | `urp_verification_audit.json` check | `0` shader errors, `0.0` pink pixel ratio, `URP 17.5.0` locked |
| `ENV-T02` | Bucket B | PlayMode: Transition `PowerOff → PowerOn → Blackout → Exfil` | Fog, floodlights, and emissives blend smoothly without GC spikes |
| `ENV-T03` | Bucket D | Windows Low vs. High visual comparison at `25 m` | All 6 zombie silhouettes and weakpoints clearly readable on Low (`REQ-ENV-001`) |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`11_Night_Atmosphere_and_Lighting`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/11_Night_Atmosphere_and_Lighting.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `11_Night_Atmosphere_and_Lighting` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `11_Night_Atmosphere_and_Lighting` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `11_Night_Atmosphere_and_Lighting` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `11_Night_Atmosphere_and_Lighting`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `11_Night_Atmosphere_and_Lighting`:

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
