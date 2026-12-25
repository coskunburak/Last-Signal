---
doc_id: LS-DOC-23
project: Project Last Signal
version: 4.0.0
date: 2026-12-17
language: en
status: IMPLEMENTED_IN_BALANCE_CATALOG_CS_V4_S041
implementation_status: IMPLEMENTED_DOMAIN_S001_S016 / S041_W1_W25_BALANCE_SYNCED
traceability: [REQ-GOV-002, REQ-DAT-002, REQ-VIS-003, ADR-010]
target_sprints: [S001, S002, S016, S041, S055, S056, S063]
---

# Master Balance Catalog (`BL-CZ-*`), Wave Tables, Weapon TTK & Economy Verification

> **Master GDD Alignment:** Project: Last Signal v4.0 · Unity `6000.5.0f1` · `URP 17.5.0` · New Input System (`activeInputHandler: 1`) · Unity NGO `2.x` Listen-Server + 1P Solo Loopback.
> **Executive Summary:** The single authoritative numerical ledger (`ADR-010`) synchronized 1:1 with `BalanceCatalog.CreateDefaultV2()` and SHA-256 verified via `BalanceCatalog.ComputeChecksum()`. Includes complete Wave 1–30 scaling, 6-archetype combat stats, 7+6+2 weapon TTK analysis, and full SP/Salvage economy tables.

---

## 1. Wave Scaling Master Table (`BL-CZ-WAVE` — Waves `1–30`)

| Wave | Base HP $H(w)$ | 1P Total | 2P Total | 3P Total | 4P Total | Active Cap | Spawn Interval | Special Event |
|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `1` | `100` | `10` | `15` | `19` | `24` | `24..36` | `1.80 s` | `Shambler` only |
| `2` | `145` | `15` | `22` | `28` | `35` | `24..36` | `1.73 s` | `Shambler` only |
| `3` | `190` | `20` | `29` | `37` | `46` | `24..36` | `1.66 s` | **`Runner` enters** |
| `4` | `235` | `25` | `36` | `47` | `58` | `24..36` | `1.59 s` | Fast `Shambler` mix |
| `5` | `280` | `30` | `43` | `57` | `70` | `24..36` | `1.52 s` | **BLACKOUT (`Stalker` + `Howler` → Max Ammo + `100 Salv`)** |
| `7` | `370` | `40` | `58` | `76` | `94` | `24..36` | `1.37 s` | **`ArmoredRiot` enters** |
| `9` | `460` | `50` | `73` | `96` | `118` | `24..36` | `1.23 s` | Peak linear ramp |
| `10` | `511` | `56` | `81` | `106` | `131` | `24..36` | `1.16 s` | **BLACKOUT + `1× SignalHusk` Boss** |
| `12` | `629` | `66` | `96` | `126` | `156` | `24..36` | `1.02 s` | Mid-game Overclock T1/T2 check |
| `15` | `860` | `82` | `119` | `156` | `194` | `24..36` | `0.80 s` | **BLACKOUT + `1× SignalHusk` + EXFIL UNLOCKED** |
| `20` | `1450` | `113` | `164` | `215` | `265` | `24..36` | `0.45 s` | **BLACKOUT + `2× SignalHusk` Boss** |
| `25` | `2443` | `149` | `216` | `283` | `350` | `24..36` | `0.45 s` | Peak Overclock T2/T3 transition |
| `30` | `4120` | `189` | `274` | `360` | `445` | `24..36` | `0.45 s` | Endless ceiling approach (Cap `5500 HP` at W36+) |

---

## 2. Zombie Archetype Combat Ledger (`BL-CZ-AI`)

| `ZombieArchetype` | First Wave | HP Mult | W10 HP | W15 HP | Speed (`m/s`) | Damage | Bleed | Kill `SP` | Salvage Chance & Amount |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `Shambler` | `1` | `1.00x` | `511` | `860` | `1.8` | `25` | `0%` | `+60` | `20% (+10)` |
| `Runner` | `3` | `0.75x` | `383` | `645` | `5.8` | `20` | `15%` | `+70` | `25% (+10)` |
| `Howler` | `5` | `1.10x` | `562` | `946` | `3.2` | `25` | `5%` | `+90` | `35% (+15)` |
| `ArmoredRiot` | `7` | `1.80x` | `920` | `1548` | `2.6` | `35` | `10%` | `+110` | `50% (+20)` |
| `Stalker` | `5n` | `0.85x` | `434` | `731` | `6.1` | `30` | `20%` | `+80` | `25% (+10)` + Wave `+100` |
| `SignalHusk` | `10` | `8.50x` | `4344` | `7310` | `3.5 / 7.0` | `55` | `25%` | `+500` | `100% (+75)` |

---

## 3. Core Weapon TTK & Shots-to-Kill (Headshot) Verification (`BL-CZ-WPN`)

Verifies `REQ-VIS-003` (Wall Buys + Overclock cleanly carry Wave 15 Exfil and Wave 25+ Endless; tuned in `S041`):

| Weapon | Body / Head Mult | Mag / Res / Reload | Fire Interval | Base Head Dmg | Tier I (`1.75x`) | Tier II (`2.50x`) | Tier III (`3.50x`) | W15 Headshots (T2) | W25 Headshots (T3) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `M9 Tact-9mm` (`wpn_m9_9mm`) | `34 × 2.2` | `15 / 120 / 1.60 s` | `0.180 s` | `74.8` | `130.9` | `187.0` | `261.8` | `5` | `10` |
| `357 Revolver` (`wpn_357_revolver`) | `100 × 2.8` | `6 / 72 / 2.10 s` | `0.340 s` | `280.0` | `490.0` | `700.0` | `980.0` | `2` | `3` |
| `Compact-45` (`wpn_compact_45`) | `30 × 1.9` | `32 / 288 / 1.85 s` | `0.085 s` | `57.0` | `99.8` | `142.5` | `199.5` | `7` | `13` |
| `M870 Pump` (`wpn_m870_pump`) | `200 × 1.65` | `8 / 72 / 2.40 s` | `0.680 s` | `330.0` | `577.5` | `825.0` | `1155.0` | `2` | `3` |
| `AR-556 Carbine` (`wpn_ar556_carbine`) | `44 × 2.1` | `30 / 240 / 2.10 s` | `0.105 s` | `92.4` | `161.7` | `231.0` | `323.4` | `4` | `8` |
| `MK14 Scout` (`wpn_mk14_scout`) | `96 × 2.5` | `14 / 112 / 2.15 s` | `0.260 s` | `240.0` | `420.0` | `600.0` | `840.0` | `2` | `3` |
| `Arc-Relay Disruptor` (`wpn_arc_disruptor`) | `140 × 2.0` | `12 / 72 / 2.50 s` | `0.280 s` | `280.0` | `490.0` | `700.0` | `980.0` | `2` (+5 chain) | `3` (+6 chain) |
| `Crowbar Melee` (`wpn_crowbar_melee`) | `150 × 1.0` | `— / — / —` | `0.750 s` | `150.0` | `—` | `—` | `—` | `6` | `17` |

*(Adding `HollowPoint` `+0.25x` reduces W15–W25 headshots-to-kill by a further `10%–14%`.)*

### 3.1 Wonder Weapon 1: Arc-Relay Disruptor (`wpn_arc_disruptor` — `S041`)

- **Chain-Arc Convention (`MaxChainTargets = 4` at `T0`):** Primary hit target (`Hop 0`) + up to `3` nearest unvisited living zombies (`Hop 1..3`) within `ChainRadiusMeters` (`7.5 m`), rendered as `Muzzle -> T0 -> T1 -> T2 -> T3` cyan electric bolts (`#00E5FF` / `#5CF2FF`) via `CoopChainArcVfx`.
- **Stun & Boss Resistance:** Applies `1.20 s` electro-stun (`StunSeconds = 1.2f`) at `T0` (interrupts `Howler` scream telegraphs and active melee windups). `SignalHusk` Bosses take `0.35x` stun duration (`ArcDisruptorBossStunScale = 0.35f`) so boss encounters remain tactical.
- **Acquisition Paths:** `12%` (`0.12f`) Supply Box weight (`SupplyBoxWonderWeaponWeight`, excludes already-owned loadout weapons) **and** guaranteed Guided Relay Quest 3/3 alignment drop (`CoopQuestWeaponDropPickup`, resolved via `CoopPolygonThemeCatalog.asset`).

| Overclock Tier | Base / Hop 0 Dmg | Max Chain Targets | Chain Radius | Stun Duration (Std / Boss) | Per-Hop Falloff |
|---|---:|---:|---:|---:|---:|
| `Tier 0` (Base) | `140.0` | `4` (`T0..T3`) | `7.50 m` | `1.20 s` / `0.42 s` | `0.85x` |
| `Tier 1` (`1.75x`) | `245.0` | `4` (`T0..T3`) | `8.25 m` | `1.35 s` / `0.47 s` | `0.88x` |
| `Tier 2` (`2.50x`) | `350.0` | `5` (`T0..T4`) | `9.00 m` | `1.50 s` / `0.53 s` | `0.90x` |
| `Tier 3` (`3.50x`) | `490.0` | `6` (`T0..T5`) | `10.00 m` | `1.65 s` / `0.58 s` | `0.92x` |

---

## 4. Complete Economy Price Ledger (`BL-CZ-ECO`)

| Category | Item | `SP` Cost | `Salvage` Cost | Notes |
|---|---|---:|---:|---|
| **Start** | Match Starting Balance | `+500 SP` | `0` | Per player |
| **Doors** | Ash Creek Wing / Courtyard / Relay Doors | `1000 / 1500 / 1750` (Shortcuts `900`) | `0` | Team-shared unlock (`S041` tuned) |
| **Power** | Main Power Generator | `1500` | `0` | Unlocks Perks, Overclock, Traps, Relay |
| **Box** | Mystery Supply Drop Box | `950` | `0` | `12%` Wonder Weapon weight |
| **Traps** | Electric Fence / Sawmill / Decon Mist | `1000` | `0` | `18–20s` active, `45s` cooldown |
| **Perks** | `FieldMedic` / `DeadEye` | `1500` | `0` | Powered required |
| **Perks** | `QuickHands` / `Overdrive` | `2000` | `0` | Powered required |
| **Perks** | `VanguardRig` / `HollowPoint` | `2500` / `2250` | `0` | Powered required |
| **Overclock** | Tier I / Tier II / Tier III | `2500 / 6000 / 12000` | `50 / 120 / 240` | `1.75x / 2.50x / 3.50x` |
| **Ammo Mod** | `Incendiary` / `CryoSlow` / `ArcChain` / `ArmorShred` | `1500` | `60` | Powered required |
| **Tactical** | Armor (`100 AP`) / Lethal / `Noise Decoy` / Solo Self-Revive | `0` | `50 / 50 / 75 / 150` | Overclock Bench |

### 4.1 Guided Relay Quest & Exfil Parameters (`BL-CZ-QST-01..04`)

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-QST-01` | `RelayNodeCount / DefenseDuration / Radius` | `3 nodes / 20.0 s / 8.0 m` | `+15%` fill rate per extra living teammate inside ring; `8.0 s` pause grace, `-3%/s` decay thereafter |
| `BL-CZ-QST-02` | `RelayRewardSp / RelayRewardSalvage` | `+500 SP / +25 Salvage` | Squad-wide per aligned node |
| `BL-CZ-QST-03` | `ExfilUnlockWave / Vote / Siege / Overtime / PadRadius / SignalHuskAt` | `Wave 15 / 15.0 s / 90.0 s / 15.0 s / 15.0 m / 60.0 s` | Requires `3/3` Relay Nodes aligned + `CurrentWave >= 15`; SignalHusk spawns at `60.0 s` remaining |
| `BL-CZ-QST-04` | `ExfilVictoryXpMultiplier` | `1.50x` | Applied on `VictoryExfil` in `MetaProfileStore` |

---

## Technical Data Contract & C# Architecture Blueprint

The following Pure C# Domain / Runtime adapter signatures enforce `REQ-ARC-001` (zero `UnityEngine` references in `Domain`) and zero-allocation hot paths (`REQ-PERF-003`):

```csharp
namespace LastSignal.CoopZombies.Domain
{
    public sealed class BalanceCatalog
    {
        public string SchemaVersion { get; } = "3.0.0";
        public static BalanceCatalog CreateDefaultV2();
        public string ComputeChecksum(); // Deterministic canonical SHA-256 hex (64 chars)
        public float GetOverclockDamageMultiplier(OverclockTier tier); // 1.0, 1.75, 2.50, 3.50
        public float GetOverclockAmmoMultiplier(OverclockTier tier);   // 1.0, 1.25, 1.50, 1.75
    }
}
```

### Assembly & Ownership Mapping
| Layer | Primary Class / Asset | Authority | Allocation Budget |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `BalanceCatalog.cs / WaveDirectorDomain.cs` | Host / Deterministic Pure C# | `0 B / tick` |
| `LastSignal.CoopZombies.Runtime` | `CoopZombieMatchController.cs` | Host Sim / Client Presentation | `0 B / frame` steady state |
| `LastSignal.Runtime` | `WeaponDefinition / ZombieDefinition` | Modular URP Core (Bridged via Adapter) | Pooled VFX/Audio |
| `LastSignal.CoopZombies.Tests` | `WaveDirectorDomainTests.cs / CoopWeaponLoadoutTests.cs` | `.NET 9` + Unity EditMode/PlayMode | Automated CI |

---

## Multiplayer Authority, Replication & Latency Compensation

### SHA-256 Lobby Handshake (`REQ-DAT-002`)
- `BalanceCatalog.ComputeChecksum()` serializes every weapon, archetype, perk, overclock, and wave constant in canonical invariant-culture order (`CultureInfo.InvariantCulture`) and hashes with SHA-256.
- Any single-digit mismatch between Host and Client rejects connection at the lobby gate before gameplay begins.

---

## Tuning Parameters & Balance Catalog Reference (`BL-CZ-*`)

All numeric constants below are authoritative in `BalanceCatalog.CreateDefaultV2()` and validated on lobby join via `BalanceCatalog.ComputeChecksum()` (`REQ-DAT-002`, `REQ-GOV-002`).

| Balance ID | Parameter | Value | Notes |
|---|---|---:|---|
| `BL-CZ-CAT-01` | `ChecksumAlgorithm` | `SHA-256 (InvariantCulture)` | Locale-independent across TR/EN OS (`8a158b5d99b212ca25129b05069b9568fe6c63c88035484b6fbaf9303096adf7`, incl. `H:`/`I:`/`O:`/`U:`/`R:` blocks) |
| `BL-CZ-CAT-02` | `PlaytestTuningGates` | `S041 (G3)` & `S063 (G5)` | Empirical adjustments logged in `06_Implementation_Records` |

### 4.2 Wave `5–20` Salvage Drop Escalation (`S041` — `R:` Checksum Block)
| Wave Band | Chance Scale (`× Base SalvageDropChance`, Cap `0.95`) | Amount Bonus | Governing Rule |
|---|---:|---:|---|
| `Wave 1–4` (`< 5`) | `0.55x` (`WaveSalvageEarlyScale`) | `+0` | Prevents early Salvage flood while keeping early Armor (`50`) attainable |
| `Wave 5–15` (Linear Ramp) | `0.55x → 0.80x` (`WaveSalvageMidPeakScale`) | `+0` (`W5–9`), `+0` (`W10–14`) | Smoothly escalates Salvage cadence through Overclock `T1–T2` & Ammo Mod windows |
| `Wave 15–20+` (Taper) | `0.80x → 0.35x` (`WaveSalvageLateTaperScale`) | `+1` (`WaveSalvageHighTierAmountBonus`) | Prevents runaway late-wave Salvage overflow as horde size scales (`SignalHusk` stays `100%`) |

### Fair Horde Arbitration & Noise Decoy Ledger (`S016` — `H:` Checksum Block)
| Constant (`BalanceCatalog.cs`) | Value | Governing Rule |
|---|---:|---|
| `AttackTokenCooldownSeconds` | `0.25 s` | Per-player-slot (`0..3`) melee & boss hit gate (`REQ-AI-002`) |
| `StrandedMonitorIntervalSeconds` | `2.0 s` | Host stranded check cadence (`REQ-AI-003`) |
| `StrandedDistanceMeters` / `StrandedStuckSeconds` / `StrandedMinDisplacementMeters` | `45.0 m` / `12.0 s` / `0.40 m` | Re-queues stranded zombies to priority `_requeueQueue` with HP + Crawler + BossNodules intact |
| `SpawnMinDistanceMeters` / `SpawnFrustumGuardRangeMeters` / `SpawnFrustumHalfAngleDegrees` | `8.0 m` / `18.0 m` / `35.0°` (`70°` cone) | Unobstructed LOS forward frustum spawn guard (`REQ-AI-004`) |
| `LastThreeSprintThreshold` / `LastThreeSprintSpeedMps` | `3` / `3.6 m/s` | Standing non-boss sprint (`CryoSlow` halves after; Crawlers `0.85 m/s` & `SignalHusk` exempt) |
| `DownedPlayerThreatWeight` | `0.05x` | Threat multiplier applied to downed co-op players |
| `NoiseDecoySalvageCost` / `NoiseDecoyMaxCharges` | `75 Salvage` / `2` | Crafted at powered `CoopOverclockBench` (`[T]`) |
| `NoiseDecoyRadiusMeters` / `NoiseDecoyDurationSeconds` | `18.0 m` / `6.0 s` | `GameplayNoiseSystem` lure (`!SignalHusk`); accelerates beep in final `1.5 s` (`NoiseDecoyAccelerateBeepFinalSeconds`) |
| `NoiseDecoyDetonationDamage` / `NoiseDecoyDetonationRadiusMeters` / `NoiseDecoyNavMeshClampMeters` | `120` / `5.5 m` / `3.0 m` | Solid-wall occluded AoE detonation; `3.0 m` NavMesh clamp (unreachable decoys detonate without luring) |

### Arena Stations, Field Perks, Overclock, Ammo Mods & Armor/Bleed Ledger (`S017` — `I:` & `O:` Checksum Blocks)
| Constant (`BalanceCatalog.cs`) | Value | Governing Rule |
|---|---:|---|
| `StationInteractRangeMeters` / `ReviveInteractRangeMeters` / `InteractViewConeMinDot` | `2.65 m` / `2.50 m` / `0.75` | Priority stack `Revive (E) > PowerUp > Barricade (F) > Station (E)` (`REQ-INT-001`) |
| `BarricadeRepairHoldSeconds` / `BarricadeRepairQuickHandsMultiplier` / `BarricadeVaultRepairGraceSeconds` | `0.95 s` / `0.60x` (`0.57 s`) / `0.50 s` | `6` planks, `+15 SP/plank` capped at `150 SP/wave` (`REQ-ECO-001`), vault grace cancels hold cleanly |
| `OverclockOverlayMaxDistanceMeters` | `3.0 m` | Auto-closes `CoopOverclockUiOverlay` when collider `ClosestPoint` exceeds `3.0 m` |
| `BaseMaxHp` / `VanguardRigMaxHp` | `100` / `175` | `VanguardRig` adds `+75 HP` & clamps smoothly on LIFO perk decay (`REQ-PRK-001`) |
| `WeaponSwapDurationSeconds` / `QuickHandsMultiplier` | `0.38 s` / `0.60x` (`0.228 s`) | Scales reload, swap, and barricade repair speeds (`0.60x`) |
| `BaseReviveDurationSeconds` / `FieldMedicReviveDurationSeconds` / `ReviveRewardSp` | `4.0 s` / `2.0 s` / `+150 SP` | `FieldMedic` halves revive/self-revive hold duration and cuts regen delay `4.5 s -> 3.0 s` (`20 HP/s`) |
| `OverdriveMoveSpeedMultiplier` / `HollowPointArmorPenetration` / `PerkDrinkDurationSeconds` | `1.12x` / `+0.35` / `1.60 s` | `Overdrive` adds `+12%` move speed & stamina boost; `HollowPoint` `+0.25x` crit + `0.75x` ArmoredRiot torso |
| `MaxArmorPoints` / `ArmorMeleeMitigationRatio` / `ArmorPlatePickupAmount` / `ArmorRefillSalvageCost` | `100 AP` / `50%` / `25 AP` / `50 Salvage` | Armor absorbs `50%` zombie melee & suppresses Bleed while `AP > 0` (`WP-05`) |
| `BandageDurationSeconds` / `BandageMoveSpeedMultiplier` / `PostReviveInvulnerabilitySeconds` | `1.50 s` / `0.50x` / `1.50 s` | `[H]` hold Bandage cures `-2 HP/s` bleed; sprint cancels, non-lethal hits preserve progress |
| `SoloSelfReviveStartCharges` / `MaxPerMatch` / `SalvageCost` / `DisperseRadius` | `1` / `3` / `150 Salvage` / `6.0 m` (`5.0 s`) | `1P Solo` only; disperses zombies within `6.0 m` on entry, `0` charges -> immediate `SquadWipe` (`REQ-SUR-001`) |
| `FragBaseDamage` / `Radius` / `Fuse` / `WaveScale` | `260` (`+10% / 5w`) / `5.5 m` / `3.0 s` | Crafted `2x` per `50 Salvage`; leg bias triggers OpenFracture Crawlers; occluded by walls |
| `MolotovDps` / `Duration` / `Radius` / `SalvageCost` | `45 DPS` / `7.0 s` / `4.0 m` / `50 Salvage` | Exact accumulator DPS + `35%` exit burn (`1.5 s`), zero friendly fire |
| `Incendiary` (`Proc` / `ICD` / `Burn` / `Spread`) | `20%` / `10.0 s` / `4.0 s` (`35% DPS`) / `2` in `3.5 m` | Ignite & spread to `2` nearest alive targets via `IAmmoModProcessor` |
| `CryoSlow` (`Proc` / `ICD` / `Duration` / `Shatter`) | `25%` / `6.0 s` / `4.0 s` (`0.50x` speed) / `+15%` | Chills & applies `+15%` shatter multiplier strictly through ICD gate |
| `ArcChain` (`Proc` / `ICD` / `Targets` / `Radius` / `Stun` / `Dmg`) | `15%` / `12.0 s` / `3` / `6.5 m` / `1.0 s` / `+85` | Stuns up to `3` zombies, interrupts Howler telegraphs, spawns `ArcChain` beam VFX |
| `ArmorShred` (`Proc` / `ICD` / `BossBonus`) | `30%` / `4.0 s` / `1.40x` | Permanently shatters `ArmoredRiot` torso mitigation & deals `+40%` vs `SignalHusk` |

### Mystery Supply Box, 5 Power-Up Pity Pool & Arena Trap Ledger (`S018` — `U:` Checksum Block)
| Constant (`BalanceCatalog.cs`) | Value | Governing Rule |
|---|---:|---|
| `SupplyBoxWonderWeaponWeight` / `SupplyBoxCostSp` | `0.12` (`12%`) / `950 SP` | Weighted Wonder Weapon table excluding owned 2 weapon slots |
| `SupplyBoxCycleDurationSeconds` / `SupplyBoxClaimWindowSeconds` | `3.50 s` / `8.00 s` | Roll animation cycle + roller-exclusive claim window before sink-back |
| `SupplyBoxRelocateMinUses` .. `SupplyBoxRelocateMaxUses` / `SupplyBoxRelocateTransitSeconds` | `5..8 uses` / `4.00 s` | Relocates to another unlocked anchor after 5–8 uses; refunds `950 SP` |
| `PowerUpBaseDropChance` / `PowerUpPityStepPerKill` | `3.5%` / `+0.8% / kill` | Pity ramp guarantees drop within `~30–40` interior kills (`REQ-ECO-002`) |
| `PowerUpMaxDropsPerWaveBase` / `PowerUpMaxDropsPerWaveHigh` (`Wave >= 15`) | `4` / `6` | Wave drop caps (`PowerUpHighCapStartWave = 15`) |
| `PowerUpOrbLifetimeSeconds` / `PowerUpOrbBlinkFinalSeconds` / `PowerUpHudBlinkFinalSeconds` | `30.0 s` / `6.0 s` / `5.0 s` | World orb lifetime (final 6s blink) + HUD timer final 5s blink |
| `PowerUpPickupRadiusMeters` / `PowerUpInteriorClampRadiusMeters` | `1.35 m` / `2.50 m` | Proximity collect radius + interior NavMesh clamp ceiling (OOB suppressed) |
| `DoubleSignalDurationSeconds` / `InstaDismemberDurationSeconds` / `InstaDismemberBossDamageMultiplier` | `30.0 s` / `20.0 s` / `2.50x` | Timed buffs refresh without stacking; `SignalHusk` receives `2.5x` instead of insta-kill |
| `CarpenterRewardSp` / `PowerSurgeDurationSeconds` / `PowerSurgeStaminaRegenMultiplier` | `+200 SP` / `20.0 s` / `2.0x` | `Carpenter` repairs all barricades to `6/6`; `PowerSurge` grants `0 SP`/`0s` traps & `+100%` stamina regen |
| `ArenaTrapCostSp` / `ArenaTrapActiveSeconds` / `ArenaTrapCooldownSeconds` / `ArenaTrapBossStunSeconds` | `1000 SP` / `18.0 s` / `45.0 s` / `2.0 s` | Powered Electric Fence kills non-bosses, stuns `SignalHusk`, `0` friendly fire (`D-005`) |

---

## Edge Cases, Failure Modes & Anti-Exploit Safeguards

| Edge Case | Expected Resolution |
|---|---|
| **Turkish OS Locale (`tr-TR`) Decimal Separator (`,` vs `.`)** | `ComputeChecksum()` MUST format all floats with `CultureInfo.InvariantCulture` so Turkish Windows players and English Windows players compute identical SHA-256 hashes! |
| **Balance hotfix shipped in `S071 (v1.0.1)`** | Increments catalog checksum; clients on `v1.0.0` receive clear `"Update required"` message on lobby join. |

---

## Audio, VFX, HUD & Accessibility Integration (`REQ-UI-001`, `REQ-ART-003`)

- **Developer Overlay (Debug Build Only):** `F9` toggles live DPS, active zombie count, `BalanceCatalog` checksum prefix (`8` hex chars), and wave economy telemetry during `S041` and `S062` balance playtests.

---

## Automated & Manual QA Verification Matrix

Per `REQ-GOV-001`, verification spans four segregated buckets: **Bucket A** (`.NET 9` & Static Audits), **Bucket B** (Unity EditMode/PlayMode), **Bucket C** (Unity 6 MPPM 4P under `100–150 ms` RTT + `2%` loss), and **Bucket D** (Windows DX11/DX12 Standalone).

| Test ID | Bucket | Scenario | Expected Assertion |
|---|---|---|---|
| `BAL-T01` | Bucket A | Run `ComputeChecksum()` under `tr-TR` and `en-US` `CurrentCulture` | Identical 64-char SHA-256 hash (`0` locale drift) |
| `BAL-T02` | Bucket A | Automated DPS Curve Audit (`S041`) | Every Wall Buy at Overclock T2 kills W15 `Shambler` in `<= 2.0 s` |
| `BAL-T03` | Bucket C | MPPM Lobby Join: `tr-TR` client joins `en-US` host | Handshake passes cleanly (`REQ-DAT-002`) |

### Acceptance Sign-Off Checklist
- [ ] Pure C# Domain tests pass `100%` in `.NET 9` (`CzDomainVerify`) with zero `UnityEngine` references.
- [ ] `python3 Tools/cz-s001-verify.py static-audit` and `cz-s002-verify.py static-audit` return `PASS`.
- [ ] Zero `UnityEngine.Input.` calls; `100%` New Input System (`activeInputHandler: 1`).
- [ ] PlayMode & MPPM 4-player tests confirm zero softlocks, zero double-spends, and zero console errors.
- [ ] Zero heap allocations (`0 B/frame` GC) confirmed in Unity Profiler during sustained 40-zombie combat.
- [ ] Accessibility toggles (`Reduced Gore`, colorblind palettes, subtitles, camera shake) verified with zero gameplay disadvantage.
---

## Deep Engineering Implementation Appendix (`14_Balance_Catalog_BL_CZ`)

> **Scope:** Production-level engineering reference extending `02_Game_Design/14_Balance_Catalog_BL_CZ.md` (`Game Design Specification`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `14_Balance_Catalog_BL_CZ` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256 (`8a158b5d99b212ca25129b05069b9568fe6c63c88035484b6fbaf9303096adf7`). | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `14_Balance_Catalog_BL_CZ` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `14_Balance_Catalog_BL_CZ` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `14_Balance_Catalog_BL_CZ`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `14_Balance_Catalog_BL_CZ`:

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
