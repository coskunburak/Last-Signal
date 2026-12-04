---
doc_id: LS-DOC-25
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: D002_LOCKED_UNITY_NGO_2_V4
implementation_status: DOMAIN_CODEC_531B_PASS / NGO_FULL_INTEGRATION_S019_S030
traceability: [REQ-NET-001, REQ-NET-002, REQ-NET-003, REQ-INP-001, REQ-SAV-001, D-002]
---

# Co-op Netcode Architecture: Unity NGO `2.x`, Steam P2P Relay, `531B` Snapshots & `<=200ms` Lag Compensation

> **Locked Decision (`D-002 LOCKED`, `2026-12-02`):** **Unity Netcode for GameObjects (`NGO 2.x`)** + **Steam Networking Sockets P2P Relay** abstracted behind `ICoopNetworkTransport` (`LS_HAS_NGO` conditional compile). Solo mode runs identically over `LocalLoopbackTransportAdapter` with zero network sockets.

---

## 1. Listen-Server + Steam P2P Topology

```mermaid
flowchart TD
    subgraph Steam["Steamworks P2P Layer (S036)"]
        Lobby["Steam Lobby API (1-4P / Friend Invite / Room Code)"]
        Relay["Steam Networking Sockets (SDR NAT Traversal)"]
    end

    subgraph Host["Host Machine (Listen-Server Authority)"]
        Domain["Pure C# Domain<br/>WaveDirector · CoopEconomyEscrow · CoopWeaponLoadout"]
        AI["Host-Only NavMesh & 40-Zombie AI (<= 2.5ms CPU)"]
        LagComp["LagCompensationBuffer (<= 200ms Ring Buffer)"]
        Codec["CoopSnapshotCodec (531B @ 30Hz = ~15.56 KB/s)"]
    end

    subgraph Clients["Remote Clients (1-3)"]
        CSP["Client-Side Prediction & Instant Fire/Recoil FX"]
        Interp["100ms Snapshot Interpolation (3P Players & 40 Zombies)"]
        HUD["HUD, Ping Wheel & Optimistic Prompts"]
    end

    Lobby --> Relay
    CSP -->|"InputFrames & CommandId RPCs"| Relay
    Relay --> LagComp
    Relay --> Domain
    Domain --> AI
    AI --> Codec
    Codec -->|"Unreliable Sequenced 30Hz Snapshots"| Relay
    Relay --> Interp
    Relay --> HUD
```

---

## 2. `CoopSnapshotCodec` `531-Byte` Binary Frame Layout (`REQ-NET-001`)

Rather than attaching 40 heavy `NetworkTransform` components (which blow past `150+ KB/s` and saturate CPU serialization), all high-frequency player and zombie state packs into **one single `<= 531 byte` binary frame** sent over NGO `CustomMessagingManager` (`NetworkDelivery.UnreliableSequenced`) at **`30 Hz`**:

| Block | Fields & Bit Packing | Bytes/Unit | Max Units | Total Bytes | Precision / Purpose |
|---|---|---:|---:|---:|---|
| **Header** | `serverTick (4B)` + `playerCount (1B)` + `zombieCount (1B)` + `protoVersion=2 (1B)` | `7 B` | `1` | **`7 B`** | Drop stale out-of-order packets (`tick <= lastTick`) |
| **Player State** | `slot (1B)` + `posX/Y/Z (6B int16)` + `yaw (1B)` + `pitch (1B)` + `flags (1B)` + `pad (1B)` | `11 B` | `4` | **`44 B`** | `±160 m` → `~4.9 mm` pos; `1.4°` angle; Downed/Bleed/Flashlight/ADS flags |
| **Zombie State** | `entityId (2B)` + `posX/Y/Z (6B int16)` + `yaw (1B)` + `meta[4b arch, 4b anim] (1B)` + `dismemberMask (1B)` + `hpRatio (1B)` | `12 B` | `40` | **`480 B`** | Full 6 archetypes, 9 anim states, 5-limb `OpenFracture` mask, HP ratio |
| **Worst-Case Ceiling** | Header + 4 Players + 40 Active Zombies | — | — | **`531 B / tick`** | **`531 B × 30 Hz = 15,930 B/s ≈ 15.56 KB/s`** (well under **`<= 80 KB/s`** ceiling, leaving `> 64 KB/s` headroom for RPCs/voice/overhead!) |

---

## 3. Host-Authoritative Lag Compensation (`LagCompensationBuffer <= 200 ms`)

```mermaid
sequenceDiagram
    autonumber
    actor Client as Remote Client (120ms RTT)
    participant LocalFX as Client Weapon FX
    participant HostLag as Host LagCompensationBuffer
    participant Escrow as Host CoopEconomyEscrow

    Client->>LocalFX: Press Fire (ShotId=42, ClientTick=1840)
    LocalFX-->>Client: 0ms Recoil, Muzzle Flash, Casing, Audio
    LocalFX->>HostLag: FireCommandPacket(ShotId=42, Origin, Dir, Tick=1840)
    HostLag->>HostLag: Compute rewindMs = clamp(RTT/2 + InterpDelay, 0, 200ms)
    HostLag->>HostLag: Interpolate ZombieHitboxFrame at (ServerTick - rewindTicks)
    HostLag->>HostLag: Raycast against rewound Head/Torso/Limb capsules
    alt Critical Headshot Kill
        HostLag->>Escrow: AwardCombatAction(HeadshotKill, +100 SP) & Flip DismemberMask
        Escrow-->>Client: HitConfirmPacket(ShotId=42, Tier=4, +100 SP)
    else Leg Sever -> Crawler
        HostLag->>Escrow: AwardHit(+10 SP) & Set DismemberMask |= LLeg -> Crawler
        Escrow-->>Client: HitConfirmPacket(ShotId=42, Tier=4, +10 SP)
    end
```

### 3.1 Ring Buffer Design (`LagCompensationBuffer.cs`)
- **History Window:** `16` ticks @ `30 Hz` (`~533 ms` stored, rewind strictly clamped to **`MaxRewindMs = 200 ms`** per `REQ-NET-001` so players with `400 ms` lag cannot shoot zombies around corners from half a second ago).
- **Zero-Alloc Storage:** Flat pre-allocated array `ZombieHitboxFrame[16 * 40]` storing center position, yaw, standing/crawler height flag, head sphere offset, and torso/leg capsule extents.

---

## 4. NGO `2.x` Channel Routing & Transport Abstraction (`S019–S030`)

| Traffic Category | NGO `2.x` Mechanism | Delivery Mode | Frequency |
|---|---|---|---|
| **30 Hz World Snapshots (`531 B`)** | `CustomMessagingManager.SendNamedMessage` | `UnreliableSequenced` | `30 Hz` |
| **Client Movement Input Frames** | `CustomMessagingManager` (redundant last `3` frames) | `UnreliableSequenced` | `30 Hz` |
| **Fire Commands & Hit Confirmations** | Unified `[Rpc(SendTo.Server)]` / `[Rpc(SendTo.SpecifiedInParams)]` | `ReliableSequenced` | Per shot |
| **Economy / Station / Revive / Ping Commands** | `[Rpc(SendTo.Server)]` with `CommandId` | `ReliableSequenced` | Event-driven |
| **Persistent Match & Arena State** | `NetworkVariable<T>` (`PowerOnline`, `UnlockedZones`, `Wave`, `Perks`) | Auto-synced (including Late-Join `D-003`) | On change |

---

## 5. Disconnect Resilience & Host-Drop XP Protection (`REQ-NET-002`, `REQ-NET-003`, `REQ-SAV-001`)

1. **Client Disconnect (`OnClientDisconnectCallback`):**
   - Host removes disconnected slot from `ActivePlayers`, unlocks any Supply Box held by that player, cancels any active Revive targeting them, and invokes `WaveDirectorDomain.OnPlayerDisconnected(remainingCount)` to scale pending spawns down cleanly.
   - If the remaining players are all Downed/Dead, evaluates `SquadWipe` cleanly.
2. **Host Drop (`REQ-NET-003` — No Host Migration in v1.0):**
   - Every client tracks a local shadow ledger of earned XP, weapon kills, and headshots synchronized on every wave clear + periodic `15 s` checkpoints.
   - If Host connection times out (`> 10 s` transport disconnect), client transitions cleanly to Lobby with an informative modal (`"Host disconnected — your earned XP and Weapon Mastery have been saved."`) and invokes `MetaProfileStore.FlushHostDropProgress(...)` atomically (`REQ-SAV-001`).
---

## Deep Engineering Implementation Appendix (`03_Coop_Netcode_Architecture`)

> **Scope:** Production-level engineering reference extending `03_Technical_Architecture/03_Coop_Netcode_Architecture.md` (`Technical Architecture`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `03_Coop_Netcode_Architecture` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `03_Coop_Netcode_Architecture` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `03_Coop_Netcode_Architecture` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `03_Coop_Netcode_Architecture`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `03_Coop_Netcode_Architecture`:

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
