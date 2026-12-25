---
doc_id: LS-PLAN-MASTER
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: ACTIVE_V4_72_SPRINT_PRODUCTION_PLAN
---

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
| [S005](sprints/S005_Hybrid_Combat_Bridge_Adapter.md) | `P01` | `D009–D010` | `OWNER_PLAYTEST_PENDING` | `G1` | Hybrid Combat Bridge (ICoopWeaponDriver & WeaponRuntimeAdapter) |
| [S006](sprints/S006_Five_Stage_Mechanical_Reload.md) | `P01` | `D011–D012` | `OWNER_PLAYTEST_PENDING` | `G1` | 5-Stage Interruptible Mechanical Reload & QuickHands Parity |
| [S007](sprints/S007_Dual_Raycast_Swarm_Grace_and_Ballistics.md) | `P01` | `D013–D014` | `OWNER_PLAYTEST_PENDING` | `G1` | Dual-Raycast 0.45m Swarm Grace, Ballistics, Recoil & Spread Curves |
| [S008](sprints/S008_MRPoly_ViewModels_and_FirstPersonGrip.md) | `P01` | `D015–D016` | `OWNER_PLAYTEST_PENDING` | `G1` | MRPoly ViewModels, CoopFirstPersonWeaponGrip & URP Layer 29 Overlay Rig |
| [S009](sprints/S009_Quick_Melee_Crowbar_and_Shove.md) | `P01` | `D017–D018` | `OWNER_PLAYTEST_PENDING` *(Bucket A 52/52 + EditMode 52/52 + PlayMode 18/18 + Real Crowbar + Audio PASS)* | `G1` | Quick-Melee (V / CrowbarLowPoly), MeleeAttackResolver & Stamina |
| [S010](sprints/S010_Four_Tier_Hitmarkers_and_Feedback.md) | `P01` | `D019–D020` | `OWNER_VERIFICATION` *(Bucket A Static Audits PASS · `CzDomainVerify` Build PASS [vstest sandbox-blocked] · Bucket B `OWNER_PENDING` [Unity Lockfile])* | `G1` | 4-Tier Dynamic Hitmarkers, Crosshair Bloom & Combat Feedback |
| [S011](sprints/S011_ProductionAudio_and_Priority_Voice_Bus.md) | `P01` | `D021–D022` | `OWNER_VERIFICATION` *(Bucket A Static Audits PASS · `CzDomainVerify` Build PASS [vstest sandbox-blocked] · Bucket B `OWNER_PENDING` [Unity Lockfile])* | `G1` | ProductionAudio Bridge, WeaponAudioPresenter & Priority Voice Bus |
| [S012](sprints/S012_Zero_Alloc_VFX_and_Casing_Pools.md) | `P01` | `D023–D024` | `OWNER_VERIFICATION` *(Bucket A Static Audits PASS · `CzDomainVerify` Build PASS [vstest sandbox-blocked] · Bucket B `OWNER_PENDING` [Unity Lockfile])* | `G1` | Zero-Alloc CosmeticCasingPool, Muzzle Flash, Tracers & Blood VFX |
| [S013](sprints/S013_Hybrid_Zombie_AI_Bridge.md) | `P01` | `D025–D026` | `OWNER_VERIFICATION` *(Bucket A Static Audits PASS · `CzDomainVerify` Build PASS [vstest sandbox-blocked] · Bucket B `OWNER_PENDING` [Unity Lockfile])* | `G1` | Hybrid Zombie AI Bridge (CoopZombieAgent <-> ZombieController & NavMesh) |
| [S014](sprints/S014_OpenFracture_Dismemberment_and_Crawlers.md) | `P01` | `D027–D028` | `OWNER_VERIFICATION` *(Bucket A Static Audits + `CzDomainVerify` `89/89` PASS · Bucket B `OWNER_PENDING` [Unity Lockfile])* | `G1` | OpenFracture Limb Dismemberment, Head-Pop & Deliberate Crawler Conversion |
| [S015](sprints/S015_Six_Infected_Archetypes_Full_Suite.md) | `P01` | `D029–D030` | `OWNER_PLAYTEST_PENDING` *(Bucket A `103/103` + Unity Prefabs/Arena `0` err + EditMode `103/103` + S015 PlayMode `6/6` + S014 PlayMode `7/7` PASS)* | `G1` | Six Infected Archetypes (Shambler, Runner, Howler, ArmoredRiot, Stalker, SignalHusk) |
| [S016](sprints/S016_Fair_Horde_Rules_and_Noise_Decoy.md) | `P01` | `D031–D032` | `OWNER_PLAYTEST_PENDING` *(Bucket A `128/128` + Unity Audio/Assets/Arena `0` err + EditMode `128/128` + S016 PlayMode `8/8` + Full PlayMode `75/80` [5 pre-existing S010/S011/S013 harness])* | `G1` | Fair Horde Arbitration (0.25s Attack Token, Stranded Re-Queue, 8m Guard, Noise Decoy) |
| [S017](sprints/S017_Arena_Stations_Perks_Overclock_and_Bleed.md) | `P01` | `D033–D034` | `OWNER_PLAYTEST_PENDING` *(Bucket A `137/137` + Unity Assets/Arena `0` err + EditMode `137/137` + S017 PlayMode `8/8` + Full PlayMode `83/88` [5 pre-existing S010/S011/S013 harness])* | `G1` | Arena Stations: Barricades, Power Grid, 6 Field Perks, Overclock T1-T3, Ammo Mods & Armor/Bleed |
| [S018](sprints/S018_Supply_Box_PowerUps_and_G1_Signoff.md) | `P01` | `D035–D036` | `OWNER_PLAYTEST_PENDING` *(Bucket A `147/147` + Unity Audio/Assets/Arena `0` err / `0` warn / `0` missing scripts + EditMode `147/147` + S018 PlayMode `5/5` + Full PlayMode `93/93` PASS)* | `G1` | Mystery Supply Box Relocation, 5 Power-Up Pity Pool & Gate G1 1P Solo Sign-Off |
| [S019](sprints/S019_NGO_Package_Install_and_Bootstrap.md) | `P02` | `D037–D038` | `OWNER_PLAYTEST_PENDING` *(Bucket A `155/155` + Unity Assets/Arena `0` err / `0` warn / `0` missing scripts + EditMode `161/161` + S019 PlayMode `6/6` + Full PlayMode `99/99` PASS)* | `G2` | Unity NGO 2.x Package Install, LS_HAS_NGO Activation & NetworkManager Bootstrap |
| [S020](sprints/S020_NgoTransportAdapter_and_Solo_Parity.md) | `P02` | `D039–D040` | `OWNER_PLAYTEST_PENDING` *(Bucket A `170/170` + PrefabRefresh `0` err + EditMode `180/180` + S020 PlayMode `5/5` + Full PlayMode `104/104` PASS)* | `G2` | NgoTransportAdapter & LocalLoopbackTransportAdapter Dual-Mode Parity |
| [S021](sprints/S021_CoopSnapshotCodec_30Hz_Integration.md) | `P02` | `D041–D042` | `OWNER_PLAYTEST_PENDING` *(Bucket A `185/185` + EditMode `199/199` + S021 PlayMode `4/4` + Full PlayMode `108/108` PASS)* | `G2` | CoopSnapshotCodec (531B Binary Framing) & 30 Hz Simulation Tick Loop |
| [S022](sprints/S022_Client_Side_Prediction_and_Reconciliation.md) | `P02` | `D043–D044` | `OWNER_PLAYTEST_PENDING` *(Bucket A `195/195` + ArenaRegen `0` err + EditMode `214/214` + S022 PlayMode `3/3` + Full PlayMode `111/111` PASS)* | `G2` | Client-Side Prediction (CSP), Input Buffering & Smooth Reconciliation |
| [S023](sprints/S023_Host_LagCompensation_and_Hitbox_History.md) | `P02` | `D045–D046` | `OWNER_PLAYTEST_PENDING` *(Bucket A `207/207` + ArenaRegen `0` err + EditMode `231/233` + `3/3` re-run + S023 PlayMode `3/4` + `1/1` re-run + Full PlayMode `114/115` + `1/1` re-run PASS)* | `G2` | Host LagCompensationBuffer (<=200ms Rewind) & Hitbox Ring Buffer |
| [S024](sprints/S024_Remote_Player_3P_Interpolation.md) | `P02` | `D047–D048` | `COMPLETED` *(Bucket A `219/219` + ArenaRegen `0` err + EditMode `248/248` + S024 PlayMode `4/4` + Full PlayMode `119/119` + Bucket C 4P NGO 150ms/2% `3/3` @ `15.56 KB/s` PASS)* | `G2` | Remote Player 3P Rig Interpolation, Aim Pitch/Yaw & Flashlight Sync |
| [S025](sprints/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync.md) | `P02` | `D049–D050` | `COMPLETED` *(Bucket A `231/231` + ArenaRegen `0` err + EditMode `268/268` + S025 PlayMode `4/4` + Full PlayMode `121/129` + `8/8` re-run + Bucket C 4P NGO 150ms/2% `3/3` @ `15.56 KB/s` PASS)* | `G2` | Remote Zombie Interpolation (<=40 Active), AnimState & DismemberMask Sync |
| [S026](sprints/S026_Host_Authoritative_Escrow_RPCs.md) | `P02` | `D051–D052` | `COMPLETED` *(Bucket A `242/242` + PrefabStamp `0` err + EditMode `285/285` + S026 PlayMode/Bucket C 4P NGO `5/5` @ `2.73 KB/s` + Full PlayMode `133/134` [1 pre-S026 melee eye-height issue] PASS)* | `G2` | Host-Authoritative CoopEconomyEscrow RPCs & CommandId Idempotency Lock |
| [S027](sprints/S027_Networked_Arena_Interactables.md) | `P02` | `D053–D054` | `COMPLETED` *(Bucket A `251/251` + PrefabStamp `0` err + EditMode `300/300` + S027 PlayMode/Bucket C 4P NGO `7/7` @ `3.21 KB/s` + S017/S018/S026 Regression `18/18` PASS)* | `G2` | Networked Doors, Wall Buys, Supply Box, Barricades, Power, Perks & Overclock |
| [S028](sprints/S028_Networked_Downed_Revive_and_Spectator.md) | `P02` | `D055–D056` | `COMPLETED` *(Bucket A `261/261` + EditMode S028 `10/10` + PlayMode/Bucket C 4P NGO `7/7` @ `3.29 KB/s` PASS)* | `G2` | Networked 45s Downed State, 15s+10s Perk Decay, 4s/2s Revive & Spectator |
| [S029](sprints/S029_Disconnect_Resilience_and_LateJoin.md) | `P02` | `D057–D058` | `COMPLETED` *(Bucket A `269/269` + PrefabStamp `0` err + EditMode S029 `8/8` + PlayMode/Bucket C 4P NGO `5/5` @ `0.83 KB/s` + S027/S028 Regression `14/14` PASS)* | `G2` | Disconnect Scaling, Wave 1-3 Late-Join & Host-Drop Atomic XP Flush |
| [S030](sprints/S030_MPPM_4P_Stress_Test_and_G2_Signoff.md) | `P02` | `D059–D060` | `COMPLETED` *(Bucket A `277/277` + Static Audits `PASS` + EditMode `330/330` + `CoopMppmNetcodeIntegrationSuite` `5/5` @ `14.29/16.45 KB/s` + Full PlayMode `158/158` `PASS` · Gate `G2` `READY_FOR_OWNER_SIGNOFF`)* | `G2` | Unity 6 MPPM 4P Stress Test (100-150ms + 2% Loss), Bandwidth Audit & Gate G2 |
| [S031](sprints/S031_Guided_Relay_Quest_State_Machine.md) | `P03` | `D061–D062` | `COMPLETED` *(Bucket A `289/289` + Static Audits `PASS` + Authoring `0` err + EditMode `289/289` + S031 PlayMode `3/3` `PASS`)* | `G3` | Guided 3-Step Relay Quest State Machine (Power -> 3x 20s Node Defenses) |
| [S032](sprints/S032_Wave15_Exfil_Siege_and_Endless.md) | `P03` | `D063–D064` | `COMPLETED` | `G3` | Wave 15+ 90s Exfil Siege, Squad Vote, Endless Mode & Victory/Wipe Flow |
| [S033](sprints/S033_Dynamic_Night_and_Blackout_Lighting.md) | `P03` | `D065–D066` | `PLANNED` | `G3` | Dynamic Cold Night Atmosphere, Power-On Floodlights & Blackout Storm Controller |
| [S034](sprints/S034_Production_UGUI_HUD_and_Scoreboard.md) | `P03` | `D067–D068` | `PLANNED` | `G3` | Production UGUI/TMP Co-op HUD, Squad Cards, Timers & Tab Scoreboard |
| [S035](sprints/S035_Six_Way_Tactical_Ping_Wheel.md) | `P03` | `D069–D070` | `PLANNED` | `G3` | 6-Way Tactical Ping Wheel (Middle Click), World Markers & Audio Callouts |
| [S036](sprints/S036_Steamworks_P2P_Transport_and_Lobby.md) | `P03` | `D071–D072` | `PLANNED` | `G3` | Steamworks SDK, Steam Networking Sockets P2P Relay & Lobby Invites |
| [S037](sprints/S037_Main_Menu_Lobby_UI_and_Settings.md) | `P03` | `D073–D074` | `PLANNED` | `G3` | Main Menu, Solo/Co-op Lobby Room, Checksum Handshake & Settings Menu |
| [S038](sprints/S038_MetaProfileStore_Armory_and_Accessibility.md) | `P03` | `D075–D076` | `PLANNED` | `G3` | MetaProfileStore Runtime Integration, Armory Cosmetics & Accessibility Suite |
| [S039](sprints/S039_Map1_AshCreek_Full_Graybox_and_NavMesh.md) | `P03` | `D077–D078` | `PLANNED` | `G3` | Map 1 (Ash Creek Relay Station) Full 6-Zone Graybox, NavMesh & POLYGON Anchors |
| [S040](sprints/S040_Map2_PineRidgeMill_Full_Graybox.md) | `P03` | `D079–D080` | `PLANNED` | `G3` | Map 2 (Pine Ridge Logging Mill) Full 6-Zone Graybox, Sawmill Trap & NavMesh |
| [S041](sprints/S041_Wonder_Weapon1_and_Balance_Pass.md) | `P03` | `D081–D082` | `OWNER_VERIFICATION` | `G3` | Wonder Weapon 1 (Arc-Relay Disruptor) Chain-Arc Combat & BL-CZ W1-W25 Balance |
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

## Deep Engineering Implementation Appendix (`00_MASTER_PLAN`)

> **Scope:** Production-level engineering reference extending `05_Production_Plan/00_MASTER_PLAN.md` (`Production Plan`) with concrete Unity `6000.5.0f1` / `URP 17.5.0` / `Unity NGO 2.x` configuration contracts, runtime diagnostics, failure-mode playbooks, and verification hooks required across the **72-Sprint (`S001–S072`)** production lifecycle.

### A.1 Concrete Unity `6000.5.0f1` & Assembly Boundary Compliance Matrix

| Verification Dimension | Enforced Rule for `00_MASTER_PLAN` | Automated Audit / Tool | Failure Severity |
|---|---|---|---|
| **Domain Purity (`REQ-ARC-001`)** | Zero `UnityEngine.*`, `Unity.Netcode.*`, or `LastSignal.Runtime.*` references inside `LastSignal.CoopZombies.Domain`. | `python3 Tools/cz-s001-verify.py static-audit` | `S0` (Immediate Blocker) |
| **Input System Lock (`ADR-002`)** | `activeInputHandler: 1` (New Input System ONLY); zero `UnityEngine.Input.` calls anywhere in `Assets/LastSignal/`. | `python3 Tools/cz-s002-verify.py static-audit` | `S0` (Immediate Blocker) |
| **URP `17.5.0` Rendering (`ADR-002`)** | Single render pipeline `PC_RPAsset.asset` (`Forward+`, SRP Batcher, GPU Resident Drawer); `0` shader errors, `0.0` pink pixels. | `urp_verification_audit.json` | `S0` (Immediate Blocker) |
| **Asset-Free-First (`ADR-012`)** | Zero paid Synty POLYGON dependencies in `S001–S042`; visual swaps routed exclusively via `CoopPolygonThemeCatalog.asset`. | `cz-s001-verify.py` + Gate `G3` Receipt | `S0` (Pre-`G3` Violation) |
| **Balance Single Truth (`REQ-GOV-002`)** | Every constant matches `BalanceCatalog.CreateDefaultV2()` and passes locale-invariant `ComputeChecksum()` SHA-256. | `.NET 9` `CzDomainVerify` | `S0` (Lobby Desync) |
| **Zero-Alloc Hot Path (`REQ-PERF-003`)** | `0 B/frame` steady-state GC inside `Update()`, `FixedUpdate()`, and `30 Hz` network tick; `NonAlloc` physics & FIFO pools. | Unity CPU/Memory Profiler (`S053`) | `S1` (Must Fix Pre-`G4`) |
| **Windows Retail Proof (`REQ-PERF-001`)** | Final `p95 <= 16.67 ms` (`60+ FPS`), `<= 150` DC, `<= 1.5 GB` VRAM measured strictly on Windows DX11/DX12 Standalone. | Windows Profiler & 2h Soak (`S054`/`S064`) | `S0` (Gate `G4`/`G5` Lock) |

### A.2 Runtime Diagnostics, Profiling Markers & Telemetry Hooks

Every subsystem specified in `00_MASTER_PLAN` MUST expose lightweight, zero-allocation `Unity.Profiling.ProfilerMarker` regions and structured telemetry codes so bottlenecks during 40-zombie 4-player combat are isolated in seconds:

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
- **72-Sprint Execution Plan:** [00_MASTER_PLAN.md](00_MASTER_PLAN.md) & [01_SPRINT_INDEX.md](01_SPRINT_INDEX.md)
- **Empirical Evidence Archive:** `06_Implementation_Records/` (`S001`, `S002`, `URP_Baseline` JSON audits)
---

### A.5 Detailed Production Execution Protocol & Gate Alignment (`G0` – `G6`)

To guarantee that `00_MASTER_PLAN` translates directly into error-free daily engineering execution across all **72 Micro-Sprints (`144` Engineering Days)**, every change touching this specification follows the four-stage verification gate:

| Gate Stage | Timing | Mandatory Deliverable & Pass Evidence | Blocking Condition (`REQ-QA-001`) |
|---|---|---|---|
| **`G0` Foundation Lock (`S001–S004`)** | Weeks `1–2` | Pure C# Domain `25/25 PASS`, static audits `PASS`, Unity Editor `CZ_Arena_AshCreek` playable, `D-001`/`D-002` locked. | Any `UnityEngine` ref in Domain or legacy `Input.` call |
| **`G1` 1P Vertical Slice (`S005–S018`)** | Weeks `3–8` | Hybrid Combat, 5-stage reload, `0.45 m` swarm grace, `OpenFracture` Crawler, 6 archetypes, 6 perks, Overclock, Supply Box, 5 Power-Ups. | Broken reload interrupt, Crawler failure, or GC spike |
| **`G2` 4P NGO Netcode (`S019–S030`)** | Weeks `9–13` | Unity NGO `2.x` MPPM 4P (`150 ms` RTT, `2%` loss): `<= 80 KB/s`, `<= 200 ms` LagComp, `0` double-spends, `45s` Revive, Disconnect scaling. | Bandwidth `> 80 KB/s`, double-spend, or wave softlock |
| **`G3` Asset-Free Master (`S031–S042`)** | Weeks `14–18` | Full 1P/4P Steam P2P match (Relay Quest, W15 Exfil/Endless, Ping Wheel, Menus, `MetaProfileStore`, Maps 1–2 graybox). **Unlocks POLYGON.** | Any `S0/S1` blocker blocks `S043` POLYGON purchase |
| **`G4` POLYGON & 60 FPS (`S043–S054`)** | Weeks `19–23` | Zero-code `CoopPolygonThemeCatalog` swap, all 3 POLYGON arenas final, Reduced Gore QA, Windows DX11/DX12 `p95 <= 16.67 ms` (`<= 150` DC). | `p95 > 16.67 ms`, `> 150` DC, or pink URP shader |
| **`G5` External Playtest (`S055–S064`)** | Weeks `24–27` | 12+2 weapons, Secret EE (`6` perks), TR/EN, Steam Cloud/Achievements, 15–30P playtest, **2-hour Windows 4P Soak → Public Steam Demo**. | Memory leak (`> 1%` RSS drift) or crash in 2h soak |
| **`G6` Commercial Launch (`S065–S072`)** | Weeks `28–30` | Steam Store capsules/trailer, RC1/RC2 regression across all 3 maps, Valve approval, **Launch Day + 14-day hotfix stabilization**. | Any open `S0` or `S1` defect on RC2 Gold Master |

### A.6 Concrete CLI Audit & Regression Checklist for `00_MASTER_PLAN`

Run the complete local verification pipeline before submitting any PR or closing any sprint referencing `00_MASTER_PLAN`:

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
