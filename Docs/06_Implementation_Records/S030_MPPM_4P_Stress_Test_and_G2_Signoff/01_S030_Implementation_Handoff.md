# S030 — Implementation Handoff & Verification Receipt

- **Sprint:** `S030` — Unity 6 MPPM 4P Stress Test (`100–150 ms` RTT + `2%` Loss), Bandwidth Audit & Gate `G2` Sign-Off (`D059–D060`, Gate `G2`)
- **Status:** `READY_FOR_VERIFICATION` *(Implementation & test suite authored; awaiting Owner execution of Bucket A / Bucket B / Bucket C verification suites — see [01_S030_Completion_Report.md](01_S030_Completion_Report.md))*
- **Traceability:** `REQ-NET-001`, `REQ-NET-002`, `REQ-NET-003`, `REQ-QA-001`, `REQ-GOV-001`, `REQ-GOV-002`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Created & Modified Files (`S030` Scope)

### Pure C# Domain (`LastSignal.CoopZombies.Domain`)
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopG2CertificationDomain.cs` *(Created — `CoopBandwidthChannel`, `CoopG2GateThresholds`, `CoopBandwidthChannelStats`, `CoopNetworkBandwidthSnapshot`, `CoopNetworkBandwidthLedger`, `CoopG2CheckFlags`, `CoopG2Verdict`, `CoopG2CertificationInput`, `CoopG2CertificationReport`, `CoopG2CertificationEvaluator`)*

### Co-op Runtime (`LastSignal.CoopZombies.Runtime`)
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopNetworkBandwidthAuditor.cs` *(Created — zero-allocation per-channel/per-slot throughput aggregator & JSON proof exporter)*
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopProfilerMarkers.cs` *(Modified — added `NetworkBandwidthAudit` and `G2StressSoakTick` profiler markers)*
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/NgoTransportAdapter.cs` *(Modified — exposed per-channel wire telemetry counters & RTT/loss hooks for S030 audit)*
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopMppmSessionBootstrapper.cs` *(Modified — wired `_bandwidthAuditor`, `[F9]`/`[F10]`/`[F11]`/`[F12]` MPPM hotkeys, live telemetry HUD, and `ExportLiveBandwidthProof`)*

### Automated Verification Suites (`LastSignal.CoopZombies.Tests` / `EditorTests` / `PlayModeTests`)
- `Assets/LastSignal/Scripts/Tests/CoopZombies/S030_MPPM_4P_Stress_Test_and_G2_Signoff_VerificationTests.cs` *(Created — `8` Pure C# Domain tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesEditor/CoopG2CertificationEditModeTests.cs` *(Created — `4` Unity EditMode tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopMppmNetcodeIntegrationSuite.cs` *(Created — `5` PlayMode / Bucket C 4P MPPM integration tests)*

### Governance, Gate `G2` & Production Documentation
- `Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/01_S030_Implementation_Handoff.md` *(Created)*
- `Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/01_S030_Completion_Report.md` *(Created)*
- `Docs/06_Implementation_Records/Gate_G2/01_Gate_G2_Signoff_Receipt.md` *(Created)*
- `Docs/05_Production_Plan/00_MASTER_PLAN.md` *(Modified)*
- `Docs/05_Production_Plan/01_SPRINT_INDEX.md` *(Modified)*
- `Docs/05_Production_Plan/phases/P02_Unity_NGO_Coop_Netcode.md` *(Modified)*
- `Docs/01_Governance_and_Vision/03_Requirements_Traceability.md` *(Modified)*
- `Docs/05_Production_Plan/sprints/S030_MPPM_4P_Stress_Test_and_G2_Signoff.md` *(Modified)*

---

## 2. Verification Commands & Owner Execution Checklist

### Bucket A — Offline Static Audits & Pure C# Domain (`.NET 9`)
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo
```
- [ ] `python3 Tools/cz-s001-verify.py static-audit` → `PENDING_EXECUTION` *(Expected: `PASS_STATIC_AUDIT`, `0` issues)*
- [ ] `python3 Tools/cz-s002-verify.py static-audit` → `PENDING_EXECUTION` *(Expected: `PASS_S002_STATIC_AUDIT`, `0` issues)*
- [ ] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` → `PENDING_EXECUTION` *(Expected: `ExitCode = 0`, `0` failed, `0` skipped)*

### Bucket B — Unity `6000.5.0f1` EditMode Verification (Close Unity Editor First)
```bash
mkdir -p Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform EditMode -assemblyNames "LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests" -testResults Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_EditMode.xml -logFile Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_EditMode.log
```
- [ ] Unity EditMode `LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests` → `PENDING_EXECUTION` *(Expected: `ExitCode = 0`, `0` failed, `0` compile errors/warnings in `LastSignal.*`, saved to `Evidence/S030_EditMode.xml`)*

### Bucket B/C — Unity `6000.5.0f1` PlayMode (`CoopMppmNetcodeIntegrationSuite` + Full Regression)
```bash
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "CoopMppmNetcodeIntegrationSuite" -testResults Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_PlayMode_IntegrationSuite.xml -logFile Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_PlayMode_IntegrationSuite.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testResults Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_Full_PlayMode.xml -logFile Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_Full_PlayMode.log
```
- [ ] PlayMode `CoopMppmNetcodeIntegrationSuite` (`5` tests) → `PENDING_EXECUTION` *(Expected: `ExitCode = 0`, `5/5 PASS`, `0` console exceptions)*
- [ ] Full `LastSignal.CoopZombies.PlayModeTests` Regression → `PENDING_EXECUTION` *(Expected: `ExitCode = 0`, `100% PASS`, `0` console exceptions)*

### Bucket C — Interactive Unity 6 MPPM 4-Player Checklist (`[F9]` / `[F10]` / `[F11]` / `[F12]`)
1. Open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity` in Unity `6000.5.0f1`.
2. Open `Window > Multiplayer > Multiplayer Play Mode` and enable **Main Editor + 3 Virtual Players** (`4P` total).
3. Enter Play Mode across all 4 instances and execute the `CoopMppmSessionBootstrapper` controls:
   - [ ] **`[F9]` Start Host:** Press `[F9]` on Main Editor (if not auto-started) and verify 3 Virtual Clients join slots `P2..P4` (`Peers: 4/4`).
   - [ ] **`[F10]` Network Simulator:** Press `[F10]` to enable `BucketCStandard` (`100–150 ms` RTT, `2%` packet loss) and verify smooth CSP kiting, lag-comp headshots (`<= 200 ms` rewind), Crawler dismemberment sync, and `45s` Revive + Perk Decay under lag.
   - [ ] **`[F11]` Telemetry HUD:** Press `[F11]` to inspect `[S030 Gate G2 MPPM Bucket C HUD]` and confirm `<= 80 KB/s`, `<= 531 B` core snapshot, `<= 40` active zombie puppets (`0` client `NavMeshAgent`s), and `Escrow ZeroNeg: OK`.
   - [ ] **`[F12]` Export Proof:** Press `[F12]` to write live bandwidth proof JSON and archive `S030_Bandwidth_Profiler_Proof.json` & `S030_G2_Certification_Telemetry.json` inside `Evidence/`.

---

## 3. Evidence Directory & Expected Outputs

- **Evidence Directory:** `Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/`
- **Expected Empirical Outputs:**
  - `ExitCode = 0` across all Bucket A, Bucket B, and Bucket B/C test runs.
  - Per-client & Host network throughput `<= 80 KB/s` under `100–150 ms` RTT and `2%` packet loss.
  - Core snapshot payload `<= 531 B` (`CoopSnapshotCodec.MaxSnapshotBytes`, and `<= 572 B` with health payload).
  - `0` Console exceptions / red errors / `LastSignal.*` compile warnings.
  - `0` open `S0` defects (zero double-spends, zero negative balances, zero wave softlocks, zero lost Host-drop XP).
