---
doc_id: LS-DOC-18
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: PROTOTYPED_S002_V4
implementation_status: HUD_PROTO_S002 / FULL_UI_PING_STEAM_S034_S038
traceability: [REQ-UI-001, REQ-VIS-001, REQ-DAT-002, D-008]
target_sprints: [S002, S034, S035, S036, S037, S038, S051, S059]
---

# Co-op UI/UX Architecture, Minimalist HUD, 6-Way Ping Wheel, Steam Lobby & Accessibility

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Specifies the production UGUI/TextMeshPro HUD layout, zero-allocation string update discipline, mandatory 6-way Tactical Ping Wheel (`D-008`), Steam P2P Lobby & Checksum handshake UI (`REQ-DAT-002`), and full accessibility suite (`Reduced Gore`, colorblind hitmarkers, directional subtitles, rebinding — `REQ-UI-001`).

---

## 1. Minimalist Co-op HUD Spatial Map (`S034`)

Designed for zero screen clutter in dark night arenas while communicating all critical survival state at a glance:

| Screen Anchor | HUD Elements | Update Cadence / Alloc Rule |
|---|---|---|
| **Top-Left** | Wave Numeral (Normal / Blackout / Exfil), Remaining Zombie count, 1-line Relay Objective | Event-driven (`0 B/frame` dirty-flag) |
| **Bottom-Left** | Own HP bar + 2-segment Armor bar + Bleed `[H]` alert; stacked **3 Teammate Cards** (Name, HP, SP, Downed `45s` ring) | Event-driven + `10 Hz` bar lerp |
| **Bottom-Center** | Active **Field Perks (`4–6`)** + Active **Power-Up Timers** (`2x SP`, `Insta`, `Power Surge`) | Radial fill `Image.fillAmount` |
| **Bottom-Right** | **`SP`** & **`Salvage`** counters (with `+SP` floating delta toasts), Active Weapon + Overclock badge + Ammo Mod icon + `Mag / Reserve` + 5-Stage Reload bar, Secondary slot silhouette, Frag/Decoy counts | Dirty-flag cached `StringBuilder` |
| **Center** | Dynamic spread Crosshair, 4-Tier Hitmarker, Contextual Interact Prompt (`[E] ...`), `4.0s` Revive radial ring | Per-frame alpha/scale only |
| **Overlay (`Tab`)** | 4-Player Scoreboard: Kills, Headshots, Revives, Downs, SP, Ping (`ms`), Mute toggle | Active only while `Tab` held |

---

## 2. Six-Way Tactical Ping Wheel (`D-008` — `S035`)

Ensures effortless 4P coordination without requiring microphones:
- **Quick Tap (`Middle Click`):** Context-smart ping — looking at a Zone Door pings `Open Door (750 SP)`, looking at a `SignalHusk` pings `Boss Spotted`, looking at terrain pings `Move Here`.
- **Hold (`Middle Click`, `> 0.18 s`):** Opens 6-slice radial wheel:
  1. **Revive / Need Help** (Crimson cross)
  2. **Group Up / Kite Here** (Cyan chevron)
  3. **Power / Relay Objective** (Amber lightning)
  4. **Need Ammo / Overclock** (Magenta mag)
  5. **High-Value Threat (Howler/Boss)** (Orange warning)
  6. **Exfil / Move to Pad** (Emerald beacon)
- **Spam Guard:** Max `3` active pings per player (`2.0 s` cooldown after `3` rapid pings); each ping lasts `8.0 s` with world-space screen-edge clamping + localized radio callout.

---

## 3. Main Menu, Steam P2P Lobby & Checksum Handshake Flow (`S036–S037`)

```mermaid
flowchart LR
    Title["Main Menu<br/>(Play Solo · Co-op Lobby · Armory · Settings · Quit)"] --> Solo["Solo Setup<br/>(Map Select -> Instant LocalLoopback)"]
    Title --> Coop["Co-op Lobby<br/>(Host Steam Lobby · Join Invite · Room Code)"]
    Coop --> Handshake{"BalanceCatalog.ComputeChecksum()<br/>SHA-256 Match?"}
    Handshake -->|Match| Ready["Lobby Ready Room<br/>(1-4P · Map Vote · Armory · Hardcore Mutator)"]
    Handshake -->|Mismatch| Reject["Clear Error Modal:<br/>Version/Balance Mismatch"]
    Ready --> Match["Load Single-Resident Arena Scene"]
```

---

## 4. Accessibility Compliance Suite (`REQ-UI-001` — `S038`, `S051`)

| Accessibility Feature | Options | Gameplay Parity Guarantee |
|---|---|---|
| **Reduced Gore** | `OFF` (Default) / `ON` | Suppresses blood bursts, decals, and detached limb meshes; **100% preserves** `0.85 m/s` Crawler conversion and hitmarkers. |
| **Colorblind Hitmarker & Beacon Palettes** | `Default`, `Protanopia`, `Deuteranopia`, `Tritanopia` | Remaps Critical/Kill hitmarkers, Perk icons, and Ping colors to high-contrast safe hues. |
| **Directional Threat Subtitles** | `OFF` / `ON` (Configurable size `80%–140%`) | Renders `[HOWLER SCREAM -> RIGHT]`, `[BLACKOUT STARTING]`, `[TEAMMATE DOWNED]` with directional arrows. |
| **Reduced Camera Shake** | `OFF` / `ON` | Scales flinch/explosion/boss shockwave camera shake to `20%`. |
| **UI Scale & Input Rebinding** | HUD Scale `0.80x – 1.25x`; Full KBM Rebinding + Toggle/Hold Sprint/ADS/Crouch | Persisted atomically in local settings JSON. |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public enum TacticalPingType : byte
    {
        NeedHelp = 0, GroupUp = 1, PowerOrRelay = 2,
        NeedAmmo = 3, HighThreat = 4, ExfilBeacon = 5
    }

    public readonly struct TacticalPingPacket
    {
        public readonly byte SenderSlot;
        public readonly TacticalPingType PingType;
        public readonly QuantizedPosition16 WorldPos;
        public readonly ushort TargetEntityId; // 0 if terrain
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `BalanceCatalog.ComputeChecksum() / MetaProfileStore.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopZombiesHud.cs / CoopPingWheelController.cs / CoopLobbyUiController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `LastSignal.Runtime/Input/UiFocus + kenney_input-prompts_1.5` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopHudZeroAllocPlayModeTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### UI & Ping Replication
- `TacticalPingPacket` (`10 bytes`) transmits via reliable RPC to Host → broadcast to all clients (rate-limited on Host to `3` pings per `4.0 s`).
- Lobby readiness, selected map ID, and `BalanceCatalog.ComputeChecksum()` exchange via Steam Lobby Metadata + NGO `ConnectionApprovalCallback` (`REQ-DAT-002`).

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-UI-01` | `PingLifetime / RateLimit` | `8.0 s / 3 per 4s` | Prevents visual/audio spam |
| `BL-CZ-UI-02` | `HudScaleRange` | `0.80x – 1.25x` | Supports 1080p, 1440p, 4K & Steam Deck |
| `BL-CZ-UI-03` | `HudGcAllocBudget` | `0 B / frame` | Pre-cached strings & `TMP_Text.SetCharArray` |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Client joins lobby with modified `BalanceCatalog`** | `ConnectionApprovalCallback` rejects join with localized modal `"Build version or balance checksum mismatch."` |
| **Player opens `Esc` Pause in 1P Solo vs 4P Co-op** | 1P Solo freezes `Time.timeScale = 0` (`REQ-VIS-001`); 4P Co-op unlocks cursor and overlays menu while match continues live. |
| **Ultra-wide `21:9` or `16:10` monitor** | Canvas Scaler uses `Scale With Screen Size (1920×1080, Match 0.5)` with safe-area padding so HUD elements never clip. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Typography:** Clean geometric tactical sans-serif (`TMP` SDF with full Turkish + English diacritics: `Ğ, ğ, Ş, ş, İ, ı, Ö, ö, Ü, ü, Ç, ç` verified in `S059`).
- **Input Glyphs:** Powered by `Assets/ThirdParty/UI/kenney_input-prompts_1.5/` with automatic KBM ↔ Xbox/PlayStation glyph swap.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `UI-T01` | Bucket B | PlayMode: 60s active HUD updates (SP, ammo, timers) | `0 B/frame` GC allocations from `CoopZombiesHud` |
| `UI-T02` | Bucket C | MPPM 4P: Send Ping Wheel callouts + check `Tab` scoreboard | All 4 clients see exact world markers and live ping `ms` |
| `UI-T03` | Bucket C | MPPM Negative Test: Alter 1 byte of client `BalanceCatalog` | Connection rejected cleanly with checksum mismatch modal (`REQ-DAT-002`) |
| `UI-T04` | Bucket D | Windows QA: Test `1920×1080`, `2560×1440`, `3440×1440`, TR/EN | Zero overlapping text, zero missing Turkish glyphs |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`13_UI_HUD_Lobby_and_Accessibility`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/13_UI_HUD_Lobby_and_Accessibility.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `13_UI_HUD_Lobby_and_Accessibility` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `13_UI_HUD_Lobby_and_Accessibility` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `13_UI_HUD_Lobby_and_Accessibility` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `13_UI_HUD_Lobby_and_Accessibility`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `13_UI_HUD_Lobby_and_Accessibility`:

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
