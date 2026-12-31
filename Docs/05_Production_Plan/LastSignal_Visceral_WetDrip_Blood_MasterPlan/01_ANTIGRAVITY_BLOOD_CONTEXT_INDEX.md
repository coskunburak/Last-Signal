# Antigravity Token-Efficient Context Index — Visceral Wet & Dripping Blood Pipeline

> **Strict Rule:** Start a **fresh Antigravity chat** for every sprint. Attach ONLY the 6–8 files listed for that sprint below. NEVER attach `Assets/ThirdParty/`, unrelated weapon/animation scripts, or `CZ_Arena_AshCreek.unity` raw YAML.

---

## 1. Per-Sprint Minimal Context Attachment Table

| Sprint | Attach ONLY These Files to Antigravity Context | Files |
|---|---|---|
| **B1-S01** | `PC_Renderer.asset`, `LP_BloodDecal_Splatter.mat`, `CoopBloodAssetLibrary.cs`, `LS_BloodSurface.shader`, `CoopExpandingBloodDecalPool.cs`, `CoopS014DismembermentAuthoringMenu.cs` | 6 |
| **B1-S02** | `CoopExpandingBloodDecalPool.cs`, `VisceralBloodPersistenceDomain.cs`, `GoreAudioVfxDomain.cs`, `LS_BloodDecal_WetDrip.shader` *(B1-S01)*, `CoopGoreVfxAudioPlayModeTests.cs`, `CoopPersistentBloodSplatterPlayModeTests.cs` | 6 |
| **B2-S03** | `CoopExpandingBloodDecalPool.cs`, `BloodSplatterKinematicsDomain.cs`, `BloodDripAndCoagulationDomain.cs` *(B1-S02)*, `VisceralBloodPersistenceDomain.cs`, `CoopGoreVfxAudioPlayModeTests.cs`, `CoopPersistentBloodSplatterPlayModeTests.cs` | 6 |
| **B2-S04** | `CoopExpandingBloodDecalPool.cs`, `CoopArterialSprayPool.cs`, `CoopVfxPoolManager.cs`, `CoopOrganicDismembermentController.cs`, `CoopExplosiveGoreOrchestrator.cs`, `CoopVisceralGoreController.cs`, `CoopPersistentBloodSplatterPlayModeTests.cs` | 7 |
| **B3-S05** | `CoopExpandingBloodDecalPool.cs`, `CoopZombieAgent.cs` *(lines 1–120, 1460–2480 only)*, `CoopGoreSettings.cs`, `CoopPersistentBloodSplatterPlayModeTests.cs`, `CoopDismembermentCrawlerPlayModeTests.cs`, `S025_Remote_Zombie_40_Interpolation_and_Gore_Sync_VerificationTests.cs` | 6 |
| **B4-S06** | `CoopExpandingBloodDecalPool.cs`, `CoopGoreVfxPool.cs`, `CoopVfxPoolManager.cs`, `VisceralBloodPersistenceDomain.cs`, `ArenaLightingDomain.cs`, `CoopGoreVfxAudioPlayModeTests.cs`, `CoopPersistentBloodSplatterPlayModeTests.cs` | 7 |
| **B5-S07** | `CoopExpandingBloodDecalPool.cs`, `CoopArterialSprayPool.cs`, `CoopGoreVfxPool.cs`, `CoopVfxPoolManager.cs`, `CoopZombieBleedTrailEmitter.cs` *(B3-S05)*, `LS_BloodDecal_WetDrip.shader` *(B1-S01)*, `CoopGoreVfxAudioPlayModeTests.cs`, `CoopPersistentBloodSplatterPlayModeTests.cs` | 8 |

---

## 2. Key Codebase Symbols & Existing Contracts (Quick Lookup Without Extra Reads)

- **URP Decal Feature (`PC_Renderer.asset`):** `DecalRendererFeature` active (`m_Active: 1`), `technique: 2` (**DBuffer**), `dBufferSettings.surfaceData: 1` (**Albedo + Normal + Smoothness**), `maxDrawDistance: 1000`.
- **Primary Decal Pool (`CoopExpandingBloodDecalPool.cs`):**
  - Existing constants: `DecalPoolCapacity = 24`, `DripDecalPoolCapacity = 36`, `WallDecalMaxDistanceMeters = 4.5f`, `FloorDecalMaxDistanceMeters = 3.5f`.
  - New sub-pools added in B1-S02 & B3-S05: `WallDripDecalPoolCapacity = 24`, `BleedTrailDecalPoolCapacity = 36` (total `120` pre-warmed slots).
  - Existing public methods (NEVER break signatures): `ProjectWallExitSplatter`, `SpawnExpandingFloorPool`, `SpawnGroundBloodSplatterCluster`, `StepPools`, `GetDecalProjector`, `GetDripDecalProjector`, `GetSlotRadius`, `ClearAll`.
- **Blood Atlas Assets (`Resources/VFX/Blood/`):**
  - `T_LS_BloodSplatter_Atlas4x4.png` (16 airborne blood frames)
  - `T_LS_BloodFloorDecal_Atlas2x2.png` (4 floor splatter shapes)
  - `T_LS_BloodLens_Atlas2x2.png` (4 camera lens shapes)
  - New in B1-S01: `Assets/LastSignal/Resources/VFX/Blood/T_LS_BloodWallDrip_Atlas2x2.png` (512x512 RGBA linear: `R` = impact splat mask, `G` = top-to-bottom gravity streak reveal ramp, `B` = meniscus edge bevel height, `A` = streak silhouette alpha).
- **Zombie Health & Crawler State (`CoopZombieAgent.cs`):**
  - `CurrentHealth`, `MaxHealth`, `IsDead`, `IsAlive`, `IsCrawler`, `DismemberMask`, `BodyWorldCenter`, `HeadWorldCenter`, `ApplyRemoteSnapshot(...)` (syncs remote zombies on Co-op clients with `0` extra RPCs!).
- **Reduced Gore Global Toggle (`CoopGoreSettings`):**
  - `CoopGoreSettings.ReducedGoreEnabled` + event `CoopGoreSettings.ReducedGoreChanged`. Every blood sub-pool and emitter MUST instantly clear and suppress when `ReducedGoreEnabled == true`.
