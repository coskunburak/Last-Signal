# Antigravity Token-Efficient Context Index — Physics Ballistics, Bullet Impacts & Micro-Destruction

> **Strict Token Rule:** Open a **fresh Antigravity chat** for every sprint. Attach ONLY the 5–8 files listed for that sprint below. Never attach `Assets/ThirdParty/`, unrelated AI/animation/UI scripts, or `CZ_Arena_AshCreek.unity` raw YAML.

---

## 1. Per-Sprint Minimal Context Attachment Table

| Sprint | Attach ONLY These Files to Antigravity Context | Files |
|---|---|---|
| **F1-S01** | `BalanceCatalog.cs` *(L155–220 & L985–1020 only)*, `CoopBallisticsResolver.cs`, `WeaponRuntimeAdapter.cs`, `CoopAudioSurfaceTag.cs`, `BallisticsAndSpreadDomainTests.cs`, `CoopBallisticsPlayModeTests.cs` | 6 |
| **F1-S02** | `CoopBallisticsResolver.cs`, `WeaponRuntimeAdapter.cs`, `WeaponImpactCaliberDomain.cs` *(F1-S01)*, `BallisticMaterialPhysicsDomain.cs` *(F1-S01)*, `CoopWeaponNetworkBridge.cs`, `CoopBallisticsPlayModeTests.cs` | 6 |
| **F2-S03** | `PC_Renderer.asset`, `LS_BloodDecal_WetDrip.shader` *(or URP `DBuffer.hlsl` reference)*, `WeaponImpactCaliberDomain.cs`, `BallisticMaterialPhysicsDomain.cs`, `CoopS033LightingAuthoringMenu.cs` *(style reference only)* | 5 |
| **F2-S04** | `CoopBallisticsResolver.cs`, `CoopBallisticProjectilePool.cs` *(F1-S02)*, `LS_BulletImpact_DBuffer.shader` *(F2-S03)*, `BallisticFeedbackPool.cs` *(for `Supported()` edge-guard pattern)*, `ArenaLightingDomain.cs`, `CoopBallisticsPlayModeTests.cs` | 6 |
| **F3-S05** | `CoopVfxPoolManager.cs` *(L595–660 & L1010–1060)*, `CoopWeaponAudioPresenter.cs`, `CoopAudioCatalog.asset` *(audio clip fields)*, `CoopBallisticProjectilePool.cs`, `CoopBulletImpactDecalPool.cs` *(F2-S04)*, `CoopPlayerController.cs` *(L4395–4440)*, `CoopBallisticsPlayModeTests.cs` | 7 |
| **F3-S06** | `CoopBallisticProjectilePool.cs`, `CoopBulletImpactDecalPool.cs`, `WeaponImpactCaliberDomain.cs`, `CoopAudioSurfaceTag.cs`, `CoopBarricadeWindow.cs` *(L1–90 for plank/wood reference)*, `CoopBallisticsPlayModeTests.cs` | 6 |
| **F4-S07** | `CoopBallisticProjectilePool.cs`, `CoopBulletImpactDecalPool.cs`, `CoopImpactDebrisPool.cs` *(F3-S05)*, `CoopWeaponNetworkBridge.cs`, `CoopLightingController.cs` *(for emergency sconce/light integration)*, `CoopLethalThrowables.cs` *(for AoE blast damage pattern)*, `S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests.cs` | 7 |
| **F4-S08** | `CoopBallisticsResolver.cs`, `CoopBallisticProjectilePool.cs`, `CoopBulletImpactDecalPool.cs`, `CoopImpactDebrisPool.cs`, `CoopBallisticPhysicsProp.cs`, `CoopDestructibleProp.cs`, `LS_BulletImpact_DBuffer.shader`, `CoopBallisticsPlayModeTests.cs` | 8 |

---

## 2. Verified Repository Symbols & Existing Assets (Quick Lookup)

- **7 Weapons in `BalanceCatalog.cs`:**
  1. `wpn_m9_9mm` — `PelletCount = 1`, `PenetrationCount = 0`, `MaxRangeMeters = 75f`
  2. `wpn_357_revolver` — `PelletCount = 1`, `PenetrationCount = 0`, `MaxRangeMeters = 90f`
  3. `wpn_compact_45` — `PelletCount = 1`, `PenetrationCount = 0`, `MaxRangeMeters = 65f`
  4. `wpn_m870_pump` — `PelletCount = 8`, `PenetrationCount = 0`, `MaxRangeMeters = 42f`, `HipfireSpread = 3.8°`, `AdsSpread = 2.2°`
  5. `wpn_ar556_carbine` — `PelletCount = 1`, `PenetrationCount = 0`, `MaxRangeMeters = 95f`
  6. `wpn_mk14_scout` — `PelletCount = 1`, `PenetrationCount = 1`, `MaxRangeMeters = 125f`
  7. `wpn_arc_disruptor` — `PelletCount = 1`, `PenetrationCount = 1`, `MaxRangeMeters = 85f`
- **Existing Surface Audio Enum (`AudioBusPriorityConfig.cs`):**
  - `CoopSurfaceAudioTag`: `Default = 0, Asphalt = 1, Concrete = 2, Wood = 3, Metal = 4, Dirt = 5, Grass = 6, Gravel = 7`.
- **Existing Ready-to-Use Surface Impact Audio Clips (`Assets/LastSignal/Audio/CombatFeedback/`):**
  - Concrete / Stone: `impactMining_000..003.ogg`
  - Metal: `impactMetal_light_000..003.ogg` + `S032A_ArmorClank_01..03.wav`
  - Wood: `impactWood_light_000..003.ogg`
  - Soft / Dirt / Generic: `impactSoft_medium_000..003.ogg` + `impactGeneric_light_000..003.ogg`
- **Existing URP DBuffer Renderer (`PC_Renderer.asset`):**
  - `DecalRendererFeature` active (`technique: 2`, `surfaceData: 1` = Albedo + Normal + Smoothness, `maxDrawDistance: 1000`).
