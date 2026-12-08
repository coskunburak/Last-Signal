---
doc_id: LS-DOC-28
project: Project Last Signal
version: 4.0.0
date: 2026-12-05
language: en
status: TRACEABILITY_V4_72_SPRINT_ALIGNED
---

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
| `REQ-VIS-003` | Supply Box RNG never softlocks progression; Wall Buys + Overclock T1–T3 clear Wave 15+ Exfil. | `LS-DOC-02` | `CoopWeaponLoadoutDomain.cs`, `CoopSupplyBoxInteractable.cs`, `BalanceCatalog.cs` | **`S018 (Bucket A/B PASS)`** → `S041` | `G1`, `G3` | `CoopPowerUpPityPoolTests` + `CoopSupplyBoxAndPowerUpsPlayModeTests` (`WP02`, `WP05`) |
| `REQ-VIS-004` | Dead players spectate until wave end and respawn at next Intermission with `M9 Tact-9mm`. | `LS-DOC-02` | `CoopZombieMatchController.cs` | `S028` | `G2` | MPPM 4P Bleedout & Respawn Test |
| `REQ-INP-001` | New Input System ONLY (`activeInputHandler: 1`), zero `UnityEngine.Input.`, plus Client-Side Prediction (CSP). | `LS-DOC-05` | `CoopPlayerController`, `PlayerInputReader` | `S002`, `S005`, `S022` | `G0`, `G2` | `cz-s002` Audit + MPPM `120 ms` CSP |
| `REQ-INT-001` | HUD prompt matches Host authority 1:1; Priority: `Revive > Power-Up > Barricade (F) > Station (E)`. | `LS-DOC-06` | `CoopInteractionDomain.cs`, `CoopInteractables.cs`, `CoopOverclockUiOverlay.cs` | **`S017 (Bucket A/B PASS)`** → `S027` | `G1`, `G2` | PlayMode + MPPM Overlap Test |
| `REQ-ECO-001` | Window barricade repair awards `+15 SP/plank` capped strictly at `150 SP` per player per wave. | `LS-DOC-08` | `CoopEconomyEscrow.cs`, `CoopBarricadeWindow.cs` | **`S001 (DONE)`** → **`S017 (Bucket A/B PASS)`** | `G0`, `G1` | `CoopEconomyEscrowTests` + `S017` |
| `REQ-ECO-002` | 5 Power-Up drops draw from a shuffle-bag pity pool preventing 4x repeats or long droughts. | `LS-DOC-08` | `CoopPowerUpDropPool.cs`, `CoopPowerUpManager.cs`, `CoopPowerUpPickup.cs` | **`S018 (Bucket A/B PASS)`** | `G1` | `CoopPowerUpPityPoolTests` (10k roll) + `CoopSupplyBoxAndPowerUpsPlayModeTests` (`WP01`, `WP03`) |
| `REQ-SUR-001` | `45s` Downed bleedout, `15s` grace + `10s` per-Perk decay, `4.0s/2.0s` Revive (`+150 SP`), Solo Self-Revive (`1` start, max `3`), 50% Armor & `[H]` Bandage. | `LS-DOC-09` | `CoopEconomyEscrow.cs`, `CoopPlayerVitalsDomain.cs`, `CoopPlayerHealthController.cs` | **`S001 (Domain)`** → **`S017 (Solo/Armor/Bleed Bucket A/B PASS)`** → `S028` | `G0`, `G1`, `G2` | `S017_...VerificationTests` + `CoopStationsAndPerksPlayModeTests` + MPPM |

---

## 3. Combat, AI, Maps, Perks & Environment Requirements (`REQ-CMB-*`, `REQ-AI-*`, `REQ-MAP-*`, `REQ-PRK-*`, `REQ-ENV-*`)

| Req ID | Normative Rule | Spec | C# Module / File | Target Sprint(s) | Gate | Verification Method |
|---|---|---|---|---|---|---|
| `REQ-CMB-001` | 4-tier hitmarkers, 5-stage interruptible reload (`QuickHands 0.60x`), dual-raycast `0.45 m` swarm grace. | `LS-DOC-10` | `Runtime/Combat/`, `WeaponRuntimeAdapter` | `S005–S010` | `G1` | PlayMode Reload/Swarm Suite |
| `REQ-CMB-002` | `OpenFracture` leg severing (`45%` HP) converts zombie to `0.85 m/s` Crawler; head-pop awards `+40 SP` crit bonus. | `LS-DOC-10` | `ZombieDismemberment`, `CoopZombieAgent` | `S014`, `S025` | `G1`, `G2` | PlayMode + MPPM `DismemberMask` Sync |
| `REQ-AI-001` | All `NavMeshAgent` pathing, barricade tearing, and AI state machines execute **Host-only**; clients interpolate snapshots. | `LS-DOC-11` | `CoopZombieAgent`, `ZombieNavigation` | `S013`, `S025` | `G1`, `G2` | MPPM Client Component Audit (`0` NavMeshAgent) |
| `REQ-AI-002` | `0.25s` per-player attack token prevents simultaneous multi-hit instant kills inside dense swarms. | `LS-DOC-11` | `CoopFairHordeDomain.cs` (`ZombieAttackTokenState`), `ZombieAttackTokenArbitrator.cs`, `CoopSignalHuskBossController.cs` | **`S016 (Bucket A/B PASS)`** | `G1` | PlayMode 20-Zombie Surround + Boss Token Test (`WP01`, `WP01B`) |
| `REQ-AI-003` | Zombies `> 45 m` away or stuck `> 12s` re-queue to nearest active window preserving remaining HP. | `LS-DOC-11` | `WaveDirectorDomain.cs` (`_requeueQueue`), `CoopFairHordeDomain.cs` (`StrandedZombieEvaluator`), `CoopWaveSpawnDirector.cs`, `CoopZombieAgent.cs` | **`S001 (DONE)`** → **`S016 (Bucket A/B PASS)`** | `G0`, `G1` | `WaveDirectorDomainTests` + `S016_...VerificationTests` + PlayMode `WP02` |
| `REQ-AI-004` | Spawn selector forbids spawning within `8 m` inside any player's forward view frustum. | `LS-DOC-11` | `CoopFairHordeDomain.cs` (`SpawnNodeFilterDomain`), `CoopSpawnNodeSelector.cs`, `CoopNoiseDecoyThrowable.cs`, `CoopGameplayNoiseBridge.cs` | **`S016 (Bucket A/B PASS)`** | `G1` | PlayMode 100-Wave Frustum + Lintel Regression (`WP03`, `WP05`, `WP05B`) |
| `REQ-MAP-001` | Zero dead ends (min `2` exits per unlockable zone), `>= 4.5 m` corridors, `10–14 m` kiting rings, `1u = 1m` anchors. | `LS-DOC-13` | `CZ_Arena_AshCreek`, `PineRidgeMill`, `BlackwaterClinic` | `S002`, `S039–S040`, `S047–S049` | `G0`, `G3`, `G4` | Automated Geometry & NavMesh Audit |
| `REQ-PRK-001` | All 6 Field Perks (`VanguardRig`, `QuickHands`, `FieldMedic`, `Overdrive`, `HollowPoint`, `DeadEye`) require `powerOnline == true`. | `LS-DOC-14` | `CoopEconomyEscrow.cs`, `CoopPerkMachine.cs`, `CoopPlayerController.cs` | `S002` → **`S017 (Bucket A/B PASS)`** → `S027` | `G0`, `G1`, `G2` | EditMode + PlayMode + MPPM |
| `REQ-ENV-001` | Client graphics quality presets never degrade flashlight reach or zombie silhouette readability at `15–30 m`. | `LS-DOC-15` | `RenderPipelineAdapter`, Lighting Presets | `S033`, `S050–S051` | `G3`, `G4` | Owner Visual QA (Low/Med/High/Ultra) |

---

## 4. Netcode, Persistence, Art, Performance & QA Requirements (`REQ-NET-*`, `REQ-SAV-*`, `REQ-UI-*`, `REQ-ART-*`, `REQ-PERF-*`, `REQ-QA-*`)

| Req ID | Normative Rule | Spec | C# Module / File | Target Sprint(s) | Gate | Verification Method |
|---|---|---|---|---|---|---|
| `REQ-NET-001` | `D-002` Unity NGO `2.x`, bandwidth `<= 80 KB/s` per client (`531B` @ `30 Hz` = `~15.56 KB/s`), Host rewind `<= 200 ms`. | `LS-DOC-25` | `NetcodeProtocol`, `LagCompensationBuffer`, `CoopNetworkBootstrap`, `NgoTransportAdapter`, `CoopNetworkBandwidthAuditor`, `CoopG2CertificationDomain` | `S001–S002`, **`S019–S029`**, **`S030 (COMPLETED — 14.29/16.45 KB/s PASS)`** | `G0`, `G2` | `NetcodeSpikeCodecTests` + `CoopNetcodeBootstrapPlayModeTests` + `CoopMppmNetcodeIntegrationSuite` + MPPM Profiler |
| `REQ-NET-002` | Client disconnect scales pending wave spawn queue proportionally via `OnPlayerDisconnected` with zero softlock. | `LS-DOC-25` | `WaveDirectorDomain.cs`, `CoopSessionResilienceController.cs` | **`S001 (DONE)`** → **`S029 (COMPLETED)`** → **`S030 (COMPLETED)`** | `G0`, `G2` | `WaveDirectorDomainTests` + `CoopDisconnectMppmTests` + `CoopMppmNetcodeIntegrationSuite` |
| `REQ-NET-003` | No Host Migration in v1.0; Host drop triggers clean client disconnect UI and atomic XP/Mastery flush. | `LS-DOC-25` | `MetaProfileStore.FlushHostDropProgress`, `CoopSessionResilienceController.cs` | **`S029 (COMPLETED)`**, **`S030 (COMPLETED)`**, `S038` | `G2`, `G3` | `CoopDisconnectMppmTests` + `CoopMppmNetcodeIntegrationSuite` |
| `REQ-SAV-001` | `MetaProfileStore` uses `.tmp` + SHA-256 + `.bak` atomic commit; recovers transparently from file corruption. | `LS-DOC-17` | `MetaProfileStore.cs` | **`S001 (DONE)`** → `S038`, `S060` | `G0`, `G3`, `G5` | `MetaProfileStoreTests` + Steam Cloud QA |
| `REQ-UI-001` | Full accessibility: Reduced Gore (Crawler parity preserved), colorblind hitmarkers, directional subtitles, shake toggle, rebinding. | `LS-DOC-18` | `CoopZombiesHud`, Settings, `ZombieDismemberment` | `S034`, `S038`, `S051` | `G3`, `G4` | Owner UX & Accessibility Checklist |
| `REQ-ART-001` | `D-001` Low-Poly POLYGON lock; zero paid POLYGON before `G3`; zero-code swap via `CoopPolygonThemeCatalog`. | `LS-DOC-19` | `CoopPolygonThemeCatalog.cs` | `S002`, `S043–S046` | `G0`, `G4` | Static Audit + Prefab Swap Verification |
| `REQ-ART-002` | Cold Tactical Night palette (`#252B2F`, `#3F464B`, `#D99B26`, `#38BDF8`, `#C044E5`, `#2EC770`); no bright arcade lighting. | `LS-DOC-19` | `CoopPolygonThemeCatalog`, URP Volumes | `S002`, `S033`, `S050` | `G0`, `G3`, `G4` | Visual Palette Audit |
| `REQ-ART-003` | `ProductionAudio` Priority Voice Bus ensures gunfire/rain never ducks *Runner* breaths or *Howler* screams. | `LS-DOC-19` | `Runtime/Audio/`, `ProductionAudio` | `S011`, `S015`, `S051` | `G1`, `G4` | Audio Mixing Bus Verification |
| `REQ-PERF-001` | Windows DX11/DX12 standalone (`RTX 3060`, 1080p High, 4P + 40 zombies + 4 flashlights) hits `p95 <= 16.67 ms` (`60+ FPS`). | `LS-DOC-20` | Full Stack | `S052–S054`, `S064` | `G4`, `G5` | Windows Profiler + 2-Hour Soak |
| `REQ-PERF-002` | Lowering graphics quality never disables 40-zombie gameplay cap or audio threat cues. | `LS-DOC-20` | Quality Manager + AI | `S054` | `G4` | Windows Low/High Parity Test |
| `REQ-PERF-003` | Zero-alloc hot paths (`0 B/frame` GC during sustained combat), `<= 2.5 ms` Host AI CPU, `<= 150` draw calls, `<= 1.5 GB` VRAM. | `LS-DOC-20` | Pools, `WaveDirector`, URP `17.5.0` | `S012`, `S052–S053` | `G1`, `G4` | Unity Memory & CPU Profiler |
| `REQ-QA-001` | Any open `S0` defect (Crash, Desync, Softlock, Save Loss, Double-Spend) automatically marks its Gate `BLOCKED`. | `LS-DOC-22` | QA Gates `G0–G6`, `CoopG2CertificationDomain.cs` | All Gates (`S003`..`S072`; **`S030 (COMPLETED — 0 S0)`**) | `G0–G6` | Gate Sign-Off Receipt |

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
| `S016_Fair_Horde_Rules_and_Noise_Decoy_VerificationTests.cs` | `.NET 9` + EditMode | `REQ-AI-002`, `REQ-AI-003`, `REQ-AI-004`, `REQ-GOV-002` | `S016 (Bucket A/B PASS)` |
| `CoopZombieFairHordePlayModeTests.cs` | Unity PlayMode | `REQ-AI-001`, `REQ-AI-002`, `REQ-AI-003`, `REQ-AI-004` | `S016 (Bucket B PASS)` |
| `S017_Arena_Stations_Perks_Overclock_and_Bleed_VerificationTests.cs` | `.NET 9` + EditMode (`9` tests) | `REQ-INT-001`, `REQ-ECO-001`, `REQ-PRK-001`, `REQ-SUR-001`, `REQ-GOV-002` | `S017 (Bucket A/B PASS)` |
| `CoopStationsAndPerksPlayModeTests.cs` | Unity PlayMode (`8` tests) | `REQ-INT-001`, `REQ-ECO-001`, `REQ-PRK-001`, `REQ-SUR-001` | `S017 (Bucket B PASS)` |
| `CoopPowerUpPityPoolTests.cs` | `.NET 9` + EditMode (`6` tests) | `REQ-ECO-002`, `REQ-VIS-003` (10k roll, Supply Box relocation, Trap/PowerSurge) | **`S018 (Bucket A/B PASS)`** |
| `S018_Supply_Box_PowerUps_and_G1_Signoff_VerificationTests.cs` | `.NET 9` + EditMode (`4` tests) | `REQ-ECO-002`, `REQ-VIS-003`, `REQ-QA-001`, `REQ-GOV-002` | **`S018 (Bucket A/B PASS)`** |
| `CoopSupplyBoxAndPowerUpsPlayModeTests.cs` | Unity PlayMode (`5` tests) | `REQ-ECO-002`, `REQ-VIS-003`, `REQ-INT-001`, `REQ-QA-001` (incl. W1–15 1P run) | **`S018 (Bucket B PASS)`** |
| `CoopMppmNetcodeIntegrationSuite` | Unity 6 MPPM (4P) | `REQ-NET-001..003`, `REQ-INP-001`, `REQ-INT-001`, `REQ-DAT-002`, `REQ-QA-001` | **`S030 (5/5 PASS)`** |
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

## Deep Engineering Implementation Appendix (`03_Requirements_Traceability`)

> **Scope:** Production-level engineering reference extending `01_Governance_and_Vision/03_Requirements_Traceability.md` (`Governance & Vision`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `03_Requirements_Traceability` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `03_Requirements_Traceability` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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

To guarantee that `03_Requirements_Traceability` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `03_Requirements_Traceability`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `03_Requirements_Traceability`:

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
