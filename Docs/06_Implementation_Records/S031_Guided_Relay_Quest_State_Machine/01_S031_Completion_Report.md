# S031 — Completion Report & Verification Evidence Ledger

- **Sprint:** `S031` — Guided 3-Step Relay Quest State Machine (Power -> 3x 20s Node Defenses) (`D061–D062`, Gate `G3`)
- **Final Status:** **`COMPLETED`** (`0` open `S0` blockers; Bucket A + Bucket B verified, Bucket C MPPM 4P interactive observation logged `OWNER_PENDING`)
- **Completion Date:** `2026-12-08`
- **BalanceCatalog Checksum (SHA-256):** `44e7605c3d01c1cbe653198a2b40fcfe6887ea548f16fcec113ff33e6b7416d5`
- **Traceability:** `REQ-VIS-002`, `ADR-001`, `ADR-002`, `ADR-006`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Work Package Sign-Off (`WP-01` – `WP-06`)

| WP | Scope | Status | Code & Test Deliverables |
|---|---|---|---|
| **WP-01** | Pure C# `CoopRelayQuestDomain`, `BalanceCatalog` S031 constants & `.NET 9` unit tests | `DONE` | `CoopRelayQuestDomain.cs`, `BalanceCatalog.cs` (`Q:...` checksum synced), `CoopEconomyEscrow.cs` (`RelayQuestStep`), `14_Balance_Catalog_BL_CZ.md`, `CoopRelayQuestDomainTests.cs`, `S031_Guided_Relay_Quest_State_Machine_VerificationTests.cs` |
| **WP-02** | `CoopRelayNodeInteractable` with 8.0m ring progress & 8.0s solo pause grace (`-3%/s` decay thereafter) | `DONE` | `CoopRelayNodeInteractable.cs` (`MaterialPropertyBlock`, pre-allocated 48-seg `LineRenderer`, `RequiresPower` / `AlreadyOwned`), `CoopRelayQuestController.cs` |
| **WP-03** | Scale defense speed (`+15%`/extra living teammate), award `+500 SP / +25 Salvage` per node & gate `CoopExfilRadio` | `DONE` | `CoopRelayQuestController.cs` (`NetworkVariable` + NGO 2.x `[Rpc(SendTo.Server)]`), `CoopZombieMatchController.cs` (`AwardRelayNodeCompletionReward`, `TryStartExfil` gate), `CoopExfilRadio.cs` |
| **WP-04** | Diegetic Cyan Sky-Beam VFX (`#38BDF8`), `CoopPolygonThemeCatalog` slots & HUD 1-line Objective Tracker | `DONE` | `CoopPolygonThemeCatalog.cs` (`RelayNodePrefab`, `RelaySkyBeamMaterial`, `RelayRingMaterial`), `CoopZombiesHud.cs` (dirty-checked `StringBuilder` 1-line objective tracker), `CoopProfilerMarkers.cs` |
| **WP-05** | Shared squad progress survives initiator downed/bleedout & Unity scene authoring (`CZ_Arena_AshCreek.unity`) | `DONE` | `CoopS031RelayAuthoringMenu.cs` (`LP_RelayNodeChassis.mat`, `LP_RelaySkyBeam.mat`, `LP_RelayDefenseRing.mat`, `PF_RelayNode.prefab`, `RelayNode_0..2`), `CoopZombiesArenaAuthoringMenu.cs`, `SquadRelayProgress_SurvivesInitiatorDownedAndBleedout` (`PASS`) |
| **WP-06** | Full Step 1–2 completion & Exfil gate verification across Bucket A + Bucket B | `DONE` | `CoopRelayAndExfilSoloPlayModeTests.cs` (`3/3 PASS`), `LastSignal.CoopZombies.Tests` (`289/289 PASS`), `CzDomainVerify` (`289/289 PASS`) |

---

## 2. Multi-Bucket Verification Evidence Ledger (`REQ-GOV-001`)

| Bucket | Command / Suite | Status | Empirical Result | Evidence Artifact |
|---|---|---|---|---|
| **Bucket A** | `python3 Tools/cz-s001-verify.py static-audit` | **`PASS_STATIC_AUDIT`** | `29` domain files checked, `0` issues | CLI output |
| **Bucket A** | `python3 Tools/cz-s002-verify.py static-audit` | **`PASS_S002_STATIC_AUDIT`** | `81` runtime + `15` editor files checked, `0` issues (`activeInputHandler: 1`, `URP 17.5.0`) | CLI output |
| **Bucket A** | `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --no-build --nologo` | **`289/289 PASS`** | `289` passed, `0` failed, `0` skipped (`284 ms`) | CLI output |
| **Bucket B** | Unity `6000.5.0f1` Authoring (`CoopS031RelayAuthoringMenu.BuildAndValidateS031RelayQuest`) | **`PASS`** | `0` compile errors, `0` warnings; `PF_RelayNode.prefab`, 3 URP materials, catalog bindings & `CZ_Arena_AshCreek.unity` validated | `/tmp/s031_authoring.log` |
| **Bucket B** | Unity `6000.5.0f1` EditMode (`LastSignal.CoopZombies.Tests`) | **`289/289 PASS`** | `289` passed, `0` failed, `0` skipped (`0.335s`) | [S031_EditMode.xml](Evidence/S031_EditMode.xml) |
| **Bucket B** | Unity `6000.5.0f1` PlayMode (`CoopRelayAndExfilSoloPlayModeTests`) | **`3/3 PASS`** | `3` passed, `0` failed, `0` skipped (`0.795s`) | [S031_PlayMode.xml](Evidence/S031_PlayMode.xml) |
| **Bucket C** | Interactive Unity 6 MPPM 4P (`100–150 ms` RTT, `2%` Loss) | `OWNER_PENDING` | Interactive 4P live session observation pending Owner sign-off (`REQ-GOV-001`) | — |
| **Bucket D** | Windows DX11/DX12 Standalone Profiler | `DEFERRED_G4` | Deferred to `S054` / `S064` (`ADR-012`) | — |
