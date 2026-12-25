# Verification Handoff — `S041` (Wonder Weapon 1 `wpn_arc_disruptor` & `BL-CZ` `W1–W25` Balance Pass)

- **Sprint / Gate:** `S041` (`LS-PLAN-S041`, Phase `P03`, Target Gate `G3`)
- **Date:** `2026-12-17`
- **Branch:** `feat/s041-wonder_weapon1_and_balance_p`
- **Status:** `OWNER_VERIFICATION` *(Bucket A Static Audits + `.NET 9` `541/541` PASS · Bucket B/C `OWNER_VERIFICATION_REQUIRED` · Bucket D deferred to `S054/S064` per `ADR-012`)*

---

## 1. Değişen ve Oluşturulan Dosyalar (Changed / Created Files)

### Pure C# Domain (`LastSignal.CoopZombies.Domain`)
- `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs` — `ArcDisruptorTuning`, `ArcChainHopResult`, `GetArcDisruptorTuning(T0..T3)`, `GetWeaponFireIntervalSeconds(...)`, `ComputeWaveSalvageDropChance/Amount(...)`, tuned `BL-CZ` weapon/perk/Overclock/door/Salvage constants, and `R:` checksum block.
- `Assets/LastSignal/Scripts/CoopZombies/Domain/ArcDisruptorChainDomain.cs` *(NEW)* — `ArcChainCandidate`, `ArcDisruptorChainPacket`, and zero-alloc `ArcDisruptorChainSolver.SolveChain` (multi-collider `EntityId` deduplication, dead/NaN exclusion, `0m` safety, boss `0.35x` stun scaling).
- `Assets/LastSignal/Scripts/CoopZombies/Domain/ICoopNetworkTransport.cs` — `CoopReliableCommandKind.ArcChainVfx = 12`.
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopTransportProtocol.cs` — `EncodeArcChainVfxBody` / `TryDecodeArcChainVfxBody` (`<= 49 bytes` quantized endpoint packet).
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopWeaponLoadoutDomain.cs` — `IsArcDisruptorEquipped`, `OwnsWonderWeapon`, `ValidateWonderWeaponWeightInvariant`, `ComputeEffectiveWonderWeaponProbability`, and idempotent `TryAwardQuestWeapon`.
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopEconomyEscrow.cs` — `CoopEconomyActionType.ClaimQuestWonderWeapon = 21`.
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopG2CertificationDomain.cs` — updated `ExpectedBalanceCatalogChecksumHex` to `8a158b5d99b212ca25129b05069b9568fe6c63c88035484b6fbaf9303096adf7`.

### Co-op Runtime & Bridge (`LastSignal.CoopZombies.Runtime` & `Bridge`)
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopChainArcVfx.cs` *(NEW)* — zero-GC pooled cyan `LineRenderer` (`20` bolts x `10` verts), `MaterialPropertyBlock` emission decay, `4` pooled `60 ms` point lights (`ReducedCameraShake` & Low quality parity), `6` pooled spatial `AudioSource` voices, clean `OnDisable`/`OnDestroy` teardown.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopArcDisruptorWeapon.cs` *(NEW)* — `NonAlloc` raycast/overlap buffers, `ArcDisruptorChainSolver` execution, Host-authoritative stun/damage, `CoopChainArcVfx` dispatch, and compact `ArcChainVfx` broadcast.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopQuestWeaponDropPickup.cs` *(NEW)* — Guided Relay Quest completion pickup resolved via `CoopPolygonThemeCatalog.GetArcDisruptorDropPrefab()` (`D-001`) with idempotent `CommandId` claiming.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs` — `ApplyArcDisruptorStun`, `ForceStagger` windup cancellation, `_electroStunTimer` & cyan `_propBlock` feedback, clean reset on timer expiry/death/disable/pool recycle.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponNetworkBridge.cs` — `BroadcastArcChainVfx` & `HandleInboundArcChainVfx`.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopHostLagCompValidator.cs` — Host lag-rewound `wpn_arc_disruptor` chain propagation.
- `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs` & `WeaponRuntimeAdapter.cs` — `BalanceCatalog.GetWeaponFireIntervalSeconds` cadence SSOT & `wpn_arc_disruptor` chain callback.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs` — caches `CoopArcDisruptorWeapon` + `CoopChainArcVfx`, delegates cadence to `BalanceCatalog.GetWeaponFireIntervalSeconds`, exposes `NotifyArcDisruptorPrimaryHit`.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPolygonThemeCatalog.cs` — `ArcDisruptorDropPrefab`, `ArcDisruptorBeamMaterial`, `GetArcDisruptorDropPrefab()`.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopRelayQuestController.cs`, `CoopEconomyNetworkAdapter.cs`, `CoopZombieMatchController.cs`, `CoopProfilerMarkers.cs` — Quest drop spawn/claim, `ArcChainVfx` command routing, Wave `5–20` Salvage scaling.

### Verification, Documentation & Plan Sync
- `Assets/LastSignal/Scripts/Tests/CoopZombies/CoopBalanceDpsCurveTests.cs` *(NEW)* — automated `W1–W30` TTK/DPS & `1P`/`4P` `W1–W25` SP/Salvage simulation suite.
- `Assets/LastSignal/Scripts/Tests/CoopZombies/S041_Wonder_Weapon1_and_Balance_Pass_VerificationTests.cs` *(NEW)* — sprint regression & checksum invariance fixture.
- Updated pinned checksum in `CoopPlayerAnimationDomainTests.cs` and `S022`..`S030` verification tests (`10` test files).
- `Docs/02_Game_Design/14_Balance_Catalog_BL_CZ.md` — atomic SSOT sync.
- `Docs/05_Production_Plan/00_MASTER_PLAN.md`, `Docs/05_Production_Plan/01_SPRINT_INDEX.md`, `Docs/05_Production_Plan/sprints/S041_Wonder_Weapon1_and_Balance_Pass.md`.

---

## 2. Balance Delta & SHA-256 Checksum Summary

- **Pre-S041 Baseline Checksum:** `219584014da2dc587b17fa50c609156c03da33a2e28ee814218f9d573c94c52a`
- **Post-S041 Final Checksum:** `8a158b5d99b212ca25129b05069b9568fe6c63c88035484b6fbaf9303096adf7` *(64-char SHA-256, `CultureInfo.InvariantCulture` verified across `tr-TR`, `en-US`, `de-DE`)*

### Core Tuning Deltas
- **Weapons:** `M9` (`32 -> 34` dmg, `1.7s -> 1.6s` reload); `357 Revolver` (`95 -> 100` dmg, `60 -> 72` res, `2.4s -> 2.1s` reload); `Compact-45` (`28 -> 30` dmg, `1.8x -> 1.9x` head, `256 -> 288` res, `1.9s -> 1.85s` reload); `M870 Pump` (`192 -> 200` dmg, `1.6x -> 1.65x` head, `64 -> 72` res, `2.6s -> 2.4s` reload, `0.72s -> 0.68s` cadence); `AR-556 Carbine` (`44` dmg, `2.1x` head, `30/240`, `2.1s`, `0.105s`); `MK14 Scout` (`88 -> 96` dmg, `12/96 -> 14/112`, `2.3s -> 2.15s` reload); `Arc-Relay Disruptor` (`140` dmg, `2.0x` head, `12/72`, `2.5s`, `0.28s`, `4->6` chain targets, `7.5->10.0m`, `1.2->1.65s` stun).
- **Economy:** `HollowPoint` `2500 -> 2250 SP`; Overclock `T2` `5000/120 -> 6000/120`, `T3` `10000/250 -> 12000/240`; Ash Creek doors `750/1250/1500 -> 1000/1500/1750` (shortcuts `1000 -> 900`); Wave `5–20` Salvage scaling (`0.55x` W1–4 -> `0.80x` W15 -> `0.35x` W20+, `+1` amount at W15+).

---

## 3. Verification Results by Bucket (`REQ-GOV-001`)

- **Bucket A (Executed & Verified):**
  - `python3 Tools/cz-s001-verify.py static-audit` -> `PASS_STATIC_AUDIT` (`domainFilesChecked: 65`, `issueCount: 0`)
  - `python3 Tools/cz-s002-verify.py static-audit` -> `PASS_S002_STATIC_AUDIT` (`runtimeFilesChecked: 174`, `editorFilesChecked: 27`, `issueCount: 0`)
  - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --no-restore --nologo -p:NuGetPackageRoot="/Users/burakcoskun/Last Signal/Tools/CzDomainVerify/.nuget/packages/"` -> `Passed! - Failed: 0, Passed: 541, Skipped: 0, Total: 541`
- **Bucket B (Unity `6000.5.0f1` Editor Compile, EditMode & PlayMode):**
  - **`OWNER_VERIFICATION_REQUIRED`** — Live Unity Editor / Test Runner was not executed in this headless CLI session. Owner must run EditMode (`LastSignal.CoopZombies.Tests`) and PlayMode verification inside Unity `6000.5.0f1` and confirm `0` Console errors/warnings.
- **Bucket C (Unity 6 MPPM 4-Player, `100–150 ms` RTT, `2%` packet loss):**
  - **`OWNER_VERIFICATION_REQUIRED`** — Live 4-player MPPM session was not executed. Owner must verify 4P chain-arc sync, Supply Box `12%` roll & Quest drop pickup, and `<= 80 KB/s` bandwidth under simulated latency/loss.
- **Bucket D (Windows DX11/DX12 Standalone Profiler):**
  - **Deferred to `S054` / `S064` per `ADR-012`.**
