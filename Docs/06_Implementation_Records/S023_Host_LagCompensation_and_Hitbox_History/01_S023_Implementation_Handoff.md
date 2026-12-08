# Implementation Handoff — `S023` (`Host LagCompensationBuffer (<=200ms Rewind) & Hitbox Ring Buffer`)

- **Sprint / Phase / Gate:** `S023` · `P02` · `G2`
- **Date:** `2026-12-07`
- **Traceability:** `REQ-NET-001`, `REQ-CMB-001` · `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`
- **Status:** `OWNER_PLAYTEST_PENDING` *(Bucket A `207/207 PASS` + Bucket B `ArenaRegen 0 err`, EditMode `231/233` + `3/3` failed-only re-run, PlayMode S023 `3/4` + `1/1` failed-only re-run, PlayMode Full `114/115` + `1/1` failed-only re-run; awaiting optional Bucket C interactive MPPM 4P GUI playtest)*
- **BalanceCatalog Checksum (SHA-256):** `b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb` *(untouched)*

---

## 1. Delivered Files Inventory

### Pure C# Domain (`LastSignal.CoopZombies.Domain`, `noEngineReferences: true`, C# 9.0)
- `Assets/LastSignal/Scripts/CoopZombies/Domain/LagCompensationBuffer.cs` *(rewritten internals — backward-compatible public contract)*
  - `Vec3` (`Lerp`, `RotateY`, `IsFinite` with zero Unity dependencies).
  - `ZombieHitboxFrame` (preserves 5-arg legacy ctor; adds standing/crawler anatomical Head, Torso/ArmorVest, LeftArm, RightArm, LeftLeg, RightLeg, and SignalHusk BossNodule spheres + `CreateFromTransform` + `Lerp`).
  - `LagCompRewindWindow` & `LagCompensationBuffer.ComputeRewindWindow` (strict `<= 0.200s` hard rewind clamp, sub-tick fractional `TickA`/`TickB`/`Alpha` computation, `NaN`/Inf/`<0` sanitization).
  - `LagCompensationBuffer` (flat pre-allocated `16`-tick × `40`-zombie ring buffer with `0 B` steady-state GC, `RecordTick(int, ReadOnlySpan<ZombieHitboxFrame>)`, `ValidateShotInterpolated`, `DismemberFlags` severed-limb skipping, head-over-torso priority margin).
- `Assets/LastSignal/Scripts/CoopZombies/Domain/NetcodeProtocol.cs` *(updated)*
  - Added `CoopWeaponIndexMap` (canonical 7 weapons).
  - Extended `FireCommandPacket` (WeaponIndex, OverclockTier, AmmoMod, Flags, MaxRangeMeters, SubTickAlpha), `HitConfirmPacket` (HitTier, HitZone, DismemberMask, Killed, Dismembered, HeadPopped, IsArmorDeflect, WasRewindClamped, HitPoint, HitNormal, RewoundServerTick), and `LimbSeverPacket` (HitZone, HitPoint, HitDirection), preserving all existing constructors.
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopTransportProtocol.cs` *(updated)*
  - Added zero-allocation little-endian codecs in `CoopTransportFrameCodec`: `EncodeFireCommandBody`/`TryDecodeFireCommandBody` (`45 B`), `EncodeHitConfirmBody`/`TryDecodeHitConfirmBody` (`44 B`), and `EncodeLimbSeverBody`/`TryDecodeLimbSeverBody` (`31 B`) with malformed-payload and non-finite float rejection.
- `Assets/LastSignal/Scripts/CoopZombies/Domain/ICoopNetworkTransport.cs` *(updated)*
  - Added narrow optional ports `ICoopPeerRttProvider` and `ICoopTargetedCommandTransport` without breaking `ICoopNetworkTransport`.

### Runtime, Bridge & Editor (`LastSignal.CoopZombies.Runtime` / `Bridge` / `Editor`)
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/BallisticHitResult.cs` *(new canonical location)* & `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs` *(removed duplicate definition)*.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopHostLagCompValidator.cs` *(new)*
  - Authoritative contract `public bool ValidateShot(in FireCommandPacket cmd, float clientRttMs, out BallisticHitResult hit)`.
  - `RecordHostTick(uint serverTick, IReadOnlyList<CoopZombieAgent>)` (40-zombie standing/crawler anatomical frames, `0 B` GC).
  - Resolves authoritative weapon specs/perks, solid world obstruction (`Physics.RaycastNonAlloc` + `0.45 m` Swarm Grace), multi-pellet spread, Overclock penetration, `HitZone` multipliers, `AmmoMod` procs (`CoopAmmoModProcessor`), and `DismemberMask` / `LimbSeverPacket`.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponNetworkBridge.cs` *(new)*
  - `SubmitFireCommand`, Host sender-slot authentication + `CoopCommandDeduplicationFilter` idempotency, RTT query via `ICoopPeerRttProvider`, reliable `HitConfirmPacket` to shooter (`ICoopTargetedCommandTransport.SendReliableCommandToClient`), reliable `LimbSeverPacket` broadcast, and client-side hitmarker/SP toast/dismemberment presentation.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/NgoTransportAdapter.cs` & `ConditionalTransportAdapters.cs` *(updated)*
  - Implemented `ICoopTargetedCommandTransport` and `ICoopPeerRttProvider` (`UnityTransport.GetCurrentRtt` + pre-allocated RTT test overrides, zero obsolete APIs).
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs` *(updated)*
  - Added `CaptureLagCompHitboxFrame()` (aligns directly with live/crawler `_cachedHitboxes`), `attackerSlot`-aware `ApplyDamage`, and EditMode-safe `DestroyImmediate` fallback.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs` *(updated)*
  - 16-tick `LagCompensationBuffer`, `CoopHostLagCompValidator`, `CoopWeaponNetworkBridge`, 30 Hz `RecordHostTick`, `NotifyZombieHitForSlot`/`NotifyZombieKilledForSlot`, and `DrainInboundReliableCommands` routing.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs` *(updated)*
  - Remote-client fire path submits `FireCommandPacket` reliably to Host without local zombie mutation; `ApplyAuthoritativeHitConfirm` drives 4-tier hitmarkers, audio, VFX, and SP toasts upon Host confirmation.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopProfilerMarkers.cs` & `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs` *(updated)*.

### Automated Tests (`Bucket A` + `Bucket B` + `Bucket C`)
- `Assets/LastSignal/Scripts/Tests/CoopZombies/LagCompensationBufferTests.cs` *(extended: 40-zombie 16-tick ring, 200ms clamp, 150ms interpolated headshot/leg-sever/crawler, binary codec round-trip)*
- `Assets/LastSignal/Scripts/Tests/CoopZombies/S023_Host_LagCompensation_and_Hitbox_History_VerificationTests.cs` *(new: 4 Domain compliance tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesEditor/CoopLagCompValidatorEditModeTests.cs` *(new: EditMode contract, 150ms headshot, 350ms clamp, leg-sever crawler + loopback `HitConfirm` & dedup)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopLagCompMppmTests.cs` *(new: 4 live NGO Host+Client UDP tests covering 150ms moving-runner headshot, 350ms clamp cap, leg-sever `LimbSeverPacket` broadcast, duplicate fire rejection & Host `ArmorShred`)*

---

## 2. Owner Verification Commands

### Bucket A — Offline Static Audits & .NET 9 Domain Suite
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false
```

### Bucket B — Unity `6000.5.0f1` EditMode & PlayMode (Run with Unity Editor Closed)
```bash
mkdir -p Docs/06_Implementation_Records/S023_Host_LagCompensation_and_Hitbox_History/Evidence

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "/Users/burakcoskun/Last Signal" -executeMethod LastSignal.CoopZombies.Editor.CoopZombiesArenaAuthoringMenu.BuildPlayableArena -logFile Docs/06_Implementation_Records/S023_Host_LagCompensation_and_Hitbox_History/Evidence/S023_ArenaRegen.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform EditMode -assemblyNames "LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests" -testResults Docs/06_Implementation_Records/S023_Host_LagCompensation_and_Hitbox_History/Evidence/S023_EditMode.xml -logFile Docs/06_Implementation_Records/S023_Host_LagCompensation_and_Hitbox_History/Evidence/S023_EditMode.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopLagCompMppmTests" -testResults Docs/06_Implementation_Records/S023_Host_LagCompensation_and_Hitbox_History/Evidence/S023_PlayMode_S023Only.xml -logFile Docs/06_Implementation_Records/S023_Host_LagCompensation_and_Hitbox_History/Evidence/S023_PlayMode_S023Only.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testResults Docs/06_Implementation_Records/S023_Host_LagCompensation_and_Hitbox_History/Evidence/S023_PlayMode_Full.xml -logFile Docs/06_Implementation_Records/S023_Host_LagCompensation_and_Hitbox_History/Evidence/S023_PlayMode_Full.log
```

### Bucket C — Unity 6 MPPM 4-Player Interactive Verification
1. Open Unity `6000.5.0f1` Editor (`Window > Multiplayer > Multiplayer Play Mode`) with `Main Editor (Host)` + `3 Virtual Players` and Network Simulator (`150 ms` RTT, `2%` packet loss).
2. Open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`, enter Play Mode, fire at moving Runners and zombie legs from a virtual client (`150 ms` RTT), and confirm:
   - Crisp remote client headshots and `HitConfirmPacket` hitmarker + `+SP` feedback.
   - Leg shots sever legs and convert zombies to Crawlers across Host & clients.
   - Zero Console exceptions/warnings and bandwidth `<= 80 KB/s`.
