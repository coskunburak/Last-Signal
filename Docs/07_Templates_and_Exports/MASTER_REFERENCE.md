# Project: Last Signal — Unified Technical & Production Master Reference (`v4.0.0`)

> **NotebookLM / Single-Book Export:** Consolidates Governance, Requirements Traceability, System & Netcode Architecture, Persistence, Performance Budgets, POLYGON Art/Audio Pipeline, and the 7-Phase / 72-Sprint Production Master Plan.


---

<!-- SOURCE: 01_Governance_and_Vision/01_Decisions_and_Scope.md -->

# Architecture Decision Records (`ADR-001..012`), Scope Boundaries & Locked Decisions (`D-001..D-008`)

> **Executive Contract:** **Project: Last Signal (v4.0 Production Specification)** is a **1–4 Player Co-op Tactical Round-Based Zombie Survival** game built on the classic *Call of Duty: Black Ops Zombies* arena architecture.
> **Engine & Toolchain Baseline:** **Unity `6000.5.0f1`** · **Universal Render Pipeline (`URP 17.5.0`)** · **Unity New Input System ONLY (`activeInputHandler: 1`)** · **Unity Netcode for GameObjects (`NGO 2.x`) + Steam P2P Relay** · **Pure C# Domain (`noEngineReferences: true`)**.
> **Evidence Discipline (`REQ-GOV-001`):** Design specifications, static audits (`.NET 9` `CzDomainVerify` `25/25 PASS`, `cz-s001` / `cz-s002` `PASS`), Unity Editor EditMode/PlayMode runs, Unity 6 MPPM 4-player sessions, and Windows DX11/DX12 standalone soak benchmarks are strictly segregated. No specification is ever marked `PASS` without empirical runtime evidence.

---

## 1. Product Identity & Hard Scope Contract (`ADR-008`, `ADR-009`, `ADR-012`)

### 1.1 Singular Product Focus
Project: Last Signal deliberately rejects genre sprawl. Every engineering hour across the **7-Phase, 72-Sprint (`S001–S072`), 3–6 Month** production schedule serves one tightly bounded player fantasy:
- **Closed, Single-Resident Tactical Arenas (`120×120 m` to `160×160 m`):** Hand-crafted kiting arenas (*Ash Creek Relay Station*, *Pine Ridge Logging Mill*, *Blackwater Quarantine Clinic*) with zero dead ends, interconnected loop corridors (`>= 4.5 m`), and open train courtyards (`10–14 m`).
- **Classic Round-Based Co-op Survival Loop:** Wall Buys, Mystery Supply Drop Box (`950 SP`), Window Barricades (`0–6` planks), Zone Doors (`750–2000 SP`), Facility Power Generator (`1500 SP`), 6 Field Perks, Signal Overclock Bench (`Tier I–III`), 4 Elemental Signal Ammo Mods, 5 Power-Up Drops, `45s` Downed/Revive with `15s + 10s` Perk Decay, Guided 3-Step Relay Quest, Wave `15+` `90s` Exfil Siege or Endless Mode, and a hidden Hardcore Easter Egg.
- **Tactile Combat Identity ("Last Signal DNA"):** 5-stage interruptible mechanical reload (`ReserveLocked → MagOut → MagIn → Chambered → Ready`), dual-raycast `0.45 m` swarm grace, `OpenFracture` physical limb dismemberment and deliberate **Crawler** creation (`0.85 m/s`), `CrowbarLowPoly` quick-melee (`V`), and Cold Tactical Night lighting contrasted by 4 player flashlights and Power-On cyan floodlights.

### 1.2 Verified Codebase Baseline (`2026-12-02`)
The production repository operates on a strict **118-script modular hybrid architecture** (`1.7 GB` total `Assets/` footprint; `Assets/LastSignal`: `43 MB`; `Assets/ThirdParty`: `1.6 GB`):

| Assembly / Layer | Active Scripts | Dependency Contract | Current Status |
|---|---:|---|---|
| `LastSignal.CoopZombies.Domain` | `9` | `"noEngineReferences": true`, `"references": []` | `IMPLEMENTED_DOMAIN` (`.NET 9` `25/25 PASS`) |
| `LastSignal.CoopZombies.Runtime` | `9` | References `Domain`, `Unity.InputSystem`, conditional `LS_HAS_NGO` | `S002_PROTOTYPED` / Expanding `S005–S030` |
| `LastSignal.CoopZombies.Editor` | `2` | Editor-only authoring menus & scene builders | `S002_ACTIVE` |
| `LastSignal.CoopZombies.Tests` | `7` (`25` tests) | EditMode + offline `.NET 9` `CzDomainVerify` | `25/25 PASS` (Offline) / Owner Editor Pending |
| `LastSignal.Runtime` (Modular Core) | `91` (`10` folders) | Pure `URP 17.5.0` AI, Combat, Character, Audio, Noise, VFX, Player, Rendering | `MODULAR_RUNTIME` (Bridged in `S005–S018`) |
| **Total Active Codebase** | **`118`** | Zero legacy `UnityEngine.Input.` / Zero Built-in RP | `STATIC_AUDIT_PASS` |

### 1.3 Asset-Free-First Economic Discipline (`ADR-012`)
A core risk in solo/indie 3D production is premature visual spending before multiplayer gameplay is proven. Project: Last Signal enforces a hard financial and architectural firewall:
1. **Zero Paid Assets During `P00–P03` (`S001–S042`):** Paid **Synty POLYGON** packs are **NOT purchased** until **Gate `G3` (Asset-Free Master Gate)** is passed at the end of `S042`.
2. **Existing Free/Low-Poly Core (`1.6 GB`):** Throughout `S001–S042`, all gameplay runs on `Assets/ThirdParty/` (`MRPoly`, `CrowbarLowPoly`, `Zombie_Survival_AssetPack_LowPoly`, `ZOMBİE ATTACK ANIMATION`, `NOX`, `FreeWeaponSFX_v1.1`, `ZombieHorrorPackageFree`, `Horror_Music_Pack`, `BloodDecals`, `Free Blood VFX`, `kenney_input-prompts_1.5`).
3. **Zero-Code Swap via `CoopPolygonThemeCatalog`:** All visual prefabs are indirection-bound via `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`. When POLYGON packs enter in **`S043` (`P04`)**, graybox and placeholder prefabs swap to final POLYGON art without altering domain logic, NavMesh topology, or netcode contracts.

---

## 2. Governance Authority Hierarchy & Requirement Rules

### 2.1 Requirement Status Vocabulary (`REQ-GOV-001`)
Every feature, system, and requirement in this documentation suite carries one exact implementation status tag:

| Status Tag | Strict Engineering Definition | Allowed to Claim `PASS`? |
|---|---|---|
| `IMPLEMENTED_DOMAIN` | Pure C# logic exists in `LastSignal.CoopZombies.Domain` and passes `.NET 9` unit tests. | Only for Domain layer; Runtime requires PlayMode/MPPM. |
| `MODULAR_RUNTIME` | Production-grade Unity script exists in `LastSignal.Runtime` (`91` scripts) awaiting Co-op adapter bridge. | No, until bridged and verified in Co-op arena. |
| `PROTOTYPED_S002` | Functional single-player prototype active in `CZ_Arena_AshCreek.unity` awaiting Owner Editor sign-off. | Pending `G0` Owner Unity sign-off. |
| `PLANNED (S0xx)` | Specified in GDD/Architecture and assigned to a concrete sprint in `05_Production_Plan/sprints/`. | No. |
| `VERIFIED_MPPM` | Passed 4-player Unity 6 Multiplayer Play Mode test under `100–150 ms` latency & `2%` packet loss. | Yes (Netcode layer). |
| `VERIFIED_WINDOWS_SOAK` | Passed Windows 10/11 DX11/DX12 standalone retail build profiling (`p95 <= 16.67 ms`) and soak. | Yes (Release layer). |
| `OUT_OF_SCOPE` | Explicitly banned from v1.0 to protect the 3–6 month schedule (`ADR-009`). | N/A (Rejected by Change Control). |

### 2.2 Synchronization Mandate (`REQ-GOV-002` & `REQ-GOV-003`)
- **`REQ-GOV-002` (Single Source of Balance Truth):** Any modification to weapon damage, reload duration, zombie HP/speed, wave scaling, perk price, or overclock multiplier MUST atomically update:
  1. `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`
  2. `Docs/02_Game_Design/14_Balance_Catalog_BL_CZ.md` (`BL-CZ-*`)
  3. `Docs/01_Governance_and_Vision/03_Requirements_Traceability.md`
  4. Regenerated SHA-256 `BalanceCatalog.ComputeChecksum()` test expectations.
- **`REQ-GOV-003` (Binding Scope Constitution):** No pull request, agent task brief, or experimental branch may introduce features violating `ADR-001..012` without a formal Decision Change Request (`templates/08_Decision_Change_Template.md`) approved by the Project Owner.

---

## 3. Comprehensive Architecture Decision Records (`ADR-001` – `ADR-012`)

### `ADR-001` — 1–4P Co-op First (Listen-Server Steam P2P) with Full 1P Solo Parity
- **Status:** `CONFIRMED` · **Effective:** `S001`
- **Context:** Dedicated server infrastructure imposes recurring monthly cloud costs and operational complexity unsuitable for an indie 1–4P PvE co-op launch. Simultaneously, solo play must feel first-class with zero network overhead.
- **Decision:** Adopt a **Host-Authoritative Listen-Server** model over **Steam Networking Sockets P2P Relay** (`2–4P`). In **1P Solo**, the exact same `ICoopNetworkTransport` interface binds to `LocalLoopbackTransportAdapter` with zero open sockets and full local `Time.timeScale = 0` Pause support (`REQ-VIS-001`).
- **Consequences:** Eliminates server hosting bills; requires strict Host-side `LagCompensationBuffer` (`<= 200 ms`), client-side prediction (`CSP`), and clean Host-drop XP preservation (`MetaProfileStore.FlushHostDropProgress`) instead of Host Migration.

### `ADR-002` — Unity `6000.5.0f1`, Single Pipeline `URP 17.5.0`, New Input System Only
- **Status:** `CONFIRMED` · **Effective:** `S001`
- **Context:** Mixed render pipelines (Built-in + URP) and dual input handlers cause shader stripping failures, pink materials, and erratic rebinding behavior.
- **Decision:** Lock strictly to **Unity `6000.5.0f1`**, **URP `17.5.0`** (`Forward+` desktop renderer with SRP Batcher & GPU Resident Drawer), and **New Input System ONLY (`activeInputHandler: 1`)**. Legacy `UnityEngine.Input.` API calls are forbidden and automatically rejected by `Tools/cz-s002-verify.py static-audit`.
- **Consequences:** Guarantees clean shader compilation (`0` shader errors, `0.0` pink pixel ratio in `urp_verification_audit.json`), native keyboard/gamepad rebinding, and deterministic input command serialization for CSP.

### `ADR-003` — Compact Hand-Crafted Single-Resident Arena Maps (`120–160 m`)
- **Status:** `CONFIRMED` · **Effective:** `S002`
- **Context:** Large open-world streaming maps dilute zombie density, shatter NavMesh reliability, and balloon lighting/art production time.
- **Decision:** Every map is a self-contained, single-resident Unity scene (`120×120 m` to `160×160 m`): *Ash Creek Relay Station* (`140×140 m`), *Pine Ridge Logging Mill* (`150×150 m`), and *Blackwater Quarantine Clinic* (`130×130 m`). Zero additive world streaming during matches.
- **Consequences:** Fast scene load times, deterministic baked NavMesh and Occlusion Culling, predictable `<= 150` draw call budgets, and tight kiting topology (`REQ-MAP-001`).

### `ADR-004` — First-Person Tactical Combat with Replicated 3P Remote Player Rigs
- **Status:** `CONFIRMED` · **Effective:** `S003`
- **Context:** Tactile gunplay requires dedicated first-person viewmodels, ADS alignment, and 5-stage reload animations, while co-op teammates must read each other's facing, flashlight cone, reload state, and revive posture.
- **Decision:** Local player renders dedicated FP arms/weapons (`FirstPersonWeaponGrip` + ArmIK) on a clean camera stack/layer; remote players (`1–3`) render full-body 3P low-poly rigs driven by quantized yaw/pitch/locomotion/anim flags from `CoopSnapshotCodec`.
- **Consequences:** Crisp zero-clipping weapon feel locally with low-bandwidth (`11 B/player`) remote replication.

### `ADR-005` — Classic 2-Slot Weapon Loadout & Dual Currency (`SP` + `Salvage`)
- **Status:** `IMPLEMENTED_DOMAIN` · **Effective:** `S002`
- **Context:** Grid-based survival inventories pause combat flow and clash with wave-based zombie pacing.
- **Decision:** Lock player equipment to `CoopWeaponLoadout` (`MaxWeaponSlots = 2` firearms + 1 quick-melee `CrowbarLowPoly` + Tactical/Lethal slots + `4` base / `6` expanded Field Perks). Economy splits cleanly into **Signal Points (`SP`)** for map/perk/box progression and **Salvage** for Overclock, Ammo Mods, Armor, and Self-Revive.
- **Consequences:** Zero inventory-screen friction during active waves; deep tactical spending decisions between map expansion, perks, and weapon scaling.

### `ADR-006` — Last Signal Signature Mechanics (Barricades, Power, 5-Stage Reload, Gore, Relay)
- **Status:** `CONFIRMED` · **Effective:** `S001–S032`
- **Context:** To stand out from generic wave shooters, the game needs mechanical depth beyond bullet sponges.
- **Decision:** Standardize five signature pillars: (1) `0–6` plank window barricades (`+15 SP/plank`, `150 SP/wave` cap), (2) Facility Power Grid (`1500 SP`) shifting lighting and unlocking perks/overclock, (3) 5-stage interruptible reload, (4) `OpenFracture` limb severing and deliberate **Crawler** tactics, (5) 3-step Guided Relay Quest culminating in Wave `15+` `90s` Exfil Siege or Endless Mode.
- **Consequences:** Clear product differentiation against *CoD Zombies*, *Sker Ritual*, and *Killing Floor 2*.

### `ADR-007` — Ephemeral Match State vs. Atomic SHA-256 `MetaProfileStore`
- **Status:** `IMPLEMENTED_DOMAIN` · **Effective:** `S001`
- **Context:** Match currency, opened doors, and bought perks must reset every session, while Account XP, Weapon Mastery, cosmetic unlocks, and Map Records must never corrupt on crash or host disconnect.
- **Decision:** Persist meta-progression exclusively via Pure C# `MetaProfileStore` using two-phase atomic writes (`.tmp` + SHA-256 checksum verification → `.bak` rotation → atomic `Replace/Move`).
- **Consequences:** Verified corruption recovery (`MetaProfileStoreTests` `PASS`) and zero P2W stat inflation in matches.

### `ADR-008` — Pure Modular Co-op Zombies Codebase (`118` Active Scripts)
- **Status:** `CONFIRMED` · **Effective:** `S001`
- **Context:** Legacy survival/open-world scripts create dead code, circular dependencies, and compile bloat.
- **Decision:** Maintain a clean separation between `LastSignal.CoopZombies.*` (`27` scripts) and the pruned, modular `LastSignal.Runtime` (`91` scripts across `10` domain-aligned folders: `AI`, `Audio`, `Character`, `Combat`, `Input`, `Interaction`, `Noise`, `Player`, `Rendering`, `VFX`).
- **Consequences:** Fast incremental compiles, clean adapter bridges (`S005–S018`), and zero dead legacy dependencies.

### `ADR-009` — Hard Out-of-Scope Firewall (`OUT_OF_SCOPE` for v1.0)
- **Status:** `CONFIRMED` · **Effective:** Permanent for v1.0
- **Decision:** The following features are **explicitly banned** from v1.0 production:
  - Open-world exploration, survival hunger/thirst/temperature meters, free-form base building, or drivable vehicles.
  - PvP competitive modes, Friendly Fire enabled by default, or cross-platform console ports.
  - Dedicated cloud servers, Host Migration mid-match (`REQ-NET-003`), or Solo mid-match save/resume (`D-004`).
  - Microtransactions, paid loot boxes, or pay-to-win damage boosters.
- **Consequences:** Protects the 3–6 month timeline and prevents feature creep from derailing `G3` and `G6`.

### `ADR-010` — Single Balance Authority (`BL-CZ-*` & `BalanceCatalog.cs`) with Checksum Handshake
- **Status:** `IMPLEMENTED_DOMAIN` · **Effective:** `S001`
- **Decision:** All numerical game parameters live in `BalanceCatalog.CreateDefaultV2()`. Clients joining a Steam/NGO lobby transmit `BalanceCatalog.ComputeChecksum()` (SHA-256); mismatches are immediately rejected (`REQ-DAT-002`).
- **Consequences:** Eliminates silent client/host desyncs caused by mismatched tuning files or tampered builds.

### `ADR-011` — Pure C# Domain (`noEngineReferences: true`) & Idempotent `CoopEconomyEscrow`
- **Status:** `IMPLEMENTED_DOMAIN` · **Effective:** `S001`
- **Decision:** `LastSignal.CoopZombies.Domain.asmdef` enforces `"noEngineReferences": true` and `"references": []`. Every economy mutation requires a unique `CommandId(int PlayerSlot, long Sequence)` validated by `CoopEconomyEscrow` to reject duplicate RPCs (`TransactionStatus.DuplicateCommand`).
- **Consequences:** Enables sub-second `.NET 9` automated verification without launching Unity and eliminates double-spend race conditions under packet loss.

### `ADR-012` — Asset-Free-First (`S001–S042` → `G3`) & Windows Retail QA Authority
- **Status:** `CONFIRMED` · **Effective:** `S001`
- **Decision:** Paid Synty POLYGON assets remain locked behind Gate `G3` (`S042`). Furthermore, macOS Editor FPS is explicitly disqualified as a release performance metric; final frame-time certification (`p95 <= 16.67 ms` @ 1080p High, 4P + 40 zombies + 4 flashlights) is conducted exclusively on **Windows 10/11 DX11/DX12 Standalone Player** builds (`REQ-PERF-001`).

---

## 4. Locked Decision Register (`D-001` – `D-008`)

| Decision ID | Topic | Locked Resolution | Lock Status | Target Enforcement Sprint / Gate |
|---|---|---|---|---|
| **`D-001`** | **Art Direction** | **Low-Poly POLYGON (`URP 17.5.0`)** with Cold Tactical Night palette (`#252B2F`, `#3F464B`, `#D99B26`, `#38BDF8`, `#C044E5`, `#2EC770`). Zero-code swap via `CoopPolygonThemeCatalog`. Purchase deferred until `G3` PASS. | `LOCKED (2026-12-02)` | Lock `S002 (G0)` · Purchase/Import `S043 (P04)` |
| **`D-002`** | **Netcode Stack** | **Unity Netcode for GameObjects (`NGO 2.x`)** + Steam Networking Sockets P2P Relay behind `ICoopNetworkTransport` (`LS_HAS_NGO` conditional compile). | `LOCKED (2026-12-02)` | Lock `S002 (G0)` · Integration `S019–S030 (G2)` |
| **`D-003`** | **Late-Join Policy** | Clients may join an active lobby via invite or room code through **Wave 1–3** (`CurrentWave <= 3`). Joins at Wave 4+ enter Spectator until next wave or are restricted to Lobby. | `CONFIRMED` | `S029 (G2)` |
| **`D-004`** | **Solo Mid-Match Save** | Deferred out of v1.0 (`DEFERRED`). Target session length is `25–45 min` to Wave 15 Exfil; local `Esc` Pause covers interruptions. | `DEFERRED` | Re-evaluate post-`G5` (`S064`) |
| **`D-005`** | **Friendly Fire** | **Disabled by default** to prevent griefing in co-op kiting corridors; optional Hardcore Lobby Mutator flag available for private lobbies. | `CONFIRMED` | `S026–S028 (G2)` |
| **`D-006`** | **Starting Loadout** | Every player spawns with `M9 Tact-9mm` (`wpn_m9_9mm`, `15/120`), `CrowbarLowPoly` melee, `500 SP`, `0 Salvage`, `100 HP`, `0 AP`. | `IMPLEMENTED` | Verified `S002 (G0)` |
| **`D-007`** | **Commercial Launch & Pricing** | Steam Early Access / 1.0 launch target in the `\$14.99–\$19.99` indie co-op tier, preceded by a free Public Steam Demo (`G5`). | `CONFIRMED` | `S064 (G5)` · `S065–S072 (G6)` |
| **`D-008`** | **Squad Communication** | Mandatory 6-way **Tactical Ping Wheel** (`Middle Click`) with localized audio/HUD callouts for mic-free coordination; Steam Voice optional. | `CONFIRMED` | `S035 (G3)` |

---

## 5. Change Control & Escalation Protocol

```mermaid
flowchart TD
    Req["Proposed Scope / Balance / Architecture Change"] --> CheckADR{"Violates ADR-001..012<br/>or D-001..D-008?"}
    CheckADR -->|No| Minor["Standard Sprint Task<br/>Update BalanceCatalog + Docs + Tests"]
    CheckADR -->|Yes| DCR["Draft Decision Change Request<br/>(08_Decision_Change_Template.md)"]
    DCR --> Impact["Assess Schedule, Netcode, Asset-Free-First<br/>& Gate (G0..G6) Impact"]
    Impact --> Owner{"Project Owner Approval?"}
    Owner -->|Rejected| Archive["Log Rejection & Keep Current Lock"]
    Owner -->|Approved| Update["Update ADR/D-Record + Traceability Matrix<br/>+ Re-run Static Audit & Checksum"]
```

### 5.1 Non-Negotiable Audit Gates
Before any sprint in `S001–S072` closes, the following automated boundary checks must return zero violations:
1. `python3 Tools/cz-s001-verify.py static-audit` → `PASS_STATIC_AUDIT` (`noEngineReferences: true`, `0` illegal cross-assembly references, `0` scripts inside `Assets/ThirdParty/`).
2. `python3 Tools/cz-s002-verify.py static-audit` → `PASS_S002_STATIC_AUDIT` (`activeInputHandler: 1`, `0` `UnityEngine.Input.` calls, `URP 17.5.0` clean).
3. `dotnet test` / `CzDomainVerify` → `100% PASS` on all Pure C# Domain tests (`25+` growing to `80+` tests across `P00–P03`).

---

## 6. Deep-Dive Architectural Boundary Specifications

### 6.1 Pure C# Domain Contract (`LastSignal.CoopZombies.Domain`)
The following `.asmdef` manifest is enforced verbatim across `S001–S072` and audited on every commit by `Tools/cz-s001-verify.py`:

```json
{
  "name": "LastSignal.CoopZombies.Domain",
  "rootNamespace": "LastSignal.CoopZombies.Domain",
  "references": [],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": true
}
```

#### Allowed vs. Prohibited Dependencies in Domain Layer
| Dependency Category | Allowed? | Concrete Examples | Enforcement Mechanism |
|---|---|---|---|
| .NET BCL Primitives & Collections | **YES** | `System`, `System.Collections.Generic`, `System.Text`, `System.Security.Cryptography` | Compiler + `.NET 9` `CzDomainVerify` |
| Deterministic Math | **YES** | `System.Math`, `System.MathF`, custom `CoopVector3` / `CoopQuantization` structs | Compiler + `noEngineReferences: true` |
| Unity Engine Types | **FORBIDDEN** | `UnityEngine.Vector3`, `MonoBehaviour`, `ScriptableObject`, `Time.deltaTime` | Unity `.asmdef` build error + `cz-s001` |
| Unity Netcode Types | **FORBIDDEN** | `NetworkBehaviour`, `NetworkVariable<T>`, `FastBufferWriter` | Unity `.asmdef` build error + `cz-s001` |
| Runtime Game Assembly | **FORBIDDEN** | `LastSignal.Runtime.*`, `WeaponController`, `ZombieController` | Zero `.asmdef` references |
| Non-Deterministic Wall Clock | **FORBIDDEN** | `DateTime.Now`, `System.Random()` without explicit seed inside simulation | Code review + Unit test determinism checks |

### 6.2 Scope Boundary Decision Matrix (`IN_SCOPE` vs `DEFERRED` vs `OUT_OF_SCOPE`)

| Feature / Capability | v1.0 Classification | Governing ADR/D | Rationale & Alternative in v1.0 |
|---|---|---|---|
| 1–4P Listen-Server Co-op via Steam P2P Relay | `IN_SCOPE` | `ADR-001`, `D-002` | Zero server hosting cost; native Steam friend invite + room code. |
| 1P Solo Mode with `Esc` Full Pause & Self-Revive | `IN_SCOPE` | `ADR-001`, `REQ-VIS-001` | Uses `LocalLoopbackTransportAdapter` with zero network sockets. |
| 3 Hand-Crafted Single-Resident Arenas (`120–160 m`) | `IN_SCOPE` | `ADR-003` | *Ash Creek*, *Pine Ridge Mill*, *Blackwater Clinic* (`100%` baked NavMesh & Occlusion). |
| 2-Slot Firearm Loadout + `CrowbarLowPoly` Melee | `IN_SCOPE` | `ADR-005`, `D-006` | Keeps combat tempo brisk; eliminates grid-inventory pause friction. |
| 5-Stage Interruptible Reload + `0.45 m` Swarm Grace | `IN_SCOPE` | `ADR-006`, `REQ-CMB-001` | Signature tactile combat identity differentiating from arcade clones. |
| `OpenFracture` Limb Severing & Deliberate Crawlers | `IN_SCOPE` | `ADR-006`, `REQ-CMB-002` | Tactical wave pacing tool; `Reduced Gore` preserves Crawler mechanic. |
| Guided 3-Step Relay Quest + Wave `15+` Exfil / Endless | `IN_SCOPE` | `ADR-006`, `REQ-VIS-002` | Gives squads a concrete `25–45 min` victory condition plus infinite replayability. |
| Secret Hardcore Easter Egg + `6`-Perk Expansion | `IN_SCOPE` (`S058`) | `LS-DOC-16` | Rewards veteran CoD Zombies puzzle solvers without blocking casual players. |
| Solo Mid-Match Save & Resume | `DEFERRED` | `D-004` | Sessions average `25–45 min`; re-evaluate post-`G5` based on Demo feedback. |
| Dedicated Linux/Windows Headless Servers | `OUT_OF_SCOPE` | `ADR-009` | Violates solo/indie ops budget; Listen-Server Steam P2P is sufficient for 1–4P PvE. |
| Mid-Match Host Migration | `OUT_OF_SCOPE` | `ADR-009`, `REQ-NET-003` | High complexity/desync risk; mitigated via `MetaProfileStore.FlushHostDropProgress`. |
| Open-World Survival (Hunger/Thirst/Vehicles/Building) | `OUT_OF_SCOPE` | `ADR-009` | Permanently outside product vision; rejected on sight. |
| Competitive PvP / Default Friendly Fire | `OUT_OF_SCOPE` | `ADR-009`, `D-005` | Pure PvE co-op focus; optional private-lobby Hardcore mutator only. |
| Paid Microtransactions / P2W Boosters | `OUT_OF_SCOPE` | `ADR-007`, `D-007` | Premium `\$14.99–\$19.99` Steam release; all Armory unlocks earned via gameplay. |

---

## 7. Governance Audit Trail & Compliance Verification Commands

### 7.1 Automated Static Audits (Bucket A)
Every sprint closure executes the following CLI suite from the Unity repository root:

```bash
# 1. Domain boundary, ThirdParty immutability, orphan .meta & legacy token audit
python3 Tools/cz-s001-verify.py static-audit

# 2. New Input System (activeInputHandler: 1), zero UnityEngine.Input., URP 17.5.0 lock
python3 Tools/cz-s002-verify.py static-audit

# 3. Offline .NET 9 Pure C# Domain Test Suite (25/25 baseline -> 80+ by G3)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --verbosity normal
```

### 7.2 Failure Modes & Remediation Protocol
| Audit Failure Signature | Root Cause | Mandatory Remediation |
|---|---|---|
| `ERR_DOMAIN_UNITY_REF` | `using UnityEngine;` added inside `CoopZombies/Domain/` | Extract Unity dependency behind an interface in `Domain` and implement adapter in `Runtime`. |
| `ERR_LEGACY_INPUT_CALL` | `Input.GetKey*` or `Input.GetAxis*` detected | Replace with `PlayerInputReader` / `UnityEngine.InputSystem.InputAction`. |
| `ERR_THIRDPARTY_SCRIPT` | Custom `.cs` file placed inside `Assets/ThirdParty/` | Relocate script to `Assets/LastSignal/Scripts/` and preserve vendor `.meta`. |
| `ERR_PRE_G3_POLYGON_REF` | Direct paid POLYGON prefab path referenced before `S043` | Route reference exclusively through `CoopPolygonThemeCatalog.asset`. |
| `ERR_CHECKSUM_MISMATCH` | `BalanceCatalog.cs` edited without updating `BL-CZ-*` docs/tests | Synchronize `14_Balance_Catalog_BL_CZ.md` and update expected SHA-256 test fixture. |

### 7.3 Decision Sign-Off Ledger
| Record ID | Date | Approver | Scope Covered | Evidence Artifact |
|---|---|---|---|---|
| `S001-SIGN` | `2026-12-02` | Project Owner | `ADR-001..012`, Pure C# Domain `9` scripts, `25/25 PASS` | `06_Implementation_Records/S001_Foundation/03_S001_Completion_Report.md` |
| `D001-LOCK` | `2026-12-02` | Project Owner | Low-Poly POLYGON (`URP 17.5.0`), Purchase at `S043` (`G3+`) | `06_Implementation_Records/S002_Lock_and_Arena/01_D001_Art_Direction_Lock.md` |
| `D002-LOCK` | `2026-12-02` | Project Owner | Unity NGO `2.x` + Steam P2P (`LS_HAS_NGO`) | `06_Implementation_Records/S002_Lock_and_Arena/02_D002_Netcode_Stack_Lock.md` |
| `G0-PENDING` | Pending | Project Owner | Unity Editor `CZ_Arena_AshCreek` + `25/25` EditMode TestRunner | `06_Implementation_Records/S002_Lock_and_Arena/04_S002_Owner_Handoff.md` |
---


---

<!-- SOURCE: 01_Governance_and_Vision/03_Requirements_Traceability.md -->

# Master Requirements Traceability Matrix (`REQ-*` → Code → `S001–S072` → Gate)

> **Purpose:** Bidirectional traceability linking every normative requirement (`REQ-*`) to its governing specification (`LS-DOC-*`), concrete C# assembly/class, target sprint(s) in the **72-Sprint Production Plan (`S001–S072`)**, release gate (`G0–G6`), and exact verification method.

---

## 1. Governance & Architectural Requirements (`REQ-GOV-*`, `REQ-ARC-*`, `REQ-DAT-*`)

| Req ID | Normative Rule | Spec | C# Module / File | Target Sprint(s) | Gate | Verification Method |
|---|---|---|---|---|---|---|
| `REQ-GOV-001` | Design intent and empirical test evidence are strictly separated; unexecuted Unity/MPPM/Soak tests never claim `PASS`. | `LS-DOC-01` | All repo + `06_Implementation_Records/` | Continuous (`S001–S072`) | `G0–G6` | Audit Receipts + Gate Checklists |
| `REQ-GOV-002` | Balance/behavior changes sync atomically across `BalanceCatalog.cs`, `14_Balance_Catalog_BL_CZ.md`, and Traceability Matrix. | `LS-DOC-01` | `BalanceCatalog.cs`, `BL-CZ-*` | Continuous (`S001–S072`) | `G0–G6` | `ComputeChecksum()` + Doc Audit |
| `REQ-GOV-003` | Approved v4.0 ADRs (`ADR-001..012`) and Decisions (`D-001..D-008`) bind all sprints unless formally amended. | `LS-DOC-01` | Governance Docs | Continuous | `G0–G6` | DCR Review (`08_Decision_Change_Template`) |
| `REQ-ARC-001` | Pure C# Domain DTOs and rules hold zero `UnityEngine` / `GameObject` references (`noEngineReferences: true`). | `LS-DOC-03` | `LastSignal.CoopZombies.Domain.asmdef` | **`S001 (DONE)`** | `G0` | `CoopZombiesArchitectureBoundaryTests` + `cz-s001` |
| `REQ-ARC-002` | All Domain rules execute headless in `.NET 9` and Unity EditMode without loading scenes. | `LS-DOC-03` | `Scripts/Tests/CoopZombies/` | **`S001–S002 (25 PASS)`** → `S004` | `G0` | `.NET 9` `CzDomainVerify` + Unity TestRunner |
| `REQ-DAT-001` | Persistent `PersistentProfileId` / `WeaponId` strictly separated from ephemeral `MatchPlayerId` / `NetworkObjectId`. | `LS-DOC-04` | `CoopIdentifiers.cs`, `MetaProfileStore.cs` | **`S001 (DONE)`** → `S038` | `G0`, `G3` | `MetaProfileStoreTests` |
| `REQ-DAT-002` | Lobby join enforces `BalanceCatalog.ComputeChecksum()` SHA-256 handshake; mismatched clients are rejected. | `LS-DOC-04` | `BalanceCatalog.cs`, Lobby Handshake | `S026`, `S037` | `G2`, `G3` | MPPM Negative Checksum Test |

---

## 2. Vision, Input, Interaction & Economy Requirements (`REQ-VIS-*`, `REQ-INP-*`, `REQ-INT-*`, `REQ-ECO-*`, `REQ-SUR-*`)

| Req ID | Normative Rule | Spec | C# Module / File | Target Sprint(s) | Gate | Verification Method |
|---|---|---|---|---|---|---|
| `REQ-VIS-001` | 1P Solo `Esc` pauses simulation (`timeScale = 0`); 2–4P Co-op opens UI overlay without pausing. | `LS-DOC-02` | `CoopZombieMatchController.cs` | `S034`, `S037` | `G3` | PlayMode (1P) + MPPM (2P) |
| `REQ-VIS-002` | Every map door, power switch, Relay defense, and Secret EE step is 100% completable in 1P Solo. | `LS-DOC-02` | `CoopRelayQuestController`, `PlayerMatchLedger` | `S031–S032`, `S058` | `G3`, `G5` | 1P Solo Full Exfil & EE Run |
| `REQ-VIS-003` | Supply Box RNG never softlocks progression; Wall Buys + Overclock T1–T3 clear Wave 15+ Exfil. | `LS-DOC-02` | `CoopWeaponLoadoutDomain`, `BalanceCatalog` | `S018`, `S041` | `G1`, `G3` | Automated DPS Curve + 4P Playtest |
| `REQ-VIS-004` | Dead players spectate until wave end and respawn at next Intermission with `M9 Tact-9mm`. | `LS-DOC-02` | `CoopZombieMatchController.cs` | `S028` | `G2` | MPPM 4P Bleedout & Respawn Test |
| `REQ-INP-001` | New Input System ONLY (`activeInputHandler: 1`), zero `UnityEngine.Input.`, plus Client-Side Prediction (CSP). | `LS-DOC-05` | `CoopPlayerController`, `PlayerInputReader` | `S002`, `S005`, `S022` | `G0`, `G2` | `cz-s002` Audit + MPPM `120 ms` CSP |
| `REQ-INT-001` | HUD prompt matches Host authority 1:1; Priority: `Revive > Power-Up > Barricade (F) > Station (E)`. | `LS-DOC-06` | `CoopInteractables.cs` | `S017`, `S027` | `G1`, `G2` | PlayMode + MPPM Overlap Test |
| `REQ-ECO-001` | Window barricade repair awards `+15 SP/plank` capped strictly at `150 SP` per player per wave. | `LS-DOC-08` | `CoopEconomyEscrow.cs` | **`S001 (DONE)`** → `S017` | `G0`, `G1` | `CoopEconomyEscrowTests` |
| `REQ-ECO-002` | 5 Power-Up drops draw from a shuffle-bag pity pool preventing 4x repeats or long droughts. | `LS-DOC-08` | `CoopPowerUpDropPool` | `S018` | `G1` | EditMode 10,000-Roll Distribution Test |
| `REQ-SUR-001` | `45s` Downed bleedout, `15s` grace + `10s` per-Perk decay, `4.0s/2.0s` Revive (`+150 SP`), Solo Self-Revive (`1` start, max `3`). | `LS-DOC-09` | `CoopEconomyEscrow.cs`, `CoopReviveController` | **`S001 (Domain)`** → `S028` | `G0`, `G2` | `CoopEconomyEscrowTests` + MPPM |

---

## 3. Combat, AI, Maps, Perks & Environment Requirements (`REQ-CMB-*`, `REQ-AI-*`, `REQ-MAP-*`, `REQ-PRK-*`, `REQ-ENV-*`)

| Req ID | Normative Rule | Spec | C# Module / File | Target Sprint(s) | Gate | Verification Method |
|---|---|---|---|---|---|---|
| `REQ-CMB-001` | 4-tier hitmarkers, 5-stage interruptible reload (`QuickHands 0.60x`), dual-raycast `0.45 m` swarm grace. | `LS-DOC-10` | `Runtime/Combat/`, `WeaponRuntimeAdapter` | `S005–S010` | `G1` | PlayMode Reload/Swarm Suite |
| `REQ-CMB-002` | `OpenFracture` leg severing (`45%` HP) converts zombie to `0.85 m/s` Crawler; head-pop awards `+40 SP` crit bonus. | `LS-DOC-10` | `ZombieDismemberment`, `CoopZombieAgent` | `S014`, `S025` | `G1`, `G2` | PlayMode + MPPM `DismemberMask` Sync |
| `REQ-AI-001` | All `NavMeshAgent` pathing, barricade tearing, and AI state machines execute **Host-only**; clients interpolate snapshots. | `LS-DOC-11` | `CoopZombieAgent`, `ZombieNavigation` | `S013`, `S025` | `G1`, `G2` | MPPM Client Component Audit (`0` NavMeshAgent) |
| `REQ-AI-002` | `0.25s` per-player attack token prevents simultaneous multi-hit instant kills inside dense swarms. | `LS-DOC-11` | `ZombieAttackTokenArbitrator` | `S016` | `G1` | PlayMode 20-Zombie Surround Test |
| `REQ-AI-003` | Zombies `> 45 m` away or stuck `> 12s` re-queue to nearest active window preserving remaining HP. | `LS-DOC-11` | `WaveDirectorDomain.RequeueStrandedZombie` | **`S001 (DONE)`** → `S016` | `G0`, `G1` | `WaveDirectorDomainTests` + PlayMode |
| `REQ-AI-004` | Spawn selector forbids spawning within `8 m` inside any player's forward view frustum. | `LS-DOC-11` | `CoopSpawnNodeSelector` | `S016` | `G1` | PlayMode Frustum Assertion |
| `REQ-MAP-001` | Zero dead ends (min `2` exits per unlockable zone), `>= 4.5 m` corridors, `10–14 m` kiting rings, `1u = 1m` anchors. | `LS-DOC-13` | `CZ_Arena_AshCreek`, `PineRidgeMill`, `BlackwaterClinic` | `S002`, `S039–S040`, `S047–S049` | `G0`, `G3`, `G4` | Automated Geometry & NavMesh Audit |
| `REQ-PRK-001` | All 6 Field Perks (`VanguardRig`, `QuickHands`, `FieldMedic`, `Overdrive`, `HollowPoint`, `DeadEye`) require `powerOnline == true`. | `LS-DOC-14` | `CoopEconomyEscrow`, `CoopPerkMachineInteractable` | `S002`, `S017`, `S027` | `G0`, `G1`, `G2` | EditMode + PlayMode + MPPM |
| `REQ-ENV-001` | Client graphics quality presets never degrade flashlight reach or zombie silhouette readability at `15–30 m`. | `LS-DOC-15` | `RenderPipelineAdapter`, Lighting Presets | `S033`, `S050–S051` | `G3`, `G4` | Owner Visual QA (Low/Med/High/Ultra) |

---

## 4. Netcode, Persistence, Art, Performance & QA Requirements (`REQ-NET-*`, `REQ-SAV-*`, `REQ-UI-*`, `REQ-ART-*`, `REQ-PERF-*`, `REQ-QA-*`)

| Req ID | Normative Rule | Spec | C# Module / File | Target Sprint(s) | Gate | Verification Method |
|---|---|---|---|---|---|---|
| `REQ-NET-001` | `D-002` Unity NGO `2.x`, bandwidth `<= 80 KB/s` per client (`531B` @ `30 Hz` = `~15.56 KB/s`), Host rewind `<= 200 ms`. | `LS-DOC-25` | `NetcodeProtocol`, `LagCompensationBuffer`, `NgoTransportAdapter` | `S001–S002`, `S019–S023`, `S030` | `G0`, `G2` | `NetcodeSpikeCodecTests` + MPPM Wireshark/Profiler |
| `REQ-NET-002` | Client disconnect scales pending wave spawn queue proportionally via `OnPlayerDisconnected` with zero softlock. | `LS-DOC-25` | `WaveDirectorDomain.cs` | **`S001 (DONE)`** → `S029` | `G0`, `G2` | `WaveDirectorDomainTests` + MPPM Drop |
| `REQ-NET-003` | No Host Migration in v1.0; Host drop triggers clean client disconnect UI and atomic XP/Mastery flush. | `LS-DOC-25` | `MetaProfileStore.FlushHostDropProgress` | `S029`, `S038` | `G2`, `G3` | MPPM Host Kill Test |
| `REQ-SAV-001` | `MetaProfileStore` uses `.tmp` + SHA-256 + `.bak` atomic commit; recovers transparently from file corruption. | `LS-DOC-17` | `MetaProfileStore.cs` | **`S001 (DONE)`** → `S038`, `S060` | `G0`, `G3`, `G5` | `MetaProfileStoreTests` + Steam Cloud QA |
| `REQ-UI-001` | Full accessibility: Reduced Gore (Crawler parity preserved), colorblind hitmarkers, directional subtitles, shake toggle, rebinding. | `LS-DOC-18` | `CoopZombiesHud`, Settings, `ZombieDismemberment` | `S034`, `S038`, `S051` | `G3`, `G4` | Owner UX & Accessibility Checklist |
| `REQ-ART-001` | `D-001` Low-Poly POLYGON lock; zero paid POLYGON before `G3`; zero-code swap via `CoopPolygonThemeCatalog`. | `LS-DOC-19` | `CoopPolygonThemeCatalog.cs` | `S002`, `S043–S046` | `G0`, `G4` | Static Audit + Prefab Swap Verification |
| `REQ-ART-002` | Cold Tactical Night palette (`#252B2F`, `#3F464B`, `#D99B26`, `#38BDF8`, `#C044E5`, `#2EC770`); no bright arcade lighting. | `LS-DOC-19` | `CoopPolygonThemeCatalog`, URP Volumes | `S002`, `S033`, `S050` | `G0`, `G3`, `G4` | Visual Palette Audit |
| `REQ-ART-003` | `ProductionAudio` Priority Voice Bus ensures gunfire/rain never ducks *Runner* breaths or *Howler* screams. | `LS-DOC-19` | `Runtime/Audio/`, `ProductionAudio` | `S011`, `S015`, `S051` | `G1`, `G4` | Audio Mixing Bus Verification |
| `REQ-PERF-001` | Windows DX11/DX12 standalone (`RTX 3060`, 1080p High, 4P + 40 zombies + 4 flashlights) hits `p95 <= 16.67 ms` (`60+ FPS`). | `LS-DOC-20` | Full Stack | `S052–S054`, `S064` | `G4`, `G5` | Windows Profiler + 2-Hour Soak |
| `REQ-PERF-002` | Lowering graphics quality never disables 40-zombie gameplay cap or audio threat cues. | `LS-DOC-20` | Quality Manager + AI | `S054` | `G4` | Windows Low/High Parity Test |
| `REQ-PERF-003` | Zero-alloc hot paths (`0 B/frame` GC during sustained combat), `<= 2.5 ms` Host AI CPU, `<= 150` draw calls, `<= 1.5 GB` VRAM. | `LS-DOC-20` | Pools, `WaveDirector`, URP `17.5.0` | `S012`, `S052–S053` | `G1`, `G4` | Unity Memory & CPU Profiler |
| `REQ-QA-001` | Any open `S0` defect (Crash, Desync, Softlock, Save Loss, Double-Spend) automatically marks its Gate `BLOCKED`. | `LS-DOC-22` | QA Gates `G0–G6` | All Gates (`S003`..`S072`) | `G0–G6` | Gate Sign-Off Receipt |

---

## 5. Gate Coverage Summary (`G0` → `G6`)

| Gate | Sprint | Cumulative Requirements Verified | Unlocks |
|---|---|---|---|
| **`G0`** | `S003` | `REQ-GOV-001..003`, `REQ-ARC-001..002`, `REQ-DAT-001`, `REQ-ECO-001`, `REQ-ART-001..002` (Lock) | Phase `P01` (Hybrid Combat & AI) |
| **`G1`** | `S018` | `REQ-CMB-001..002`, `REQ-AI-001..004` (1P), `REQ-ECO-002`, `REQ-INT-001` (1P), `REQ-PRK-001`, `REQ-ART-003` | Phase `P02` (Unity NGO `2.x` Netcode) |
| **`G2`** | `S030` | `REQ-NET-001..003`, `REQ-INP-001` (CSP), `REQ-SUR-001` (4P), `REQ-VIS-004`, `REQ-DAT-002`, `REQ-INT-001` (4P) | Phase `P03` (Full Loop & Steam P2P) |
| **`G3`** | `S042` | `REQ-VIS-001..003`, `REQ-SAV-001`, `REQ-UI-001` (Core), `REQ-MAP-001` (Maps 1–2), `REQ-ENV-001` | **Synty POLYGON Purchase & Phase `P04`** |
| **`G4`** | `S054` | `REQ-ART-001..003` (Final), `REQ-MAP-001` (All 3 Maps), `REQ-PERF-001..003`, `REQ-UI-001` (Reduced Gore) | Phase `P05` (Arsenal, EE & Playtest) |
| **`G5`** | `S064` | Full 12+ Weapons + 2 Wonders, Secret EE, TR/EN, Steam Cloud/Achievements, 2h Windows Soak | **Public Steam Demo & Phase `P06`** |
| **`G6`** | `S072` | Store RC, Launch Ops, 14-Day Hotfix Stabilization, `0` Open `S0/S1` | **Commercial 1.0 / EA Launch** |

---

## 6. Requirement-to-Test Automated Verification Matrix

Every `REQ-*` ID maps directly to automated test fixtures across `.NET 9` (`CzDomainVerify`), Unity EditMode (`LastSignal.CoopZombies.Tests`), Unity PlayMode, Unity 6 MPPM, and Windows Standalone Soak suites:

| Test Suite / Fixture | Execution Layer | Verified Requirements | Target Sprint |
|---|---|---|---|
| `CoopZombiesArchitectureBoundaryTests.cs` | `.NET 9` + EditMode | `REQ-ARC-001`, `REQ-ARC-002`, `REQ-GOV-003` | `S001 (DONE)` |
| `WaveDirectorDomainTests.cs` | `.NET 9` + EditMode | `REQ-AI-003`, `REQ-NET-002`, `REQ-VIS-004` | `S001 (DONE)` |
| `CoopEconomyEscrowTests.cs` | `.NET 9` + EditMode | `REQ-ECO-001`, `REQ-SUR-001`, `REQ-PRK-001` | `S001 (DONE)` |
| `CoopWeaponLoadoutTests.cs` | `.NET 9` + EditMode | `REQ-VIS-003`, `REQ-CMB-001` (Domain ammo) | `S002 (DONE)` |
| `LagCompensationBufferTests.cs` | `.NET 9` + EditMode | `REQ-NET-001` (`<= 200 ms` rewind clamp) | `S002 (DONE)` |
| `NetcodeSpikeCodecTests.cs` | `.NET 9` + EditMode | `REQ-NET-001` (`531B` frame, `~15.56 KB/s`) | `S002 (DONE)` |
| `MetaProfileStoreTests.cs` | `.NET 9` + EditMode | `REQ-DAT-001`, `REQ-SAV-001` (SHA-256 + `.bak`) | `S001 (DONE)` |
| `CoopReloadAndSwarmGracePlayModeTests.cs` | Unity PlayMode | `REQ-CMB-001` (5-stage reload, `0.45 m` grace) | `S006–S007` |
| `CoopDismembermentCrawlerPlayModeTests.cs` | Unity PlayMode | `REQ-CMB-002`, `REQ-UI-001` (Reduced Gore parity) | `S014` |
| `CoopZombieFairHordePlayModeTests.cs` | Unity PlayMode | `REQ-AI-001`, `REQ-AI-002`, `REQ-AI-004` | `S016` |
| `CoopPowerUpPityPoolTests.cs` | `.NET 9` + EditMode | `REQ-ECO-002` (10k roll chi-square distribution) | `S018` |
| `CoopMppmNetcodeIntegrationSuite` | Unity 6 MPPM (4P) | `REQ-NET-001..003`, `REQ-INP-001`, `REQ-INT-001`, `REQ-DAT-002` | `S030` |
| `CoopRelayAndExfilSoloPlayModeTests.cs` | Unity PlayMode (1P) | `REQ-VIS-001`, `REQ-VIS-002` | `S031–S032` |
| `CoopMapTopologyAuditEditorTool.cs` | Unity Editor Audit | `REQ-MAP-001` (corridor width, dead-end graph) | `S039–S040` |
| `WindowsRetailSoakProfilerSuite` | Windows DX11/DX12 | `REQ-PERF-001..003`, `REQ-ENV-001`, `REQ-ART-001..003` | `S054`, `S064` |

---

## 7. Orphan & Regression Audit Rules

1. **Zero Orphan Requirements:** Every `REQ-*` defined in `01_Governance_and_Vision` through `04_Art_and_Audio` MUST appear in this matrix with a non-empty C# Module, Sprint ID, and Verification Method.
2. **Zero Orphan Sprints:** Every sprint `S001–S072` in `05_Production_Plan/sprints/` MUST trace back to at least one `REQ-*`, `ADR-*`, `D-*`, or `G0–G6` Gate deliverable.
3. **Regression Escalation (`REQ-QA-001`):** If a previously `DONE` requirement fails in a later sprint (e.g., `S019` NGO install accidentally adds a `UnityEngine` reference to `Domain`), the defect is automatically classified **`S0 — Blocker`** and halts sprint progression until fixed.
4. **Traceability Update Cadence:** Updated at the close of every Phase (`P00`–`P06`) and whenever a Decision Change Request (`08_Decision_Change_Template.md`) modifies scope or balance.

---

## 8. Requirement Coverage Heatmap by Phase (`P00` – `P06`)

| Phase | Sprints | Primary Requirement Families Delivered | Gate Verified |
|---|---|---|---|
| **`P00` Foundation & Lock** | `S001–S004` | `REQ-GOV-*`, `REQ-ARC-*`, `REQ-DAT-001`, `REQ-ECO-001`, `REQ-ART-001..002` (Locks) | `G0` |
| **`P01` Combat, AI & Stations** | `S005–S018` | `REQ-CMB-*`, `REQ-AI-*`, `REQ-ECO-002`, `REQ-INT-001` (1P), `REQ-PRK-001`, `REQ-ART-003` | `G1` |
| **`P02` Unity NGO 2.x Netcode** | `S019–S030` | `REQ-NET-*`, `REQ-INP-001` (CSP), `REQ-SUR-001` (4P), `REQ-VIS-004`, `REQ-DAT-002` | `G2` |
| **`P03` Full Loop, Steam & Graybox** | `S031–S042` | `REQ-VIS-001..003`, `REQ-SAV-001`, `REQ-UI-001`, `REQ-MAP-001` (Maps 1–2), `REQ-ENV-001` | `G3` |
| **`P04` POLYGON Art & 60 FPS** | `S043–S054` | `REQ-ART-001..003` (Final), `REQ-MAP-001` (Map 3), `REQ-PERF-001..003`, `REQ-UI-001` (Gore) | `G4` |
| **`P05` Expansion & Playtest** | `S055–S064` | Arsenal 12+2, Secret EE (`REQ-VIS-002`), TR/EN, Steam Cloud (`REQ-SAV-001`), 2h Soak | `G5` |
| **`P06` Release & Launch Ops** | `S065–S072` | Store RC, `REQ-QA-001` Zero `S0/S1`, Launch Monitoring & 14-Day Hotfixes | `G6` |
---


---

<!-- SOURCE: 03_Technical_Architecture/01_System_Architecture_Overview.md -->

# System Architecture Overview: Hexagonal Pure C# Domain & Modular Runtime (`118` Active Scripts)

> **Verified Repository Baseline (`2026-12-02`):** Unity `6000.5.0f1` · **URP `17.5.0`** · **New Input System ONLY (`activeInputHandler: 1`)** · **`Assets/`: `1.7 GB`** (`Assets/LastSignal`: `43 MB` · `Assets/ThirdParty`: `1.6 GB`) · **`118` Active C# Scripts** (`9` Domain + `9` Co-op Runtime + `2` Co-op Editor + `7` Test Fixtures [`25` unit tests] + `91` Modular `LastSignal.Runtime`).

---

## 1. Hexagonal Clean Architecture & Dependency Direction

Project: Last Signal enforces a **strictly acyclic, four-tier assembly architecture** so game rules, economy, wave math, binary netcode framing, lag-compensation geometry, and SHA-256 profile persistence execute headlessly in `.NET 9` (`< 1.0 s`) while Unity presentation, URP `17.5.0` rendering, `OpenFracture` dismemberment, and Unity NGO `2.x` transport sit cleanly on the outer adapter ring.

```mermaid
flowchart TD
    subgraph Ring0["Ring 0: Pure C# Domain (noEngineReferences: true)"]
        Domain["LastSignal.CoopZombies.Domain (9 C#)<br/>CoopIdentifiers · BalanceCatalog · WaveDirectorDomain<br/>CoopEconomyEscrow · CoopWeaponLoadoutDomain · LagCompensationBuffer<br/>NetcodeProtocol · ICoopNetworkTransport · MetaProfileStore"]
    end

    subgraph Ring1["Ring 1: Co-op Orchestration & Adapters"]
        CZRT["LastSignal.CoopZombies.Runtime (9 C#)<br/>CoopZombieMatchController · CoopPlayerController · CoopZombieAgent<br/>CoopInteractables · CoopZombiesHud · CoopPolygonThemeCatalog<br/>ConditionalTransportAdapters (LS_HAS_NGO) · CoopNetcodeSpikeHarness · ArtBenchmarkController"]
    end

    subgraph Ring2["Ring 2: Modular URP Core (91 C# across 10 Folders)"]
        ModRT["LastSignal.Runtime (91 C#)<br/>AI · Audio · Character · Combat · Input<br/>Interaction · Noise · Player · Rendering · VFX"]
    end

    subgraph Verification["Verification & Tooling"]
        Tests["LastSignal.CoopZombies.Tests (7 Fixtures / 25+ Tests)"]
        Editor["LastSignal.CoopZombies.Editor (2 Authoring Menus)"]
        Tools["Tools/cz-s001-verify.py & cz-s002-verify.py"]
    end

    CZRT -->|"Direct Calls (Pure C#)"| Domain
    CZRT -->|"Narrow Adapters (S005-S018)"| ModRT
    Tests --> Domain
    Editor --> CZRT
    Tools -.->|"Static Boundary Audit"| Ring0
    Tools -.->|"Input & URP Audit"| Ring1
```

### 1.1 Hard Dependency Rules (`REQ-ARC-001`, `REQ-ARC-002`)
1. `LastSignal.CoopZombies.Domain` references **NOTHING** (`"references": []`, `"noEngineReferences": true`).
2. `LastSignal.Runtime` (`91` scripts) NEVER references `LastSignal.CoopZombies.Runtime` (zero circular dependencies).
3. `LastSignal.CoopZombies.Runtime` bridges `Domain` to `LastSignal.Runtime` exclusively through narrow adapters (`WeaponRuntimeAdapter`, `ZombieRuntimeAdapter`, `NgoTransportAdapter`).
4. `Assets/ThirdParty/` (`1.6 GB`) is immutable to custom code (`0` custom `.cs` scripts allowed).

---

## 2. Verified Script Inventory (`118` Active Scripts)

### 2.1 Co-op Zombies Core (`27` Scripts)
| Assembly | Count | Exact Script Manifest | Primary Responsibility |
|---|---:|---|---|
| **`LastSignal.CoopZombies.Domain`** | `9` | `CoopIdentifiers.cs`, `BalanceCatalog.cs`, `WaveDirectorDomain.cs`, `CoopEconomyEscrow.cs`, `CoopWeaponLoadoutDomain.cs`, `LagCompensationBuffer.cs`, `NetcodeProtocol.cs`, `ICoopNetworkTransport.cs`, `MetaProfileStore.cs` | Authoritative zero-Unity game rules, SHA-256 balance checksum, idempotent escrow, `<= 200 ms` hitbox rewind, `531B` binary snapshot codec, atomic profile persistence. |
| **`LastSignal.CoopZombies.Runtime`** | `9` | `CoopZombieMatchController.cs`, `CoopPlayerController.cs`, `CoopZombieAgent.cs`, `CoopInteractables.cs`, `CoopZombiesHud.cs`, `CoopPolygonThemeCatalog.cs`, `ConditionalTransportAdapters.cs`, `CoopNetcodeSpikeHarness.cs`, `ArtBenchmarkController.cs` | Match lifecycle orchestrator, New Input System FPS controller, 9 arena stations, HUD, zero-code POLYGON prefab catalog, `LocalLoopback` / `NgoTransportAdapter` (`LS_HAS_NGO`). |
| **`LastSignal.CoopZombies.Editor`** | `2` | `CoopZombiesArenaAuthoringMenu.cs`, `CoopS002AuthoringMenu.cs` | Automated generation of `CZ_Arena_AshCreek.unity`, `CoopPolygonThemeCatalog.asset`, Netcode Spike & Art Benchmark validation scenes. |
| **`LastSignal.CoopZombies.Tests`** | `7` | `CoopZombiesArchitectureBoundaryTests.cs`, `WaveDirectorDomainTests.cs`, `CoopEconomyEscrowTests.cs`, `CoopWeaponLoadoutTests.cs`, `LagCompensationBufferTests.cs`, `NetcodeSpikeCodecTests.cs`, `MetaProfileStoreTests.cs` | `25` passing offline `.NET 9` unit tests (expanding to `80+` across `S004–S042`). |

### 2.2 Modular `LastSignal.Runtime` Core (`91` Scripts across `10` Folders)
| Folder (`Assets/LastSignal/Scripts/Runtime/`) | Key Production Modules | Bridge Sprint(s) |
|---|---|---|
| **`AI/`** | `ZombieController`, `ZombieNavigation`, `ZombieHealth`, `ZombieDismemberment` (`OpenFracture`), `ZombieLocalizedWounds`, `ZombieAuditoryMemory`, `ZombieAudioPresenter`, `ZombieDefinition` | `S013–S016` (`P01`) |
| **`Combat/`** | `WeaponController` (5-stage reload, ballistics, recoil), `WeaponDefinition`, `WeaponRuntimeState`, `WeaponAudioPresenter`, `MeleeAttackResolver`, `MeleeWeaponController`, `MeleeWeaponPresenter`, `PlayerCombatController`, `IDamageable` | `S005–S010` (`P01`) |
| **`Character/`** | `FirstPersonWeaponGrip`, `CharacterWeaponRig`, Arm/Hand IK & weapon sockets, `CharacterInspectionCamera` | `S008` (ViewModel) & `S046` (POLYGON ArmIK) |
| **`Player/`** | `PlayerInputReader` (New Input System), `FirstPersonLook`, `PlayerLocomotionPresenter` | `S005`, `S022` |
| **`Audio/`** | `ProductionAudio` (Priority Voice Bus), `FootstepAudioPresenter` | `S011` |
| **`Noise/`** | `GameplayNoiseSystem`, `GameplayNoiseEvent`, `GameplayNoiseContext` (Noise Decoy & Howler) | `S016` |
| **`VFX/`** | Blood bursts, tracers, `CosmeticCasingPool`, `ZombieLocalizedWounds` decals | `S012`, `S014` |
| **`Interaction/`** | Core interaction interfaces & raycast helpers | `S017` |
| **`Input/`** | `UiFocus` cursor/action-map arbiter | `S034`, `S037` |
| **`Rendering/`** | `RenderPipelineAdapter` (pure `URP 17.5.0`) | `S002`, `S033`, `S050` |

---

## 3. Tick Execution Order & Simulation Loop

To guarantee deterministic simulation between 1P Solo (`LocalLoopback`) and 4P Co-op (`Unity NGO 2.x`), `CoopZombieMatchController` enforces a fixed `30 Hz` network simulation step (`dt = 0.03333 s`) decoupled from rendering (`60–144+ FPS`):

1. **Input Sampling (Render Frame):** `PlayerInputReader` captures New Input System actions and accumulates look delta.
2. **Fixed Network Tick (`30 Hz`):**
   - Client builds `CoopMovementInputFrame`, predicts locally, and queues to transport.
   - Host drains incoming `CommandId` economy/interaction/fire RPCs sequentially.
   - Host executes `LagCompensationBuffer.RecordFrame(serverTick, activeZombies)` BEFORE advancing AI, or right after AI movement so tick indices align cleanly.
   - Host ticks `WaveDirectorDomain`, `PlayerMatchLedger.AdvanceDownedDecay`, `CoopRelayQuestDomain`, and time-sliced `NavMeshAgent` buckets (`10` zombies/bucket).
   - Host encodes `CoopSnapshotCodec` (`<= 531 B`) and broadcasts via `ICoopNetworkTransport`.
3. **Render Interpolation (`Update`):** Remote players and up to `40` zombies interpolate smoothly across the `100 ms` snapshot buffer (`0 B/frame` GC).

---

## 4. Automated Boundary & CI Verification

```bash
# Enforces noEngineReferences, zero ThirdParty scripts, zero orphan .meta
python3 Tools/cz-s001-verify.py static-audit

# Enforces activeInputHandler: 1, zero UnityEngine.Input., pure URP 17.5.0
python3 Tools/cz-s002-verify.py static-audit

# Executes headless Pure C# Domain verification suite (.NET 9)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
---


---

<!-- SOURCE: 03_Technical_Architecture/02_Data_Identifiers_and_Commands.md -->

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


---

<!-- SOURCE: 03_Technical_Architecture/03_Coop_Netcode_Architecture.md -->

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


---

<!-- SOURCE: 03_Technical_Architecture/04_Meta_Profile_and_Persistence.md -->

# Atomic Meta-Profile Persistence (`MetaProfileStore`), Schema Evolution & Steam Cloud Sync

> **Architectural Contract (`ADR-007`):** In-match arena state (`SP`, `Salvage`, Zone Doors, Perks, Overclock) is strictly ephemeral and resets every session. Permanent player progression persists exclusively through Pure C# `MetaProfileStore.cs` using **two-phase SHA-256 atomic writes** with automatic `.bak` corruption recovery (verified `PASS` in `MetaProfileStoreTests.cs`).

---

## 1. Two-Phase Atomic Write & Recovery Pipeline

Power loss, OS crashes, or Steam Cloud write interruptions can leave half-written JSON files. `MetaProfileStore` guarantees zero silent data loss:

```mermaid
flowchart TD
    Save["Commit(MetaProfileData)"] --> Ser["1. Serialize Canonical JSON<br/>+ Compute SHA-256 Payload Digest"]
    Ser --> Tmp["2. Write & Flush to profile.json.tmp<br/>(FileStream.Flush(flushToDisk: true))"]
    Tmp --> Verify["3. Read Back & Verify SHA-256 of .tmp"]
    Verify --> Bak["4. Copy existing profile.json -> profile.json.bak"]
    Bak --> Swap["5. Atomic File.Move(.tmp -> profile.json, overwrite: true)"]
```

### 1.1 Load & Self-Healing Recovery Sequence
1. Attempt to read `profile.json` and recompute `SHA-256(payload)`.
2. If hash matches `PayloadSha256` and `SchemaVersion <= CurrentSchemaVersion`: run forward schema migrator if needed → return `LoadResult.Ok`.
3. If `profile.json` is missing, truncated, or fails SHA-256: automatically load `profile.json.bak`, verify its SHA-256, restore it over `profile.json`, and log `LoadResult.RecoveredFromBackup`.
4. Only if BOTH primary and backup are missing/corrupt: initialize a clean profile (preserving `PersistentProfileId`) and preserve corrupted bytes in `profile.corrupt.<timestamp>.bin` for bug evidence.

---

## 2. Profile JSON Schema (`SchemaVersion = 1`)

```json
{
  "schemaVersion": 1,
  "savedAtUtc": "2026-12-02T14:30:00Z",
  "payloadSha256": "<64-char-uppercase-hex>",
  "payload": {
    "persistentProfileId": "STEAM_76561198000000000",
    "accountXp": 14850,
    "accountLevel": 12,
    "unlockedTitles": ["SIGNAL_BREAKER", "ASH_CREEK_EXFIL"],
    "weaponMastery": {
      "wpn_ar556_carbine": { "kills": 642, "headshots": 318, "selectedCamoId": "camo_arctic_slate", "selectedOpticId": "optic_holo_cyan" }
    },
    "mapRecords": {
      "map_ash_creek": { "highestWaveSolo": 22, "highestWaveCoop": 28, "fastestExfilSeconds": 1842, "secretEeCompleted": true }
    }
  }
}
```

- **Zero P2W Invariant (`ADR-007`):** No field in `MetaProfileStore` grants in-match damage, HP, or SP bonuses.
- **Host-Drop Flush (`REQ-SAV-001`):** Invoked automatically on `WaveCleared`, `VictoryExfil`, `SquadWipe`, and `HostDisconnected` (`FlushHostDropProgress`).
- **Steam Cloud Auto-Cloud (`S060`):** Configured in Steamworks App Admin to sync `profile.json` + `profile.json.bak` (`< 64 KB` total) per Steam user account, with timestamp + highest-XP conflict merge rule.
---


---

<!-- SOURCE: 03_Technical_Architecture/05_Performance_and_Build_Ops.md -->

# Performance Budgets, URP `17.5.0` Optimization & Build/CI Operations

> **Truthfulness Mandate (`REQ-PERF-001`, `ADR-012`):** macOS Editor FPS is NEVER accepted as release performance evidence. Final performance certification is measured exclusively on **Windows 10/11 DX11/DX12 Standalone Player** (`RTX 3060 / 16 GB RAM`, `1080p High`, **4 Players + 40 Active Zombies + 4 Active Flashlights + Power-On/Blackout**).

---

## 1. Hard Frame-Time, CPU, GPU, Memory & Network Budgets

| Subsystem | Hard Production Target | Engineering Strategy | Verification Sprint |
|---|---|---|---|
| **Total Frame Time (`1080p High`)** | **`p95 <= 16.67 ms`** (`60+ FPS`), `p99 <= 20.0 ms` | URP `17.5.0` Forward+, SRP Batcher, GPU Resident Drawer, Occlusion Culling | `S054`, `S064` |
| **Host AI & NavMesh (`40` Zombies)** | **`CPU <= 2.50 ms`** | `MaxActiveCap = 40`, 4-bucket `10 Hz` staggered updates, `RaycastNonAlloc` | `S016`, `S053` |
| **Network Bandwidth (Per Client)** | **`<= 80 KB/s`** (Measured core: `~15.56 KB/s`) | `531 B` `CoopSnapshotCodec` @ `30 Hz` + quantized `int16` transforms | `S021`, `S030` |
| **Steady-State GC Allocations** | **`0 B / frame`** during sustained wave combat | Object pools (`24` limbs, `64` decals, casings, VFX), cached HUD `StringBuilder`, zero LINQ | `S012`, `S053` |
| **Active Draw Calls (Arena View)** | **`<= 150` draw calls** | Shared POLYGON palette atlas materials, SRP Batcher, GPU Instancing, Baked + GPU Occlusion | `S052` |
| **VRAM / System RAM Footprint** | **`<= 1.5 GB` VRAM** · **`<= 3.5 GB` RAM** | Single-resident arena scenes, BC7/DXT5 compressed atlases, mipmap streaming | `S053` |

---

## 2. Unity 6 + URP `17.5.0` Optimization Configuration Checklist (`S052`)

1. **Universal Renderer (`PC_RPAsset.asset`):**
   - Rendering Path: **`Forward+`** (handles 4 player flashlights + courtyard floodlights cleanly without per-object light limit hits).
   - **SRP Batcher:** `Enabled` (verify 100% of POLYGON/arena shaders report *SRP Batcher Compatible*).
   - **GPU Resident Drawer:** `Instanced Drawing` + **GPU Occlusion Culling** enabled (`Project Settings > Graphics > BatchRendererGroup Variants = Keep All`; disable legacy Static Batching on instanced meshes).
   - **Volume Update Mode:** `Via Scripting` (invoke `UpdateVolumeStack` only on `ArenaLightingState` transitions, never every frame).
   - **Shadows:** `Max Distance = 55 m`, `2` Cascades (`High`), `1` Cascade (`Low/Med`); `Soft Shadows = Medium`.
   - **Spatial-Temporal Post-Processing (STP):** Optional upscaler exposed in Video Settings for lower-end GPUs (`GTX 1650` / Steam Deck).

---

## 3. Four-Stage CI & Release Build Pipeline (`REQ-PERF-003`)

1. **Stage 1 — Pre-Commit / Sprint Static Gate (Seconds):** `cz-s001-verify.py`, `cz-s002-verify.py`, `.NET 9` `CzDomainVerify`.
2. **Stage 2 — Unity Headless EditMode & PlayMode (Minutes):** `LastSignal.CoopZombies.Tests` + combat/AI/UI PlayMode suites.
3. **Stage 3 — Unity 6 MPPM 4P Integration (`P02–P03`):** `100–150 ms` RTT + `2%` packet loss stress validation.
4. **Stage 4 — Windows x64 Retail Build & 2-Hour Soak (`P04–P06`):** `IL2CPP` x64 Windows build, Steamworks depot upload via `steamcmd`, `2`-hour continuous 4P soak checking for memory leaks (`< 1%` RSS drift over 120 minutes).
---


---

<!-- SOURCE: 04_Art_and_Audio/01_LowPoly_POLYGON_Art_Guide.md -->

# Low-Poly POLYGON Art Direction, Cold Night Palette & Zero-Code Swap Guide

> **Locked Visual Identity (`D-001 LOCKED`, `2026-12-02`):** **Cold Tactical Night Low-Poly POLYGON (`URP 17.5.0`)**. Bright cartoon saturation or sunny arcade palettes are strictly prohibited.
> **Asset-Free-First Discipline (`ADR-012`):** `S001–S042` (`P00–P03`) execute `100%` on free/low-poly assets and metric graybox. Paid Synty POLYGON packs enter in **`S043` (`P04`)** exclusively after Gate `G3` passes.

---

## 1. Authoritative Cold Tactical Night Color Palette (`REQ-ART-002`)

| Semantic Role | Hex Code | Linear RGB (`CoopPolygonThemeCatalog`) | World & Gameplay Application |
|---|---|---|---|
| **Ground Dark Slate** | `#252B2F` | `(0.145, 0.169, 0.184)` | Wet asphalt, courtyard slabs, perimeter roads |
| **Structure Concrete Grey** | `#3F464B` | `(0.247, 0.275, 0.294)` | Warehouse walls, bunker pillars, low kiting cover |
| **Emergency Amber** | `#D99B26` | `(0.851, 0.608, 0.149)` | Power-Off warning beacons, Wall Buy chalk frames, Zone Door tags |
| **Active Power Cyan** | `#38BDF8` | `(0.220, 0.741, 0.973)` | Power-On courtyard floodlights, Relay sky-beams, *Arc-Relay Disruptor*, *Stalker* eyes |
| **Overclock Magenta** | `#C044E5` | `(0.753, 0.267, 0.898)` | Signal Overclock Bench, Tier I–III weapon circuit glow |
| **Exfil Emerald** | `#2EC770` | `(0.180, 0.780, 0.440)` | Wave `15+` Exfil Radio beacon, extraction pad perimeter flares |

### 1.1 `15–30 m` Night Silhouette Readability Rules
1. **Archetype Silhouette Separation:** Every infected archetype reads instantaneously at `25 m` in fog via height, posture, and emissive accents:
   - `Shambler`: upright ragged profile, dim pale eyes.
   - `Runner`: aggressive forward hunch, frantic arm swing.
   - `Howler`: elongated neck + pulsing **amber throat sac** during `1.2 s` scream telegraph.
   - `ArmoredRiot`: wide riot-helmet/vest silhouette + metallic specular catch under flashlights.
   - `Stalker`: low crouching flanker + sharp **cyan eye glint** reacting to flashlights.
   - `SignalHusk`: `1.45x` hulking scale + radio antenna backpack + **2 glowing amber/crimson `3.0x` back nodules**.

---

## 2. `CoopPolygonThemeCatalog` Zero-Code Prefab Swap Contract (`S043–S046`)

`Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset` decouples all gameplay code from visual meshes. Swapping from `S002–S042` Graybox to `S043–S049` POLYGON requires **zero C# edits**:

| Catalog Section | Serialized Slot Fields | Asset-Free (`S002–S042`) | Final POLYGON (`S043–S049`) |
|---|---|---|---|
| **6 Zombies** | `ShamblerPrefab` .. `SignalHuskPrefab` | Color/scale-coded `Zombie_Survival_AssetPack_LowPoly` | POLYGON Zombies + `OpenFracture` detachable Head/Arm/Leg sub-meshes |
| **Arena Stations** | `BarricadePlank`, `SupplyBox`, `PowerGenerator`, `OverclockBench`, `PerkMachine[6]`, `WallBuyFrame`, `ExfilRadio` | Metric `1u = 1m` graybox prefabs with emissive strips | POLYGON Apocalypse/Military crates, diesel generator, vending/perk terminals, tactical radio |
| **Weapons (`13+2`)** | `WeaponViewModels[]` (`WeaponId → Prefab`) | `MRPoly` + `CrowbarLowPoly` | POLYGON Weapons + Overclock T1–T3 magenta emissive overlays + FP/3P ArmIK sockets |

---

## 3. Triangle, Texture & Material Budgets (`URP 17.5.0`)

| Asset Class | Triangle Budget | Texture / Material Rule | Pooling / Instancing |
|---|---:|---|---|
| **Zombies (Standard / Boss)** | `1.5K – 3.5K` / `4.5K` | `1` shared URP Lit palette atlas material (`SRP Batcher`) | Pooled (`40` active) + `24` FIFO limbs |
| **FP Weapon ViewModel** | `2.0K – 4.5K` | `1` material + `MaterialPropertyBlock` for Overclock emissive | Cached per slot (`2` max) |
| **Environment Props** | `100 – 1,500` | Shared atlas; `Static Occluder/Occludee` + GPU Resident Drawer | Instanced (`<= 150` DC/frame) |
| **3P Remote Player Rig** | `2.5K – 4.0K` | `1` shared character atlas + flashlight cone mesh | Max `3` remote rigs |
---


---

<!-- SOURCE: 04_Art_and_Audio/03_Art_Audio_VFX_Pipeline.md -->

# Art, `ProductionAudio` Priority Voice Bus & Zero-Alloc VFX Pipeline

> **Core Mandate (`REQ-ART-003`):** Tactical survival audio is a gameplay radar, not background noise. Player full-auto gunfire, explosions, and rain storms MUST NEVER mask approaching *Runner* breaths, *Howler* `1.2 s` scream telegraphs, *SignalHusk* charges, or downed teammate alerts.

---

## 1. `ProductionAudio` Priority Voice Bus Architecture (`S011`)

Routed through `Assets/LastSignal/Scripts/Runtime/Audio/ProductionAudio.cs` backed by `Assets/ThirdParty/Audio/` (`NOX`, `FreeWeaponSFX_v1.1`, `ZombieHorrorPackageFree`, `Horror_Music_Pack`, `Kenney`):

| Priority Tier | Bus Name | Max Voices | Ducking Behavior | Example Gameplay Cues |
|---:|---|---:|---|---|
| **Tier 1 (Highest)** | `BUS_THREAT_CRITICAL` | `12` | **Never culled**; ducks `BUS_AMBIENCE` by `-6 dB` & `BUS_GUNFIRE` by `-2 dB` | *Howler* `1.2 s` scream, *SignalHusk* charge roar, *Runner* proximity panting (`< 10 m`), Teammate Downed alarm |
| **Tier 2** | `BUS_COMBAT_FEEDBACK` | `16` | High priority; crisp transient clarity | 4-Tier Hitmarkers, `OpenFracture` Head-Pop/Limb Sever, 5-Stage Reload Foley, Ping Wheel callouts |
| **Tier 3** | `BUS_WEAPONS_PLAYER` | `20` | Steals oldest voice (`> 20`) | Local & 3P gunshot layers, Overclock harmonic punch, Melee impacts |
| **Tier 4** | `BUS_STATIONS_VO` | `8` | Moderate priority | Power Generator turbine, Perk jingles, Supply Box roll, Exfil radio |
| **Tier 5 (Lowest)** | `BUS_AMBIENCE_FOLEY` | `12` | Ducked dynamically by Tier 1–2 | Cold night wind, Blackout rain/thunder, footsteps, casing clinks, horror music bed |

### 1.1 Spatial 3D Attenuation Standard
- **Zombie Threat Vocalizations:** Logarithmic rolloff (`Min = 2.0 m`, `Max = 35.0 m`), subtle low-pass occlusion filter when behind `1+` concrete walls so players instinctively distinguish *outside window* vs. *inside corridor*.
- **Weapon Audio (`WeaponAudioPresenter`):** Layered 3-part synthesis (`Mechanical Punch` + `Caliber Crack` + `Outdoor/Indoor Tail`) with `±4%` pitch micro-variation (`0 B` GC) to eliminate ear fatigue over 45-minute runs.

---

## 2. Zero-Allocation VFX & Gore Pooling Pipeline (`S012`, `S014`)

| VFX Pool (`CosmeticCasingPool` & `CoopVfxPool`) | Pre-Warmed Size | Eviction Policy | Reduced Gore Behavior (`REQ-UI-001`) |
|---|---:|---|---|
| **Bullet Casings** | `48` | FIFO Ring | Unchanged |
| **Muzzle Flashes & Tracers** | `24` | FIFO Ring | Unchanged (Overclock T1–T3 magenta/cyan tint) |
| **Impact Sparks (Concrete / Riot Armor)** | `32` | FIFO Ring | Unchanged |
| **Blood Impact Bursts (`Free Blood VFX`)** | `32` | FIFO Ring | Replaced with neutral dark-dust/spark puff |
| **Blood Floor/Wall Decals (`BloodDecals`)** | **`64`** | Strict FIFO | Suppressed (`0` decals spawned) |
| **`OpenFracture` Severed Limbs** | **`24`** | Strict FIFO | Suppressed; intact leg-break stagger + `0.85 m/s` **Crawler** 100% preserved |
---


---

<!-- SOURCE: 05_Production_Plan/00_MASTER_PLAN.md -->

# Project: Last Signal — Production Master Plan (`v4.0.0`: 7 Phases · 72 Micro-Sprints · 144 Engineering Days)

> **Core Philosophy (Asset-Free-First):** *Build, network, balance, and prove a complete, rock-solid 1–4 Player CoD-Zombies game with zero paid assets first (`P00–P03`: `S001–S042` → Gate `G3`), then unlock Synty POLYGON art for a clean zero-code visual transformation across all 3 arenas (`P04`: `S043–S054` → Gate `G4`), expand the arsenal & Secret Easter Egg for external playtesting (`P05`: `S055–S064` → Gate `G5` Public Demo), and execute a disciplined Steam Commercial Launch (`P06`: `S065–S072` → Gate `G6`).*

---

## 1. Live Production Snapshot (`2026-12-02`)

| Dimension | Verified State |
|---|---|
| **Engine & Toolchain** | Unity `6000.5.0f1` · **URP `17.5.0`** · **New Input System ONLY (`activeInputHandler: 1`)** |
| **Verified Codebase** | **`118` Active C# Scripts** (`9` Pure C# Domain + `9` Co-op Runtime + `2` Editor + `7` Tests [`25` unit tests] + `91` Modular `LastSignal.Runtime`) |
| **Repository Footprint** | `Assets/`: `1.7 GB` (`Assets/LastSignal`: `43 MB` · `Assets/ThirdParty`: `1.6 GB` free/low-poly core) |
| **Locked Decisions** | **`D-001`:** Low-Poly POLYGON (purchase locked until `G3` → `S043`) · **`D-002`:** Unity NGO `2.x` + Steam P2P (`LS_HAS_NGO`) |
| **Active Execution Pointer** | **`S001` `COMPLETED`** · **`S002` `IN_PROGRESS` (Owner Unity Sign-Off)** · **`S003` `NEXT_UP` (Gate `G0` Closure)** |
| **Schedule Horizon (3–6 Months)** | `72` Micro-Sprints × `2` Engineering Days = **`144` Net Engineering Days** (`~24–28` weeks at `5` days/week = **5.5–6 months**, or `~18–20` weeks at high intensity = **4–4.5 months**). |

---

## 2. Seven-Phase Production Architecture (`P00` – `P06`)

| Phase | Sprints | Days | Paid POLYGON? | Exit Gate | Phase Focus |
|---|---|---|---|---|---|
| [P00](phases/P00_Foundation_and_Lock.md) | `S001–S004` | `D001–D008` | `0 (Asset-Free)` | **`G0`** | Foundation, Architecture Lock & Arena Baseline |
| [P01](phases/P01_Combat_AI_and_Stations.md) | `S005–S018` | `D009–D036` | `0 (Asset-Free)` | **`G1`** | Hybrid Combat, 5-Stage Reload, Zombie AI & Arena Stations |
| [P02](phases/P02_Unity_NGO_Coop_Netcode.md) | `S019–S030` | `D037–D060` | `0 (Asset-Free)` | **`G2`** | Unity NGO 2.x Co-op Netcode, CSP, Lag-Comp & Authority |
| [P03](phases/P03_Full_Loop_Steam_and_Graybox.md) | `S031–S042` | `D061–D084` | `0 (Asset-Free — POLYGON Unlock Gate)` | **`G3`** | Guided Relay Quest, Exfil, Steam P2P, UI & Asset-Free Master |
| [P04](phases/P04_POLYGON_Art_and_Maps.md) | `S043–S054` | `D085–D108` | `Synty POLYGON (Unlocked post-G3)` | **`G4`** | Synty POLYGON Import, 3-Map Final Art & Windows 60 FPS Pass |
| [P05](phases/P05_Expansion_and_External_Playtest.md) | `S055–S064` | `D109–D128` | `Included` | **`G5`** | Arsenal Expansion, Secret Easter Egg, TR/EN & External Playtest |
| [P06](phases/P06_Release_and_Launch_Ops.md) | `S065–S072` | `D129–D144` | `Included` | **`G6`** | Steam Store Ops, Release Candidate & 14-Day Launch Stabilization |

```mermaid
flowchart LR
    P00["P00: Foundation<br/>S001-S004 (G0)"] --> P01["P01: Combat & AI<br/>S005-S018 (G1)"]
    P01 --> P02["P02: NGO 2.x Netcode<br/>S019-S030 (G2)"]
    P02 --> P03["P03: Full Loop & Steam<br/>S031-S042 (G3)"]
    P03 ==>|"POLYGON PURCHASE UNLOCKED"| P04["P04: POLYGON Art & 60FPS<br/>S043-S054 (G4)"]
    P04 --> P05["P05: Expansion & Demo<br/>S055-S064 (G5)"]
    P05 --> P06["P06: Launch & Hotfixes<br/>S065-S072 (G6)"]
```

---

## 3. Release Gates (`G0` – `G6`) Authority Summary

| Gate | Closing Sprint | Paid Assets? | Mandatory Empirical Proof (`REQ-GOV-001`) |
|---|---|---|---|
| **`G0`** | `S003` (`P00`) | `0` | `noEngineReferences: true`, `D-001`/`D-002` locked, `.NET 9` `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` + EditMode `25/25 PASS`. |
| **`G1`** | `S018` (`P01`) | `0` | Complete 1P Solo vertical slice: 5-stage reload, `0.45 m` swarm grace, `CrowbarLowPoly`, `ProductionAudio`, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock T1–T3, Supply Box, 5 Power-Ups. |
| **`G2`** | `S030` (`P02`) | `0` | Unity NGO `2.x` 4P MPPM (`100–150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, zero double-spend, `45s` Downed/Revive + Perk Decay, Disconnect scaling. |
| **`G3`** | **`S042` (`P03`)** | **`0` *(UNLOCK GATE)*** | **ASSET-FREE MASTER:** Full 1P & 4P Steam P2P match (Wave 1 → Power → 3 Relays → Wave 15+ Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox, `Arc-Relay Disruptor`). **Unlocks Synty POLYGON purchase in `S043`.** |
| **`G4`** | `S054` (`P04`) | `POLYGON` | Zero-code `CoopPolygonThemeCatalog` swap complete, all 3 POLYGON arenas final, Reduced Gore QA PASS, Windows DX11/DX12 `p95 <= 16.67 ms`, `<= 150` DC, `<= 1.5 GB` VRAM. |
| **`G5`** | `S064` (`P05`) | Included | 12+2 weapons, Secret Hardcore Easter Egg (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P external playtest, **2-hour Windows 4P Soak PASS → Public Steam Demo**. |
| **`G6`** | `S072` (`P06`) | Included | Steam Store RC2 Gold Master, `0` open `S0/S1`, Valve approval, **Commercial Steam Launch & 14-Day Hotfix Stabilization**. |

---

## 4. Complete 72-Sprint Master Schedule (`S001` – `S072`)

| Sprint | Phase | Days | Status | Gate | Production Deliverable |
|---|---|---|---|---|---|
| [S001](sprints/S001_Domain_and_Boundaries.md) | `P00` | `D001–D002` | `COMPLETED` | `G0` | Pure C# Domain Core, Assembly Boundaries & Static Audit Baseline |
| [S002](sprints/S002_Decisions_Loadout_and_Arena.md) | `P00` | `D003–D004` | `IN_PROGRESS` | `G0` | D-001/D-002 Locks, 2-Slot Loadout, Theme Catalog & Ash Creek Prototype |
| [S003](sprints/S003_G0_Editor_Signoff_and_URP_Baseline.md) | `P00` | `D005–D006` | `NEXT_UP` | `G0` | G0 Unity Editor Sign-Off, EditMode TestRunner & URP 17.5.0 Baseline Lock |
| [S004](sprints/S004_CI_Automation_and_Telemetry_Scaffold.md) | `P00` | `D007–D008` | `PLANNED` | `G0` | CI Verification Harness, Perf Telemetry Stub & P01 Adapter Scaffolding |
| [S005](sprints/S005_Hybrid_Combat_Bridge_Adapter.md) | `P01` | `D009–D010` | `PLANNED` | `G1` | Hybrid Combat Bridge (ICoopWeaponDriver & WeaponRuntimeAdapter) |
| [S006](sprints/S006_Five_Stage_Mechanical_Reload.md) | `P01` | `D011–D012` | `PLANNED` | `G1` | 5-Stage Interruptible Mechanical Reload & QuickHands Parity |
| [S007](sprints/S007_Dual_Raycast_Swarm_Grace_and_Ballistics.md) | `P01` | `D013–D014` | `PLANNED` | `G1` | Dual-Raycast 0.45m Swarm Grace, Ballistics, Recoil & Spread Curves |
| [S008](sprints/S008_MRPoly_ViewModels_and_FirstPersonGrip.md) | `P01` | `D015–D016` | `PLANNED` | `G1` | MRPoly ViewModels, FirstPersonWeaponGrip & ADS/Sway/Kick Rigging |
| [S009](sprints/S009_Quick_Melee_Crowbar_and_Shove.md) | `P01` | `D017–D018` | `PLANNED` | `G1` | Quick-Melee (V / CrowbarLowPoly), MeleeAttackResolver & Stamina |
| [S010](sprints/S010_Four_Tier_Hitmarkers_and_Feedback.md) | `P01` | `D019–D020` | `PLANNED` | `G1` | 4-Tier Dynamic Hitmarkers, Crosshair Bloom & Combat Feedback |
| [S011](sprints/S011_ProductionAudio_and_Priority_Voice_Bus.md) | `P01` | `D021–D022` | `PLANNED` | `G1` | ProductionAudio Bridge, WeaponAudioPresenter & Priority Voice Bus |
| [S012](sprints/S012_Zero_Alloc_VFX_and_Casing_Pools.md) | `P01` | `D023–D024` | `PLANNED` | `G1` | Zero-Alloc CosmeticCasingPool, Muzzle Flash, Tracers & Blood VFX |
| [S013](sprints/S013_Hybrid_Zombie_AI_Bridge.md) | `P01` | `D025–D026` | `PLANNED` | `G1` | Hybrid Zombie AI Bridge (CoopZombieAgent <-> ZombieController & NavMesh) |
| [S014](sprints/S014_OpenFracture_Dismemberment_and_Crawlers.md) | `P01` | `D027–D028` | `PLANNED` | `G1` | OpenFracture Limb Dismemberment, Head-Pop & Deliberate Crawler Conversion |
| [S015](sprints/S015_Six_Infected_Archetypes_Full_Suite.md) | `P01` | `D029–D030` | `PLANNED` | `G1` | Six Infected Archetypes (Shambler, Runner, Howler, ArmoredRiot, Stalker, SignalHusk) |
| [S016](sprints/S016_Fair_Horde_Rules_and_Noise_Decoy.md) | `P01` | `D031–D032` | `PLANNED` | `G1` | Fair Horde Arbitration (0.25s Attack Token, Stranded Re-Queue, 8m Guard, Noise Decoy) |
| [S017](sprints/S017_Arena_Stations_Perks_Overclock_and_Bleed.md) | `P01` | `D033–D034` | `PLANNED` | `G1` | Arena Stations: Barricades, Power Grid, 6 Field Perks, Overclock T1-T3, Ammo Mods & Armor/Bleed |
| [S018](sprints/S018_Supply_Box_PowerUps_and_G1_Signoff.md) | `P01` | `D035–D036` | `PLANNED` | `G1` | Mystery Supply Box Relocation, 5 Power-Up Pity Pool & Gate G1 1P Solo Sign-Off |
| [S019](sprints/S019_NGO_Package_Install_and_Bootstrap.md) | `P02` | `D037–D038` | `PLANNED` | `G2` | Unity NGO 2.x Package Install, LS_HAS_NGO Activation & NetworkManager Bootstrap |
| [S020](sprints/S020_NgoTransportAdapter_and_Solo_Parity.md) | `P02` | `D039–D040` | `PLANNED` | `G2` | NgoTransportAdapter & LocalLoopbackTransportAdapter Dual-Mode Parity |
| [S021](sprints/S021_CoopSnapshotCodec_30Hz_Integration.md) | `P02` | `D041–D042` | `PLANNED` | `G2` | CoopSnapshotCodec (531B Binary Framing) & 30 Hz Simulation Tick Loop |
| [S022](sprints/S022_Client_Side_Prediction_and_Reconciliation.md) | `P02` | `D043–D044` | `PLANNED` | `G2` | Client-Side Prediction (CSP), Input Buffering & Smooth Reconciliation |
| [S023](sprints/S023_Host_LagCompensation_and_Hitbox_History.md) | `P02` | `D045–D046` | `PLANNED` | `G2` | Host LagCompensationBuffer (<=200ms Rewind) & Hitbox Ring Buffer |
| [S024](sprints/S024_Remote_Player_3P_Interpolation.md) | `P02` | `D047–D048` | `PLANNED` | `G2` | Remote Player 3P Rig Interpolation, Aim Pitch/Yaw & Flashlight Sync |
| [S025](sprints/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync.md) | `P02` | `D049–D050` | `PLANNED` | `G2` | Remote Zombie Interpolation (<=40 Active), AnimState & DismemberMask Sync |
| [S026](sprints/S026_Host_Authoritative_Escrow_RPCs.md) | `P02` | `D051–D052` | `PLANNED` | `G2` | Host-Authoritative CoopEconomyEscrow RPCs & CommandId Idempotency Lock |
| [S027](sprints/S027_Networked_Arena_Interactables.md) | `P02` | `D053–D054` | `PLANNED` | `G2` | Networked Doors, Wall Buys, Supply Box, Barricades, Power, Perks & Overclock |
| [S028](sprints/S028_Networked_Downed_Revive_and_Spectator.md) | `P02` | `D055–D056` | `PLANNED` | `G2` | Networked 45s Downed State, 15s+10s Perk Decay, 4s/2s Revive & Spectator |
| [S029](sprints/S029_Disconnect_Resilience_and_LateJoin.md) | `P02` | `D057–D058` | `PLANNED` | `G2` | Disconnect Scaling, Wave 1-3 Late-Join & Host-Drop Atomic XP Flush |
| [S030](sprints/S030_MPPM_4P_Stress_Test_and_G2_Signoff.md) | `P02` | `D059–D060` | `PLANNED` | `G2` | Unity 6 MPPM 4P Stress Test (100-150ms + 2% Loss), Bandwidth Audit & Gate G2 |
| [S031](sprints/S031_Guided_Relay_Quest_State_Machine.md) | `P03` | `D061–D062` | `PLANNED` | `G3` | Guided 3-Step Relay Quest State Machine (Power -> 3x 20s Node Defenses) |
| [S032](sprints/S032_Wave15_Exfil_Siege_and_Endless.md) | `P03` | `D063–D064` | `PLANNED` | `G3` | Wave 15+ 90s Exfil Siege, Squad Vote, Endless Mode & Victory/Wipe Flow |
| [S033](sprints/S033_Dynamic_Night_and_Blackout_Lighting.md) | `P03` | `D065–D066` | `PLANNED` | `G3` | Dynamic Cold Night Atmosphere, Power-On Floodlights & Blackout Storm Controller |
| [S034](sprints/S034_Production_UGUI_HUD_and_Scoreboard.md) | `P03` | `D067–D068` | `PLANNED` | `G3` | Production UGUI/TMP Co-op HUD, Squad Cards, Timers & Tab Scoreboard |
| [S035](sprints/S035_Six_Way_Tactical_Ping_Wheel.md) | `P03` | `D069–D070` | `PLANNED` | `G3` | 6-Way Tactical Ping Wheel (Middle Click), World Markers & Audio Callouts |
| [S036](sprints/S036_Steamworks_P2P_Transport_and_Lobby.md) | `P03` | `D071–D072` | `PLANNED` | `G3` | Steamworks SDK, Steam Networking Sockets P2P Relay & Lobby Invites |
| [S037](sprints/S037_Main_Menu_Lobby_UI_and_Settings.md) | `P03` | `D073–D074` | `PLANNED` | `G3` | Main Menu, Solo/Co-op Lobby Room, Checksum Handshake & Settings Menu |
| [S038](sprints/S038_MetaProfileStore_Armory_and_Accessibility.md) | `P03` | `D075–D076` | `PLANNED` | `G3` | MetaProfileStore Runtime Integration, Armory Cosmetics & Accessibility Suite |
| [S039](sprints/S039_Map1_AshCreek_Full_Graybox_and_NavMesh.md) | `P03` | `D077–D078` | `PLANNED` | `G3` | Map 1 (Ash Creek Relay Station) Full 6-Zone Graybox, NavMesh & POLYGON Anchors |
| [S040](sprints/S040_Map2_PineRidgeMill_Full_Graybox.md) | `P03` | `D079–D080` | `PLANNED` | `G3` | Map 2 (Pine Ridge Logging Mill) Full 6-Zone Graybox, Sawmill Trap & NavMesh |
| [S041](sprints/S041_Wonder_Weapon1_and_Balance_Pass.md) | `P03` | `D081–D082` | `PLANNED` | `G3` | Wonder Weapon 1 (Arc-Relay Disruptor) Chain-Arc Combat & BL-CZ W1-W25 Balance |
| [S042](sprints/S042_Internal_4P_Full_Match_and_G3_Signoff.md) | `P03` | `D083–D084` | `PLANNED` | `G3` | Internal 4P Full-Match Playtest & Gate G3 Asset-Free Master Sign-Off (POLYGON Unlock) |
| [S043](sprints/S043_POLYGON_Import_and_URP_Normalization.md) | `P04` | `D085–D086` | `PLANNED` | `G4` | Synty POLYGON Package Import, .meta Audit & URP 17.5.0 Material Normalization |
| [S044](sprints/S044_POLYGON_Zombie_Swap_and_OpenFracture.md) | `P04` | `D087–D088` | `PLANNED` | `G4` | CoopPolygonThemeCatalog Swap for 6 Zombie Archetypes & OpenFracture Meshes |
| [S045](sprints/S045_POLYGON_Arena_Stations_Swap.md) | `P04` | `D089–D090` | `PLANNED` | `G4` | CoopPolygonThemeCatalog Swap for All Arena Stations & Diegetic Signifiers |
| [S046](sprints/S046_POLYGON_Weapons_Overclock_and_ArmIK.md) | `P04` | `D091–D092` | `PLANNED` | `G4` | POLYGON Weapon ViewModels, Overclock T1-T3 Emissives & FP/3P ArmIK Rigging |
| [S047](sprints/S047_Map1_AshCreek_Final_POLYGON_Art.md) | `P04` | `D093–D094` | `PLANNED` | `G4` | Map 1 (Ash Creek Relay Station) Final POLYGON Art Pass & Collision Cleanup |
| [S048](sprints/S048_Map2_PineRidgeMill_Final_POLYGON_Art.md) | `P04` | `D095–D096` | `PLANNED` | `G4` | Map 2 (Pine Ridge Logging Mill) Final POLYGON Art Pass & Sawmill VFX |
| [S049](sprints/S049_Map3_BlackwaterClinic_Full_Production.md) | `P04` | `D097–D098` | `PLANNED` | `G4` | Map 3 (Blackwater Quarantine Clinic) Complete POLYGON Layout, Morgue & Helipad |
| [S050](sprints/S050_URP_Night_Lighting_and_Shadow_Pass.md) | `P04` | `D099–D100` | `PLANNED` | `G4` | URP 17.5.0 Cold Night Lighting, 4-Flashlight Shadow Budget & Post-Processing |
| [S051](sprints/S051_Reduced_Gore_Audio_Mix_and_Silhouette_QA.md) | `P04` | `D101–D102` | `PLANNED` | `G4` | Reduced Gore Visual Parity QA, Final Audio Mix & 15-30m Silhouette Audit |
| [S052](sprints/S052_URP_ForwardPlus_GPU_Resident_and_Occlusion.md) | `P04` | `D103–D104` | `PLANNED` | `G4` | URP 17.5.0 Forward+, GPU Resident Drawer, SRP Batcher & Occlusion Culling (<=150 DC) |
| [S053](sprints/S053_Zero_Alloc_HotPath_AI_CPU_and_VRAM_Audit.md) | `P04` | `D105–D106` | `PLANNED` | `G4` | Zero-Alloc Hot-Path Audit (0 B/frame GC), Host AI CPU (<=2.5ms) & VRAM (<=1.5GB) |
| [S054](sprints/S054_Windows_Retail_60FPS_Cert_and_G4_Signoff.md) | `P04` | `D107–D108` | `PLANNED` | `G4` | Windows DX11/DX12 Standalone 60 FPS Certification (p95<=16.67ms) & Gate G4 |
| [S055](sprints/S055_Arsenal_Expansion_Batch_A.md) | `P05` | `D109–D110` | `PLANNED` | `G5` | Arsenal Expansion Batch A (Vector-9PDW, Auto-12, AK-762) |
| [S056](sprints/S056_Arsenal_Expansion_Batch_B.md) | `P05` | `D111–D112` | `PLANNED` | `G5` | Arsenal Expansion Batch B (Burst-BR3, Bolt-308, LMG-249) & Pool Tuning |
| [S057](sprints/S057_Wonder_Weapon2_Acoustic_Pulse_Cannon.md) | `P05` | `D113–D114` | `PLANNED` | `G5` | Wonder Weapon 2 (Acoustic Pulse Cannon) Shockwave, Armor Shred & Quest Drop |
| [S058](sprints/S058_Secret_Hardcore_Easter_Egg_Layer_B.md) | `P05` | `D115–D116` | `PLANNED` | `G5` | Secret Hardcore Easter Egg (Frequency Clues, Ammo Mod Puzzle & 6-Perk Unlock) |
| [S059](sprints/S059_Localization_TR_EN_and_Font_Audit.md) | `P05` | `D117–D118` | `PLANNED` | `G5` | Full Turkish & English Localization (TR/EN), TMP Font Fallbacks & Subtitles |
| [S060](sprints/S060_Steam_Achievements_Cloud_and_Presence.md) | `P05` | `D119–D120` | `PLANNED` | `G5` | Steam Achievements, Steam Cloud MetaProfileStore Sync & Rich Presence |
| [S061](sprints/S061_Telemetry_CrashDump_and_Playtest_Build.md) | `P05` | `D121–D122` | `PLANNED` | `G5` | Playtest Telemetry, Crash Evidence Pipeline & Closed Beta Steam Depot |
| [S062](sprints/S062_External_15_30P_Closed_Playtest.md) | `P05` | `D123–D124` | `PLANNED` | `G5` | External 15-30 Player Closed Playtest Execution & Funnel Data Collection |
| [S063](sprints/S063_Playtest_Bug_Triage_and_Balance_Iteration.md) | `P05` | `D125–D126` | `PLANNED` | `G5` | Playtest P0/P1 Bug Burn-Down, Weapon/Wave Balance Iteration & UX Polish |
| [S064](sprints/S064_Two_Hour_Windows_Soak_and_G5_Demo.md) | `P05` | `D127–D128` | `PLANNED` | `G5` | 2-Hour Windows 4P Continuous Soak, Public Steam Demo & Gate G5 Sign-Off |
| [S065](sprints/S065_Steam_Store_Assets_and_Compliance.md) | `P06` | `D129–D130` | `PLANNED` | `G6` | Steam Store Capsule Art, Screenshots, Localized TR/EN Copy & Age Ratings |
| [S066](sprints/S066_Gameplay_Reveal_and_Launch_Trailer.md) | `P06` | `D131–D132` | `PLANNED` | `G6` | Gameplay Reveal & Launch Trailer Capture (60 FPS), Audio Mix & Editing |
| [S067](sprints/S067_Security_AntiTamper_and_Depot_Config.md) | `P06` | `D133–D134` | `PLANNED` | `G6` | Checksum Anti-Tamper Audit, Steamworks Depots/Branches & Legal Docs |
| [S068](sprints/S068_RC1_Full_Regression_Matrix.md) | `P06` | `D135–D136` | `PLANNED` | `G6` | Release Candidate 1 (RC1) Full Regression (1P + 4P Steam P2P + All 3 Maps) |
| [S069](sprints/S069_RC2_Freeze_and_G6_Launch_Readiness.md) | `P06` | `D137–D138` | `PLANNED` | `G6` | RC1 P0/P1 Burn-Down, RC2 Gold Master Freeze & Gate G6 Sign-Off |
| [S070](sprints/S070_Steam_Launch_Day_Deployment.md) | `P06` | `D139–D140` | `PLANNED` | `G6` | Steam Launch Day Deployment, Live Monitoring & Community Triage |
| [S071](sprints/S071_Post_Launch_Stabilization_Week1.md) | `P06` | `D141–D142` | `PLANNED` | `G6` | Post-Launch Stabilization Week 1 (Hotfix v1.0.1 — Crash, NAT & Balance) |
| [S072](sprints/S072_Post_Launch_Week2_and_v1_1_Handoff.md) | `P06` | `D143–D144` | `PLANNED` | `G6` | Post-Launch Stabilization Week 2 (v1.0.2), Post-Mortem & v1.1 Handoff |

---

## 5. Governance & Management Sub-Documents
- [01_SPRINT_INDEX.md](01_SPRINT_INDEX.md) — Detailed 72-Sprint Traceability & Verification Index
- [02_Roadmap_Summary.md](02_Roadmap_Summary.md) — Executive 3–6 Month Schedule & Velocity Curves
- [03_Milestones_and_Playtest.md](03_Milestones_and_Playtest.md) — Two-Stage Validation (`G3` Asset-Free Master & `G5` Public Demo)
- [04_QA_Strategy_and_Gates.md](04_QA_Strategy_and_Gates.md) — 4-Bucket QA Verification Pyramid
- `management/01` – `management/07` — Planning Model, Scope Lock, Daily Workflow, Gate Specs, Risk/Budget, Usage Guide & Traceability Index
---
