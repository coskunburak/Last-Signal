# Implementation Handoff — `S024` (`Remote Player 3P Rig Interpolation, Aim Pitch/Yaw & Flashlight Sync`)

- **Sprint / Phase / Gate:** `S024` · `P02` · `G2`
- **Date:** `2026-12-07`
- **Traceability:** `ADR-004`, `REQ-ENV-001` · `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`
- **Status:** **`COMPLETED`** *(Bucket A `cz-s001` `PASS_STATIC_AUDIT`, `cz-s002` `PASS_S002_STATIC_AUDIT`, `CzDomainVerify` `219/219 PASS` + Bucket B `BuildPlayableArena` `0` err, `S024_EditMode.xml` `248/248 PASS`, `S024_PlayMode_S024Only.xml` `4/4 PASS`, `S024_PlayMode_Full.xml` `119/119 PASS` + Bucket C `S024_BucketC_4P_Stress.xml` `3/3 PASS` @ `15.56 KB/s` <= `80 KB/s`; **`S025` UNLOCKED**)*
- **BalanceCatalog Checksum (SHA-256):** `b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb` *(untouched)*

---

## 1. Delivered Files Inventory

### Pure C# Domain (`LastSignal.CoopZombies.Domain`, `noEngineReferences: true`, C# 9.0)
- `Assets/LastSignal/Scripts/CoopZombies/Domain/NetcodeProtocol.cs` *(updated)*
  - `PlayerSnapshotFlags` (`None`, `Downed`, `Bleeding`, `Flashlight`, `Ads`, `Reloading`, `Crouching`, `Sprinting`, `Airborne`).
  - `PlayerSnapshotEntry` (slot, position, yaw/pitch, stance, `WeaponIndex`, `OverclockTier`, `Flags`, `AckInputTickLow`, `HasAckInputTick`, `FromSnapshotState`, `ToSnapshotState`, `IsDead` = `IsDowned && Stance == Airborne`).
  - Extended `CoopSnapshotCodec` 11-byte player stride (`531 B` max snapshot @ 30 Hz) to pack `OverclockTier`, `Bleeding`, `Flashlight`, `Reloading`, `Ads`, `Downed`, `HasAckInputTick`, `Stance`, and `WeaponIndex`.
  - `CoopRemotePlayerInterpolationConstants` (`DefaultInterpolationDelaySeconds = 0.100`, `MaxExtrapolationSeconds = 0.150`, `TeleportSnapDistanceMeters = 8.0f`, `DefaultBufferCapacity = 32`).
  - `TimedPlayerSnapshot`, `InterpolatedRemotePlayerState`, and zero-allocation `CoopRemotePlayerInterpolationBuffer` (`PushSnapshot`, `Sample`, `SampleAtTargetTime`, shortest-arc `LerpAngleDeg`, bounded extrapolation, teleport snap).
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopPredictionDomain.cs` *(updated)*
  - Extended `CoopMovementInputFrame` (`PresentationMeta` byte + `PackPresentationMeta(weaponIndex, overclockTier, isFlashlightOn, isReloading, isCrouching)`) within the fixed `42 B` `CoopMovementInputPacketCodec` packet budget.
  - Added `CoopRemotePlayerHostState` and extended `CoopHostMovementAuthority` (`TryGetRemoteHostState`, `SetAuthoritativeBleeding`, tracking latest `WeaponIndex`, `OverclockTier`, `IsAiming`, `IsCrouching`, `IsFlashlightOn`, `IsReloading`).
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopTransportProtocol.cs` *(updated for Bucket C)*
  - Added `CoopNetworkSimulationProfile` (`Disabled`, `BucketCStandard` `130 ms` / `12 ms` / `2%`, `BucketCHighLatency` `150 ms` / `15 ms` / `2%`) and zero-GC `CoopNetworkConditionQueue` (unreliable delay/jitter/loss + reliable monotonic FIFO `0%` drop).
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopPlayerAnimationDomain.cs` *(existing S013/S022 contract consumed by `CoopRemotePlayerPresenter`: `CoopSoldierPosture.Crouching`, `CoopPlayerAnimationState`, `CoopPlayerAnimationMapper.BuildState`)*

### Co-op Runtime & Editor (`LastSignal.CoopZombies.Runtime` / `Editor`)
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopRemotePlayerPresenter.cs` *(new)*
  - Authoritative contract `public sealed class CoopRemotePlayerPresenter : MonoBehaviour` with `PushSnapshot(uint tick, in PlayerSnapshotEntry entry)` and `Interpolate(double renderTime)`.
  - Drives `CoopPlayerAnimatorDriver` (when soldier prefab is assigned in `CoopPolygonThemeCatalog`) and procedural fallback soldier rig (`VisualRoot`, `UpperBodyAimPivot` clamped to `±75°`, `RightHandWeaponSocket` hip/ADS offsets, crouch/downed/dead postures, slot accent & `CoopGoreSettings.ReducedGoreEnabled`-aware bleeding pulse via `MaterialPropertyBlock`).
  - Pre-caches all 7 `CoopWeaponIndexMap` weapons on Layer `0` with disabled/stripped colliders, `ShadowCastingMode.On`, and `MaterialPropertyBlock` Overclock Tier `0..3` / Wonder emissions (never mutating `sharedMaterial`).
  - Attaches `FlashlightAnchor` (`LightType.Spot`, `LightShadows.None`) + shared volumetric cone mesh (`URP/Unlit` transparent material, `ShadowCastingMode.Off`, 0 colliders) and `TriggerRemoteMuzzleFlash(...)` (`MuzzleFlashBurst` + `CoopVfxPoolManager.OnWeaponFired`).
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopRemotePlayerManager.cs` *(new)*
  - Coordinates up to 3 active `CoopRemotePlayerPresenter` puppets (`RemotePlayer_P1..4`, skipping `LocalPlayerSlot`).
  - Subscribes to `CoopSnapshotReceiver.SnapshotAccepted` & `CoopWeaponNetworkBridge.RemoteShotObserved`, maintains slewed server clock estimate, and cleans up via `DespawnRemotePlayer(slot)`, `DespawnAll()`, and `Unbind()`.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopSnapshotBroadcaster.cs` *(updated)*
  - Added `RemoteHostStateProvider` (`SetRemoteHostStateProvider`) and full `PlayerSnapshotFlags` / `OverclockTier` / `PitchDeg` / `Stance` / `WeaponIndex` packing for local and remote slots.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponNetworkBridge.cs` *(updated)*
  - Added `FlagServerBroadcast`, `RemoteShotObserved`, `BroadcastHostShotVfx(...)`, and server-broadcast anti-spoof rejection (`senderClientId != 0UL`) for remote 3P muzzle flash replication.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs` *(updated)*
  - Exposed `IsBleeding`, `IsFlashlightOn`, `IsCrouching` (and `LeftCtrl` crouch handling + height/speed scaling), packs `PresentationMeta` into `CaptureMovementInputFrame`, and invokes `BroadcastHostShotVfx` when Host fires with remote clients connected.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs` *(updated)*
  - Auto-wires and binds `CoopRemotePlayerManager`, provides `TryGetRemotePlayerHostState` to `CoopSnapshotBroadcaster`, and despawns disconnected slots cleanly.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerAnimatorDriver.cs` *(existing runtime driver consumed by `CoopRemotePlayerPresenter` for `ApplyState`, `TriggerReload`, `TriggerWeaponSwap`, `TriggerFire`, `SetBodyVisibilityMode`)*
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPolygonThemeCatalog.cs` *(updated)*
  - Added `TeammateFlashlightConeMaterial` zero-code override slot.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopProfilerMarkers.cs` *(updated)*
  - Added `RemotePlayerPushSnapshot` and `RemotePlayerInterpolate` markers.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/NgoTransportAdapter.cs` *(updated for Bucket C)*
  - Added `ConfigureNetworkSimulation(in CoopNetworkSimulationProfile)` + `SimulatedPacketsDropped` routing live NGO snapshot/input/command frames through zero-GC `CoopNetworkConditionQueue`s and augmenting `TryGetPeerRttMs` when enabled.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopNetworkBootstrap.cs` *(updated for Bucket C)*
  - Added serialized Bucket C simulator config + `ConfigureNetworkSimulation(in CoopNetworkSimulationProfile)` propagated on `StartCoopHost`/`StartCoopClient`.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopMppmSessionBootstrapper.cs` *(new — Bucket C MPPM)*
  - Reflection-based `Unity.Multiplayer.Playmode.CurrentPlayer` role/tag auto-start (`Host` / `VirtualClient` retry-backoff), `[F9]` Host start, `[F10]` live `130 ms / 2%` Network Simulator toggle, `[F11]` 4 Hz Bucket C live telemetry HUD (`OnGUI`).
- `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs` *(updated)*
  - Added `CoopRemotePlayerManager` and `CoopMppmSessionBootstrapper` components to `CoopZombieMatchController` GameObject during arena authoring.

### Automated Tests (`Bucket A` + `Bucket B` + `Bucket C`)
- `Assets/LastSignal/Scripts/Tests/CoopZombies/CoopRemotePlayerInterpolationTests.cs` *(new — 8 Pure C# Domain tests including `CoopNetworkConditionQueue` tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombies/S024_Remote_Player_3P_Interpolation_VerificationTests.cs` *(new — 4 Pure C# compliance tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesEditor/CoopRemotePlayerPresenterEditModeTests.cs` *(new — 5 EditMode tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopRemotePlayerSyncMppmTests.cs` *(new — 4 PlayMode tests including `#if LS_HAS_NGO` live Host+Client replication test)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopRemotePlayerBucketC4PStressTests.cs` *(new — 3 live 4-Player NGO + `150 ms` RTT / `2%` loss stress, escrow idempotency, and mid-match disconnect tests + `S024_BucketC_4P_Telemetry.json` receipt)*

---

## 2. 11B Player Snapshot & 42B Input Binary Bit Layouts

### 11-Byte `PlayerSnapshotEntry` (`CoopSnapshotCodec.PlayerStrideBytes = 11`)
| Offset | Size | Field | Bit / Encoding Specification |
|---:|---:|---|---|
| `0` | `1 B` | `slotAndExt` | Bits `0..2`: `Slot` (`1..4`) · Bits `3..4`: `OverclockTier` (`0..3`) · Bit `5`: `Bleeding` · Bit `6`: `Flashlight` · Bit `7`: `Reloading` |
| `1..2` | `2 B` | `PosX` | Little-endian `int16` `QuantizedPosition16` (`±160.0 m`) |
| `3..4` | `2 B` | `PosY` | Little-endian `int16` `QuantizedPosition16` (`±64.0 m`) |
| `5..6` | `2 B` | `PosZ` | Little-endian `int16` `QuantizedPosition16` (`±160.0 m`) |
| `7` | `1 B` | `YawDeg` | `uint8` quantized (`0..360°`) |
| `8` | `1 B` | `PitchDeg` | `uint8` quantized (`-90..+90°`) |
| `9` | `1 B` | `packedFlags` | Bits `0..1`: `Stance` (`0=Standing, 1=Sprinting, 2=Crouching, 3=Airborne`) · Bits `2..4`: `WeaponIndex` (`0..6`) · Bit `5`: `IsDowned` (`Downed+Airborne => IsDead`) · Bit `6`: `HasAckInputTick` · Bit `7`: `IsAiming` (`Ads`) |
| `10` | `1 B` | `AckInputTickLow` | Low `8` bits of Host-acked client input tick (`0` if `!HasAckInputTick`) |

### 42-Byte Redundant Movement + Presentation Input Packet (`CoopMovementInputPacketCodec.MaxPacketBytes = 42`)
- **Header (`6 B`):** Magic `'L'` (`0x4C`), `'I'` (`0x49`), `ProtocolVersion` (`1`), `PlayerSlot` (`1..4`), `FrameCount` (`1..3`), Reserved (`0`).
- **Frame Stride (`12 B` × up to `3` frames = `36 B`):**
  - `0..3` (`4 B`, `uint32` LE): `Tick`
  - `4..5` (`2 × 1 B`, `sbyte`): `MoveX`, `MoveZ` (`-1..+1`)
  - `6..7` (`2 B`, `uint16` LE): `YawDeg`
  - `8..9` (`2 B`, `int16` LE): `PitchDeg`
  - `10` (`1 B`): `CoopMovementInputFlags` (`Sprint`, `Jump`, `Aiming`, `Downed`, `HasOverdrive`, `HasPowerSurge`, `IsBandaging`)
  - `11` (`1 B`, `PresentationMeta`): Bits `0..2`: `WeaponIndex` (`0..6`) · Bits `3..4`: `OverclockTier` (`0..3`) · Bit `5`: `IsFlashlightOn` · Bit `6`: `IsReloading` · Bit `7`: `IsCrouching`

---

## 3. Owner Verification Commands (`OWNER_VERIFICATION_PENDING`)

### Bucket A — Offline Static Audits & .NET 9 Domain Suite
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false
```

### Bucket B — Unity `6000.5.0f1` Arena Regen, EditMode & PlayMode (Run with Unity Editor Closed)
```bash
mkdir -p Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "/Users/burakcoskun/Last Signal" -executeMethod LastSignal.CoopZombies.Editor.CoopZombiesArenaAuthoringMenu.BuildPlayableArena -logFile Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_ArenaRegen.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform EditMode -assemblyNames "LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests" -testResults Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_EditMode.xml -logFile Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_EditMode.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopRemotePlayerSyncMppmTests" -testResults Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_PlayMode_S024Only.xml -logFile Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_PlayMode_S024Only.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testResults Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_PlayMode_Full.xml -logFile Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_PlayMode_Full.log
```

### Bucket C — Automated 4P Live NGO + Network Simulator Stress Suite & Interactive MPPM Walkthrough
```bash
# 1. Domain re-check including CoopNetworkConditionQueue tests (< 2s)
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false

# 2. Arena Regen to attach CoopMppmSessionBootstrapper to CZ_Arena_AshCreek.unity
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "/Users/burakcoskun/Last Signal" -executeMethod LastSignal.CoopZombies.Editor.CoopZombiesArenaAuthoringMenu.BuildPlayableArena -logFile Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_BucketC_ArenaRegen.log

# 3. Bucket C 4-Player Live NGO + 150ms RTT / 2% Loss Stress Suite (writes S024_BucketC_4P_Telemetry.json)
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopRemotePlayerBucketC4PStressTests" -testResults Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_BucketC_4P_Stress.xml -logFile Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_BucketC_4P_Stress.log
```

1. Open `/Users/burakcoskun/Last Signal` in Unity `6000.5.0f1` Editor (`Window > Multiplayer > Multiplayer Play Mode`) with `Main Editor` (tag `Host` + `NetSim`, or press **`[F9]`** Host / **`[F10]`** `130 ms` RTT & `2%` Loss Simulator / **`[F11]`** Telemetry HUD in Play Mode) + `3 Virtual Players` (auto-join as Clients).
2. Open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`, enter Play Mode, move, crouch, ADS, reload, cycle weapons (`1–7`), upgrade Overclock Tier `1–3`, toggle flashlights (`T`), and fire across clients:
   - Verify remote 3P puppets interpolate smoothly (`100 ms` delay) with shortest-arc yaw wraparound and upper-body aim pitch.
   - Verify all 7 weapons swap on Layer `0` with shadows + Overclock `MaterialPropertyBlock` tints, volumetric teammate flashlight cones track aim pitch, and 3P muzzle flashes appear on shots.
   - Verify `Reduced Gore` parity (bleeding amber pulse vs crimson) and combined bandwidth `<= 80 KB/s` with `0` Console exceptions/warnings.
