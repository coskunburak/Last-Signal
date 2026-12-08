# S025 — Implementation Handoff & Verification Receipt

- **Sprint:** `S025` — Remote Zombie Interpolation (`<=40` Active), `AnimState` & `DismemberMask` Sync (`D049–D050`, Gate `G2`)
- **Status:** `OWNER_VERIFICATION_PENDING` *(Bucket A static audits passed `0` issues; .NET 9, EditMode, PlayMode & Bucket C commands queued below for owner execution)*
- **Traceability:** `REQ-AI-001`, `REQ-CMB-002`, `REQ-NET-001`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Delivered Work Packages (`WP-01` – `WP-06`)

| WP | Scope | Implemented Deliverables |
|---|---|---|
| **WP-01** | Strip/Disable `NavMeshAgent` & Host AI Scripts on Non-Server Clients | `CoopRemoteZombiePuppet.StripHostAiComponents(...)` removes `NavMeshAgent`, `NavMeshObstacle`, `CoopZombieAgent`, `CoopArchetypeBehaviors`, `CoopSignalHuskBossController`, `CoopZombieHitbox`, `ICoopZombieDriver*`, `ICoopDismembermentBridge`, `ICoopAuditoryMemoryBridge`, `AudioListener`, `Collider`, `Rigidbody`, and legacy AI components; `CoopZombieAgent.SetHostAuthority(false)` disables AI behaviours; `CoopZombieMatchController` clears host agents when switching to non-host client. |
| **WP-02** | Pre-Warmed 40-Zombie Client Puppet Pool (`0 B` Spawn/Despawn) | `CoopZombiePoolTracker` (Pure C# fixed-capacity `40` slot table, free stack, zero-alloc `Span<int>` sweep & deterministic eviction) + `CoopZombiePoolManager` (`Prewarm(40)`, `IngestZombieSnapshotBatch`, `MissingSnapshotDespawnGraceTicks = 9`, `DeadCorpseHoldSeconds = 1.25`). |
| **WP-03** | Smooth `100 ms` Interpolation of Quantized Position & Yaw | `ZombieSnapshotEntry`, `CoopSnapshotCodec.TryEncodeZombieEntry12B` / `TryDecodeZombieEntry12B`, `CoopRemoteZombieInterpolationBuffer` (`100 ms` delay, shortest-arc yaw wraparound, `> 8.0 m` teleport snap, `<= 150 ms` bounded extrapolation). |
| **WP-04** | 9-State `ZombieAnimState` & 6-Archetype Visual Variants | `CoopRemoteZombiePuppet` maps all 9 `ZombieAnimState` values (`Idle`, `Walk`, `Run`, `Attack`, `Stagger`, `Crawl`, `Dead`, `TearBarricade`, `SpecialTelegraph`) on Animator + articulated procedural fallback rig; supports all 6 archetypes (`Shambler`, `Runner`, `Howler` throat glow + telegraph pulse, `ArmoredRiot` vest plate, `Stalker` cyan eye glint, `SignalHusk` 1.35x scale + shoulder nodules) via `CoopPolygonThemeCatalog` + `MaterialPropertyBlock`. |
| **WP-05** | `DismemberMask` Bit Transitions -> Head-Pop / Crawler Mesh & ReducedGore Parity | `ZombieDismemberTransition.Evaluate(...)` enforces monotonic bitmask transitions, Head-Pop detection, Crawler conversion (blocked for `SignalHusk`), `CoopSeveredLimbPool` chunk spawning, 5 Layer-2 gore stump caps, `LateUpdate` skeletal bone collapse, and `CoopGoreSettings` `ReducedGore` parity (hides gore stumps/chunks while keeping Crawler gameplay state intact). Wired end-to-end with `CoopWeaponNetworkBridge.BroadcastHostLimbSever(...)` and `LimbSeverReceived`. |
| **WP-06** | Verification Suites & MPPM Telemetry | Pure C# Domain tests (`S025_Remote_Zombie_40_Interpolation_and_Gore_Sync_VerificationTests`, `CoopRemoteZombieInterpolationTests`), EditMode tests (`CoopRemoteZombiePuppetEditModeTests`), PlayMode MPPM tests (`CoopRemoteZombieSyncMppmTests`), Bucket C 4P 150ms/2% stress suite (`CoopRemoteZombieBucketC4PStressTests`), `[F11]` HUD remote zombie telemetry in `CoopMppmSessionBootstrapper`, and `CoopZombiesArenaAuthoringMenu` scene authoring wiring. |

---

## 2. Authoritative C# Contract Verification

- `LastSignal.CoopZombies.Domain.ZombieSnapshotEntry` (`NetcodeProtocol.cs`)
- `LastSignal.CoopZombies.Runtime.CoopRemoteZombiePuppet : MonoBehaviour` (`CoopRemoteZombiePuppet.cs`):
  ```csharp
  public void ApplySnapshot(in ZombieSnapshotEntry entry, bool reducedGore)
  ```
- `LastSignal.CoopZombies.Runtime.CoopZombiePoolManager : MonoBehaviour` (`CoopZombiePoolManager.cs`)

---

## 3. Verification Commands (Owner Execution)

### Bucket A — Offline Static Audits & Pure C# Domain (`.NET 9`)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false
```

### Bucket B — Unity `6000.5.0f1` Arena Regen, EditMode & PlayMode (Close Unity Editor First)
```bash
mkdir -p Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "/Users/burakcoskun/Last Signal" -executeMethod LastSignal.CoopZombies.Editor.CoopZombiesArenaAuthoringMenu.BuildPlayableArena -logFile Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_ArenaRegen.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform EditMode -assemblyNames "LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests" -testResults Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_EditMode.xml -logFile Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_EditMode.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopRemoteZombieSyncMppmTests" -testResults Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_PlayMode_S025Only.xml -logFile Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_PlayMode_S025Only.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testResults Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_PlayMode_Full.xml -logFile Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_PlayMode_Full.log
```

### Bucket C — Automated 4P Live NGO + 150ms RTT / 2% Loss Stress Suite
```bash
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopRemoteZombieBucketC4PStressTests" -testResults Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_BucketC_4P_Stress.xml -logFile Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_BucketC_4P_Stress.log
```
