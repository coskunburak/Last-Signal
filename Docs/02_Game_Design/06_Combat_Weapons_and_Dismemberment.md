---
doc_id: LS-DOC-10
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: MODULAR_COMBAT_CORE_V4
implementation_status: MODULAR_RUNTIME / BRIDGE_S005_S012 / DISMEMBERMENT_S014
traceability: [REQ-CMB-001, REQ-CMB-002, REQ-UI-001, REQ-PERF-003, ADR-006]
target_sprints: [S005, S006, S007, S008, S009, S010, S014, S041, S055, S056, S057]
---

# Tactical Combat, 5-Stage Mechanical Reload, Full Arsenal, OpenFracture Dismemberment & Overclock

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** Deep engineering specification for gunfeel, 5-stage interruptible reload (`WeaponRuntimeState`), dual-raycast `0.45 m` swarm grace, 4-tier hitmarkers, complete v1.0 weapon roster (7 core + 6 `S055–S056` + 2 Wonder Weapons), `OpenFracture` Crawler dismemberment (`REQ-CMB-002`), and Tier I–III Overclock / 4 Signal Ammo Mods.

---

## 1. Five-Stage Interruptible Mechanical Reload (`REQ-CMB-001`)

Unlike arcade shooters that reset reload progress to `0%` on sprint or quick-melee, `WeaponRuntimeState` tracks **five discrete mechanical milestones** so tactical movement interruptions preserve completed physical actions:

```mermaid
stateDiagram-v2
    [*] --> Ready: "Can Fire (Mag > 0)"
    Ready --> Stage1_ReserveLocked: "Press R (0% - 24%)"
    Stage1_ReserveLocked --> Stage2_MagOut: "25% (Empty Mag Ejected)"
    Stage2_MagOut --> Stage3_MagIn: "55% (Fresh Mag Seated)"
    Stage3_MagIn --> Stage4_Chambered: "85% (Bolt/Slide Racked)"
    Stage4_Chambered --> Ready: "100% (Ammo Transferred)"

    Stage2_MagOut --> Interrupted_MagOut: "Sprint / Quick-Melee"
    Stage3_MagIn --> Interrupted_MagIn: "Sprint / Quick-Melee"
    Interrupted_MagOut --> Stage2_MagOut: "Resume R (Starts at 25%)"
    Interrupted_MagIn --> Stage3_MagIn: "Resume R (Starts at 55%)"
```

- **Tactical vs. Dry Reload:** If `MagAmmo > 0` when pressing `R` (a bullet remains in the chamber), `Stage4_Chambered` (`85% → 100%`) is skipped, reducing total reload time by `15%`.
- **`QuickHands` Perk (`2000 SP`):** Multiplies all 5 stage durations by **`0.60x`** (`40%` faster).
- **Shell-by-Shell Shotgun (`M870 Pump`):** Loads 1 shell per `0.45 s` (`0.27 s` w/ `QuickHands`); pressing `Fire` immediately interrupts and shoots loaded shells.

---

## 2. Dual-Raycast `0.45 m` Swarm Grace & 4-Tier Hitmarkers (`REQ-CMB-001`)

### 2.1 Dual-Raycast Anti-Clip Ballistics
When zombies press against the player inside `0.45 m`, a muzzle-origin raycast can clip behind a zombie's capsule collider or into a nearby wall. `WeaponRuntimeAdapter` fires:
1. **Primary Eye Ray (`0.0 m → 0.45 m`):** Evaluates solely against `ZombieHitbox` layer (`SwarmGraceDistance = 0.45 m`). If a zombie hitbox is struck within `0.45 m`, the shot registers cleanly even if the viewmodel barrel overlaps geometry.
2. **Standard Ballistic Ray (`0.45 m → WeaponRange`):** Evaluates `Environment + ZombieHitbox` using `Physics.RaycastNonAlloc` (`0 B` GC) with penetration pass-through (`1` extra target for `MK14 Scout` / `Bolt-308` / Overclock T2+).

### 2.2 Four-Tier Hitmarker Matrix
| Tier | Trigger Condition | Crosshair Visual | Audio Cue (`WeaponAudioPresenter`) | Economic Award |
|---|---|---|---|---|
| **1. Body Hit** | Standard torso/limb hit | Crisp White `+` (`0.10 s`) | Dry thud tick | `+10 SP` |
| **2. Armor Deflect** | `ArmoredRiot` vest/helmet (`60%` reduction) | Metallic Grey chevron + spark VFX | High-pitched steel ricochet | `+10 SP` |
| **3. Critical Head / Weakpoint** | Head hitbox or `SignalHusk` back nodule (`3.0x`) | Bright Amber `X` (`0.14 s`) | Crisp bone/glass crunch | `+10 SP` (Kill: `+100 SP`) |
| **4. Kill / Dismember** | Fatal blow or `OpenFracture` limb sever | Bold Crimson `X` (`0.18 s`) | Low-end impact thump + pop | `+60..+500 SP` |

---

## 3. Complete v1.0 Weapon Roster (`BL-CZ-WPN`)

### 3.1 Core Launch Arsenal (`BalanceCatalog.CreateDefaultV2` — `S005–S041`)
| Class | `WeaponId` | Name | Body | Head | RPM | Mag / Res | Reload | Source / Cost | Tactical Niche |
|---|---|---|---:|---:|---:|---:|---:|---|---|
| Pistol | `wpn_m9_9mm` | `M9 Tact-9mm` | `32` | `2.2x` | `400` | `15 / 120` | `1.7s` | Spawn (`D-006`) | Early SP leg-tap & Downed sidearm |
| Revolver | `wpn_357_revolver` | `357 Signal Revolver` | `95` | `2.8x` | `160` | `6 / 60` | `2.4s` | Wall `750 SP` | Early 1-tap head-pops (`W1–W5`) |
| SMG | `wpn_compact_45` | `Compact-45 SMG` | `28` | `1.8x` | `780` | `32 / 256` | `1.9s` | Wall `1250 SP` | High-mobility kiting & SP farming |
| Shotgun | `wpn_m870_pump` | `M870 Pump` | `192` (`8×24`) | `1.6x` | `75` | `8 / 64` | `2.6s` | Wall `1500 SP` | Chokepoint clearing & Crawler leg blasts |
| Carbine | `wpn_ar556_carbine` | `AR-556 Carbine` | `44` | `2.1x` | `640` | `30 / 240` | `2.1s` | Wall `1750 SP` | All-round workhorse for Exfil/Endless |
| DMR | `wpn_mk14_scout` | `MK14 Scout` | `88` | `2.5x` | `280` | `12 / 96` | `2.3s` | Wall `2000 SP` | *Howler* interrupt & *SignalHusk* nodules |
| **Wonder 1** | `wpn_arc_disruptor` | `Arc-Relay Disruptor` | `140` | `2.0x` | `150` | `12 / 72` | `2.5s` | Box (`12%`) / Quest | Chains cyan arc to `4` targets + `1.2s` stun |

### 3.2 Phase `P05` Arsenal Expansion (`S055–S057`)
| Class | `WeaponId` | Name | Body | Head | RPM | Mag / Res | Reload | Source |
|---|---|---|---:|---:|---:|---:|---:|---|
| PDW | `wpn_vector_9pdw` | `Vector-9PDW` | `24` | `1.9x` | `1020` | `36 / 288` | `1.8s` | Supply Box |
| Auto Shotgun | `wpn_auto_12` | `Auto-12 Breacher` | `144` (`8×18`) | `1.5x` | `240` | `12 / 84` | `2.9s` | Supply Box |
| Assault Rifle | `wpn_ak_762` | `AK-762 Heavy` | `58` | `2.2x` | `540` | `30 / 210` | `2.4s` | Wall `1850 SP` / Box |
| Burst Rifle | `wpn_burst_br3` | `Burst-BR3 Tactical` | `46` (3-rd) | `2.3x` | `720` | `30 / 240` | `2.0s` | Wall `1600 SP` / Box |
| Bolt Sniper | `wpn_bolt_308` | `Bolt-308 Precision` | `220` | `3.2x` | `55` | `5 / 50` | `2.8s` | Supply Box |
| LMG | `wpn_lmg_249` | `LMG-249 Suppressor` | `48` | `1.9x` | `700` | `80 / 320` | `4.2s` | Supply Box |
| **Wonder 2** | `wpn_acoustic_pulse` | `Acoustic Pulse Cannon` | `185` | `1.6x` | `90` | `8 / 48` | `2.8s` | Quest / Box (`S057`) |

---

## 4. `OpenFracture` Dismemberment & Deliberate *Crawler* Tactics (`REQ-CMB-002`)

| Hitbox Zone | Damage Multiplier | Dismemberment Threshold | Gameplay Consequence |
|---|---:|---:|---|
| **Head** | Weapon Head Mult (`1.6x–3.2x`) + `+25%` (`HollowPoint`) | Lethal blow to Head | Physical `OpenFracture` Head-Pop + `+40 SP` critical bonus; cancels *Howler* scream. |
| **Torso** | `1.0x` (`0.4x` on `ArmoredRiot` vest) | None (localized wound decal) | Standard kill (`+60–110 SP`). |
| **Left / Right Arm** | `0.85x` | `40%` Total HP | Severs arm; reduces zombie melee reach by `15%`. |
| **Left / Right Leg** | `0.80x` | **`45%` Total HP** | **Severs leg without killing zombie → converts into `0.85 m/s` Crawler!** |
| **SignalHusk Back Nodule** | **`3.0x`** | `30%` Boss HP per nodule (×2) | Staggers Boss for `2.0s` and exposes core. |

- **Pool Caps & Reduced Gore (`REQ-UI-001`, `REQ-PERF-003`):** Hard FIFO pool of **`24` severed limbs** and **`64` blood decals** (`0 B/frame` GC). When **Reduced Gore** is toggled ON, blood bursts and detached limb meshes are suppressed, while leg-break stagger and `0.85 m/s` **Crawler** conversion remain **100% functionally identical**.

---

## 5. Signal Overclock (Tier I–III) & 4 Signal Ammo Mods

| Upgrade | Cost (`SP + Salvage`) | Damage Mult | Mag & Reserve Bonus | Visual / Audio Signature |
|---|---|---:|---:|---|
| **Overclock Tier I** | `2500 SP + 50 Salvage` | `1.75x` | `+25%` | Subtle magenta circuit emissive (`#C044E5`) + punchier layered shot audio |
| **Overclock Tier II** | `5000 SP + 120 Salvage` | `2.50x` | `+50%` | Bright magenta rail glow + `1`-target bullet penetration |
| **Overclock Tier III** | `10000 SP + 250 Salvage` | `3.50x` | `+75%` | Pulsing cyan-magenta overdrive tracer + max audio punch |

| Signal Ammo Mod (`1500 SP + 60 Salvage`) | Proc Chance / Cooldown | Effect | Best Counter Against |
|---|---|---|---|
| **`Incendiary`** | `20%` / `10s` ICD | Ignites target (`4.0s` burn, `35%` weapon dmg/s), spreads to `2` adjacent zombies | Dense `Shambler` / `Runner` trains |
| **`CryoSlow`** | `25%` / `6s` ICD | Chills target (`-45%` move speed for `4.0s`, `+15%` shatter damage) | Fast `Runner` & Blackout `Stalker` |
| **`ArcChain`** | `15%` / `12s` ICD | Jumps electric arc across `3` targets (`1.0s` stun + `85` bonus dmg) | Crowd control & *Howler* interruption |
| **`ArmorShred`** | `30%` / `4s` ICD | Permanently shatters `ArmoredRiot` vest/helmet & deals `+40%` vs `SignalHusk` | `ArmoredRiot` & `SignalHusk` Boss |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Runtime
{
    public interface ICoopWeaponDriver
    {
        void EquipWeapon(string weaponId, OverclockTier tier, AmmoModType ammoMod, byte savedReloadStage);
        bool TryFire(out ShotTelemetry telemetry);
        void BeginOrResumeReload(bool hasQuickHands);
        void InterruptReloadForAction();
        bool TryQuickMelee(out MeleeTelemetry telemetry);
    }

    public readonly struct ShotTelemetry
    {
        public readonly uint ShotId;
        public readonly UnityEngine.Vector3 Origin;
        public readonly UnityEngine.Vector3 Direction;
        public readonly byte HitTier; // 0:Miss, 1:Body, 2:Armor, 3:Head, 4:Kill/Dismember
        public readonly ushort HitZombieEntityId;
        public readonly byte HitZone; // 0:Torso, 1:Head, 2:LArm, 3:RArm, 4:LLeg, 5:RLeg, 6:BossNodule
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `BalanceCatalog.cs / CoopWeaponLoadoutDomain.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `WeaponRuntimeAdapter.cs / CoopDismembermentBridge.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `WeaponController / WeaponRuntimeState / MeleeAttackResolver / ZombieDismemberment` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `CoopReloadAndSwarmGracePlayModeTests.cs / CoopDismembermentCrawlerPlayModeTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### Lag-Compensated Hit Validation & Dismemberment Sync (`S023`, `S025`)
1. Client fires locally with zero delay (instant recoil, muzzle flash, casing eject, audio).
2. Client sends `FireCommandPacket(ShotId, Origin, Dir, ClientTick)` to Host.
3. Host rewinds zombie hitboxes inside `LagCompensationBuffer` (`<= 200 ms` clamp) and resolves authoritative HitZone, damage, Ammo Mod proc, and `DismemberMask` bitflip.
4. Host replies with `HitConfirmPacket(ShotId, HitTier, SpDelta)` for exact client hitmarker audio/visuals and embeds the updated `DismemberMask` byte in the `30 Hz` `CoopSnapshotCodec` zombie entry so all 4 clients see the exact same severed limb / Crawler transition.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-CMB-01` | `SwarmGraceDistance` | `0.45 m` | Dual-raycast close-range guarantee |
| `BL-CZ-CMB-02` | `QuickMeleeDamage / Cooldown` | `65 / 0.75 s` | 2-hit kill W1 Shambler (`+130 SP` kill) |
| `BL-CZ-CMB-03` | `LegSeverThresholdRatio` | `0.45` | `45%` of total HP triggers Crawler |
| `BL-CZ-CMB-04` | `CrawlerMoveSpeed` | `0.85 m/s` | Slow enough for tactical wave management |
| `BL-CZ-CMB-05` | `SeveredLimbPoolCap / BloodDecalCap` | `24 / 64` | Hard FIFO zero-alloc caps (`REQ-PERF-003`) |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Player interrupts reload at `54%` (just before `Stage3_MagIn`)** | Resumes from `Stage2_MagOut (25%)`; ammo only seats once `55%` milestone is crossed. |
| **Shotgun fires 8 pellets at 150 ms ping** | Single `FireCommandPacket` with deterministic `ShotId` seed reproduces identical 8-pellet spread pattern on Host without sending 8 separate RPCs. |
| **Leg severed on a zombie already at `5%` HP** | If remaining HP `<= 0`, zombie dies cleanly instead of spawning an unkillable `0 HP` Crawler. |
| **Reduced Gore toggled mid-match** | Immediately hides active severed limb meshes and blood pools without altering any active Crawler's AI state or hitbox. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Zero-Alloc VFX (`S012`):** `CosmeticCasingPool`, muzzle flashes, tracer lines, spark bursts (Armor), and `Free Blood VFX` are pre-warmed at scene load (`0 B/frame` GC).
- **Audio (`S011`):** Per-stage mechanical reload Foley (`MagOut`, `MagIn`, `SlideRack`) routed through `WeaponAudioPresenter` & `ProductionAudio` Priority Voice Bus.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `CMB-T01` | Bucket B | PlayMode: Interrupt reload at `60%` with Sprint, then press `R` | Resumes at `Stage3_MagIn (55%)` and completes in remaining `45%` time |
| `CMB-T02` | Bucket B | PlayMode: Stand `0.30 m` from 5 zombies against a wall and fire | `100%` of shots hit zombie capsules (`SwarmGraceDistance = 0.45 m`) |
| `CMB-T03` | Bucket B | PlayMode: Shoot `Shambler` leg for `50%` HP with Reduced Gore OFF & ON | Converts to `0.85 m/s` Crawler in both modes; `0` gore meshes when ON |
| `CMB-T04` | Bucket C | MPPM 4P (`150 ms` RTT): Client head-pops moving `Runner` | Host `LagCompensationBuffer` confirms `HitTier = 4`; all 4 clients see Head-Pop |
| `CMB-T05` | Bucket D | Windows Profiler: 60s continuous full-auto firing + 40 zombies | `0 B/frame` GC alloc; severed limbs `<= 24`; decals `<= 64` |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`06_Combat_Weapons_and_Dismemberment`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/06_Combat_Weapons_and_Dismemberment.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `06_Combat_Weapons_and_Dismemberment` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `06_Combat_Weapons_and_Dismemberment` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `06_Combat_Weapons_and_Dismemberment` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `06_Combat_Weapons_and_Dismemberment`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `06_Combat_Weapons_and_Dismemberment`:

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
