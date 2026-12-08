# S028 — Implementation Handoff & Verification Receipt

- **Sprint:** `S028` — Networked 45s Downed State, 15s+10s Perk Decay, 4s/2s Revive & Spectator (`D055–D056`, Gate `G2`)
- **Status:** `COMPLETED` *(Bucket A `261/261` + EditMode S028 `10/10` + PlayMode/Bucket C 4P NGO `7/7` @ `3.29 KB/s` PASS; see [01_S028_Completion_Report.md](01_S028_Completion_Report.md))*
- **Traceability:** `REQ-SUR-001`, `REQ-VIS-004`, `REQ-INT-001`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Delivered Work Packages (`WP-01` – `WP-06`)

| WP | Scope | Implemented Deliverables |
|---|---|---|
| **WP-01** | Sync `PlayerVitalState` (`Alive`/`Downed`/`DeadSpectator`) & `DownedRemainingSeconds` | `CoopEconomyEscrow.cs` (`PlayerVitalState`, `PlayerMatchLedger.VitalState`, `DownedRemainingSeconds`, `IsInDownedGraceWindow`, `ApplyAuthoritativeVitalMirror`), `CoopReviveDomain.cs` (`CoopPlayerVitalReplicatedSlot`, `CoopReviveDomain`), `CoopReviveNetworkController.cs` (`NetworkVariable<CoopSquadVitalsNetState> SquadVitalsState`). |
| **WP-02** | Enforce Bleedout Timer Pause While Teammate Actively Holds Revive (`E`) | `CoopEconomyEscrow.cs` (`AdvanceDownedDecay(dt, isBeingRevived)`), `CoopReviveDomain.cs` (`SetReviveHold`, `Tick`), `CoopReviveNetworkController.cs` (`SetReviveHoldRpc(int targetSlot, bool isHolding)`), `CoopInteractionSensor.cs`, `CoopRemotePlayerPresenter.cs` (`CoopDownedTeammateInteractable` + trigger collider), `CoopPlayerController.cs` (downed `M9` fallback sidearm + crawl hip-fire). |
| **WP-03** | Sync `15s` Grace + `10s` LIFO Perk Decay Removal to HUD & `PlayerMatchLedger` | `CoopEconomyEscrow.cs` (`AdvanceDownedDecay`, `TickDownedStateWithLossCount`, `CompleteRevive`), `CoopReviveDomain.cs` (`PerkDecayed` event, `VanguardRig` decay HP clamping to `100 HP`, fresh grace reset on subsequent down), `CoopZombiesHud.cs` (zero-GC dirty-checked `[GRACE]` / `[PERK DECAY]` / `[PAUSED]` badge + Squad Vitals strip). |
| **WP-04** | Multi-Reviver Arbitration (`1.25x` Cap, `FieldMedic` `2.0s`, `1.5s` Invuln) & Single `+150 SP` Payout | `CoopReviveDomain.cs` (`ComputeEffectiveReviveDurationSeconds`, `PrimaryReviverSlot` inheritance on release/disconnect/down, single `CommandId` `+150 SP` payout), `CoopReviveNetworkController.cs` (range guard `<= 2.75m`, disconnect handoff, `CoopEconomyNetworkAdapter` publish). |
| **WP-05** | Spectator Orbit / Teammate-Follow Camera & Intermission `M9` Respawn (`500 SP` Floor) | `CoopReviveDomain.cs` (`CoopSpectatorTargetSelector`, `HandleIntermissionRespawn`), `CoopEconomyEscrow.cs` (`RespawnDeadSpectatorsOnIntermission`), `CoopWeaponLoadoutDomain.cs` (`ResetToStarter`), `CoopSpectatorCamera.cs` (`TeammateFollow` / `FreeOrbit`, New Input System cycling, `SphereCastNonAlloc` collision clamp), `CoopPlayerController.cs` (`EnterSpectatorMode`, `ExitSpectatorAndRespawn`), `CoopZombieMatchController.cs` (`RespawnSpectatorsOnIntermission`). |
| **WP-06** | Immediate `SquadWipe` When All Living Players Downed/Dead + 4P MPPM & Solo Parity | `CoopReviveDomain.cs` (`EvaluateSquadWipe`, `ClearOutgoingReviveHoldsBy` on down/disconnect), `CoopReviveNetworkController.cs` (`HandleServerClientDisconnected`, `HandleSlotDisconnected`), `CoopZombieMatchController.cs` (authoritative wipe & AI living-target fallback), `S028_Networked_Downed_Revive_and_Spectator_VerificationTests.cs` (`10` tests), `CoopReviveMppmTests.cs` (`7` PlayMode/MPPM tests). |

---

## 2. Authoritative C# Contract & Prefab Wiring

- `LastSignal.CoopZombies.Domain.PlayerMatchLedger` (`CoopEconomyEscrow.cs`):
  - `public int AdvanceDownedDecay(float deltaSeconds, bool isBeingRevived)`
  - `public PlayerVitalState VitalState` (`Alive`, `Downed`, `DeadSpectator`)
- `LastSignal.CoopZombies.Runtime.CoopReviveNetworkController : NetworkBehaviour` (`CoopReviveNetworkController.cs`):
  - `[Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)] public void SetReviveHoldRpc(int targetSlot, bool isHolding, RpcParams rpcParams = default)`
  - `public readonly NetworkVariable<CoopSquadVitalsNetState> SquadVitalsState`
- `LastSignal.CoopZombies.Runtime.CoopSpectatorCamera : MonoBehaviour` (`CoopSpectatorCamera.cs`):
  - `Activate(...)`, `Deactivate()`, `CycleNextTarget()`, `CyclePreviousTarget()`, `ToggleOrbitMode()`, `StepCamera(float dt, bool allowInput = true)`
- Prefab & Authoring:
  - `Assets/LastSignal/Prefabs/CoopZombies/Network/PF_Net_CoopPlayer.prefab` stamped with `CoopReviveNetworkController` (`guid: d3a9f72e4c814b6e91a5d2e7c3f840b2`).
  - `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS019NetcodeBootstrapAuthoringMenu.cs` updated to attach & validate `CoopReviveNetworkController`.

---

## 3. Pending Owner Verification (Buckets A, B, C)

- [x] **Bucket A:** `python3 Tools/cz-s001-verify.py static-audit` → `PASS_STATIC_AUDIT` (`26` domain files, `0` issues)
- [x] **Bucket A:** `python3 Tools/cz-s002-verify.py static-audit` → `PASS_S002_STATIC_AUDIT` (`77` runtime + `14` editor files, `0` issues)
- [x] **Bucket A:** `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` → `261/261 PASS` (`0` failed)
- [x] **Bucket B:** Unity `6000.5.0f1` Editor compile (`0` errors, `0` warnings in `LastSignal.*`) + EditMode `S028_Networked_Downed_Revive_and_Spectator_VerificationTests` → `10/10 PASS`
- [x] **Bucket B/C:** Unity PlayMode & 4P NGO MPPM `CoopReviveMppmTests` (`7/7 PASS`, `3.2911 KB/s <= 80 KB/s`, `Evidence/S028_BucketC_4P_Telemetry.json`)
