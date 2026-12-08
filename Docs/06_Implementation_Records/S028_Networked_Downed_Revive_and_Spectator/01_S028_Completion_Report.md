# S028 — Completion Report & Verification Evidence Ledger

- **Sprint:** `S028` — Networked 45s Downed State, 15s+10s Perk Decay, 4s/2s Revive & Spectator (`D055–D056`, Gate `G2`)
- **Final Status:** **`COMPLETED`** (`0` open `S0` S028 blockers, `S029` unlocked)
- **Completion Date:** `2026-12-08`
- **Traceability:** `REQ-SUR-001`, `REQ-VIS-004`, `REQ-INT-001`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Work Package Sign-Off (`WP-01` – `WP-06`)

| WP | Scope | Status | Verification Proof |
|---|---|---|---|
| **WP-01** | Sync `PlayerVitalState` (`Alive`/`Downed`/`DeadSpectator`) & `DownedRemainingSeconds` | `DONE` | `CoopEconomyEscrow.cs` (`PlayerVitalState`, `PlayerMatchLedger.VitalState`, `DownedRemainingSeconds`, `IsInDownedGraceWindow`, `ApplyAuthoritativeVitalMirror`), `CoopReviveDomain.cs` (`CoopPlayerVitalReplicatedSlot`, `CoopReviveDomain`), `CoopReviveNetworkController.cs` (`SquadVitalsState`), `S028_WP01_WP03_FourPlayer_DownedVitalState_And_15sGrace_10sPerkDecay_ReplicatesToAllClients` |
| **WP-02** | Enforce Bleedout Timer Pause While Teammate Actively Holds Revive (`E`) | `DONE` | `CoopEconomyEscrow.cs` (`AdvanceDownedDecay(float, bool)`), `CoopReviveDomain.cs` (`SetReviveHold`, `Tick`), `CoopReviveNetworkController.cs` (`SetReviveHoldRpc`), `CoopInteractionSensor.cs`, `CoopRemotePlayerPresenter.cs` (`CoopDownedTeammateInteractable`), `CoopPlayerController.cs`, `S028_WP02_BleedoutTimerPauses_WhileTeammateHoldsReviveAt43Seconds`, `S028_WP02_SUR_T04_ReviveAt43s_PausesBleedout_CompletesIn4sAnd2sFieldMedic_With150SpAndInvuln` |
| **WP-03** | Sync `15s` Grace + `10s` LIFO Perk Decay Removal to HUD & `PlayerMatchLedger` | `DONE` | `CoopEconomyEscrow.cs` (`AdvanceDownedDecay`, `TickDownedStateWithLossCount`, `CompleteRevive`), `CoopReviveDomain.cs` (`VanguardRig` decay clamping to `100 HP`, fresh grace reset on second down), `CoopZombiesHud.cs` (zero-GC `[GRACE]` / `[PERK DECAY]` / `[PAUSED]` + Squad Vitals strip), `S028_WP01_WP03_AdvanceDownedDecay_Enforces15sGrace_10sLifoDecay_And45sDeadSpectator`, `S028_WP03_VanguardRigDecay_ClampsRevivedMaxHpTo100_AndResetsDecayCounterForSecondDown` |
| **WP-04** | Implement Multi-Reviver Arbitration (`1.25x` Cap, `FieldMedic` `2.0s`, `1.5s` Invuln) & Single `+150 SP` Payout | `DONE` | `CoopReviveDomain.cs` (`ComputeEffectiveReviveDurationSeconds`, `PrimaryReviverSlot` inheritance, single `CommandId` `+150 SP`), `CoopReviveNetworkController.cs` (`<= 2.75m` range guard, disconnect handoff), `S028_WP04_MultiReviverArbitration_FieldMedic2s_Cap125x_Single150SpPayout_AndPrimaryHandoff`, `S028_WP04_MultiReviverArbitration_RejectsOutOfRange_Single150SpPayout_AndDisconnectHandoff` |
| **WP-05** | Implement Spectator Orbit/Teammate-Follow Camera & Intermission `M9` Respawn (`500 SP` Floor) | `DONE` | `CoopReviveDomain.cs` (`CoopSpectatorTargetSelector`, `HandleIntermissionRespawn`), `CoopEconomyEscrow.cs` (`RespawnDeadSpectatorsOnIntermission`), `CoopWeaponLoadoutDomain.cs` (`ResetToStarter`), `CoopSpectatorCamera.cs` (`TeammateFollow` / `FreeOrbit`, `SphereCastNonAlloc` clamp), `CoopPlayerController.cs` (`EnterSpectatorMode`, `ExitSpectatorAndRespawn`), `CoopZombieMatchController.cs` (`RespawnSpectatorsOnIntermission`), `S028_WP05_SpectatorTargetSelector_AndIntermissionRespawn_500SpFloor_M9Starter`, `S028_WP05_SUR_T05_BleedoutEntersSpectatorCamera_CyclesTargets_AndRespawnsOnIntermissionWithM9` |
| **WP-06** | Verify `SquadWipe` Trigger Immediately When All Living Players Are Downed/Dead & Solo Parity | `DONE` | `CoopReviveDomain.cs` (`EvaluateSquadWipe`, `ClearOutgoingReviveHoldsBy`), `CoopReviveNetworkController.cs` (`HandleServerClientDisconnected`, `HandleSlotDisconnected`), `CoopZombieMatchController.cs`, `S028_WP06_ImmediateSquadWipe_WhenLastLivingDownedWhileReviving_DisconnectWipe_AndSoloParity`, `S028_WP06_ImmediateSquadWipe_LastLivingDownedWhileReviving_DisconnectWipe_AndSoloParity`, `S028_SoloLoopbackParity_SelfRevive_PausesBleedout_AndWipesAtZeroCharges` |

---

## 2. Multi-Bucket Verification Evidence Ledger (`REQ-GOV-001`)

| Bucket | Command / Suite | Result | Evidence Artifact |
|---|---|---|---|
| **Bucket A** | `python3 Tools/cz-s001-verify.py static-audit` | **`PASS_STATIC_AUDIT`** (`26` domain files, `0` issues) | CLI output |
| **Bucket A** | `python3 Tools/cz-s002-verify.py static-audit` | **`PASS_S002_STATIC_AUDIT`** (`77` runtime + `14` editor files, `0` issues) | CLI output |
| **Bucket A** | `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` | **`261/261 PASS`** (`0` failed, `0` skipped) | CLI output |
| **Bucket B** | Unity `6000.5.0f1` EditMode (`S028_Networked_Downed_Revive_and_Spectator_VerificationTests`) | **`10/10 PASS`** (`0` compile errors, `0` warnings in `LastSignal.*`) | [S028_EditMode.xml](Evidence/S028_EditMode.xml) |
| **Bucket B** | Unity `6000.5.0f1` PlayMode (`CoopReviveMppmTests`) | **`7/7 PASS`** (`0` failed) | [S028_PlayMode.xml](Evidence/S028_PlayMode.xml) |
| **Bucket C** | Unity 4P Live NGO `130 ms` RTT / `12 ms` Jitter / `2%` Loss (`CoopReviveMppmTests`) | **`PASS`** (`3.2911 KB/s <= 80.0 KB/s`, `4` players, `2` RPCs, `1` revive completed, `1` spectator respawn, `zeroNegativeBalances: true`) | [S028_BucketC_4P_Telemetry.json](Evidence/S028_BucketC_4P_Telemetry.json) |
| **Bucket D** | Windows DX11/DX12 Standalone Profiler | Deferred to `S054` / `S064` (`ADR-012`) | — |
