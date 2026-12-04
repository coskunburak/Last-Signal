---
doc_id: LS-DOC-04
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: IMPLEMENTED_DOMAIN_V4
implementation_status: DOMAIN_COMPLETE_S001 / NGO_RPC_S026_S027
traceability: [REQ-DAT-001, REQ-DAT-002, ADR-007, ADR-010, ADR-011]
---

# Data Dictionary, Identity Separation & Host-Authoritative Command Contracts

> **Purpose:** Defines strict separation between persistent player/catalog identities and ephemeral match handles (`REQ-DAT-001`), the SHA-256 balance handshake (`REQ-DAT-002`), and every Host-authoritative idempotent `CommandId` transaction across `CoopEconomyEscrow` and `NetcodeProtocol`.

---

## 1. Persistent vs. Ephemeral Identity Taxonomy (`REQ-DAT-001`)

Mixing ephemeral network IDs (`NetworkObjectId`, `ClientId`, `MatchPlayerId`) into persistent save files causes irreversible profile corruption when players rejoin in different lobby slots. Project: Last Signal enforces a hard compile-time taxonomy in `CoopIdentifiers.cs`:

| Identifier Type | Backing Representation | Lifetime | Allowed Storage | Forbidden Usage |
|---|---|---|---|---|
| **`PersistentProfileId`** | `string` (`SteamId64` or local UUID) | Permanent (Disk / Steam Cloud) | `MetaProfileStore` | Never used as `0..3` array index |
| **`WeaponId`** | Canonical `string` (`wpn_m9_9mm`, etc.) | Build Constant (`BalanceCatalog`) | `MetaProfileStore`, `BalanceCatalog` | Never indexed by mutable Inspector array order |
| **`PerkType` / `AmmoModType` / `OverclockTier`** | Explicit `byte` enum | Build Constant | `BalanceCatalog`, `CoopSnapshotCodec` | Never renumbered after v1.0 launch |
| **`CatalogChecksum`** | `string` (64-char SHA-256 hex) | Build Constant (`InvariantCulture`) | Lobby Handshake (`REQ-DAT-002`) | Never computed using OS locale float formatting |
| **`MatchPlayerId` (`PlayerSlot`)** | `byte` (`0..3`) | Single Match | `CoopEconomyEscrow`, `CoopWeaponLoadout` | **FORBIDDEN** in `MetaProfileStore` |
| **`ZombieEntityId`** | `ushort` (`1..65535`) | Single Zombie Spawn | `CoopSnapshotCodec`, `LagCompensationBuffer` | Reused only after pool despawn |
| **`CommandId`** | `readonly struct (int PlayerSlot, long Sequence)` | Single Transaction | `CoopEconomyEscrow` idempotency ring | Never reset mid-match |

---

## 2. Host-Authoritative Command Catalog (`Client → Host`)

Every state-mutating client request transmits a monotonically increasing `CommandId(PlayerSlot, Sequence)`. `CoopEconomyEscrow` records processed sequences per player slot in a fixed-capacity ring buffer (`256` recent commands per slot, `0 B` heap alloc) and immediately rejects duplicates with `TransactionStatus.DuplicateCommand`:

| Command Struct | Payload Size | Host Validation Checks | Replicated Event / Result |
|---|---:|---|---|
| **`FireCommandPacket`** | `36 B` | `MagAmmo > 0`, RPM window, `LagCompensationBuffer` (`<= 200 ms`) rewind | `HitConfirmPacket` + `DismemberMask` bitflip |
| **`ReloadCommandPacket`** | `8 B` | `ReserveAmmo > 0`, `MagAmmo < MaxMag`, `QuickHands` multiplier | `WeaponReloadStateEvent` (Stage `1..5`) |
| **`PurchaseZoneDoorCmd`** | `16 B` | Range `<= 2.65 m`, `!Door.IsOpen`, `SpendSignalPoints(cmdId, slot, cost)` | `UnlockedZonesBitmask` update + Spawn nodes enabled |
| **`BuyWallWeaponCmd`** | `20 B` | Range `<= 2.65 m`, `SpendSignalPoints`, `EquipOrBuyWeapon(spec)` | Slot `0/1` weapon or `RefillFullAmmo` |
| **`RollSupplyBoxCmd`** | `16 B` | Range `<= 2.65 m`, `Box.State == Idle`, `SpendSignalPoints(950)` | `SupplyBoxRolledEvent` (`WeaponId` or `Relocate`) |
| **`ActivatePowerCmd`** | `16 B` | Range `<= 2.65 m`, `!powerOnline`, `SpendSignalPoints(1500)` | `PowerOnline = true` + Cyan floodlights + Perks |
| **`BuyPerkCmd`** | `16 B` | `powerOnline`, `Count < MaxSlots`, `!HasPerk`, `SpendSignalPoints` | `OwnedPerksBitmask` update + Perk jingle |
| **`RepairBarricadeCmd`** | `16 B` | Range `<= 2.65 m`, `Planks < 6` | `Planks++`, `+15 SP` (clamped at `150 SP/wave`) |
| **`OverclockOrModCmd`** | `20 B` | `powerOnline`, `SpendSignalPoints` + `SpendSalvage` atomically | `OverclockTier` / `AmmoModType` upgraded |
| **`ReviveActionCmd`** | `16 B` | Target `Downed`, distance `<= 2.5 m`, `4.0 s` / `2.0 s` hold | Target revived (`1.5s` invuln), reviver `+150 SP` |
| **`TacticalPingCmd`** | `10 B` | Rate limit (`<= 3` pings per `4.0 s`) | `TacticalPingBroadcastRpc` to all clients |

---

## 3. Canonical SHA-256 Balance Checksum (`REQ-DAT-002`)

```csharp
// Guaranteed locale-independent checksum across tr-TR, en-US, de-DE, etc.
public string ComputeChecksum()
{
    var sb = new System.Text.StringBuilder(2048);
    sb.Append("SCHEMA=").Append(SchemaVersion).Append(';');
    foreach (var w in WeaponsOrderedById)
    {
        sb.Append(w.WeaponId).Append(':')
          .Append(w.BodyDamage.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(':')
          .Append(w.HeadshotMultiplier.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(':')
          .Append(w.MagazineSize).Append(':').Append(w.MaxReserveAmmo).Append(';');
    }
    // ... appends Archetypes, Perks, Overclock tiers, Economy constants in canonical order
    byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sb.ToString()));
    return System.Convert.ToHexString(hash);
}
```

### 3.1 Handshake Rejection Rules
- Client appends `CatalogChecksum` (`64` ASCII bytes) + `BuildVersion` inside NGO `NetworkConfig.ConnectionData`.
- Host `NetworkManager.ConnectionApprovalCallback` compares byte-for-byte against its local `BalanceCatalog.ComputeChecksum()`.
- On mismatch: `response.Approved = false; response.Reason = "ERR_CATALOG_CHECKSUM_MISMATCH";` — client displays a clear localized upgrade notice without ever loading the arena scene.
---

## Deep Engineering Implementation Appendix (`02_Data_Identifiers_and_Commands`)

> **Scope:** Production-level engineering reference extending `03_Technical_Architecture/02_Data_Identifiers_and_Commands.md` (`Technical Architecture`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `02_Data_Identifiers_and_Commands` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `02_Data_Identifiers_and_Commands` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `02_Data_Identifiers_and_Commands` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `02_Data_Identifiers_and_Commands`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `02_Data_Identifiers_and_Commands`:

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
