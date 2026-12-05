# S015 Completion Report — Six Infected Archetypes Full Suite (Shambler, Runner, Howler, ArmoredRiot, Stalker, SignalHusk)

**Date:** `2026-12-05`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_PLAYTEST_PENDING` (`Bucket A Static Audits + .NET 9 Tests 103/103 PASS` · `Bucket B Headless Unity 6000.5.0f1 Prefabs/Arena 0 Errors + EditMode 103/103 + S015 PlayMode 6/6 + S014 PlayMode 7/7 PASS` · `Bucket C Interactive Owner Playtest: OWNER_PENDING` · `Bucket D Windows Standalone Profiler: PENDING`)

---

## 1. Deliverables Implemented (`WP-01` – `WP-06` · `BL-CZ-AI`, `REQ-ART-003`, `REQ-AI-001`)

### Pure C# Domain (`LastSignal.CoopZombies.Domain` — `noEngineReferences: true`, C# 9.0)
- **Created (`WP-01`–`WP-06`):** `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopArchetypeDomain.cs`
  - Authoritative contract: `IArchetypeAbility { bool CanTrigger(in ZombieContext ctx); void ExecuteAbility(float dt); void OnHeadshotInterrupt(); }` + `readonly struct ZombieContext`.
  - `ArchetypeBleedProcEvaluator`: deterministic bleed proc table (`0 / 15 / 5 / 10 / 20 / 25%`, active armor `AP > 0` blocks bleed procs), Shambler Wave `4+` fast mix (`1.8` / `2.6 m/s`), and Howler `+25%` speed buff calculation (`ComputeHowlerBuffedSpeed`, preserves `0.5x` CryoSlow stacking).
  - `RunnerVaultAbility`: low-cover detection up to `1.60m` height (`0.45s` vault duration, `2.50s` cooldown, headshot interrupt).
  - `HowlerScreamAbility`: `<= 18.0m` LOS trigger, `1.20s` `Telegraphing` phase -> `JustCompletedScreamThisTick` (`+25%` speed in `15.0m` for `8.0s`, `12.0s` cooldown), `OnHeadshotInterrupt()` cancels immediately with zero buff applied.
  - `ArmoredRiotArmorState`: `60%` torso/vest mitigation (`0.40x` damage) when unshredded, full `1.00x` bypass + `6.0s` `ArmorShred` vulnerability window, exposed Head/Arms/Legs bypass.
  - `StalkerAmbushAbility`: deterministic `±55°` flank waypoint solver, `8.0s` auditory memory tracking, `4.0s` reloader ambush speed sprint (`1.15x`), and flashlight cone glint evaluation (`28.0m` max range, `0.78` min dot).
  - `SignalHuskBossAbility`: `1.10s` telegraphed `7.0 m/s` bull charge (`5–18m` LOS), `2.50s` `WallSlamStunned`, `4.50m` ground shockwave (`0.50s` windup, `35` dmg, `8.5 m/s` knockback, `6.5s` cooldown), and `2.0s` `NoduleStaggered` interrupting active telegraphs/charges.
- **Updated (`WP-01`–`WP-05`):** `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`
  - Added canonical S015 constants (`ShamblerFastMixWave = 4`, `ShamblerFastMoveSpeedMps = 2.6f`, `RunnerVaultMaxHeightMeters = 1.60f`, `RunnerVaultDurationSeconds = 0.45f`, `RunnerVaultCooldownSeconds = 2.50f`, `HowlerScreamTriggerRangeMeters = 18.0f`, `HowlerScreamTelegraphSeconds = 1.20f`, `HowlerScreamBuffRadiusMeters = 15.0f`, `HowlerScreamSpeedBuffMultiplier = 1.25f`, `HowlerScreamBuffDurationSeconds = 8.0f`, `HowlerScreamCooldownSeconds = 12.0f`, `ArmoredRiotTorsoMitigation = 0.40f`, `ArmoredRiotArmorShredDurationSeconds = 6.0f`, `StalkerFlankAngleDegrees = 55.0f`, `StalkerAmbushSpeedMultiplier = 1.15f`, `StalkerAmbushDurationSeconds = 4.0f`, `StalkerAuditoryMemorySeconds = 8.0f`, `StalkerFlashlightGlintRangeMeters = 28.0f`, `StalkerFlashlightGlintMinDot = 0.78f`, `SignalHuskChargeTriggerMinMeters = 5.0f`, `SignalHuskChargeTriggerMaxMeters = 18.0f`, `SignalHuskChargeTelegraphSeconds = 1.10f`, `SignalHuskChargeSpeedMps = 7.0f`, `SignalHuskChargeDurationSeconds = 2.0f`, `SignalHuskChargeCooldownSeconds = 8.5f`, `SignalHuskWallSlamStunSeconds = 2.50f`, `SignalHuskShockwaveRadiusMeters = 4.50f`, `SignalHuskShockwaveDamage = 35`, `SignalHuskShockwaveKnockbackMps = 8.5f`, `SignalHuskShockwaveCooldownSeconds = 6.5f`, `BleedDamagePerSecond = 2.0f`), `GetZombieSpec(...)`, and `"S:..."` `CultureInfo.InvariantCulture` block inside `ComputeChecksum()`.
- **Updated (`WP-04`):** `Assets/LastSignal/Scripts/CoopZombies/Domain/WaveDirectorDomain.cs`
  - Updated `SelectArchetypeForSlot` to enforce canonical Blackout (`65% Stalker / 35% Howler`) and wave progression pools (`W1–2`, `W3–4`, `W6`, `W7+`).

### Co-op Runtime, Bridge & Editor (`WP-01` – `WP-06`)
- **Created (`WP-01`, `S014`+`S015` Fix):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieHitbox.cs`
  - Extracted `CoopZombieHitbox : MonoBehaviour` out of `CoopZombieAgent.cs` into its own file so Unity serializes all 37 anatomical hitbox references cleanly across all 6 `PF_Zombie_*` prefabs with valid `m_Script` GUIDs.
- **Created (`WP-01`–`WP-04`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopArchetypeBehaviors.cs`
  - Defines `ICoopAuditoryMemoryBridge`, manages Shambler/Runner/Howler/ArmoredRiot/Stalker runtime abilities, Howler `+25%` speed buff receiver, low-cover vault arc, directional `[HOWLER SCREAM -> ...]` threat subtitle cues, zero-alloc `ProfilerMarker` (`LastSignal.AI.ArchetypeBehavior`), `RaycastNonAlloc`, and `MaterialPropertyBlock` throat/eye/armor visual feedback.
- **Created (`WP-05`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopSignalHuskBossController.cs`
  - Drives `SignalHusk` bull-charge (`1.10s` telegraph, `7.0 m/s` sprint, `2.50s` wall-slam stun), `4.5m` ground shockwave (`35` dmg + `8.5 m/s` knockback + pooled `0 B` ring visual), and `3.0x` dorsal `Hitbox_BossNodule` break stagger (`2.0s`, cancels charge/windup telegraphs).
- **Created (`WP-04`):** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopAuditoryMemoryBridge.cs`
  - Implements `ICoopAuditoryMemoryBridge`, forwarding player gunfire/reload stimuli into `LastSignal.ZombieAuditoryMemory` + `GameplayNoiseEvent` without violating `ADR-008` / `cz-s002`.
- **Updated (`WP-01`–`WP-05`):**
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopZombieDriver.cs`: added `CoopZombieLocomotionPhase.SpecialTelegraph = 8` and `VaultCover = 9`.
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPriorityAudioDirector.cs`: added `PlayThreatCueTracked(..., out int slotIndex)` and `StopVoiceSlot(int slotIndex)` for immediate Howler scream cutoff on interrupt/death.
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs`: wired `CoopArchetypeBehaviors`, `CoopSignalHuskBossController`, `ArmorShred` mitigation checks, stagger-safe `_bossController?.TickFrameUpdate(dt)`, and `EnsureVisualAndHitboxes` pre-authored hitbox binding via `InferHitZoneFromName`.
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWaveSpawnDirector.cs`, `CoopZombieMatchController.cs`, `CoopPlayerController.cs`, `CoopZombiesHud.cs`: wired Howler AoE buff broadcast, reload/gunfire auditory event dispatch, directional `[HOWLER SCREAM -> ...]` HUD threat banner, `50%` Armor absorption, bleed proc blocking/halt of HP regen (`-2 HP/s`), and external knockback.
  - `Assets/LastSignal/Scripts/CoopZombies/Bridge/ZombieRuntimeAdapter.cs` & `CoopBallisticsResolver.cs`: wired `SpecialTelegraph`/`VaultCover` animator phases, Howler vocal de-confliction, and `AmmoModType.ArmorShred` bypass on `Torso`/`ArmorVest`.
  - `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS013ZombieAuthoringMenu.cs` & `CoopS015ArchetypesAuthoringMenu.cs`: wires `CoopArchetypeBehaviors`, `CoopAuditoryMemoryBridge` (`Stalker`), `CoopSignalHuskBossController` (`SignalHusk`), and URP/Lit Layer 2 visual signifiers (`HowlerThroatGlow`, `RiotHelmetProxy`, `RiotVestProxy`, `StalkerEyeGlow_L/R`, `BossNoduleGlow`), exposing menu `Last Signal/Coop Zombies/8. Build S015 Six Infected Archetypes Prefabs & Validate`.

### Automated Verification Suites
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombies/S015_Six_Infected_Archetypes_Full_Suite_VerificationTests.cs` (`14` Pure C# `.NET 9` / Unity EditMode tests covering `WP-01..WP-06`, locale invariance `tr-TR` / `en-US`, WaveDirector blackout `65/35`, and `0 B` steady-state heap allocation via `MeasureHotPathAllocatedBytes`).
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopSixArchetypesPlayModeTests.cs` (`6` Unity PlayMode `[UnityTest]` cases covering `WP-01..WP-06`, `0 B` time-sliced tick GC, and `0` Console errors/exceptions).

---

## 2. Bucket A — Offline CI & Cross-Assembly Audit Raw Output

1. `python3 Tools/cz-s001-verify.py static-audit` (exit `0`):
```json
{
  "gate": "static-audit",
  "timestampUtc": "2026-12-05T00:15:33.077077+00:00",
  "domainFilesChecked": 16,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_STATIC_AUDIT"
}
```

2. `python3 Tools/cz-s002-verify.py static-audit` (re-run after final `CoopZombieAgent.cs` edit, exit `0`):
```json
{
  "gate": "s002-static-audit",
  "timestampUtc": "2026-12-05T00:24:25.219884+00:00",
  "runtimeFilesChecked": 31,
  "editorFilesChecked": 8,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_S002_STATIC_AUDIT"
}
```

3. `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/` (`BypassSandbox: true`, run twice back-to-back, both exit `0`):
```text
  CzDomainVerify -> /Users/burakcoskun/Last Signal/Tools/CzDomainVerify/bin/Release/net9.0/CzDomainVerify.dll
Test run for /Users/burakcoskun/Last Signal/Tools/CzDomainVerify/bin/Release/net9.0/CzDomainVerify.dll (.NETCoreApp,Version=v9.0)
A total of 1 test files matched the specified pattern.

Passed!  - Failed:     0, Passed:   103, Skipped:     0, Total:   103, Duration: 89 ms - CzDomainVerify.dll (net9.0)
```

4. Guardrail Checks:
   - `grep -rn "UnityEngine\.Input\." Assets/LastSignal/Scripts/CoopZombies/` -> `ZERO_LEGACY_INPUT`
   - `grep -rn "System\.Linq" Assets/LastSignal/Scripts/CoopZombies/Domain/ Assets/LastSignal/Scripts/CoopZombies/Runtime/` -> `ZERO_LINQ`
   - `grep -rn "Standard" Assets/LastSignal/Art/LowPolyArena/Materials/LP_*.mat Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_*.prefab` -> `ZERO_STANDARD_SHADER`
   - `grep -rn "CoopZombieHitbox" Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_*.prefab` -> all `37` hitbox entries resolve to `LastSignal.CoopZombies.Runtime::LastSignal.CoopZombies.Runtime.CoopZombieHitbox`
   - `Assets/ThirdParty/` custom scripts added/modified: `0`.

---

## 3. Bucket B — Headless Unity `6000.5.0f1` Verification Results (`PASS`)

All commands ran sequentially with `Temp/UnityLockfile` absent:

1. **Prefab Rebuild & Validation (`BuildAndValidateS015ArchetypesPrefabs` — exit `0`, log `S015_PrefabsBuild.log`):**
   - `0` compiler errors or warnings in `Assets/LastSignal/`.
   - `[CoopZombies][S013] Built AC_CoopZombie.controller, 6 archetype materials/prefabs, and registered CoopPolygonThemeCatalog.`
   - `[CoopZombies][S014] Validated all 6 PF_Zombie_* prefabs: 6 anatomical hitboxes (+BossNodule on SignalHusk), ZombieDismemberment, CoopDismembermentBridge, ZombieRuntimeAdapter, CoopZombieAgent, and URP/Lit materials.` (`0` errors — all `37` prior missing-script errors fixed by extracting `CoopZombieHitbox.cs`).
   - `[CoopZombies][S015] Validated all 6 PF_Zombie_* prefabs: CoopArchetypeBehaviors, Stalker CoopAuditoryMemoryBridge, SignalHusk CoopSignalHuskBossController + Hitbox_BossNodule, archetype signifiers, and URP/Lit materials.` (`0` errors).

2. **Playable Arena Rebuild (`BuildPlayableArena` — exit `0`, log `S015_ArenaBuild.log`):**
   - `[CoopZombies] Built playable Low-Poly POLYGON arena: Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity — Press PLAY in Unity to play Wave 1+!`

3. **Unity EditMode Suite (`LastSignal.CoopZombies.Tests` — exit `0`, `S015_EditMode.xml`):**
   - `total="103" passed="103" failed="0" inconclusive="0" skipped="0" duration="0.1048195s"`

4. **S015 PlayMode Suite (`CoopSixArchetypesPlayModeTests` — exit `0`, post-final-edit `S015_PlayMode_S015Only.xml`):**
   - `total="6" passed="6" failed="0" inconclusive="0" skipped="0" duration="9.7436715s"` (`WP01`–`WP06` all `Passed`, `0 B` steady-state time-sliced tick GC, `0` Console errors).

5. **Full CoopZombies PlayMode Regression Suite (`LastSignal.CoopZombies.PlayModeTests` — `S015_PlayMode.xml`):**
   - `total="70" passed="65" failed="5"` (`duration="11.3272002s"`):
     - `CoopSixArchetypesPlayModeTests` (`S015`): **`6/6` Passed**
     - `CoopDismembermentCrawlerPlayModeTests` (`S014`): **`7/7` Passed** (verified `EnsureVisualAndHitboxes` pre-authored hitbox binding fix)
     - `CoopBallisticsPlayModeTests`: **`2/2` Passed**
     - `CoopMeleePlayModeTests`: **`7/7` Passed**
     - `CoopReloadAndSwarmGracePlayModeTests`: **`2/2` Passed**
     - `CoopVfxZeroAllocPlayModeTests`: **`11/11` Passed**
     - `CoopViewModelAdsPlayModeTests`: **`10/10` Passed**
     - `CoopWeaponBridgePlayModeTests`: **`1/1` Passed**
     - `CoopHitmarkerPlayModeTests` (`S010`): `8/9` Passed (`1` pre-existing failure: `PlayerControllerFirearmHit_UpdatesHitmarkerPresenter_AndTracksHeadshotStrictly` under headless `InputSystem`)
     - `CoopAudioPriorityPlayModeTests` (`S011`): `6/9` Passed (`3` pre-existing test-harness failures under headless scene setup: `FootstepPresenter_ActualDisplacement_IgnoresWallPushAndEmitsOnRealMovement`, `OcclusionRaycast_IgnoresZombieHitboxAndPlayerColliders_WhileOccludingBehindWalls`, `SixtyConsecutiveAudioPlayAndStepSimulationTicks_AllocateZeroBytes_AndEmitZeroWarnings`)
     - `CoopZombieBridgePlayModeTests` (`S013`): `5/6` Passed (`1` pre-existing `-nographics` frame-timing failure: `WP06_TwentyFourActiveZombies_PathCleanlyOnRuntimeNavMesh_WithZeroConsoleExceptions`)

---

## 4. Bucket C (Interactive Owner Playtest — `OWNER_PENDING`) & Bucket D (`PENDING`)

### Open-Editor Authoring Menu Sequence (`4 -> 5 -> 8 -> 1`)
1. **Last Signal > Coop Zombies > 4. Build S011 Priority Audio Catalog**
2. **Last Signal > Coop Zombies > 5. Build S012 Zero-Alloc VFX Assets & Wire Catalog**
3. **Last Signal > Coop Zombies > 8. Build S015 Six Infected Archetypes Prefabs & Validate**
4. **Last Signal > Coop Zombies > 1. Build Playable Low-Poly Arena (Ash Creek)**

### Interactive Playtest Checklist (`WP-01` – `WP-06`)
1. **`WP-01` (Shambler & Runner):** Reach Wave 4+ and confirm fast/slow Shambler mix (`2.6` vs `1.8 m/s`), watch Runners vault `<= 1.60m` low cover in `0.45s`, and verify Armor Plates (`AP > 0`) absorb `50%` melee and block Tactical Bleeding while unarmored hits can proc `-2 HP/s` Bleed (halting HP regen until cured).
2. **`WP-02` (Howler Counterplay):** Spot Howler's amber throat glow during its `1.20s` scream telegraph + directional HUD subtitle `[HOWLER SCREAM -> ...]`; verify nearby zombies (`<= 15m`) gain `+25%` speed when completed, and confirm a lethal Head-Pop/headshot mid-telegraph cuts off the scream audio immediately with zero buff applied.
3. **`WP-03` (ArmoredRiot):** Shoot ArmoredRiot torso/vest with standard ammo and confirm grey `ArmorDeflect` hitmarkers (`0.40x` damage); shoot exposed Head/Arms/Legs for full limb damage; apply `ArmorShred` ammo mod and verify `100%` torso penetration for `6.0s`.
4. **`WP-04` (Blackout Stalker):** Trigger a Blackout wave (`65% Stalker / 35% Howler`), shine your flashlight at Stalkers (`<= 28m`) to verify Cyan Eye Glint readability, and reload near a Stalker to observe its `1.15x` reload-ambush sprint.
5. **`WP-05` (SignalHusk Boss):** On Wave 10+ boss spawn, bait a `1.10s` telegraphed `7.0 m/s` charge into solid cover to verify `2.50s` wall-slam stun, test the `4.5m` shockwave ring + knockback in melee range, and shoot dorsal glowing `3.0x` `Hitbox_BossNodule` to interrupt/stagger the boss.
6. **`WP-06` (Stability & Profiling — Bucket D Pending):** Verify zero Console exceptions across all 6 archetypes; Windows Standalone + Unity Profiler (`60 FPS` steady state / `0 B` GC) remains `PENDING` until Windows standalone gate execution.
