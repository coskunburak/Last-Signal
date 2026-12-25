# S036 — Steamworks P2P NAT Traversal & Lobby Integration Manual Verification Checklist

- **Sprint:** `S036` — Steamworks SDK, Steam Networking Sockets P2P Relay & Lobby Invites (`P03`, Target Gate `G3`)
- **Primary Code Surfaces:**
  - `Assets/LastSignal/Scripts/CoopZombies/Domain/ICoopNetworkTransport.cs`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/SteamP2PTransportBridge.cs`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/SteamLobbyManager.cs`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopNetworkBootstrap.cs`
- **Target Budgets (`REQ-NET-001`, `REQ-PERF-001..003`):**
  - Steady-State GC: `0 B / frame` in `Update()` / `FixedUpdate()` / `30 Hz` ticks
  - Per-Client Network Bandwidth: `<= 80 KB/s` (`531 B` @ `30 Hz` = `~15.56 KB/s`)
  - `BalanceCatalog.ComputeChecksum()` SHA-256 parity enforced before NGO client startup
  - Zero leaked `NetworkObject`s or dangling Steam lobby handles on disconnect / return-to-menu / quit

---

## 1. Prerequisites & Steamworks Test Environment Setup

1. **Steamworks SDK & NGO Transport Installation (Required for Live Steam P2P):**
   - Confirm either **Steamworks.NET** (`LS_HAS_STEAMWORKS_NET`) or **Facepunch.Steamworks** (`LS_HAS_FACEPUNCH_STEAMWORKS`) is imported into the Unity `6000.5.0f1` project.
   - Confirm a **Steam Networking Sockets NGO `NetworkTransport`** component (for example `SteamNetworkingSocketsTransport` or `FacepunchTransport`) is attached and assigned to `SteamP2PTransportBridge._steamNgoTransport` alongside `NetworkManager` and `CoopNetworkBootstrap`.
   - Confirm the active Scripting Define Symbols include `LS_HAS_STEAMWORKS_NET` (or `LS_HAS_FACEPUNCH_STEAMWORKS`) for the target standalone/editor platform.
2. **Pre-Release Steam AppID `480` (Spacewar) Configuration:**
   - Place `steam_appid.txt` containing `480` at the project root (for Editor PlayMode) and next to the built standalone executable (for Two-PC testing).
   - Verify two distinct Steam accounts (`HostAccount`, `ClientAccount`) are logged into the Steam Desktop Client on two separate PCs behind different NAT routers (no router port forwarding configured).
   - Verify both accounts are Steam Friends for Friends-Only and Overlay Invite tests.

---

## 2. Manual Verification Scenarios (Bucket B & Bucket C)

### Scenario 1 — 1P Offline Solo (`LocalLoopback`) Without Steam Running (`WP-05`)
- **Precondition:** Close the Steam Desktop Client completely on the test machine (or omit `LS_HAS_STEAMWORKS_NET` / `LS_HAS_FACEPUNCH_STEAMWORKS`).
- **Steps:**
  1. Launch `CZ_Arena_AshCreek.unity` (or bootstrap scene with `CoopNetworkBootstrap` + `SteamP2PTransportBridge`).
  2. Invoke `CoopNetworkBootstrap.StartSoloOrSteamFallback()` (and test `StartSteamP2PHost(..., fallbackToSoloOnFailure: true)`).
- **Expected Pass Assertions:**
  - [ ] Zero uncaught exceptions or red errors in Unity Console.
  - [ ] `CoopNetworkBootstrap.SessionState == CoopNetworkSessionState.SoloLoopback`.
  - [ ] `CoopNetworkBootstrap.IsOfflineSoloFallbackActive == true` and `OfflineFallbackReason` is populated cleanly.
  - [ ] `SteamP2PTransportBridge.State == CoopSteamTransportState.OfflineFallback`.
  - [ ] Full 1P Solo gameplay parity works (player movement, weapons, wave spawns, stations, economy).

### Scenario 2 — Host Lobby Creation (`Public` / `Friends` / `Private`) & 6-Char Room Code Join (`WP-02`)
- **Precondition:** Steam Desktop Client running on both PC-A (Host) and PC-B (Client); AppID `480` active.
- **Steps:**
  1. On PC-A, call `SteamLobbyManager.CreateLobbyAsync(maxPlayers: 4, friendsOnly: true)` and record the returned 6-character Room Code (verify exclusion of `0`, `1`, `I`, `L`, `O`).
  2. Repeat creation tests for `CoopLobbyVisibility.Public` and `CoopLobbyVisibility.Private`.
  3. Inspect lobby metadata (`ls_room_code`, `ls_balance_sha256`, `ls_map_id`, `ls_proto_ver`, `ls_build_tag`, `ls_visibility`, `ls_host_steam_id`, `ls_max_players`).
  4. On PC-B, enter the Room Code in lowercase with hyphen/spaces (e.g., `" ab2-3cd "`) and invoke `SteamLobbyManager.JoinByCodeAsync(code)`.
- **Expected Pass Assertions:**
  - [ ] Host receives a deterministic 6-character uppercase Room Code and `CoopNetworkBootstrap.SessionState == HostRunning` (`IsUsingSteamP2P == true`).
  - [ ] `ls_balance_sha256` equals the 64-char `BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex` and `ls_map_id` equals active `MapId`.
  - [ ] Client normalizes the input code, locates the lobby via `ls_room_code` filter, passes metadata validation, and connects via Steam P2P (`SessionState == ClientConnected`).

### Scenario 3 — Steam Overlay Friend Invite & Rich Presence Join Callbacks (`WP-03`)
- **Precondition:** PC-A hosting an active Friends-Only or Private lobby; PC-B at Main Menu and then in a separate active lobby for mid-session switch verification.
- **Steps:**
  1. On PC-A, call `SteamLobbyManager.OpenFriendInviteOverlay()` and invite PC-B (or test `InviteFriend(clientSteamId)`).
  2. On PC-B (from Main Menu), accept the Steam Overlay invite -> verify `GameLobbyJoinRequested` fires `HandleGameLobbyJoinRequestedAsync`.
  3. On PC-B, join or host a temporary lobby `L_temp`, then accept a new Rich Presence join (`"Join Game"` in Steam Friends list -> `+connect_lobby <lobbyId>`) targeting PC-A's lobby `L_host`.
  4. Trigger duplicate rapid join calls while a join is already in progress.
- **Expected Pass Assertions:**
  - [ ] Main Menu invite joins `L_host` cleanly and connects NGO client via Steam P2P.
  - [ ] Mid-session invite cleanly shuts down the prior NGO session and leaves `L_temp` before entering `L_host`.
  - [ ] Duplicate concurrent join requests are rejected deterministically with `CoopLobbyJoinFailureReason.DuplicateJoinInProgress`.
  - [ ] Launch-arg `+connect_lobby <id>` join works when accepting an invite while the game was closed.

### Scenario 4 — BalanceCatalog Checksum & MapId Mismatch Rejection (`WP-04`)
- **Precondition:** PC-A hosting lobby with valid 64-char `BalanceCatalog` SHA-256 and `MapId = "map_ash_creek"`.
- **Steps:**
  1. On PC-B, simulate a modified `BalanceCatalog` checksum (or change `SteamLobbyManager._activeMapId` to `"map_mismatch_test"`).
  2. Attempt to join PC-A's lobby via Room Code AND via Friend Invite.
- **Expected Pass Assertions:**
  - [ ] `SteamLobbyManager.ValidateRemoteLobbyMetadata` rejects the join **before** `CoopNetworkBootstrap.StartSteamP2PClient` is invoked.
  - [ ] PC-B immediately leaves the Steam lobby and remains disconnected from NGO.
  - [ ] `LobbyJoinFailed` emits `BalanceChecksumMismatch` (`UI.LOBBY.ERR_CHECKSUM_MISMATCH`) or `MapIdMismatch` (`UI.LOBBY.ERR_MAP_MISMATCH`) with human-readable `LastErrorMessage`.

### Scenario 5 — Real Two-PC Steam P2P NAT Traversal Session (`WP-06`, Bucket C)
- **Precondition:** PC-A and PC-B on separate networks / NATs with **zero** port forwarding; target simulated or real conditions `100–150 ms` RTT and `2%` packet loss.
- **Steps:**
  1. Host starts 2P+ Steam P2P match on PC-A (`IsRelayActive == true`); Client connects from PC-B.
  2. Play 5+ waves including weapon firing, zombie kills/dismemberment, station buys (`CoopEconomyEscrow`), and ping wheel usage.
  3. Profile Unity Profiler / `CoopNetworkBandwidthAuditor` on both Host and Client.
  4. Disconnect PC-B mid-wave, verify Host scales/releases slot cleanly, then rejoin PC-B (during late-join window `<= Wave 3`).
  5. Leave lobby / shut down Host on PC-A and verify Client transitions cleanly with zero leaked `NetworkObject`s or dangling Steam lobbies.
- **Expected Pass Assertions:**
  - [ ] Connection succeeds over Steam Datagram Relay (SDR) with zero router port forwarding.
  - [ ] Per-client bandwidth remains `<= 80 KB/s` (`~15.56 KB/s` nominal at `30 Hz`).
  - [ ] Steady-state `Update()` / `FixedUpdate()` GC allocations remain `0 B/frame`.
  - [ ] Zero double-spends, zero softlocks, zero leaked `NetworkObject`s, and `ActiveLobbyId == 0` on both PCs after teardown.

---

## 3. Sign-Off Ledger

| Verification Bucket | Status | Executor | Notes / Evidence Path |
|---|---|---|---|
| **Bucket A** (`cz-s001`, `cz-s002`, `.NET 9 CzDomainVerify`) | Executed in CLI | Agent | See S036 completion report / CLI logs |
| **Bucket B** (Unity `6000.5.0f1` Compile, EditMode, PlayMode) | `OWNER_VERIFICATION_REQUIRED` | Project Owner | Run Unity Test Runner after importing Steamworks SDK |
| **Bucket C** (MPPM 4P + Real Two-PC Steam P2P NAT Traversal) | `OWNER_VERIFICATION_REQUIRED` | Project Owner | Execute Scenarios 1–5 above with Steam AppID `480` |
