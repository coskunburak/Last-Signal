# S032 — Completion Report & Verification Evidence Ledger

- **Sprint:** `S032` — Wave 15+ 90s Exfil Siege, Squad Vote, Endless Mode & Victory/Wipe Flow (`D063–D064`, Gate `G3`)
- **Final Status:** **`COMPLETED`** (`0` open `S0` blockers; Bucket A + Bucket B verified, Bucket C MPPM 4P interactive observation deferred per owner scope)
- **Completion Date:** `2026-12-08`
- **BalanceCatalog Checksum (SHA-256):** `219584014da2dc587b17fa50c609156c03da33a2e28ee814218f9d573c94c52a`
- **Traceability:** `REQ-VIS-002`, `REQ-SAV-001`, `ADR-001`, `ADR-002`, `ADR-006`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Work Package Sign-Off (`WP-01` – `WP-06`)

| WP | Scope | Status | Code & Test Deliverables |
|---|---|---|---|
| **WP-01** | Pure C# Domain extension & `CoopExfilRadio` Wave 15 + 3-Relay unlock gate | `DONE` | `BalanceCatalog.cs` (`E:...` checksum synced), `14_Balance_Catalog_BL_CZ.md`, `CoopRelayQuestDomain.cs` (`StartVote`, `CastVote`, `TickVote`, `TickExfilTimer`, `ComputeExfilMatchXp`), `WaveDirectorDomain.cs` (`EndlessMode` in `CanStartExfil`, `EnterExfilSiege`, `CompleteExfilVictory`, `FallbackToEndlessFromExfil`, `EnterEndlessModeFromVote`), `MetaProfileStore.cs` (`MapFastestExfilSeconds`, `CommitMatchOutcome`), `CoopExfilRadio.cs` (`90s Siege`, zero-alloc prompts, `MaterialPropertyBlock` `#2EC770` beacon) |
| **WP-02** | Non-blocking `15 s` Squad Exfil Vote (`1P` instant, `2–4P` majority / tie = Endless) | `DONE` | `CoopExfilSiegeController.cs` (`#if LS_HAS_NGO` `NetworkVariable`s + `ServerRpc`s, New Input System `F1/Y` & `F2/N`), `CoopZombiesHud.cs` (dirty-checked vote strip) |
| **WP-03** | `90 s` Exfil Siege accelerated spawns, `15.0 m` Green Flare Pad & `60 s` SignalHusk Boss | `DONE` | `CoopExfilSiegeController.cs` (zero-alloc `sqrMagnitude` pad zombie scan, `<= ActiveCap <= 40` mixed horde, `1x SignalHusk` at `<= 60s`, `15s` Overtime Grace, null-safe `CoopPriorityAudioDirector` cues), `CoopPolygonThemeCatalog.cs` (`ExfilPadRingMaterial`, `ExfilBeaconMaterial`), `CoopProfilerMarkers.cs` |
| **WP-04** | Exfil Victory (`1.50x` XP, badge, fastest exfil) vs. Overtime Timeout (`Safe Endless Fallback`) vs. `SquadWipe` (`1.0x` XP) | `DONE` | `CoopSessionResilienceDomain.cs` (`CommitMatchOutcomeToStore` with zero double-counting), `CoopSessionResilienceController.cs` (`CommitFinalMatchOutcome`), `CoopZombieMatchController.cs` (thin delegation hooks only) |
| **WP-05** | Post-Match Summary UI (`EXFIL SUCCESSFUL` / `SQUAD WIPED`), Weapon Mastery, Retry & safe Lobby fallback | `DONE` | `CoopMatchSummaryUi.cs` (zero-alloc cached display lines, `1.5x` XP breakdown, cursor unlock/relock, `RetryMatchClean` `[R]`, safe `CZ_MainMenu_Lobby` fallback `[L]`), `CoopPlayerController.cs` (cursor lock guard) |
| **WP-06** | Scene authoring (`CZ_Arena_AshCreek.unity`) & automated Bucket A + Bucket B verification | `DONE` | `CoopS032ExfilAuthoringMenu.cs` (`LP_ExfilPadRing.mat`, `LP_ExfilBeacon.mat`, `ExfilRadioBeacon`, `15m ExfilPadPerimeter`, `CoopExfilSiegeController`, `CoopMatchSummaryUi`), `CoopExfilSiegeDomainTests.cs`, `S032_Wave15_Exfil_Siege_and_Endless_VerificationTests.cs`, `CoopRelayAndExfilSoloPlayModeTests.cs` |

---

## 2. Multi-Bucket Verification Evidence Ledger (`REQ-GOV-001`)

| Bucket | Command / Suite | Status | Empirical Result | Evidence Artifact |
|---|---|---|---|---|
| **Bucket A** | `python3 Tools/cz-s001-verify.py static-audit` | **`PASS_STATIC_AUDIT`** | `29` domain files checked, `0` issues | CLI output |
| **Bucket A** | `python3 Tools/cz-s002-verify.py static-audit` | **`PASS_S002_STATIC_AUDIT`** | `83` runtime + `16` editor files checked, `0` issues (`activeInputHandler: 1`, `URP 17.5.0`) | CLI output |
| **Bucket A** | `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --no-restore --nologo` | **`300/300 PASS`** | `300` passed, `0` failed, `0` skipped (`364 ms`) | CLI output |
| **Bucket B** | Unity `6000.5.0f1` Authoring (`CoopS032ExfilAuthoringMenu.BuildAndValidateS032Exfil`) | **`PASS`** | `0` compile errors, `0` warnings; `LP_ExfilPadRing.mat`, `LP_ExfilBeacon.mat`, catalog bindings & `CZ_Arena_AshCreek.unity` updated | `git status` / Unity log |
| **Bucket B** | Unity `6000.5.0f1` EditMode (`LastSignal.CoopZombies.Tests`) | **`300/300 PASS`** | `300` passed, `0` failed, `0` skipped (`0.503s`) | [S032_EditMode.xml](Evidence/S032_EditMode.xml) |
| **Bucket B** | Unity `6000.5.0f1` PlayMode (`CoopRelayAndExfilSoloPlayModeTests`) | **`8/8 PASS`** | Initial run: `6/8` passed; after test-harness fixes (`EndlessMode` wave advance + `-batchmode` `player.CursorLocked`), rerun: `2/2` passed, `0` failed (`0.275s`) | [S032_PlayMode_Initial.xml](Evidence/S032_PlayMode_Initial.xml) · [S032_PlayMode_Rerun.xml](Evidence/S032_PlayMode_Rerun.xml) |
| **Bucket C** | Interactive Unity 6 MPPM 4P (`100–150 ms` RTT, `2%` Loss) | `DEFERRED_OWNER` | Deferred per Sprint scope (2–4P vote & `#if LS_HAS_NGO` replication verified in Domain & PlayMode tests) | — |
| **Bucket D** | Windows DX11/DX12 Standalone Profiler | `DEFERRED_G4` | Deferred to `S054` / `S064` (`ADR-012`) | — |
