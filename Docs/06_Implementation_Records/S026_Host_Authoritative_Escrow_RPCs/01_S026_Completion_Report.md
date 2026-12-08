# S026 — Completion Report & Verification Evidence Ledger

- **Sprint:** `S026` — Host-Authoritative CoopEconomyEscrow RPCs & CommandId Idempotency Lock (`D051–D052`, Gate `G2`)
- **Final Status:** **`COMPLETED`** (`0` open `S0` S026 blockers, `S027` unlocked)
- **Completion Date:** `2026-12-07`
- **Traceability:** `ADR-011`, `REQ-ECO-001`, `REQ-DAT-002`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-012`, `D-001`, `D-002`

---

## 1. Work Package Sign-Off (`WP-01` – `WP-06`)

| WP | Scope | Status | Verification Proof |
|---|---|---|---|
| **WP-01** | Monotonic Client `CommandId` Generator per `PlayerSlot` | `DONE` | `CoopIdentifiers.cs` (`CommandId.IsValid`, `CommandId.TryCreate`, `CoopCommandIdGenerator`, `CoopEconomyTargetId`), `CommandIdGenerator_EmitsStrictlyMonotonicSequencesPerSlot_AndSupportsAdvanceAndReset`, `CommandId_TryCreate_HandlesBoundaryAndMalformedInputsWithoutThrowing` |
| **WP-02** | Route All SP/Salvage Mutations Exclusively Through Host `CoopEconomyEscrow` | `DONE` | `CoopEconomyNetworkAdapter.cs` (`SubmitTransactionRpc(CommandId, byte, int, RpcParams)`), `CoopZombieMatchController.cs` (`ExecuteAuthoritativeEconomyAction`, `NextHostCommandId`, remote-client non-mutation guard), `CoopZoneDoor.cs`, `CoopWeaponNetworkBridge.cs`, `CoopS019NetcodeBootstrapAuthoringMenu.cs` |
| **WP-03** | Replicate Authoritative SP & Salvage Ledgers via `NetworkVariable` / Delta RPC | `DONE` | `CoopEconomyEscrow.cs` (`CoopReplicatedPlayerLedger`, `ApplyAuthoritativeLedgerSnapshot`), `CoopTransportProtocol.cs` (`EconomyTransactionRequest`, `EconomyTransactionReceipt`, `EconomyLedgerSync`), `CoopEconomyNetworkAdapter.cs` (`NetworkVariable<CoopEconomyLedgerNetState>`), `AuthoritativeLedgerSnapshot_RoundTripsViaBinaryCodec_AndRejectsStaleRevisionsOnClient`, `S026_CommandIdAndLedgerNetState_SerializeRoundTripViaNgoFastBuffers` |
| **WP-04** | Reject Duplicate `CommandId`s with `TransactionStatus.DuplicateCommand` | `DONE` | `TransactionStatus.DuplicateCommand`, `CoopEconomyEscrow.TryValidateCommand` + `TotalDuplicateCommandsRejected`, `S026_EscrowIdempotency_RejectsDuplicateCommand`, `AllEscrowTransactions_RejectDuplicateCommandWithDuplicateCommandStatus_AndRejectNonPositiveSequence`, `S026_WP01_WP04_DuplicateCommandReplay_And_SpoofedSlot_ZeroDoubleSpend_Live4PNgo` |
| **WP-05** | Automated 4-Client Simultaneous Door/Box Race Test in MPPM | `DONE` | `Simultaneous4Client_DoorAndSupplyBoxRace_ChargesExactlyOneWinner_ZeroDoubleCharges`, `S026_WP05_Simultaneous4Client_ZoneDoorRace_OnlyOnePlayerCharged_Live4PNgo`, `S026_WP05_Simultaneous4Client_SupplyBoxRace_OnlyOneRollerCharged_And_DisconnectReleasesLock_Live4PNgo` |
| **WP-06** | Verify Zero Negative Balances & Zero Double-Charges | `DONE` | `CoopEconomyEscrow.ValidateZeroNegativeBalances()`, `SafeAddNonNegative`, `HighVolumeInterleavedTransactions_EnforceZeroNegativeBalancesAcrossAll4Slots`, `S026_WP03_WP06_AuthoritativeSpAndSalvageReplication_ZeroNegativeBalances_And_BandwidthCeiling_Live4PNgo` (`2.73 KB/s <= 80.0 KB/s`, `zeroNegativeBalances: true`) |

---

## 2. Multi-Bucket Verification Evidence Ledger (`REQ-GOV-001`)

| Bucket | Command / Suite | Result | Evidence Artifact |
|---|---|---|---|
| **Bucket A** | `python3 Tools/cz-s001-verify.py static-audit` | **`PASS_STATIC_AUDIT`** (`25` domain files, `0` issues) | CLI output |
| **Bucket A** | `python3 Tools/cz-s002-verify.py static-audit` | **`PASS_S002_STATIC_AUDIT`** (`74` runtime + `14` editor files, `0` issues) | CLI output |
| **Bucket A** | `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` | **`242/242 PASS`** (`0` failed, `0` skipped) | CLI output |
| **Bucket B** | Unity `6000.5.0f1` `CoopS019NetcodeBootstrapAuthoringMenu.BuildAndValidateS019Assets` | **`PASS`** (`0` compile errors, `0` warnings, 16 NetworkPrefabs validated) | [S026_PrefabStamp.log](Evidence/S026_PrefabStamp.log) |
| **Bucket B** | Unity EditMode (`LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests`) | **`285/285 PASS`** (`0` failed) | [S026_EditMode.xml](Evidence/S026_EditMode.xml) |
| **Bucket B** | Unity PlayMode S026 (`LastSignal.CoopZombies.PlayModeTests.CoopDoubleSpendMppmTests`) | **`5/5 PASS`** (`0` failed) | [S026_PlayMode_S026Only.xml](Evidence/S026_PlayMode_S026Only.xml) |
| **Bucket B** | Unity PlayMode Full Regression (`LastSignal.CoopZombies.PlayModeTests`) | **`133/134 PASS`** *(1 pre-existing non-S026 failure in `CoopMeleePlayModeTests.QuickMelee_SurvivingZombieAndAdjacentConeZombie_ReceiveEmergencyShoveStagger_WhileBossResists` caused by the pre-S026 `18:29` `CoopPlayerController.cs` standing eye-height update where the `1.35x` `SignalHusk` hitbox intersects closer to eye height than `PrimaryTank`)* | [S026_PlayMode_Full.xml](Evidence/S026_PlayMode_Full.xml), [S026_Melee_Rerun.xml](Evidence/S026_Melee_Rerun.xml) |
| **Bucket C** | Unity 4P Live NGO `150 ms` RTT / `15 ms` Jitter / `2%` Loss (`CoopDoubleSpendMppmTests`) | **`PASS`** (`2.7300 KB/s <= 80.0 KB/s`, `4` players, `9` committed / `2` overdraft rejected, `zeroNegativeBalances: true`) | [S026_BucketC_4P_Telemetry.json](Evidence/S026_BucketC_4P_Telemetry.json) |
| **Bucket D** | Windows DX11/DX12 Standalone Profiler | Deferred to `S054` / `S064` (`ADR-012`) | — |
