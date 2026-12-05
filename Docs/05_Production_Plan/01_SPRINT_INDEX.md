---
doc_id: LS-PLAN-INDEX
project: Project Last Signal
version: 4.0.0
date: 2026-12-02
language: en
status: ACTIVE_72_SPRINT_144_DAY_INDEX
---

# Complete 72-Sprint & 144-Day Execution Index (`S001–S072` / `D001–D144`)

> **Usage:** Master operational lookup table mapping all **72 Production Micro-Sprints (`144` Engineering Days)** across Phases `P00–P06` to their exact daily work packages, target files, and verification tests.

---

### `S001` (`D001–D002`) — [Pure C# Domain Core, Assembly Boundaries & Static Audit Baseline](sprints/S001_Domain_and_Boundaries.md)
- **Phase / Gate / Status:** `P00` · Gate `G0` · **`COMPLETED`** · Traceability: `REQ-ARC-001, REQ-ARC-002, REQ-DAT-001, REQ-ECO-001, REQ-AI-003, REQ-NET-002, REQ-SAV-001`
- **Day `D001` Focus:** Audit & Lock Assembly Definitions (noEngineReferences: true) → Implement CoopIdentifiers & BalanceCatalog SHA-256 Checksum → Implement WaveDirectorDomain Scaling & Disconnect Math
- **Day `D002` Focus:** Implement CoopEconomyEscrow Idempotent Command Ledger → Implement MetaProfileStore Two-Phase SHA-256 Atomic Commit → Execute cz-s001 Static Audit & .NET 9 25/25 Verification
- **Primary Artifacts:** Domain: `CoopIdentifiers.cs, BalanceCatalog.cs, WaveDirectorDomain.cs, CoopEconomyEscrow.cs, MetaProfileStore.cs` | Runtime: `LastSignal.CoopZombies.Domain.asmdef, Tools/cz-s001-verify.py` | QA: `CoopZombiesArchitectureBoundaryTests.cs, WaveDirectorDomainTests.cs, CoopEconomyEscrowTests.cs, MetaProfileStoreTests.cs`
### `S002` (`D003–D004`) — [D-001/D-002 Locks, 2-Slot Loadout, Theme Catalog & Ash Creek Prototype](sprints/S002_Decisions_Loadout_and_Arena.md)
- **Phase / Gate / Status:** `P00` · Gate `G0` · **`IN_PROGRESS`** · Traceability: `D-001, D-002, D-006, REQ-INP-001, REQ-ART-001, REQ-ART-002, REQ-NET-001`
- **Day `D003` Focus:** Formalize D-001 (POLYGON) & D-002 (Unity NGO 2.x) Lock Records → Implement 2-Slot CoopWeaponLoadout & 950 SP Supply Box Service → Implement 531B CoopSnapshotCodec & 200ms LagCompensationBuffer
- **Day `D004` Focus:** Create CoopPolygonThemeCatalog.asset & Cold Night Palette → Author CZ_Arena_AshCreek.unity Playable Prototype & New Input System → Run cz-s002 Static Audit & Prepare Owner G0 Handoff
- **Primary Artifacts:** Domain: `CoopWeaponLoadoutDomain.cs, LagCompensationBuffer.cs, NetcodeProtocol.cs, ICoopNetworkTransport.cs` | Runtime: `CoopZombieMatchController.cs, CoopPlayerController.cs, CoopInteractables.cs, CoopPolygonThemeCatalog.cs, ConditionalTransportAdapters.cs` | QA: `CoopWeaponLoadoutTests.cs, LagCompensationBufferTests.cs, NetcodeSpikeCodecTests.cs`
### `S003` (`D005–D006`) — [G0 Unity Editor Sign-Off, EditMode TestRunner & URP 17.5.0 Baseline Lock](sprints/S003_G0_Editor_Signoff_and_URP_Baseline.md)
- **Phase / Gate / Status:** `P00` · Gate `G0` · **`NEXT_UP`** · Traceability: `REQ-GOV-001, ADR-002, REQ-ARC-002, REQ-QA-001`
- **Day `D005` Focus:** Verify Zero-Error / Zero-Warning Compilation in Unity 6000.5.0f1 → Execute Full 25/25 EditMode Suite in Unity Test Runner → Generate & Playtest CZ_Arena_AshCreek.unity Interactive Stations
- **Day `D006` Focus:** Run Netcode Spike & Art Benchmark Validation Scenes → Refresh urp_pipeline_baseline.json & urp_verification_audit.json → Sign Formal Gate G0 Receipt & Unlock Phase P01
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (checksum baseline snapshot)` | Runtime: `CoopZombiesArenaAuthoringMenu.cs, CoopS002AuthoringMenu.cs, RenderPipelineAdapter.cs` | QA: `LastSignal.CoopZombies.Tests (Unity EditMode Runner), urp_verification_audit.json`
### `S004` (`D007–D008`) — [CI Verification Harness, Perf Telemetry Stub & P01 Adapter Scaffolding](sprints/S004_CI_Automation_and_Telemetry_Scaffold.md)
- **Phase / Gate / Status:** `P00` · Gate `G0` · **`PLANNED`** · Traceability: `REQ-PERF-003, REQ-GOV-001, REQ-ARC-001`
- **Day `D007` Focus:** Create Unified Tools/cz-ci-run-all.py Verification Orchestrator → Define Narrow ICoopWeaponDriver & ICoopZombieDriver Contracts → Implement Zero-Alloc Frame-Time & GC Allocation Telemetry Stub
- **Day `D008` Focus:** Add Locale-Invariant (tr-TR / en-US) Balance Checksum CI Test → Verify Zero Circular Dependencies Between CoopZombies & Runtime → Archive P00 Completion Summary in 06_Implementation_Records
- **Primary Artifacts:** Domain: `ICoopTelemetrySink.cs (Domain-safe event metrics)` | Runtime: `CoopPerfOverlayStub.cs, ICoopWeaponDriver.cs, ICoopZombieDriver.cs` | QA: `CoopTelemetryStubTests.cs, Tools/cz-ci-run-all.py`
### `S005` (`D009–D010`) — [Hybrid Combat Bridge (ICoopWeaponDriver & WeaponRuntimeAdapter)](sprints/S005_Hybrid_Combat_Bridge_Adapter.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`PLANNED`** · Traceability: `REQ-CMB-001, REQ-INP-001, ADR-008`
- **Day `D009` Focus:** Wire PlayerInputReader (New Input System) into CoopPlayerController → Implement WeaponRuntimeAdapter Bridging Domain Loadout to WeaponController → Synchronize 2-Slot Weapon Switching (1/2/Q/Scroll) with Swap Cooldown
- **Day `D010` Focus:** Map BalanceCatalog WeaponSpecs to Runtime WeaponDefinition Assets → Verify Zero UnityEngine Leakage in Domain Assembly → Execute Combat Bridge PlayMode Smoke Tests
- **Primary Artifacts:** Domain: `CoopWeaponLoadoutDomain.cs` | Runtime: `WeaponRuntimeAdapter.cs, CoopPlayerController.cs, PlayerInputReader.cs` | QA: `CoopWeaponBridgePlayModeTests.cs`
### `S006` (`D011–D012`) — [5-Stage Interruptible Mechanical Reload & QuickHands Parity](sprints/S006_Five_Stage_Mechanical_Reload.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`PLANNED`** · Traceability: `REQ-CMB-001, REQ-PRK-001, ADR-006`
- **Day `D011` Focus:** Map 5 Reload Milestones (0/25/55/85/100%) to CoopWeaponLoadout Slot State → Implement Sprint & Quick-Melee Interrupt Preserving Stage2/Stage3 → Implement Tactical Reload (Chambered Round Skips Stage 4, -15% Time)
- **Day `D012` Focus:** Implement M870 Pump Shell-by-Shell Loading with Fire-Cancel → Wire QuickHands Perk 0.60x Stage Duration Multiplier → Write PlayMode Reload Interrupt/Resume Automated Test Suite
- **Primary Artifacts:** Domain: `CoopWeaponLoadoutDomain.cs (ReloadStage persistence per slot)` | Runtime: `WeaponRuntimeAdapter.cs, WeaponController.cs, WeaponRuntimeState.cs` | QA: `CoopReloadAndSwarmGracePlayModeTests.cs`
### `S007` (`D013–D014`) — [Dual-Raycast 0.45m Swarm Grace, Ballistics, Recoil & Spread Curves](sprints/S007_Dual_Raycast_Swarm_Grace_and_Ballistics.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`PLANNED`** · Traceability: `REQ-CMB-001, REQ-PERF-003`
- **Day `D013` Focus:** Implement Zero-Alloc Physics.RaycastNonAlloc Dual-Raycast Resolver → Enforce 0.45m SwarmGraceDistance Anti-Wall-Clip Eye Ray → Implement Deterministic ShotId-Seeded 8-Pellet Shotgun Spread
- **Day `D014` Focus:** Wire Hipfire/ADS Recoil Kick, Recovery & DeadEye 0.65x Spread → Implement 1-Target Penetration for MK14 Scout & Overclock Tier II+ → Verify 0 B/frame GC Under Continuous Full-Auto Firing
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (Spread & Penetration specs)` | Runtime: `CoopBallisticsResolver.cs, WeaponRuntimeAdapter.cs` | QA: `CoopBallisticsPlayModeTests.cs`
### `S008` (`D015–D016`) — [MRPoly ViewModels, FirstPersonWeaponGrip & ADS/Sway/Kick Rigging](sprints/S008_MRPoly_ViewModels_and_FirstPersonGrip.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_PLAYTEST_PENDING`** · Traceability: `ADR-004, REQ-ART-001, REQ-CMB-001`
- **Day `D015` Focus:** Normalize MRPoly Weapon Prefabs (M9, 357, Compact-45, M870, AR-556, MK14) → Register All 6 Core ViewModels in CoopPolygonThemeCatalog.asset → Integrate FirstPersonWeaponGrip Procedural ADS & DeadEye 0.70x Speed
- **Day `D016` Focus:** Add Velocity-Scaled Walk Bob, Jump Dip & Procedural Recoil Kick → Configure Dedicated FP ViewModel Camera Layer / Near-Clip Anti-Wall-Clip → Verify Clean Sight Alignment Across 75-105 Degree FOV Range
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (ADS durations 0.14s-0.24s)` | Runtime: `FirstPersonWeaponGrip.cs, CoopWeaponViewModelRig.cs, CoopPolygonThemeCatalog.asset` | QA: `CoopViewModelAdsPlayModeTests.cs`
### `S009` (`D017–D018`) — [Quick-Melee (V / CrowbarLowPoly), MeleeAttackResolver & Stamina](sprints/S009_Quick_Melee_Crowbar_and_Shove.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_PLAYTEST_PENDING`** *(Bucket A 52/52 + EditMode 52/52 + PlayMode 18/18 + Real Crowbar + Audio PASS)* · Traceability: `D-006, REQ-CMB-001, ADR-005`
- **Day `D017` Focus:** Wire Quick-Melee (V) Action from PlayerInputReader to MeleeWeaponController → Configure CrowbarLowPoly ViewModel Swing & 0.75s Cooldown Window → Implement Zero-Alloc OverlapSphereNonAlloc 1.8m Forward Cone Sweep
- **Day `D018` Focus:** Integrate Reload Interrupt (Preserves Stage 2/3) & Emergency Shove Stagger → Award +130 SP on Fatal Melee Strike via CoopEconomyEscrow → Verify Melee Stamina, Hitbox & Kill Reward in PlayMode
- **Primary Artifacts:** Domain: `CoopEconomyEscrow.cs (MeleeKill +130 SP)` | Runtime: `MeleeWeaponController.cs, MeleeAttackResolver.cs, CoopPlayerController.cs` | QA: `CoopMeleePlayModeTests.cs`
### `S010` (`D019–D020`) — [4-Tier Dynamic Hitmarkers, Crosshair Bloom & Combat Feedback](sprints/S010_Four_Tier_Hitmarkers_and_Feedback.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_VERIFICATION`** *(Bucket A Static Audits PASS · `CzDomainVerify` Build PASS [vstest sandbox-blocked] · Bucket B `OWNER_PENDING` [Unity Lockfile])* · Traceability: `REQ-CMB-001, REQ-UI-001`
- **Day `D019` Focus:** Build 4-Tier Hitmarker Sprite & Animation Presenter on CoopZombiesHud → Connect Ballistics HitZone & Armor Mitigation to Tier 1-4 Events → Wire Dynamic 4-Segment Crosshair Bloom Driven by Current Weapon Spread
- **Day `D020` Focus:** Implement Protanopia/Deuteranopia/Tritanopia Hitmarker Colorblind Palettes → Add Pooled Floating +10/+100/+130 SP Delta Toasts (0 B GC) → Verify Distinct Visual & Audio Differentiation Across All 4 Tiers
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (HitFeedbackTier, HitZoneKind, ColorblindPaletteMode), CoopHitFeedbackDomain.cs` | Runtime: `CoopHitmarkerPresenter.cs, CoopZombiesHud.cs` | QA: `S010_Four_Tier_Hitmarkers_and_Feedback_VerificationTests.cs (6), CoopHitmarkerPlayModeTests.cs (9)`
### `S011` (`D021–D022`) — [ProductionAudio Bridge, WeaponAudioPresenter & Priority Voice Bus](sprints/S011_ProductionAudio_and_Priority_Voice_Bus.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_VERIFICATION`** *(Bucket A Static Audits PASS · `CzDomainVerify` Build PASS [vstest sandbox-blocked] · Bucket B `OWNER_PENDING` [Unity Lockfile])* · Traceability: `REQ-ART-003, REQ-PERF-003`
- **Day `D021` Focus:** Configure 5-Tier Unity AudioMixer & Priority Voice Bus Ducking Rules → Map FreeWeaponSFX_v1.1 Layered Fire + 5-Stage Reload Foley per Weapon → Wire FootstepAudioPresenter Surface Tags (Asphalt, Concrete, Wood, Metal)
- **Day `D022` Focus:** Implement Pitch Micro-Variation & Pooled AudioSource Voice Stealing → Verify Tier 1 Threat Cues Never Drop Under 4P Full-Auto Fire → Audit Zero Audio Clip Allocation / Zero Console Warnings
- **Primary Artifacts:** Domain: `AudioBusPriorityConfig.cs` | Runtime: `CoopPriorityAudioDirector.cs, CoopWeaponAudioPresenter.cs, CoopFootstepAudioPresenter.cs, CoopAudioCatalogAsset.cs, CoopCombatAudioBridge.cs` | QA: `S011_ProductionAudio_and_Priority_Voice_Bus_VerificationTests.cs (7), CoopAudioPriorityPlayModeTests.cs (9)`
### `S012` (`D023–D024`) — [Zero-Alloc CosmeticCasingPool, Muzzle Flash, Tracers & Blood VFX](sprints/S012_Zero_Alloc_VFX_and_Casing_Pools.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_VERIFICATION`** *(Bucket A Static Audits PASS · `CzDomainVerify` Build PASS [vstest sandbox-blocked] · Bucket B `OWNER_PENDING` [Unity Lockfile])* · Traceability: `REQ-PERF-003, REQ-UI-001`
- **Day `D023` Focus:** Implement Generic Ring-Buffer FIFO Pool for Casings, Tracers & Sparks → Integrate Free Blood VFX & BloodDecals with Strict 64-Decal Eviction → Wire Reduced Gore Toggle to Swap Blood Bursts for Neutral Dust/Sparks
- **Day `D024` Focus:** Connect ArmoredRiot Ricochet Sparks & Overclock Magenta Tracers → Profile 60s Continuous Automatic Firing for 0 B/frame GC Allocations → Verify Clean Pool Reset on Match Restart / Scene Reload
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (VFX pool cap constants), CoopRingBufferPool.cs` | Runtime: `CoopVfxPoolManager.cs, CoopGoreSettings.cs, ICoopVfxSessionResettable.cs, CoopVfxBridge.cs` | QA: `S012_Zero_Alloc_VFX_and_Casing_Pools_VerificationTests.cs (6), CoopVfxZeroAllocPlayModeTests.cs (11)`
### `S013` (`D025–D026`) — [Hybrid Zombie AI Bridge (CoopZombieAgent <-> ZombieController & NavMesh)](sprints/S013_Hybrid_Zombie_AI_Bridge.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_VERIFICATION`** *(Bucket A Static Audits PASS · `CzDomainVerify` Build PASS [vstest sandbox-blocked] · Bucket B `OWNER_PENDING` [Unity Lockfile])* · Traceability: `REQ-AI-001, ADR-008, REQ-PERF-003`
- **Day `D025` Focus:** Implement ZombieRuntimeAdapter Connecting CoopZombieAgent to ZombieHealth/ZombieNavigation → Wire AC_CoopZombie.controller & 6 Hybrid Prefabs (incl. SignalHusk Hitbox_BossNodule) → Enforce Host-Only NavMeshAgent Initialization & 4-Bucket 10Hz Time-Slicing
- **Day `D026` Focus:** Integrate Exterior Window Approach, 1.80s/Plank Barricade Tearing & 0.65s Vaulting → Connect ZombieHealth Damage Intake to CoopEconomyEscrow SP/Salvage Awards → Verify 24 Active Zombies Path Cleanly on Runtime NavMesh
- **Primary Artifacts:** Domain: `BalanceCatalog.cs, WaveDirectorDomain.cs, NetcodeProtocol.cs` | Runtime & Bridge: `CoopZombieAgent.cs, CoopWaveSpawnDirector.cs, ICoopZombieDriver.cs, ZombieRuntimeAdapter.cs, CoopS013ZombieAuthoringMenu.cs` | QA: `S013_Hybrid_Zombie_AI_Bridge_VerificationTests.cs (7), CoopZombieBridgePlayModeTests.cs (6)`
### `S014` (`D027–D028`) — [OpenFracture Limb Dismemberment, Head-Pop & Deliberate Crawler Conversion](sprints/S014_OpenFracture_Dismemberment_and_Crawlers.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_VERIFICATION`** *(Bucket A Static Audits + `CzDomainVerify` `89/89` PASS · Bucket B `OWNER_PENDING` [Unity Lockfile])* · Traceability: `REQ-CMB-002, REQ-UI-001, REQ-PERF-003`
- **Day `D027` Focus:** Configure Per-Limb Hitbox Colliders (Head, Torso, LArm, RArm, LLeg, RLeg) → Wire 45% Leg Durability Threshold -> 0.85 m/s Crawler State Transition → Implement Lethal Head-Pop OpenFracture Mesh Detach + +40 SP Crit Bonus
- **Day `D028` Focus:** Enforce Strict 24-Limb FIFO Pool with Auto-Despawn & 0 B GC → Verify Reduced Gore Hides Flesh/Blood While Keeping Crawler 100% Intact → Run Automated Crawler & Head-Pop PlayMode Verification
- **Primary Artifacts:** Domain: `CoopDismembermentDomain.cs, NetcodeProtocol.cs (DismemberFlags), BalanceCatalog.cs, CoopEconomyEscrow.cs` | Runtime & Bridge: `ICoopDismembermentBridge.cs, CoopSeveredLimbPool.cs, CoopDismembermentBridge.cs, CoopZombieAgent.cs, ZombieRuntimeAdapter.cs, CoopBallisticsResolver.cs, ZombieDismemberment.cs, CoopS014DismembermentAuthoringMenu.cs` | QA: `S014_OpenFracture_Dismemberment_and_Crawlers_VerificationTests.cs (11), CoopDismembermentCrawlerPlayModeTests.cs (7)`
### `S015` (`D029–D030`) — [Six Infected Archetypes (Shambler, Runner, Howler, ArmoredRiot, Stalker, SignalHusk)](sprints/S015_Six_Infected_Archetypes_Full_Suite.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_PLAYTEST_PENDING`** *(Bucket A Audits + `CzDomainVerify` `103/103` + Unity Prefabs/Arena `0` err + EditMode `103/103` + S015 PlayMode `6/6` + S014 PlayMode `7/7` PASS · Full PlayMode `65/70` [5 pre-existing S010/S011/S013 harness])* · Traceability: `BL-CZ-AI, REQ-ART-003, REQ-AI-001`
- **Day `D029` Focus:** Implement Shambler & Vaulting Runner Behaviors + Bleed Proc Tables → Implement Howler 1.2s Telegraphed Scream (+25% Speed in 15m) & Head-Pop Cancel → Implement ArmoredRiot 60% Torso Mitigation & ArmorShred Vulnerability
- **Day `D030` Focus:** Implement Blackout Stalker Flanking, Cyan Eye Glint & ZombieAuditoryMemory → Implement SignalHusk Boss (8.5x HP, 1.1s Charge, Wall-Slam Stun, 3.0x Nodules) → Verify All 6 Archetypes Spawn, Fight & Die Cleanly in PlayMode
- **Primary Artifacts:** Domain: `CoopArchetypeDomain.cs, BalanceCatalog.cs, WaveDirectorDomain.cs` | Runtime & Bridge: `CoopArchetypeBehaviors.cs, CoopSignalHuskBossController.cs, CoopZombieHitbox.cs, CoopZombieAgent.cs, CoopAuditoryMemoryBridge.cs, CoopS015ArchetypesAuthoringMenu.cs` | QA: `S015_Six_Infected_Archetypes_Full_Suite_VerificationTests.cs (14), CoopSixArchetypesPlayModeTests.cs (6)`
### `S016` (`D031–D032`) — [Fair Horde Arbitration (0.25s Attack Token, Stranded Re-Queue, 8m Guard, Noise Decoy)](sprints/S016_Fair_Horde_Rules_and_Noise_Decoy.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`OWNER_PLAYTEST_PENDING`** *(Bucket A Audits + `CzDomainVerify` `128/128` + Unity Audio/Assets/Arena `0` err + EditMode `128/128` + S016 PlayMode `8/8` + S015 `6/6` + S014 `7/7` PASS · Full PlayMode `75/80` [5 pre-existing S010/S011/S013 harness])* · Traceability: `REQ-AI-002, REQ-AI-003, REQ-AI-004`
- **Day `D031` Focus:** Implement 0.25s Per-Player ZombieAttackTokenArbitrator (Anti-Stacking) → Implement 2s Monitor for >45m / >12s Stranded Zombies -> Requeue with HP → Implement 8m Distance + 18m Forward Frustum CoopSpawnNodeSelector
- **Day `D032` Focus:** Implement Last-Three Sprint Acceleration (Explicitly Exempting Crawlers) → Wire Noise Decoy Throwable into GameplayNoiseSystem (18m, 6s, !Boss) → Run 20-Zombie Surround & 100-Wave Frustum Guard PlayMode Tests
- **Primary Artifacts:** Domain: `CoopFairHordeDomain.cs, WaveDirectorDomain.cs, BalanceCatalog.cs, CoopEconomyEscrow.cs, CoopDismembermentDomain.cs` | Runtime & Bridge: `ZombieAttackTokenArbitrator.cs, CoopSpawnNodeSelector.cs, CoopNoiseDecoyThrowable.cs, ICoopGameplayNoiseBridge.cs, CoopGameplayNoiseBridge.cs, CoopWaveSpawnDirector.cs, CoopZombieAgent.cs, CoopZombieMatchController.cs, CoopOverclockBench.cs, CoopPlayerController.cs, CoopZombiesHud.cs, CoopPriorityAudioDirector.cs, CoopVfxPoolManager.cs, CoopS016FairHordeAuthoringMenu.cs` | QA: `S016_Fair_Horde_Rules_and_Noise_Decoy_VerificationTests.cs (25), CoopZombieFairHordePlayModeTests.cs (8)`
### `S017` (`D033–D034`) — [Arena Stations: Barricades, Power Grid, 6 Field Perks, Overclock T1-T3, Ammo Mods & Armor/Bleed](sprints/S017_Arena_Stations_Perks_Overclock_and_Bleed.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`PLANNED`** · Traceability: `REQ-INT-001, REQ-ECO-001, REQ-PRK-001, REQ-SUR-001`
- **Day `D033` Focus:** Finalize Interaction Conflict Priority Stack (Revive > PowerUp > Barricade > Station) → Implement Facility Power Grid Unlocking Perks, Overclock & Cyan Floodlights → Wire All 6 Field Perks (VanguardRig, QuickHands, FieldMedic, Overdrive, HollowPoint, DeadEye)
- **Day `D034` Focus:** Implement Overclock Bench UI (T1-T3, 4 Ammo Mods, Armor 50 Salv, Gear, Solo Self-Revive) → Implement 4 Signal Ammo Mod Procs (Incendiary, CryoSlow, ArcChain, ArmorShred) → Implement 50% Armor Mitigation & [H] 1.5s Bandage Bleeding Cure
- **Primary Artifacts:** Domain: `CoopEconomyEscrow.cs, BalanceCatalog.cs` | Runtime: `CoopInteractables.cs, CoopOverclockUiOverlay.cs, CoopPlayerHealthController.cs, CoopAmmoModProcessor.cs` | QA: `CoopStationsAndPerksPlayModeTests.cs`
### `S018` (`D035–D036`) — [Mystery Supply Box Relocation, 5 Power-Up Pity Pool & Gate G1 1P Solo Sign-Off](sprints/S018_Supply_Box_PowerUps_and_G1_Signoff.md)
- **Phase / Gate / Status:** `P01` · Gate `G1` · **`PLANNED`** · Traceability: `REQ-ECO-002, REQ-VIS-003, REQ-QA-001`
- **Day `D035` Focus:** Implement Shuffle-Bag CoopPowerUpDropPool & 10,000-Roll Distribution Test → Build All 5 Power-Up Orbs (MaxAmmo, DoubleSignal, InstaDismember, Carpenter, PowerSurge) → Implement Mystery Supply Box 3.5s Cycle, 8s Claim & 5-8 Roll Relocation
- **Day `D036` Focus:** Verify Zero Out-of-Bounds Power-Up Spawns Outside Windows → Execute Complete 1P Solo Wave 1-15 Playtest on CZ_Arena_AshCreek → Compile Evidence & Sign Gate G1 (Unlocks Phase P02 Netcode)
- **Primary Artifacts:** Domain: `CoopPowerUpDropPool.cs, CoopWeaponLoadoutDomain.cs` | Runtime: `CoopSupplyBoxInteractable.cs, CoopPowerUpPickup.cs, CoopPowerUpManager.cs` | QA: `CoopPowerUpPityPoolTests.cs, G1_Gate_Verification_Checklist`
### `S019` (`D037–D038`) — [Unity NGO 2.x Package Install, LS_HAS_NGO Activation & NetworkManager Bootstrap](sprints/S019_NGO_Package_Install_and_Bootstrap.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `D-002, REQ-NET-001, ADR-001`
- **Day `D037` Focus:** Install com.unity.netcode.gameobjects 2.x & MPPM via Unity Package Manager → Verify versionDefines Auto-Activates LS_HAS_NGO Without Breaking Domain → Author CoopNetworkBootstrap with NetworkManager & ConnectionApproval
- **Day `D038` Focus:** Configure NetworkPrefabsList (Player, Zombies, Projectiles, PowerUps) → Run cz-s001 & cz-s002 Static Audits Confirming Zero Domain Contamination → Verify 2-Instance MPPM Local Host/Client Handshake
- **Primary Artifacts:** Domain: `ICoopNetworkTransport.cs (unchanged Pure C#)` | Runtime: `ConditionalTransportAdapters.cs, CoopNetworkBootstrap.cs, LastSignal.CoopZombies.Runtime.asmdef` | QA: `CoopNetcodeBootstrapEditModeTests.cs`
### `S020` (`D039–D040`) — [NgoTransportAdapter & LocalLoopbackTransportAdapter Dual-Mode Parity](sprints/S020_NgoTransportAdapter_and_Solo_Parity.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `ADR-001, D-002, REQ-VIS-001`
- **Day `D039` Focus:** Implement NgoTransportAdapter Wrapping NGO 2.x CustomMessagingManager → Verify Zero-Socket LocalLoopbackTransportAdapter Path for 1P Solo → Wire ConnectionApprovalCallback with Build Version & Slot Cap (Max 4)
- **Day `D040` Focus:** Implement Clean Disconnect / Timeout Event Forwarding to MatchController → Write Mocked ICoopNetworkTransport Unit Tests for Fast CI Coverage → Validate Host + 3 MPPM Clients Connect & Receive Heartbeat
- **Primary Artifacts:** Domain: `ICoopNetworkTransport.cs` | Runtime: `ConditionalTransportAdapters.cs, NgoTransportAdapter.cs` | QA: `CoopTransportParityTests.cs`
### `S021` (`D041–D042`) — [CoopSnapshotCodec (531B Binary Framing) & 30 Hz Simulation Tick Loop](sprints/S021_CoopSnapshotCodec_30Hz_Integration.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `REQ-NET-001, REQ-PERF-003`
- **Day `D041` Focus:** Implement Fixed 30 Hz Accumulator Tick in CoopZombieMatchController → Wire Pre-Allocated 531B Byte Buffer into CoopSnapshotCodec.Encode → Transmit via CustomMessagingManager (NetworkDelivery.UnreliableSequenced)
- **Day `D042` Focus:** Implement Client-Side Out-of-Order Tick Rejection (tick <= lastTick) → Verify QuantizedPosition16 (~4.9mm) Accuracy Across 160m Arena → Measure Live 4P+40-Zombie Bandwidth in MPPM (Target ~15.56 KB/s <= 80 KB/s)
- **Primary Artifacts:** Domain: `NetcodeProtocol.cs (CoopSnapshotCodec)` | Runtime: `CoopSnapshotBroadcaster.cs, CoopSnapshotReceiver.cs` | QA: `NetcodeSpikeCodecTests.cs, CoopBandwidthProfilerTests.cs`
### `S022` (`D043–D044`) — [Client-Side Prediction (CSP), Input Buffering & Smooth Reconciliation](sprints/S022_Client_Side_Prediction_and_Reconciliation.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `REQ-INP-001, REQ-NET-001`
- **Day `D043` Focus:** Implement 64-Slot Pre-Allocated Prediction & Input History Ring Buffer → Send Redundant Last-3 Movement Input Frames at 30 Hz (Loss Resilience) → Implement Host Authoritative Kinematic Simulation + Anti-Speedhack Clamp
- **Day `D044` Focus:** Implement Error Thresholding (<0.08m Ignore, 0.08-2.5m Replay+Lerp, >2.5m Snap) → Decouple Visual Camera Root Smoothing (0.08s) from Physics Root → Verify Crisp Local Kiting Under MPPM 150ms RTT + 2% Packet Loss
- **Primary Artifacts:** Domain: `CoopMovementInputFrame, CoopPredictedState` | Runtime: `CoopPlayerPredictionController.cs, CoopPlayerController.cs` | QA: `CoopPlayerPredictionTests.cs`
### `S023` (`D045–D046`) — [Host LagCompensationBuffer (<=200ms Rewind) & Hitbox Ring Buffer](sprints/S023_Host_LagCompensation_and_Hitbox_History.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `REQ-NET-001, REQ-CMB-001`
- **Day `D045` Focus:** Record 40-Zombie Standing/Crawler Hitbox Frames Every 30 Hz Host Tick → Compute Per-Client Rewind Offset Clamped Strictly to <= 200 ms → Interpolate Zombie Head/Torso/Leg Hitboxes Between Adjacent History Ticks
- **Day `D046` Focus:** Resolve Authoritative HitZone, Damage, Ammo Mod & DismemberMask on Host → Return Reliable HitConfirmPacket (ShotId, HitTier, SpDelta) to Shooter → Verify 150ms RTT Moving-Runner Headshots & 350ms Clamp Cap in MPPM
- **Primary Artifacts:** Domain: `LagCompensationBuffer.cs` | Runtime: `CoopHostLagCompValidator.cs, CoopWeaponNetworkBridge.cs` | QA: `LagCompensationBufferTests.cs, CoopLagCompMppmTests.cs`
### `S024` (`D047–D048`) — [Remote Player 3P Rig Interpolation, Aim Pitch/Yaw & Flashlight Sync](sprints/S024_Remote_Player_3P_Interpolation.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `ADR-004, REQ-ENV-001`
- **Day `D047` Focus:** Implement 100ms Snapshot Interpolation Buffer for Remote Players (1-3) → Bind Quantized Yaw & Pitch to 3P Upper-Body Aim Blend Tree → Sync Player Flags Byte (Downed, Bleeding, Flashlight, ADS, Reloading)
- **Day `D048` Focus:** Replicate Active WeaponId & Overclock Tier Visuals on 3P Hands → Attach Teammate Flashlight Spot + Lightweight Volumetric Cone Mesh → Verify Smooth 3P Movement & Firing VFX Across 4 MPPM Clients
- **Primary Artifacts:** Domain: `NetcodeProtocol.cs (PlayerSnapshotEntry)` | Runtime: `CoopRemotePlayerPresenter.cs, CoopPlayerController.cs` | QA: `CoopRemotePlayerSyncMppmTests.cs`
### `S025` (`D049–D050`) — [Remote Zombie Interpolation (<=40 Active), AnimState & DismemberMask Sync](sprints/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `REQ-AI-001, REQ-CMB-002, REQ-NET-001`
- **Day `D049` Focus:** Strip/Disable NavMeshAgent & Host AI Scripts on Non-Server Clients → Implement Pre-Warmed 40-Zombie Client Puppet Pool (0 B Spawn/Despawn) → Interpolate Quantized Position & Yaw Smoothly Across 100ms Buffer
- **Day `D050` Focus:** Drive 9-State ZombieAnimState & 6-Archetype Visual Variants → Detect DismemberMask Bit Transitions -> Trigger Head-Pop / Crawler Mesh → Verify 40 Active Zombies + Simultaneous Crawlers Sync Cleanly in MPPM
- **Primary Artifacts:** Domain: `NetcodeProtocol.cs (ZombieSnapshotEntry)` | Runtime: `CoopRemoteZombiePuppet.cs, CoopZombiePoolManager.cs` | QA: `CoopRemoteZombieSyncMppmTests.cs`
### `S026` (`D051–D052`) — [Host-Authoritative CoopEconomyEscrow RPCs & CommandId Idempotency Lock](sprints/S026_Host_Authoritative_Escrow_RPCs.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `ADR-011, REQ-ECO-001, REQ-DAT-002`
- **Day `D051` Focus:** Implement Monotonic Client CommandId Generator per PlayerSlot → Route All SP/Salvage Mutations Exclusively Through Host CoopEconomyEscrow → Replicate Authoritative SP & Salvage Ledgers via NetworkVariable / Delta RPC
- **Day `D052` Focus:** Reject Duplicate CommandIds with TransactionStatus.DuplicateCommand → Run Automated 4-Client Simultaneous Door/Box Race Test in MPPM → Verify Zero Negative Balances & Zero Double-Charges
- **Primary Artifacts:** Domain: `CoopEconomyEscrow.cs, CoopIdentifiers.cs` | Runtime: `CoopEconomyNetworkAdapter.cs, CoopZombieMatchController.cs` | QA: `CoopEconomyEscrowTests.cs, CoopDoubleSpendMppmTests.cs`
### `S027` (`D053–D054`) — [Networked Doors, Wall Buys, Supply Box, Barricades, Power, Perks & Overclock](sprints/S027_Networked_Arena_Interactables.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `REQ-INT-001, REQ-PRK-001, D-003`
- **Day `D053` Focus:** Replicate ZoneDoors (UnlockedZonesMask) & Dynamic NavMeshObstacle Carving → Replicate Window Barricade Plank Counts (0..6) & Synchronized Repair Audio → Replicate Supply Box State Machine (Idle/Rolling/Claimable/Relocating)
- **Day `D054` Focus:** Replicate Facility Power Grid, 6 Field Perks & Overclock Bench Upgrades → Replicate Arena Trap Active/Cooldown Timers & Friendly-Fire-Safe Damage → Verify Late-Joiner on Wave 2 Sees Exact Open Doors, Power & Planks
- **Primary Artifacts:** Domain: `CoopWeaponLoadoutDomain.cs, CoopEconomyEscrow.cs` | Runtime: `CoopInteractables.cs, CoopStationNetworkState.cs` | QA: `CoopNetworkedStationsMppmTests.cs`
### `S028` (`D055–D056`) — [Networked 45s Downed State, 15s+10s Perk Decay, 4s/2s Revive & Spectator](sprints/S028_Networked_Downed_Revive_and_Spectator.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `REQ-SUR-001, REQ-VIS-004, REQ-INT-001`
- **Day `D055` Focus:** Sync PlayerVitalState (Alive/Downed/DeadSpectator) & DownedRemainingSeconds → Enforce Bleedout Timer Pause While Teammate Actively Holds Revive (E) → Sync 15s Grace + 10s Perk Decay Removal to HUD & PlayerMatchLedger
- **Day `D056` Focus:** Implement Multi-Reviver Arbitration & Single +150 SP Reviver Payout → Implement Spectator Orbit/Teammate-Follow Camera & Intermission Respawn → Verify SquadWipe Trigger Immediately When All Living Players Are Downed
- **Primary Artifacts:** Domain: `PlayerMatchLedger.cs (AdvanceDownedDecay)` | Runtime: `CoopReviveNetworkController.cs, CoopSpectatorCamera.cs` | QA: `CoopReviveMppmTests.cs`
### `S029` (`D057–D058`) — [Disconnect Scaling, Wave 1-3 Late-Join & Host-Drop Atomic XP Flush](sprints/S029_Disconnect_Resilience_and_LateJoin.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `REQ-NET-002, REQ-NET-003, REQ-SAV-001, D-003`
- **Day `D057` Focus:** Hook NetworkManager.OnClientDisconnectCallback -> WaveDirectorDomain Scaling → Release Supply Box Lock & Cancel Active Revive When Involved Client Drops → Implement Wave 1-3 Late-Join Approval & Full NetworkVariable State Sync
- **Day `D058` Focus:** Implement Periodic 15s Client Shadow XP/Mastery Checkpoint Sync → Implement Host-Drop Modal & MetaProfileStore.FlushHostDropProgress → Test 4P->2P->1P Drops & Deliberate Host Kill in MPPM
- **Primary Artifacts:** Domain: `WaveDirectorDomain.cs, MetaProfileStore.cs` | Runtime: `CoopSessionResilienceController.cs, CoopNetworkBootstrap.cs` | QA: `CoopDisconnectMppmTests.cs`
### `S030` (`D059–D060`) — [Unity 6 MPPM 4P Stress Test (100-150ms + 2% Loss), Bandwidth Audit & Gate G2](sprints/S030_MPPM_4P_Stress_Test_and_G2_Signoff.md)
- **Phase / Gate / Status:** `P02` · Gate `G2` · **`PLANNED`** · Traceability: `REQ-NET-001, REQ-NET-002, REQ-NET-003, REQ-QA-001`
- **Day `D059` Focus:** Run 4-Player MPPM Wave 1-20 Match Under 120ms RTT & 2% Packet Loss → Capture Unity Network Profiler Bandwidth Proof (<= 80 KB/s / Client) → Verify Lag-Comp Headshots, Crawler Dismemberment & 45s Revive Under Lag
- **Day `D060` Focus:** Execute Negative Checksum Mismatch & Host-Drop XP Preservation Tests → Run Full Static Audits + .NET 9 + EditMode Regression Suite → Sign Gate G2 Receipt & Unlock Phase P03 (Full Loop & Steam P2P)
- **Primary Artifacts:** Domain: `All 9 Domain Scripts (Zero Regressions)` | Runtime: `All NGO Runtime Scripts` | QA: `CoopMppmNetcodeIntegrationSuite, G2_Gate_Verification_Checklist`
### `S031` (`D061–D062`) — [Guided 3-Step Relay Quest State Machine (Power -> 3x 20s Node Defenses)](sprints/S031_Guided_Relay_Quest_State_Machine.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-VIS-002, ADR-006`
- **Day `D061` Focus:** Implement Pure C# CoopRelayQuestDomain & Unit Tests (.NET 9) → Build CoopRelayNodeInteractable with 8m Ring Progress & Solo Pause Grace → Scale Defense Speed (+15% per Extra Teammate) & Award +500 SP / +25 Salvage
- **Day `D062` Focus:** Add Diegetic Cyan Sky-Beam VFX & HUD 1-Line Objective Tracker → Verify Shared Squad Progress Survives Carrier Bleedout → Test Full Step 1-2 Completion in Both 1P Solo & 4P MPPM
- **Primary Artifacts:** Domain: `CoopRelayQuestDomain.cs` | Runtime: `CoopRelayQuestController.cs, CoopRelayNodeInteractable.cs` | QA: `CoopRelayQuestDomainTests.cs, CoopRelayAndExfilSoloPlayModeTests.cs`
### `S032` (`D063–D064`) — [Wave 15+ 90s Exfil Siege, Squad Vote, Endless Mode & Victory/Wipe Flow](sprints/S032_Wave15_Exfil_Siege_and_Endless.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-VIS-002, REQ-SAV-001, ADR-006`
- **Day `D063` Focus:** Wire CoopExfilRadioInteractable Unlock Gate (Wave >= 15 && All 3 Nodes) → Implement Non-Blocking 15s Squad Exfil Vote (Majority Wins, Tie=Endless) → Implement 90s Exfil Siege Accelerated Spawns, Green Flare Pad & SignalHusk
- **Day `D064` Focus:** Handle Exfil Victory (1.5x XP) vs. Exfil Timeout (Safe Endless Fallback) → Build Post-Match Summary Screen (Stats, XP Gain, Mastery, Retry/Lobby) → Verify Full Wave 15 Exfil & Endless Transitions in 1P & 4P MPPM
- **Primary Artifacts:** Domain: `CoopRelayQuestDomain.cs, WaveDirectorDomain.cs` | Runtime: `CoopExfilSiegeController.cs, CoopMatchSummaryUi.cs` | QA: `CoopRelayAndExfilSoloPlayModeTests.cs`
### `S033` (`D065–D066`) — [Dynamic Cold Night Atmosphere, Power-On Floodlights & Blackout Storm Controller](sprints/S033_Dynamic_Night_and_Blackout_Lighting.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-ENV-001, REQ-ART-002, ADR-002`
- **Day `D065` Focus:** Author 4 URP Volume & Fog Profiles (PowerOff, PowerOn, Blackout, Exfil) → Configure Volume Update Mode = Via Scripting (Zero Per-Frame Overhead) → Wire Power Generator Activation -> Courtyard Cyan Floodlight Sweep
- **Day `D066` Focus:** Implement Wave 5n Blackout Flicker, Storm Fog & Stalker Eye Contrast → Configure 4-Player Flashlight Spotlights & Cross-Quality Invariant → Verify Smooth Transitions & Zero GC Spikes in PlayMode
- **Primary Artifacts:** Domain: `WaveDirectorDomain.MatchPhase` | Runtime: `CoopLightingController.cs, RenderPipelineAdapter.cs` | QA: `UrpLightingParityAuditTests.cs`
### `S034` (`D067–D068`) — [Production UGUI/TMP Co-op HUD, Squad Cards, Timers & Tab Scoreboard](sprints/S034_Production_UGUI_HUD_and_Scoreboard.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-UI-001, REQ-VIS-001, REQ-PERF-003`
- **Day `D067` Focus:** Design Minimalist 1920x1080 Safe-Area Canvas Supporting 16:9, 16:10 & 21:9 → Implement Zero-Alloc CoopHudStringCache (Dirty-Flag TMP Updates) → Build Squad Vitals Panel (Own HP/AP/Bleed + 3 Teammates & Downed Rings)
- **Day `D068` Focus:** Build Bottom-Center Perk Badges & Radial Power-Up Countdown Sweeps → Build Bottom-Right SP/Salvage, Weapon/Overclock/AmmoMod & 5-Stage Reload Bar → Implement Tab 4-Player Scoreboard (Kills, Headshots, Revives, SP, Ping ms)
- **Primary Artifacts:** Domain: `PlayerMatchLedger, CoopWeaponLoadout` | Runtime: `CoopZombiesHud.cs, CoopScoreboardOverlay.cs, CoopHudStringCache.cs` | QA: `CoopHudZeroAllocPlayModeTests.cs`
### `S035` (`D069–D070`) — [6-Way Tactical Ping Wheel (Middle Click), World Markers & Audio Callouts](sprints/S035_Six_Way_Tactical_Ping_Wheel.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `D-008, REQ-UI-001, REQ-ART-003`
- **Day `D069` Focus:** Wire Middle-Click / LB Tap-vs-Hold (0.18s) Radial Wheel Input → Implement Context-Smart Raycast Ping (Doors, Perks, Bosses, Terrain) → Build Pooled Screen-Edge Clamped World Markers (8.0s Lifetime)
- **Day `D070` Focus:** Implement Host-Side Rate Limit (Max 3 Pings / 4s) & Reliable Broadcast → Bind Tier-2 Radio Callout Audio & Directional Subtitles per Ping Type → Verify 4-Player Ping Visibility & Anti-Spam in MPPM
- **Primary Artifacts:** Domain: `TacticalPingPacket (10B)` | Runtime: `CoopPingWheelController.cs, CoopWorldPingMarkerPool.cs` | QA: `CoopPingWheelMppmTests.cs`
### `S036` (`D071–D072`) — [Steamworks SDK, Steam Networking Sockets P2P Relay & Lobby Invites](sprints/S036_Steamworks_P2P_Transport_and_Lobby.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `ADR-001, D-002, REQ-NET-001`
- **Day `D071` Focus:** Integrate Steamworks SDK & NGO SteamNetworkingSockets Transport → Implement CreateLobby (Public/Friends/Private) & 6-Char Room Code Metadata → Wire Steam Overlay Friend Invites & Rich Presence Join Callbacks
- **Day `D072` Focus:** Embed BalanceCatalog.ComputeChecksum() & MapId in Steam Lobby Metadata → Implement Clean Offline Fallback for 1P Solo Without Steam Running → Validate Real Two-PC Steam P2P NAT Traversal Session
- **Primary Artifacts:** Domain: `ICoopNetworkTransport.cs` | Runtime: `SteamLobbyManager.cs, SteamP2PTransportBridge.cs, CoopNetworkBootstrap.cs` | QA: `SteamLobbyIntegrationManualChecklist`
### `S037` (`D073–D074`) — [Main Menu, Solo/Co-op Lobby Room, Checksum Handshake & Settings Menu](sprints/S037_Main_Menu_Lobby_UI_and_Settings.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-VIS-001, REQ-DAT-002, REQ-UI-001`
- **Day `D073` Focus:** Build CZ_Bootstrap.unity & CZ_MainMenu_Lobby.unity Scene Flow → Implement Solo Setup & 1-4P Co-op Lobby Room (Map Vote, Ready, Mutator) → Wire BalanceCatalog Checksum Handshake & Localized Rejection Modal
- **Day `D074` Focus:** Implement Esc Pause Menu (TimeScale=0 in 1P Solo, Live Overlay in Co-op) → Build Video (FOV, Quality, STP Upscaling), Audio (5 Buses) & Input Rebind Tabs → Verify Clean Return-to-Lobby & Re-Host Cycle Without Leaked NetworkObjects
- **Primary Artifacts:** Domain: `BalanceCatalog.ComputeChecksum()` | Runtime: `CoopMainMenuController.cs, CoopLobbyUiController.cs, CoopSettingsController.cs` | QA: `CoopMenuAndHandshakePlayModeTests.cs`
### `S038` (`D075–D076`) — [MetaProfileStore Runtime Integration, Armory Cosmetics & Accessibility Suite](sprints/S038_MetaProfileStore_Armory_and_Accessibility.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-SAV-001, REQ-DAT-001, REQ-UI-001, ADR-007`
- **Day `D075` Focus:** Bind MetaProfileStore Atomic .tmp/.bak Persistence to Application.persistentDataPath → Award Account XP, Weapon Mastery & Map Records on Wave Clear / Exfil / Wipe → Build Cosmetic-Only Armory UI (Optic Reticle, Camo, Title — Zero P2W Stats)
- **Day `D076` Focus:** Implement Directional Threat Subtitle Presenter ([HOWLER -> RIGHT]) → Wire Reduced Gore, Colorblind Palettes, Reduced Shake & UI Scale Toggles → Test Simulated File Corruption Recovery & Host-Drop XP Flush
- **Primary Artifacts:** Domain: `MetaProfileStore.cs` | Runtime: `CoopMetaProfileService.cs, CoopArmoryUiController.cs, CoopSubtitlePresenter.cs` | QA: `MetaProfileStoreTests.cs, CoopAccessibilityPlayModeTests.cs`
### `S039` (`D077–D078`) — [Map 1 (Ash Creek Relay Station) Full 6-Zone Graybox, NavMesh & POLYGON Anchors](sprints/S039_Map1_AshCreek_Full_Graybox_and_NavMesh.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-MAP-001, ADR-003, REQ-ART-001`
- **Day `D077` Focus:** Block Out All 6 Interconnected Zones of Ash Creek (140x140m, 1u=1m Grid) → Place 22 Barricaded Windows, 6 Zone Doors, 2 Shortcuts & Electric Trap → Place Power Generator, 6 Perk Pedestals, Overclock, 4 Box Anchors, 3 Relays
- **Day `D078` Focus:** Build Automated CoopMapTopologyAuditEditorTool (Corridor >=4.5m, 0 Dead Ends) → Bake Clean NavMesh & Verify All 40 Zombies Navigate Every Loop → Tag All Graybox Prefabs with CoopPolygonThemeCatalog Swap Anchors
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (Ash Creek Door & Spawn Config)` | Runtime: `ArenaTopologyDescriptor.cs, CoopMapTopologyAuditEditorTool.cs` | QA: `CoopMapTopologyAuditEditorTool (Automated Map 1 Audit)`
### `S040` (`D079–D080`) — [Map 2 (Pine Ridge Logging Mill) Full 6-Zone Graybox, Sawmill Trap & NavMesh](sprints/S040_Map2_PineRidgeMill_Full_Graybox.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-MAP-001, ADR-003`
- **Day `D079` Focus:** Author 6-Zone Pine Ridge Logging Mill Graybox (150x150m, 1u=1m Anchors) → Implement Signature Twin-Blade Sawmill Trap (1000 SP, 18s, Dismemberment) → Place 24 Windows, 6 Zone Doors, Boiler Generator, 6 Perks, 3 Relays, Exfil
- **Day `D080` Focus:** Run CoopMapTopologyAuditEditorTool (0 Dead Ends, >=4.5m Corridors) → Bake NavMesh & Verify Multi-Level Catwalk/Tunnel Zombie Pathing → Register CZ_Arena_PineRidgeMill in Lobby Map Selector & Build Settings
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (Pine Ridge Map Entry)` | Runtime: `CoopSawmillTrapInteractable.cs, ArenaTopologyDescriptor.cs` | QA: `CoopMapTopologyAuditEditorTool (Automated Map 2 Audit)`
### `S041` (`D081–D082`) — [Wonder Weapon 1 (Arc-Relay Disruptor) Chain-Arc Combat & BL-CZ W1-W25 Balance](sprints/S041_Wonder_Weapon1_and_Balance_Pass.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `REQ-VIS-003, REQ-GOV-002, BL-CZ-WPN`
- **Day `D081` Focus:** Implement Arc-Relay Disruptor 4-Target Chain-Arc & 1.2s Stun Logic → Build Pooled Cyan Electric Arc LineRenderer VFX & Zap Audio → Wire 12% Supply Box Weight + Quest Drop Path for Arc-Relay Disruptor
- **Day `D082` Focus:** Write Automated W1-W30 Weapon TTK & Economy Income Simulation Tests → Tune Door/Perk/Overclock Costs & Wave 5-20 Salvage Drop Rates → Sync BalanceCatalog.cs, 14_Balance_Catalog_BL_CZ.md & SHA-256 Checksum
- **Primary Artifacts:** Domain: `BalanceCatalog.cs, CoopWeaponLoadoutDomain.cs` | Runtime: `CoopArcDisruptorWeapon.cs, CoopChainArcVfx.cs` | QA: `CoopBalanceDpsCurveTests.cs`
### `S042` (`D083–D084`) — [Internal 4P Full-Match Playtest & Gate G3 Asset-Free Master Sign-Off (POLYGON Unlock)](sprints/S042_Internal_4P_Full_Match_and_G3_Signoff.md)
- **Phase / Gate / Status:** `P03` · Gate `G3` · **`PLANNED`** · Traceability: `ADR-012, REQ-QA-001, REQ-VIS-001, REQ-VIS-002`
- **Day `D083` Focus:** Run Complete 1P Solo Wave 1-15 Exfil on Ash Creek & Pine Ridge Mill → Run Complete 4P Steam P2P Wave 1-20 Match (Exfil + Endless) on Both Maps → Verify Zero S0/S1 Bugs Across Combat, AI, Netcode, Steam Lobby & Save
- **Day `D084` Focus:** Run Full Bucket A/B/C Automated Regression & Static Audits → Document Fun-Factor & Economy Pacing Findings in Implementation Records → Sign Gate G3 Receipt — Officially Unlock Synty POLYGON Purchase for S043
- **Primary Artifacts:** Domain: `All Domain Assemblies (Full Regression)` | Runtime: `Full Asset-Free Vertical Slice (Maps 1-2)` | QA: `G3_Asset_Free_Master_Gate_Receipt`
### `S043` (`D085–D086`) — [Synty POLYGON Package Import, .meta Audit & URP 17.5.0 Material Normalization](sprints/S043_POLYGON_Import_and_URP_Normalization.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `D-001, REQ-ART-001, REQ-ART-002, ADR-002`
- **Day `D085` Focus:** Import Synty POLYGON Packs Strictly Under Assets/ThirdParty/POLYGON/ → Verify Zero Vendor Script Conflicts & Zero Orphan .meta via cz-s001 → Copy & Convert Materials to URP 17.5.0 Lit/Simple Lit Under Assets/LastSignal/Art/
- **Day `D086` Focus:** Calibrate Atlas Albedo/Roughness to Cold Night Palette (#252B2F / #3F464B) → Audit 100% SRP Batcher Compatibility & 0 Pink Pixels in ArtBenchmark → Update 06_Asset_Hierarchy.md & urp_verification_audit.json
- **Primary Artifacts:** Domain: `None (Zero Domain Changes)` | Runtime: `Assets/ThirdParty/POLYGON/, Assets/LastSignal/Art/POLYGON_Materials/` | QA: `urp_verification_audit.json, cz-s001-verify.py`
### `S044` (`D087–D088`) — [CoopPolygonThemeCatalog Swap for 6 Zombie Archetypes & OpenFracture Meshes](sprints/S044_POLYGON_Zombie_Swap_and_OpenFracture.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-ART-001, REQ-CMB-002, REQ-UI-001`
- **Day `D087` Focus:** Build Normalized POLYGON Prefabs for Shambler, Runner & Howler (<=3.5K Tris) → Build Normalized POLYGON Prefabs for ArmoredRiot, Stalker & SignalHusk (<=4.5K) → Author Clean OpenFracture Detachable Head/Arm/Leg Sub-Meshes per Rig
- **Day `D088` Focus:** Configure Emissive Materials (Howler Amber Throat, Stalker Cyan Eyes, Boss Nodules) → Assign All 6 Prefabs in CoopPolygonThemeCatalog.asset (Zero Code Change) → Verify 15-30m Silhouette Readability & Crawler Parity in PlayMode
- **Primary Artifacts:** Domain: `None` | Runtime: `CoopPolygonThemeCatalog.asset, Assets/LastSignal/Prefabs/Zombies/PF_Zombie_*.prefab` | QA: `CoopDismembermentCrawlerPlayModeTests.cs`
### `S045` (`D089–D090`) — [CoopPolygonThemeCatalog Swap for All Arena Stations & Diegetic Signifiers](sprints/S045_POLYGON_Arena_Stations_Swap.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-ART-001, REQ-ART-002, REQ-INT-001`
- **Day `D089` Focus:** Author POLYGON Barricade Window Frames, Planks & Zone Door Barriers → Author POLYGON Diesel Power Generator & Animated Supply Drop Box → Author 6 Color-Coded Field Perk Machines with Power-On Emissive Strips
- **Day `D090` Focus:** Author Magenta Signal Overclock Bench, Relay Dishes & Exfil Radio → Drop All Station Prefabs into CoopPolygonThemeCatalog.asset → Verify Kiting Colliders, 1u=1m Pivots & Prompt Ranges Across All Stations
- **Primary Artifacts:** Domain: `None` | Runtime: `CoopPolygonThemeCatalog.asset, Assets/LastSignal/Prefabs/Stations/PF_Station_*.prefab` | QA: `CoopStationsAndPerksPlayModeTests.cs`
### `S046` (`D091–D092`) — [POLYGON Weapon ViewModels, Overclock T1-T3 Emissives & FP/3P ArmIK Rigging](sprints/S046_POLYGON_Weapons_Overclock_and_ArmIK.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `ADR-004, REQ-ART-001, REQ-CMB-001`
- **Day `D091` Focus:** Normalize POLYGON Weapon Prefabs for All 7 Core Firearms + CrowbarLowPoly → Align Muzzle, Ejection Port, Magazine & ADS Sight Sockets per Weapon → Wire MaterialPropertyBlock Overclock T1/T2/T3 Emissive Shaders (0 B GC)
- **Day `D092` Focus:** Rig FirstPersonWeaponGrip Hands & 5-Stage Reload Magazine Socket Motion → Rig 3P Remote Player CharacterWeaponRig & ArmIK Two-Hand Grip → Verify Crisp ADS, Reload & 3P Replication in 4P MPPM
- **Primary Artifacts:** Domain: `None` | Runtime: `CoopPolygonThemeCatalog.asset, FirstPersonWeaponGrip.cs, CharacterWeaponRig.cs` | QA: `CoopViewModelAdsPlayModeTests.cs`
### `S047` (`D093–D094`) — [Map 1 (Ash Creek Relay Station) Final POLYGON Art Pass & Collision Cleanup](sprints/S047_Map1_AshCreek_Final_POLYGON_Art.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-MAP-001, REQ-ART-001, REQ-ART-002`
- **Day `D093` Focus:** Swap All Structural Walls, Roofs & Ground Slabs to POLYGON Apocalypse/City → Dress All 6 Zones with Wet Night Props, Emergency Signs & Perimeter Fencing → Replace Complex Prop Colliders with Snag-Free Box/Capsule Kiting Shells
- **Day `D094` Focus:** Re-Bake NavMesh & Verify Zero Regressions via CoopMapTopologyAuditEditorTool → Wire Electric Fence Trap Sparks & Diegetic Zone Name Signage → Complete Full Visual Walkthrough Across Power-Off, Power-On & Blackout
- **Primary Artifacts:** Domain: `None` | Runtime: `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity` | QA: `CoopMapTopologyAuditEditorTool (Map 1 Final Audit)`
### `S048` (`D095–D096`) — [Map 2 (Pine Ridge Logging Mill) Final POLYGON Art Pass & Sawmill VFX](sprints/S048_Map2_PineRidgeMill_Final_POLYGON_Art.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-MAP-001, REQ-ART-001, REQ-ART-002`
- **Day `D095` Focus:** Swap All 6 Zones to POLYGON Industrial/Nature Timber Mill Modules → Dress River Gorge Perimeter, Log Stacks (14m Ring) & Boiler Machinery → Polish Twin-Blade Sawmill Trap Rotation, Spark Bursts & Gore FX
- **Day `D096` Focus:** Enforce Simplified Kiting Colliders & Re-Bake Clean Arena NavMesh → Run CoopMapTopologyAuditEditorTool (Corridor >=4.5m, 0 Dead Ends) → Verify 4-State Lighting Readability Across Indoor Tunnel & Outdoor Yard
- **Primary Artifacts:** Domain: `None` | Runtime: `Assets/LastSignal/Scenes/Arena/CZ_Arena_PineRidgeMill.unity` | QA: `CoopMapTopologyAuditEditorTool (Map 2 Final Audit)`
### `S049` (`D097–D098`) — [Map 3 (Blackwater Quarantine Clinic) Complete POLYGON Layout, Morgue & Helipad](sprints/S049_Map3_BlackwaterClinic_Full_Production.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-MAP-001, REQ-ART-001, ADR-003`
- **Day `D097` Focus:** Author 6-Zone Blackwater Quarantine Clinic (130x130m, 1u=1m POLYGON) → Implement Signature Chemical Decontamination Mist Trap (1000 SP, 20s) → Place 20 Windows, 6 Zone Doors, Morgue Generator, 6 Perks, 3 Relays, Helipad
- **Day `D098` Focus:** Bake NavMesh & Validate Zero Dead Ends via CoopMapTopologyAuditEditorTool → Register Map 3 in Lobby Selector, MetaProfileStore & Build Settings → Playtest Complete Wave 1-15 Exfil Loop on Blackwater Clinic
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (Blackwater Map Entry)` | Runtime: `Assets/LastSignal/Scenes/Arena/CZ_Arena_BlackwaterClinic.unity, CoopDeconMistTrap.cs` | QA: `CoopMapTopologyAuditEditorTool (Map 3 Audit)`
### `S050` (`D099–D100`) — [URP 17.5.0 Cold Night Lighting, 4-Flashlight Shadow Budget & Post-Processing](sprints/S050_URP_Night_Lighting_and_Shadow_Pass.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-ENV-001, REQ-ART-002, REQ-PERF-001`
- **Day `D099` Focus:** Bake Static Lightmaps & Dense Light Probe Grids Across All 3 Arenas → Configure Forward+ 4-Flashlight Shadow Cascade & Atlas Resolution Budgets → Tune ACES Tonemapping & Restrained Bloom (Threshold 1.15) for Emissives
- **Day `D100` Focus:** Verify Blackout Storm Fog & Exfil Green Beacon Contrast on All 3 Maps → Audit Low/Med/High/Ultra Quality Presets for REQ-ENV-001 Readability → Confirm 0 Shader Errors & 0.0 Pink Pixels in Automated URP Audit
- **Primary Artifacts:** Domain: `None` | Runtime: `PC_RPAsset.asset, CoopLightingController.cs, All 3 Arena Scenes` | QA: `UrpLightingParityAuditTests.cs`
### `S051` (`D101–D102`) — [Reduced Gore Visual Parity QA, Final Audio Mix & 15-30m Silhouette Audit](sprints/S051_Reduced_Gore_Audio_Mix_and_Silhouette_QA.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-UI-001, REQ-ART-003, REQ-CMB-002`
- **Day `D101` Focus:** Verify Reduced Gore Toggle Across All 6 POLYGON Rigs & Sawmill Trap → Stress-Test 24-Limb & 64-Decal FIFO Eviction During Wave 20 Explosions → Finalize 5-Tier ProductionAudio Mix & Indoor/Outdoor Reverb Zones
- **Day `D102` Focus:** Verify Howler/Runner/Boss Threat Cues Cut Through 4P Full-Auto + Rain → Audit 15-30m Archetype Silhouette Recognition in Fog & Flashlight Cones → Resolve All Visual Clipping, Z-Fighting & Audio Pop Defects
- **Primary Artifacts:** Domain: `None` | Runtime: `ProductionAudio.cs, ZombieDismemberment.cs, All 3 Arena Scenes` | QA: `CoopReducedGoreAndAudioQaChecklist`
### `S052` (`D103–D104`) — [URP 17.5.0 Forward+, GPU Resident Drawer, SRP Batcher & Occlusion Culling (<=150 DC)](sprints/S052_URP_ForwardPlus_GPU_Resident_and_Occlusion.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-PERF-001, REQ-PERF-003`
- **Day `D103` Focus:** Enable GPU Resident Drawer (Instanced Drawing) & Keep All BRG Variants → Disable Conflicting Legacy Static Batching on Instanced Arena Geometry → Bake Static Occlusion Culling & Enable GPU Occlusion Culling on All 3 Maps
- **Day `D104` Focus:** Consolidate Shared POLYGON Atlas Materials to Maximize SRP Batching → Verify Rendering Debugger Occlusion Overlay & Frame Debugger <= 150 DC → Confirm Zero Missing/Stripped Shaders in Standalone Build
- **Primary Artifacts:** Domain: `None` | Runtime: `PC_RPAsset.asset, GraphicsSettings, All 3 Arena Occlusion Data` | QA: `Unity Frame Debugger & Rendering Debugger Audit`
### `S053` (`D105–D106`) — [Zero-Alloc Hot-Path Audit (0 B/frame GC), Host AI CPU (<=2.5ms) & VRAM (<=1.5GB)](sprints/S053_Zero_Alloc_HotPath_AI_CPU_and_VRAM_Audit.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-PERF-003, REQ-PERF-001`
- **Day `D105` Focus:** Profile 4P + 40-Zombie Combat in Unity Deep Profiler (CPU & GC Alloc) → Eliminate Any Remaining LINQ, Boxing, String Concat or RaycastAll Calls → Tune 4-Bucket AI Time-Slicing & NavMesh Obstacle Carving (<= 2.5 ms Host)
- **Day `D106` Focus:** Apply BC7/DXT5 Texture Compression & Mipmap Streaming (<= 1.5 GB VRAM) → Verify Zero Memory Growth Across 30-Minute Repeated Wave Cycling → Document Before/After Profiling Metrics in 06_Implementation_Records
- **Primary Artifacts:** Domain: `None (Verify Domain 0 B/tick)` | Runtime: `All Runtime Hot Paths (Update/FixedUpdate/NetworkTick)` | QA: `Unity CPU & Memory Profiler Snapshots`
### `S054` (`D107–D108`) — [Windows DX11/DX12 Standalone 60 FPS Certification (p95<=16.67ms) & Gate G4](sprints/S054_Windows_Retail_60FPS_Cert_and_G4_Signoff.md)
- **Phase / Gate / Status:** `P04` · Gate `G4` · **`PLANNED`** · Traceability: `REQ-PERF-001, REQ-PERF-002, ADR-012, REQ-QA-001`
- **Day `D107` Focus:** Build Clean Windows x64 Standalone Player (Release + Profiler Capture) → Benchmark All 3 Arenas (4P + 40 Zombies + 4 Flashlights + Blackout) → Certify p95 Frame Time <= 16.67 ms (60+ FPS) & p99 <= 20.0 ms on Reference GPU
- **Day `D108` Focus:** Verify Low-Quality Preset Preserves 40-Zombie Cap & Audio Threat Cues → Run Full Static Audits + EditMode/PlayMode Regression Suite → Sign Gate G4 Content & Visual Lock Receipt (Unlocks Phase P05)
- **Primary Artifacts:** Domain: `All Domain Assemblies` | Runtime: `Windows x64 Standalone Build Pipeline` | QA: `G4_Visual_and_Perf_Gate_Receipt`
### `S055` (`D109–D110`) — [Arsenal Expansion Batch A (Vector-9PDW, Auto-12, AK-762)](sprints/S055_Arsenal_Expansion_Batch_A.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `BL-CZ-WPN, REQ-GOV-002, REQ-ART-001`
- **Day `D109` Focus:** Add Vector-9PDW, Auto-12 & AK-762 Specs to BalanceCatalog & BL-CZ Docs → Author Normalized POLYGON ViewModels, Sockets & Overclock Emissives → Configure Recoil Curves, 5-Stage Reload Timings & Layered Weapon Audio
- **Day `D110` Focus:** Integrate into Supply Box Pool, Map Wall Buys & Armory Mastery UI → Verify Automated TTK Curves & Zero-Alloc Firing in PlayMode → Update SHA-256 Checksum Test Fixtures & Static Audits
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (3 new WeaponSpecs + Checksum update)` | Runtime: `CoopPolygonThemeCatalog.asset, WeaponRuntimeAdapter.cs, WeaponAudioPresenter.cs` | QA: `CoopWeaponLoadoutTests.cs, CoopBalanceDpsCurveTests.cs`
### `S056` (`D111–D112`) — [Arsenal Expansion Batch B (Burst-BR3, Bolt-308, LMG-249) & Pool Tuning](sprints/S056_Arsenal_Expansion_Batch_B.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `BL-CZ-WPN, REQ-GOV-002, REQ-VIS-003`
- **Day `D111` Focus:** Add Burst-BR3, Bolt-308 & LMG-249 Specs to BalanceCatalog & BL-CZ Docs → Implement 3-Round Burst Fire Mode & Bolt-Action Chamber Cycle → Author Normalized POLYGON ViewModels, Belt Reload Audio & Overclock VFX
- **Day `D112` Focus:** Balance Supply Box Weights Across All 12 Standard + Wonder Weapons → Verify All 12 Firearms Across Overclock T1-T3 & All 4 Ammo Mods → Run Full .NET 9 & PlayMode Weapon Regression Suite
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (3 new WeaponSpecs + Burst/Belt flags)` | Runtime: `CoopPolygonThemeCatalog.asset, WeaponController.cs` | QA: `CoopWeaponLoadoutTests.cs, CoopBalanceDpsCurveTests.cs`
### `S057` (`D113–D114`) — [Wonder Weapon 2 (Acoustic Pulse Cannon) Shockwave, Armor Shred & Quest Drop](sprints/S057_Wonder_Weapon2_Acoustic_Pulse_Cannon.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `BL-CZ-WPN, REQ-CMB-002, REQ-PERF-003`
- **Day `D113` Focus:** Add wpn_acoustic_pulse Spec to BalanceCatalog & Supply Box Wonder Table → Implement Zero-Alloc Cone/Sphere Shockwave Hit & Armor-Shred Logic → Author POLYGON Acoustic Pulse Cannon ViewModel & Distortion Ring VFX
- **Day `D114` Focus:** Bind Deep Sub-Bass Pulse Audio on Tier-3 Bus Without Masking Tier-1 Threats → Wire Map-Specific Quest Reward & Supply Box Acquisition Paths → Verify 4P MPPM Shockwave Sync & Knockback Stability
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (wpn_acoustic_pulse)` | Runtime: `CoopAcousticPulseWeapon.cs, CoopPolygonThemeCatalog.asset` | QA: `CoopWonderWeaponsPlayModeTests.cs`
### `S058` (`D115–D116`) — [Secret Hardcore Easter Egg (Frequency Clues, Ammo Mod Puzzle & 6-Perk Unlock)](sprints/S058_Secret_Hardcore_Easter_Egg_Layer_B.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `REQ-VIS-002, REQ-SAV-001, ADR-006`
- **Day `D115` Focus:** Place 3 Hidden Shortwave Radios & Frequency-Coded Junction Boxes per Map → Implement Unguided Ammo Mod Resonance Sequence (Cryo -> Arc -> Incendiary) → Build Overloaded Signal Husk 3-Phase Shield Lockdown Encounter
- **Day `D116` Focus:** Unlock ExpandedMaxPerkSlots (4 -> 6) + Wonder Weapon Drop on Victory → Commit Permanent Arena Master Signal Badge & Camo to MetaProfileStore → Verify 100% Solo & 4P Co-op Completability Without HUD Spoilers
- **Primary Artifacts:** Domain: `CoopRelayQuestDomain.cs (SecretEasterEggState)` | Runtime: `CoopSecretEasterEggController.cs, CoopOverloadedBossEncounter.cs` | QA: `CoopSecretEasterEggSoloPlayModeTests.cs`
### `S059` (`D117–D118`) — [Full Turkish & English Localization (TR/EN), TMP Font Fallbacks & Subtitles](sprints/S059_Localization_TR_EN_and_Font_Audit.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `REQ-UI-001, REQ-DAT-002`
- **Day `D117` Focus:** Install com.unity.localization & Create EN / TR StringTables → Externalize 100% of Hardcoded UI, Prompt, Objective & Error Strings → Generate Crisp TMP SDF Font Atlases Covering All Turkish Characters
- **Day `D118` Focus:** Translate & Proofread Full TR/EN Copy (Menus, Perks, Weapons, Subtitles) → Build Automated Missing-Key & Truncation Audit Across Both Languages → Verify Language Hot-Swap & Locale-Independent Balance Checksum
- **Primary Artifacts:** Domain: `None (Verify ComputeChecksum locale invariance)` | Runtime: `Assets/LastSignal/Localization/ (TR & EN StringTables), TMP Font Assets` | QA: `CoopLocalizationAuditEditorTool.cs`
### `S060` (`D119–D120`) — [Steam Achievements, Steam Cloud MetaProfileStore Sync & Rich Presence](sprints/S060_Steam_Achievements_Cloud_and_Presence.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `REQ-SAV-001, D-007`
- **Day `D119` Focus:** Define 20+ Production Steam Achievement IDs & Unlock Triggers → Implement SteamAchievementsService Driven by Verified Match Events → Configure Steam Auto-Cloud Paths for profile.json & profile.json.bak
- **Day `D120` Focus:** Implement Deterministic Highest-XP / Union-Unlocks Cloud Merge Unit Tests → Wire Steam Rich Presence (e.g., 'Ash Creek — Wave 14 (3/4 Players)') → Verify Achievement Popups & Cross-Machine Cloud Sync on Steam
- **Primary Artifacts:** Domain: `MetaProfileStore.cs (Cloud conflict merge helper)` | Runtime: `SteamAchievementsService.cs, SteamRichPresenceService.cs` | QA: `SteamCloudMergeUnitTests.cs`
### `S061` (`D121–D122`) — [Playtest Telemetry, Crash Evidence Pipeline & Closed Beta Steam Depot](sprints/S061_Telemetry_CrashDump_and_Playtest_Build.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `REQ-GOV-001, REQ-QA-001`
- **Day `D121` Focus:** Wire Opt-In Anonymized Match Funnel Telemetry (Doors, Power, W15 Exfil) → Build In-Game 'Report Bug / Export Diagnostics' Zip Bundler → Configure Steamworks Playtest AppID / Beta Branch & Key Distribution
- **Day `D122` Focus:** Run Pre-Playtest Smoke Matrix on Clean Windows Machine → Publish Playtester Onboarding Brief & Feedback Survey Form → Verify Clean Install & Launch From Steam Client
- **Primary Artifacts:** Domain: `ICoopTelemetrySink.cs` | Runtime: `CoopPlaytestTelemetryExporter.cs, CoopBugBundleGenerator.cs` | QA: `Playtest Smoke Verification`
### `S062` (`D123–D124`) — [External 15-30 Player Closed Playtest Execution & Funnel Data Collection](sprints/S062_External_15_30P_Closed_Playtest.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `REQ-VIS-001, REQ-VIS-002, REQ-NET-001`
- **Day `D123` Focus:** Onboard 15-30 External Playtesters Across Varied GPUs & Regions → Monitor Live Steam P2P Lobby Creation, Room Codes & NAT Success Rate → Collect First-3-Minute Onboarding Recordings & Friction Notes
- **Day `D124` Focus:** Aggregate Wave Survival Funnel, Weapon Pick Rates & Economy Bottlenecks → Log Every Reported Defect Using 09_Bug_Evidence_Template (S0-S3) → Produce Prioritized Playtest Insights & Balance Action Plan
- **Primary Artifacts:** Domain: `Telemetry Analysis Datasets` | Runtime: `Live Playtest Build (Steam Beta Branch)` | QA: `Playtest Funnel & Crash Triage Report`
### `S063` (`D125–D126`) — [Playtest P0/P1 Bug Burn-Down, Weapon/Wave Balance Iteration & UX Polish](sprints/S063_Playtest_Bug_Triage_and_Balance_Iteration.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `REQ-GOV-002, REQ-QA-001, BL-CZ-*`
- **Day `D125` Focus:** Fix 100% of Playtest S0 (Crash/Desync/Softlock) & S1 (Major) Defects → Apply Empirical Balance Tuning to Weapons, Wave Economy & Boss Pacing → Polish Top 5 UX Friction Points Identified in First-3-Minute Videos
- **Day `D126` Focus:** Synchronize Updated Constants in BalanceCatalog.cs & BL-CZ Docs → Re-Run Full Static Audits, .NET 9 Tests & 4P MPPM Regression → Verify Fixes on Updated Steam Beta Branch with Playtesters
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (Playtest-tuned v1.0 lock)` | Runtime: `Targeted Fixes Across Runtime, AI, Netcode & UI` | QA: `Full Regression Suite (.NET 9 + EditMode + PlayMode + MPPM)`
### `S064` (`D127–D128`) — [2-Hour Windows 4P Continuous Soak, Public Steam Demo & Gate G5 Sign-Off](sprints/S064_Two_Hour_Windows_Soak_and_G5_Demo.md)
- **Phase / Gate / Status:** `P05` · Gate `G5` · **`PLANNED`** · Traceability: `REQ-PERF-001, REQ-PERF-003, REQ-QA-001, D-007`
- **Day `D127` Focus:** Execute 120-Minute Uninterrupted 4P Windows Standalone Soak Test → Verify Frame Time p95 <= 16.67 ms, <= 150 DC & < 1% RAM/VRAM Drift → Configure Public Steam Demo Content Gate (Ash Creek + Save Carryover)
- **Day `D128` Focus:** Verify Demo-to-Full-Game MetaProfileStore Upgrade Compatibility → Publish Public Steam Demo / Steam Next Fest Build → Sign Formal Gate G5 Receipt (Unlocks Phase P06 Launch Ops)
- **Primary Artifacts:** Domain: `All Domain Assemblies` | Runtime: `Windows Retail Build & Public Steam Demo Branch` | QA: `G5_Public_Demo_and_Soak_Gate_Receipt`
### `S065` (`D129–D130`) — [Steam Store Capsule Art, Screenshots, Localized TR/EN Copy & Age Ratings](sprints/S065_Steam_Store_Assets_and_Compliance.md)
- **Phase / Gate / Status:** `P06` · Gate `G6` · **`PLANNED`** · Traceability: `D-007, REQ-ART-002`
- **Day `D129` Focus:** Produce All Required Steam Capsule Graphics & Library Hero/Logo Assets → Capture 10 Authentic 4P Co-op, Power-On, Blackout & Exfil Screenshots → Write & Proofread Compelling TR/EN Store Copy, Feature Bullets & Tags
- **Day `D130` Focus:** Complete Steamworks Mature Content (Gore + Reduced Gore Note) & Ratings → Configure System Requirements (Min GTX 1060 / Rec RTX 3060, 16 GB RAM) → Submit Steam Store Page for Valve Pre-Release Review
- **Primary Artifacts:** Domain: `None` | Runtime: `Steamworks Partner Portal Assets` | QA: `Steam Store Review Checklist`
### `S066` (`D131–D132`) — [Gameplay Reveal & Launch Trailer Capture (60 FPS), Audio Mix & Editing](sprints/S066_Gameplay_Reveal_and_Launch_Trailer.md)
- **Phase / Gate / Status:** `P06` · Gate `G6` · **`PLANNED`** · Traceability: `D-007, REQ-ART-003`
- **Day `D131` Focus:** Record Clean 60 FPS 4P Gameplay Clips Across All 3 Final POLYGON Arenas → Capture Signature Moments (Power On Cyan Flip, Head-Pop, Crawler, Revive) → Edit 75-90s High-Momentum Launch Trailer + 15s Social/Short Cuts
- **Day `D132` Focus:** Mix Punchy Weapon/Howler SFX with Horror_Music_Pack Soundtrack → Render Localized TR/EN Title Cards & Wishlist/Available-Now End Slates → Upload & Verify Steam Store Trailer Transcoding Quality
- **Primary Artifacts:** Domain: `None` | Runtime: `Trailer Capture Scene Hooks (HUD-Toggle Camera)` | QA: `Trailer Quality & Bitrate Checklist`
### `S067` (`D133–D134`) — [Checksum Anti-Tamper Audit, Steamworks Depots/Branches & Legal Docs](sprints/S067_Security_AntiTamper_and_Depot_Config.md)
- **Phase / Gate / Status:** `P06` · Gate `G6` · **`PLANNED`** · Traceability: `REQ-DAT-002, REQ-SAV-001, D-007`
- **Day `D133` Focus:** Verify IL2CPP Release Stripping & Zero Debug/Cheat Keys in Retail Build → Verify Client Tampering Rejection via BalanceCatalog SHA-256 Handshake → Author Automated steamcmd Depot & Branch Build Scripts
- **Day `D134` Focus:** Compile Complete In-Game Credits & Third-Party License Attribution Screen → Configure Steamworks Launch Options, Crash Reporting & Cloud Quotas → Verify Clean Download, Install & Uninstall on Fresh Windows PC
- **Primary Artifacts:** Domain: `BalanceCatalog.ComputeChecksum()` | Runtime: `Steamworks Depot Scripts (app_build.vdf / depot_build.vdf)` | QA: `Clean-Machine Steam Install & Anti-Tamper Check`
### `S068` (`D135–D136`) — [Release Candidate 1 (RC1) Full Regression (1P + 4P Steam P2P + All 3 Maps)](sprints/S068_RC1_Full_Regression_Matrix.md)
- **Phase / Gate / Status:** `P06` · Gate `G6` · **`PLANNED`** · Traceability: `REQ-QA-001, REQ-PERF-001, REQ-NET-001`
- **Day `D135` Focus:** Execute Full 1P Solo & 4P Steam P2P Matrix Across All 3 Final Arenas → Verify All 12 Standard + 2 Wonder Weapons, 6 Perks & 4 Ammo Mods → Verify Secret Hardcore Easter Egg & 6-Perk Expansion on All 3 Maps
- **Day `D136` Focus:** Verify Reduced Gore, Colorblind Palettes, Subtitles & KBM/Gamepad Rebinds → Verify Steam Achievements, Cloud Sync & Host-Drop XP Preservation → Triage Every Remaining Defect into RC2 Burn-Down Queue
- **Primary Artifacts:** Domain: `Full Frozen v1.0 Domain` | Runtime: `RC1 Windows x64 Steam Build` | QA: `RC1_Full_Regression_Matrix_Report`
### `S069` (`D137–D138`) — [RC1 P0/P1 Burn-Down, RC2 Gold Master Freeze & Gate G6 Sign-Off](sprints/S069_RC2_Freeze_and_G6_Launch_Readiness.md)
- **Phase / Gate / Status:** `P06` · Gate `G6` · **`PLANNED`** · Traceability: `REQ-QA-001, REQ-GOV-001`
- **Day `D137` Focus:** Resolve 100% of RC1 S0/S1 Defects with Targeted Minimal-Risk Commits → Build & Upload RC2 Gold Master Depot to Steamworks Default Branch → Re-Run Full Bucket A/B/C/D Verification & 60-Min Smoke Soak on RC2
- **Day `D138` Focus:** Confirm Valve Store & Build Review Approval + Pricing ($14.99-$19.99) → Prepare Launch Day Patch Notes (TR/EN) & Community FAQ/Troubleshooting → Sign Formal Gate G6 Launch Readiness Receipt
- **Primary Artifacts:** Domain: `Frozen Gold Master Domain` | Runtime: `RC2 Gold Master Steam Build` | QA: `G6_Launch_Readiness_Gate_Receipt`
### `S070` (`D139–D140`) — [Steam Launch Day Deployment, Live Monitoring & Community Triage](sprints/S070_Steam_Launch_Day_Deployment.md)
- **Phase / Gate / Status:** `P06` · Gate `G6` · **`PLANNED`** · Traceability: `D-007, REQ-QA-001`
- **Day `D139` Focus:** Flip Steam Release Live & Verify Public Store/Download Availability → Verify Live 4P Steam P2P Lobby Creation, Invites & Achievements → Publish Launch Announcement, Known-Issues & Bug-Report Guide (TR/EN)
- **Day `D140` Focus:** Monitor Crash Telemetry, Steam Discussions & Discord in Real Time → Triage & Reproduce Any Day-1 Hardware/Driver/NAT Edge Cases → Cut Hotfix v1.0.1 Branch If Any S0/S1 Issue Emerges
- **Primary Artifacts:** Domain: `Live Telemetry & Crash Logs` | Runtime: `Steam Production Default Branch (v1.0.0)` | QA: `Day-1 Live Operations Log`
### `S071` (`D141–D142`) — [Post-Launch Stabilization Week 1 (Hotfix v1.0.1 — Crash, NAT & Balance)](sprints/S071_Post_Launch_Stabilization_Week1.md)
- **Phase / Gate / Status:** `P06` · Gate `G6` · **`PLANNED`** · Traceability: `REQ-GOV-002, REQ-QA-001`
- **Day `D141` Focus:** Analyze Week-1 Live Crash Dumps, Lobby Drop Rates & Wave Funnel Data → Implement & Test Targeted Fixes for Top Community S1/S2 Bugs → Apply Safe Community-Validated QoL & Balance Adjustments
- **Day `D142` Focus:** Verify 100% Backwards Compatibility with v1.0.0 MetaProfileStore Saves → Deploy Hotfix v1.0.1 to Steamworks & Publish Clear TR/EN Patch Notes → Verify Crash Rate Drops Below Target Threshold (<0.2% Sessions)
- **Primary Artifacts:** Domain: `BalanceCatalog.cs (v1.0.1 hotfix if needed)` | Runtime: `Targeted Live Fixes (v1.0.1)` | QA: `v1.0.1 Regression & Steam Smoke Verification`
### `S072` (`D143–D144`) — [Post-Launch Stabilization Week 2 (v1.0.2), Post-Mortem & v1.1 Handoff](sprints/S072_Post_Launch_Week2_and_v1_1_Handoff.md)
- **Phase / Gate / Status:** `P06` · Gate `G6` · **`PLANNED`** · Traceability: `REQ-GOV-001, D-004`
- **Day `D143` Focus:** Ship Stabilization Hotfix v1.0.2 Addressing Remaining Long-Tail Bugs → Archive Final v1.0 Windows Perf, Netcode & Player Retention Metrics → Write Honest Engineering Post-Mortem (What Worked, Risks, Lessons)
- **Day `D144` Focus:** Evaluate Deferred Items (D-004 Solo Mid-Match Save, New Maps/Perks) → Publish v1.1 Post-Launch Content Roadmap to Steam Community → Archive Final Docs v4.0 & Close v1.0 Production Program
- **Primary Artifacts:** Domain: `v1.0 Final Archived Docs & Records` | Runtime: `Steam Production Branch (v1.0.2)` | QA: `v1.0_Production_PostMortem_and_v1_1_Roadmap`
