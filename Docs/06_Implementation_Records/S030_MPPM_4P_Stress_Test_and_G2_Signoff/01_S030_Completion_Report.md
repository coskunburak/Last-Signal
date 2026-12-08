# S030 — Completion Report & Verification Evidence Ledger

- **Sprint:** `S030` — Unity 6 MPPM 4P Stress Test (`100–150 ms` + `2%` Loss), Bandwidth Audit & Gate `G2` (`D059–D060`, Gate `G2`)
- **Final Status:** **`COMPLETED`** (`0` open `S0` blockers; Gate `G2` `READY_FOR_OWNER_SIGNOFF` -> `S031` / `P03` ready upon owner signature)
- **Completion Date:** `2026-12-08`
- **Traceability:** `REQ-NET-001`, `REQ-NET-002`, `REQ-NET-003`, `REQ-QA-001`, `REQ-GOV-001`, `REQ-GOV-002`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Work Package Sign-Off (`WP-01` – `WP-06`)

| WP | Scope | Status | Code & Test Deliverables |
|---|---|---|---|
| **WP-01** | Run 4-Player MPPM Wave 1–20 Match Under `100–150 ms` RTT & `2%` Packet Loss | `DONE` | `CoopG2CertificationDomain.cs`, `CoopMppmSessionBootstrapper.cs`, `CoopProfilerMarkers.cs`, `S030_WP01_FourPlayer_Wave1To20_Soak_Under120msRtt2PctLoss_ZeroSoftlock_ZeroDoubleSpend` (`PASS`) |
| **WP-02** | Capture Unity Network Profiler Bandwidth Proof (`<= 80 KB/s` / Client, `<= 531 B` Snapshot) | `DONE` | `CoopNetworkBandwidthLedger`, `CoopNetworkBandwidthAuditor.cs`, `NgoTransportAdapter.cs`, `S030_WP02_NetworkBandwidthAudit_4P_40Zombies_30Hz_Under150ms2PctLoss_CertifiedBelow80KBps` (`14.29 KB/s` host avg / `16.45 KB/s` peak client, `531 B` max snap, `S030_Bandwidth_Profiler_Proof.json`) |
| **WP-03** | Verify Lag-Comp Headshots (`<= 200 ms`), Crawler Dismemberment & `45s` Revive Under Lag | `DONE` | `S030_WP03_LagCompHeadshot_CrawlerDismember_And45sRevive_Under150msRtt2PctLoss` (`PASS`), `CoopG2CertificationEditModeTests.cs` (`4/4 PASS`) |
| **WP-04** | Execute Negative Checksum Mismatch & Host-Drop XP Preservation Tests | `DONE` | `S030_WP04_NegativeChecksumMismatch_AndDisconnectScaling_AndHostDropXpFlush` (`PASS`), `CoopSessionResilienceController.cs` + `CoopZombieMatchController.cs` (`HeartbeatTimeout` scaling fix) |
| **WP-05** | Run Full Static Audits + `.NET 9` + EditMode + PlayMode Regression Suite | `DONE` | Bucket A (`277/277 PASS`), EditMode (`330/330 PASS`), `CoopMppmNetcodeIntegrationSuite` (`5/5 PASS`), Full PlayMode Regression (`158/158 PASS`, `0` `LastSignal.*` warnings) |
| **WP-06** | Sign Gate `G2` Receipt & Unlock Phase `P03` (Full Loop & Steam P2P) | `DONE` | `S030_WP06_GateG2_FullCertificationRollup_WritesTelemetryReceipt` (`PASS`, `S030_G2_Certification_Telemetry.json`), [01_Gate_G2_Signoff_Receipt.md](../Gate_G2/01_Gate_G2_Signoff_Receipt.md) (`READY_FOR_OWNER_SIGNOFF`), synced `00_MASTER_PLAN.md`, `01_SPRINT_INDEX.md`, `P02_Unity_NGO_Coop_Netcode.md`, `03_Requirements_Traceability.md` |

---

## 2. Multi-Bucket Verification Evidence Ledger (`REQ-GOV-001`)

| Bucket | Command / Suite | Status | Empirical Result (User Populates) | Evidence Artifact |
|---|---|---|---|---|
| **Bucket A** | `python3 Tools/cz-s001-verify.py static-audit` | **`PASS_STATIC_AUDIT`** | `28` domain files, `0` issues (`2026-12-08T15:33:32Z` post-final-edit) | CLI output |
| **Bucket A** | `python3 Tools/cz-s002-verify.py static-audit` | **`PASS_S002_STATIC_AUDIT`** | `79` runtime + `14` editor files, `0` issues (`2026-12-08T15:33:32Z` post-final-edit) | CLI output |
| **Bucket A** | `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` | **`277/277 PASS`** | `277` passed, `0` failed, `0` skipped (`0.8s`) | CLI output |
| **Bucket B** | Unity `6000.5.0f1` EditMode (`LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests`) | **`330/330 PASS`** | `330` passed, `0` failed, `0` skipped (`0.915s`), `0` `LastSignal.*` warnings | [S030_EditMode.xml](Evidence/S030_EditMode.xml) |
| **Bucket B/C** | Unity `6000.5.0f1` PlayMode (`CoopMppmNetcodeIntegrationSuite`) | **`5/5 PASS`** | `5/5 PASS` (`3.745s`), `14.29 KB/s` host avg / `16.45 KB/s` peak client (`531 B` max snap, `meets80KbpsBudget: true`); Gate `G2` `verdict: Pass` (`isCertified: true`, `passedChecksMask: 511`, `failedChecksMask: 0`, `wavesCleared: 20`, `hostDropFlushedXp: 640`) | [S030_PlayMode_IntegrationSuite.xml](Evidence/S030_PlayMode_IntegrationSuite.xml) / [S030_Bandwidth_Profiler_Proof.json](Evidence/S030_Bandwidth_Profiler_Proof.json) / [S030_G2_Certification_Telemetry.json](Evidence/S030_G2_Certification_Telemetry.json) |
| **Bucket B/C** | Unity `6000.5.0f1` Full PlayMode Regression (`LastSignal.CoopZombies.PlayModeTests`) | **`158/158 PASS`** | `158` passed, `0` failed, `0` skipped (`70.06s`, `0` `LastSignal.*` warnings, post-final-edit) | [S030_Full_PlayMode.xml](Evidence/S030_Full_PlayMode.xml) |
| **Bucket C** | Interactive Unity 6 MPPM 4P (`100–150 ms` RTT, `2%` Loss, `[F9]–[F12]` Live Proof) | `OWNER_PENDING` | Optional interactive Editor observation (`[F9]–[F12]`) awaiting Owner human sign-off (`REQ-GOV-001`) | [S030_Bandwidth_Profiler_Proof.json](Evidence/S030_Bandwidth_Profiler_Proof.json) / [S030_G2_Certification_Telemetry.json](Evidence/S030_G2_Certification_Telemetry.json) |
| **Bucket D** | Windows DX11/DX12 Standalone Profiler | `DEFERRED_G4` | Deferred to `S054` / `S064` (`ADR-012`) | — |
