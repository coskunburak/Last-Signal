---
doc_id: LS-HANDOFF-S003-S004-GROUNDTRUTH
project: Project Last Signal
date: 2026-12-02
audit_mode: Read-Only Allowlist Ground-Truth Extraction
---

# `S003` + `S004` (`P00 / Gate G0`) — Repo Ground-Truth Handoff

> **Amaç:** Kod yazacak bir sonraki ajanın veya prompt mühendisinin repo taraması yapmadan **%100 gerçek, koddan kopyalanmış imzalar, `.asmdef` tanımları ve araç kurallarıyla** `S003` + `S004` (`Gate G0`) adımlarını sıfır halüsinasyonla tamamlaması için salt-okunur doğrulanmış referans belgesi.

---

## 1. Ortam & Lock Anlık Görüntüsü

| Bileşen | Gerçek Durum (`2026-12-02`) | Kaynak |
|---|---|---|
| **Unity Sürümü** | `6000.5.0f1 (88b47c5e7076)` | `ProjectSettings/ProjectVersion.txt` |
| **.NET SDK Sürümü** | `.NET SDK 9.0.306` (`Microsoft.NETCore.App 9.0.10`, `osx-arm64`) | `dotnet --info` |
| **Unity Editor Lock (`Temp/UnityLockfile`)** | **`UNITY_EDITOR_LOCK_PRESENT`** (Unity Editor şu an açık; batchmode `-runTests` komutu bu lock varken çalışmaz, lock asla silinmemeli) | `test -f Temp/UnityLockfile` |
| **Render Pipeline & Script Sayısı** | `URP 17.5.0`, `shaderErrors: 0`, `pinkPixelRatio: 0.0`, `total: 118` aktif betik (`LastSignal.Runtime: 91`, `CoopZombies.Domain: 9`, `CoopZombies.Runtime: 9`, `CoopZombies.Editor: 2`, `CoopZombies.Tests: 7`) | `Docs/06_Implementation_Records/URP_Baseline/urp_verification_audit.json` |
| **`Tools/CzDomainVerify`** | **YOK (`MISSING`)** — `Tools/` altında henüz `CzDomainVerify/` klasörü veya `.csproj` bulunmuyor (`S004` kapsamında oluşturulmalı) | `ls -la Tools/` |
| **`Tools/cz-ci-run-all.py`** | **YOK (`MISSING`)** — `S004` kapsamında oluşturulmalı | `ls -la Tools/` |

### Ham Komut Çıktısı: `test -f Temp/UnityLockfile`
```text
UNITY_EDITOR_LOCK_PRESENT
```

### Ham Komut Çıktısı: `dotnet --info`
```text
.NET SDK:
 Version:           9.0.306
 Commit:            cc9947ca66
 Workload version:  9.0.300-manifests.87361a52
 MSBuild version:   17.14.28+09c1be848

Runtime Environment:
 OS Name:     Mac OS X
 OS Version:  15.5
 OS Platform: Darwin
 RID:         osx-arm64
 Base Path:   /usr/local/share/dotnet/sdk/9.0.306/

.NET SDKs installed:
  9.0.306 [/usr/local/share/dotnet/sdk]

.NET runtimes installed:
  Microsoft.AspNetCore.App 9.0.10 [/usr/local/share/dotnet/shared/Microsoft.AspNetCore.App]
  Microsoft.NETCore.App 9.0.10 [/usr/local/share/dotnet/shared/Microsoft.NETCore.App]
```

### Ham Komut Çıktısı: `ls -la Tools/` (1. Seviye)
```text
total 760
drwxr-xr-x@ 51 burakcoskun  staff   1632 Oct 21 00:54 __pycache__
drwxr-xr-x@ 57 burakcoskun  staff   1824 Nov 30 13:22 .
drwxr-xr-x@ 24 burakcoskun  staff    768 Dec  2 15:27 ..
-rw-r--r--@  1 burakcoskun  staff   8196 Oct 25 14:55 .DS_Store
drwxr-xr-x@  4 burakcoskun  staff    128 Oct 23 14:49 AssetAudit
-rw-r--r--@  1 burakcoskun  staff   5577 Oct 25 12:42 bld-s005-verify.py
-rw-r--r--@  1 burakcoskun  staff   7181 Oct 14 01:03 character-verify.py
-rw-r--r--@  1 burakcoskun  staff   8390 Dec  2 14:29 cz-s001-verify.py
-rw-r--r--@  1 burakcoskun  staff   3594 Dec  2 12:52 cz-s002-verify.py
-rw-r--r--@  1 burakcoskun  staff   2162 Oct 16 01:00 first-town-atmosphere.py
-rw-r--r--@  1 burakcoskun  staff   1847 Oct 16 01:35 first-town-forest.py
-rw-r--r--@  1 burakcoskun  staff  20179 Oct 16 22:00 first-town-slice-refine.py
-rw-r--r--@  1 burakcoskun  staff   6704 Oct 15 20:12 first-town.py
drwxr-xr-x@  4 burakcoskun  staff    128 Oct 23 11:00 ForestPrototype120
-rw-r--r--@  1 burakcoskun  staff   5630 Oct 21 09:48 hdrp-active-material-audit.py
-rw-r--r--@  1 burakcoskun  staff  12798 Oct 20 22:27 hdrp-material-integrity-audit.py
-rw-r--r--@  1 burakcoskun  staff   6335 Oct 20 22:51 hdrp-medicine-geometry-audit.py
-rwxr-xr-x@  1 burakcoskun  staff   5805 Oct 20 22:53 hdrp-migration.py
drwxr-xr-x@  8 burakcoskun  staff    256 Oct 21 19:44 HDRPProductionOptimization
-rw-r--r--@  1 burakcoskun  staff   6214 Oct 19 19:45 p01-tree-verify.py
-rw-r--r--@  1 burakcoskun  staff   1392 Oct 12 10:58 pistol-grip-verify.py
-rw-r--r--@  1 burakcoskun  staff   1888 Oct 12 19:24 pistol-integration-textures.py
-rw-r--r--@  1 burakcoskun  staff   1341 Oct 12 20:57 pistol-integration-verify.py
-rw-r--r--@  1 burakcoskun  staff  15667 Oct 11 12:36 reorganize_assets.py
-rw-r--r--@  1 burakcoskun  staff   5560 Oct  2 16:34 run-optics-validation.py
-rw-r--r--@  1 burakcoskun  staff   1157 Sep 17 19:43 s001.sh
-rw-r--r--@  1 burakcoskun  staff   1228 Sep 28 15:43 s010-verify.sh
-rwxr-xr-x@  1 burakcoskun  staff   1587 Sep 29 14:48 s011-verify.sh
-rw-r--r--@  1 burakcoskun  staff   4150 Oct  3 16:02 s012-verify.py
-rw-r--r--@  1 burakcoskun  staff   1860 Oct  5 18:45 s013-build.py
-rw-r--r--@  1 burakcoskun  staff   2650 Oct  4 23:37 s013-run.py
drwxr-xr-x@  3 burakcoskun  staff     96 Oct  5 00:45 S014
-rw-r--r--@  1 burakcoskun  staff   3684 Oct  7 12:24 s014-population-summary.py
-rw-r--r--@  1 burakcoskun  staff   2528 Oct  7 11:33 s014-population.py
-rw-r--r--@  1 burakcoskun  staff   7967 Oct 11 12:35 s014-verify.py
-rw-r--r--@  1 burakcoskun  staff   9189 Oct  7 18:34 s015-regression.py
-rw-r--r--@  1 burakcoskun  staff   4027 Oct  7 17:01 s015-verify.py
-rw-r--r--@  1 burakcoskun  staff   7828 Oct  8 03:08 s016-verify.py
-rw-r--r--@  1 burakcoskun  staff   9482 Oct  9 00:22 s017-verify.py
-rw-r--r--@  1 burakcoskun  staff  24433 Oct  9 00:04 s018-evidence.py
-rw-r--r--@  1 burakcoskun  staff   4327 Oct  9 09:19 s019-author.py
-rw-r--r--@  1 burakcoskun  staff   8021 Oct  9 09:23 s019-verify.py
-rw-r--r--@  1 burakcoskun  staff   7837 Oct  9 15:27 s020-verify.py
-rw-r--r--@  1 burakcoskun  staff   1626 Oct 11 16:05 s021-item-icons.py
-rw-r--r--@  1 burakcoskun  staff  10484 Oct 11 22:52 s021-verify.py
-rw-r--r--@  1 burakcoskun  staff  11179 Oct 13 09:46 s022-verify.py
-rw-r--r--@  1 burakcoskun  staff   4872 Oct 15 11:59 s023-author.py
-rw-r--r--@  1 burakcoskun  staff   3176 Oct 15 12:03 s023-compare.py
-rw-r--r--@  1 burakcoskun  staff  10780 Oct 15 12:11 s023-verify.py
drwxr-xr-x@  5 burakcoskun  staff    160 Oct 23 17:39 SceneReconstruction
drwxr-xr-x@  3 burakcoskun  staff     96 Oct  8 23:59 tests
-rw-r--r--@  1 burakcoskun  staff   5578 Oct 11 12:50 thirdparty_audit.py
-rw-r--r--@  1 burakcoskun  staff   2607 Oct  6 02:54 veh001-performance.py
-rw-r--r--@  1 burakcoskun  staff   5119 Oct  6 13:50 veh001-verify.py
-rw-r--r--@  1 burakcoskun  staff   2710 Oct 13 14:36 weapon-grip-verify.py
drwxr-xr-x@  4 burakcoskun  staff    128 Oct 24 13:50 WorldReconstruction
-rw-r--r--@  1 burakcoskun  staff  10156 Oct 11 10:26 zombie-wounds-verify.py
```

---

## 2. `.asmdef` Tam İçerikleri

### `Assets/LastSignal/Scripts/CoopZombies/Domain/LastSignal.CoopZombies.Domain.asmdef`
```json
{
  "name": "LastSignal.CoopZombies.Domain",
  "rootNamespace": "LastSignal.CoopZombies.Domain",
  "references": [],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": true
}
```

### `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef`
```json
{
  "name": "LastSignal.CoopZombies.Runtime",
  "rootNamespace": "LastSignal.CoopZombies.Runtime",
  "references": [
    "LastSignal.CoopZombies.Domain",
    "Unity.InputSystem",
    "Unity.RenderPipelines.Core.Runtime",
    "Unity.RenderPipelines.Universal.Runtime"
  ],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [
    {
      "name": "com.unity.netcode.gameobjects",
      "expression": "2.0.0",
      "define": "LS_HAS_NGO"
    },
    {
      "name": "com.firstgeargames.fishnet",
      "expression": "4.0.0",
      "define": "LS_HAS_FISHNET"
    }
  ],
  "noEngineReferences": false
}
```

### `Assets/LastSignal/Scripts/CoopZombies/Editor/LastSignal.CoopZombies.Editor.asmdef`
```json
{
  "name": "LastSignal.CoopZombies.Editor",
  "rootNamespace": "LastSignal.CoopZombies.Editor",
  "references": [
    "LastSignal.CoopZombies.Domain",
    "LastSignal.CoopZombies.Runtime",
    "Unity.RenderPipelines.Core.Runtime",
    "Unity.RenderPipelines.Universal.Runtime"
  ],
  "includePlatforms": [
    "Editor"
  ],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": false
}
```

### `Assets/LastSignal/Scripts/Tests/CoopZombies/LastSignal.CoopZombies.Tests.asmdef`
```json
{
  "name": "LastSignal.CoopZombies.Tests",
  "rootNamespace": "LastSignal.CoopZombies.Tests",
  "references": [
    "LastSignal.CoopZombies.Domain"
  ],
  "includePlatforms": [
    "Editor"
  ],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": false,
  "defineConstraints": [
    "UNITY_INCLUDE_TESTS"
  ],
  "versionDefines": [],
  "noEngineReferences": true
}
```

---

## 3. `cz-s001-verify.py` & `cz-s002-verify.py` Kural Özeti ve Ham Çalıştırma Sonuçları

### `Tools/cz-s001-verify.py` Kuralları
* **CLI Kapıları (`GATES`):**
  * `static-audit` → Çevrimdışı statik denetim (**beklenen JSON `status`: `PASS_STATIC_AUDIT`**, çıkış kodu `0`).
  * `coop-domain-edit` / `full-edit` → Unity batchmode EditMode (`LastSignal.CoopZombies.Tests`); `Temp/UnityLockfile` varsa `parser.error(...)` ile durur; başarıda `PASS_OWNER_VERIFIED`. Evidence dizini: `Docs/06_Implementation_Records/S001_Foundation/Evidence`.
* **Kontrol Edilen Dosyalar & Kurallar (`run_static_audit`):**
  1. **Kök Hijyeni (`STALE_ROOT_PATTERNS`):** `mono_crash.`, `patch.cs`, `patch.py`, `patch2.py`, `patch3.py`, `patch_combat.sh`, `patch_methods.sh`, `run_logic.cs`, `test_linecast.cs`, `EditModeRegression.xml`, `PlayModeRegression.xml`, `full-editmode-post-integrity.xml`, `full-playmode-post-integrity.xml`.
  2. **Manifest URP Kilidi:** `Packages/manifest.json` içinde `com.unity.render-pipelines.universal` ZORUNLU, `com.unity.render-pipelines.high-definition` YASAK.
  3. **Pure C# Domain (`CoopZombies/Domain/`):**
     * `LastSignal.CoopZombies.Domain.asmdef` içinde `"noEngineReferences": true` ve `"references": []` ZORUNLU.
     * En az `4` `.cs` dosyası (`Domain/*.cs`) beklenir (şu an `9` dosya).
     * **`FORBIDDEN_DOMAIN_TOKENS`:** `'using UnityEngine'`, `'using UnityEditor'`, `'LastSignal.Vehicles'`, `'LastSignal.WorldCells'`, `'LastSignal.Gathering'`, `'LastSignal.Forest'`, `'LastSignal.Regions'`, `'LastSignal.VisualSlice'`.
  4. **Emekli Legacy Klasör & Token Kontrolü:**
     * Şu `16` yolun hiçbiri diskte olmamalı: `Assets/LastSignal/Scripts/Runtime/{Loot,Inventory,Vehicles,Forest,Gathering,WorldCells,WorldTime,Regions,VisualSlice,Shelter,Session}`, `Assets/LastSignal/Scripts/Runtime/Player/PlayerSurvival.cs`, `Assets/LastSignal/Scripts/Integrations`, `Assets/ThirdParty/{Loot,Vehicles,Realistic Tree}`.
     * `Assets/LastSignal/Scripts/Runtime/**/*.cs` altında yasaklı tokenlar: `'LastSignal.Loot'`, `'LastSignal.Inventory'`, `'LastSignal.Vehicles'`, `'LastSignal.Gathering'`, `'LastSignal.Forest'`, `'LastSignal.WorldCells'`, `'LastSignal.WorldTime'`, `'LastSignal.Regions'`, `'LastSignal.VisualSlice'`, `'PlayerSurvival'`, `'UnityEngine.Rendering.HighDefinition'`, `'MotionCore'`, `'SessionFlow'`.
  5. **`.gitignore` Kuralları:** `'mono_crash.*'`, `'/patch*.py'`, `'/*.xml'` satırları zorunlu.

### `Tools/cz-s002-verify.py` Kuralları
* **CLI Kapısı:** `static-audit` (**beklenen JSON `status`: `PASS_S002_STATIC_AUDIT`**, çıkış kodu `0`).
* **Yasaklı Runtime Referansları (`FORBIDDEN_RUNTIME_REFS` — `LastSignal.CoopZombies.Runtime.asmdef` `references[]` içinde):**
  * `'LastSignal.Runtime'`
  * `'LastSignal.MotionCore'`
  * `'MotionCore.Vehicle.Core'`
* **`versionDefines` Zorunluluğu:** `LastSignal.CoopZombies.Runtime.asmdef` içinde `com.unity.netcode.gameobjects` → `LS_HAS_NGO` tanımlı olmalı.
* **Yasaklı Tokenlar (`FORBIDDEN_RUNTIME_TOKENS` — `CoopZombies/Runtime/*.cs` ve `CoopZombies/Editor/*.cs` içinde):**
  * `'LastSignal.Vehicles'`
  * `'LastSignal.WorldCells'`
  * `'LastSignal.Gathering'`
  * `'LastSignal.Forest'`
  * `'UnityEngine.Input.'`
* **Zorunlu Dosya Listesi (`20` dosya):**
  * `Domain/`: `NetcodeProtocol.cs`, `LagCompensationBuffer.cs`, `ICoopNetworkTransport.cs`, `CoopWeaponLoadoutDomain.cs`
  * `Runtime/`: `LastSignal.CoopZombies.Runtime.asmdef`, `ConditionalTransportAdapters.cs`, `CoopNetcodeSpikeHarness.cs`, `ArtBenchmarkController.cs`, `CoopPolygonThemeCatalog.cs`, `CoopInteractables.cs`, `CoopZombieAgent.cs`, `CoopZombieMatchController.cs`, `CoopPlayerController.cs`, `CoopZombiesHud.cs`
  * `Editor/`: `LastSignal.CoopZombies.Editor.asmdef`, `CoopS002AuthoringMenu.cs`, `CoopZombiesArenaAuthoringMenu.cs`
  * `Tests/`: `NetcodeSpikeCodecTests.cs`, `LagCompensationBufferTests.cs`, `CoopWeaponLoadoutTests.cs`

### Ham Çalıştırma Sonuçları (`2026-12-02`)
```json
// python3 Tools/cz-s001-verify.py static-audit (exit code: 0)
{
  "gate": "static-audit",
  "timestampUtc": "2026-12-02T13:13:14.819067+00:00",
  "domainFilesChecked": 9,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_STATIC_AUDIT"
}
```
```json
// python3 Tools/cz-s002-verify.py static-audit (exit code: 0)
{
  "gate": "s002-static-audit",
  "timestampUtc": "2026-12-02T13:13:16.562274+00:00",
  "runtimeFilesChecked": 9,
  "editorFilesChecked": 2,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_S002_STATIC_AUDIT"
}
```

---

## 4. Doğrulanmış Gerçek C# Sembol & İmza Sözlüğü

### 4.1 `CoopIdentifiers.cs` (`namespace LastSignal.CoopZombies.Domain`)
* `public readonly struct SteamAccountId : IEquatable<SteamAccountId>` — `SteamAccountId(ulong value)`, `public ulong Value { get; }`, `public bool IsValid => Value != 0UL;`
* `public readonly struct MatchPlayerId : IEquatable<MatchPlayerId>` — `MatchPlayerId(int slot)` (`1..4`), `public int Slot { get; }`, `public bool IsValid => Slot >= 1 && Slot <= 4;`
* `public readonly struct CommandId : IEquatable<CommandId>` — `CommandId(int playerSlot, long sequence)` (`playerSlot` `0..4`, `sequence > 0`), `public int PlayerSlot { get; }`, `public long Sequence { get; }`
* `public readonly struct ZoneId : IEquatable<ZoneId>` — `ZoneId(string value)`, `public string Value { get; }`
* `public readonly struct SocketId : IEquatable<SocketId>` — `SocketId(string value)`, `public string Value { get; }`
* `public readonly struct WeaponId : IEquatable<WeaponId>` — `WeaponId(string value)`, `public string Value { get; }`
* `CatalogChecksum` tanımı (`Assets/LastSignal/Scripts/CoopZombies/Domain/CoopIdentifiers.cs#L137-L154`):
```csharp
public readonly struct CatalogChecksum : IEquatable<CatalogChecksum>
{
    public string Hex { get; }
    public CatalogChecksum(string hex) // 64-char SHA-256 hex, Hex = hex.ToLowerInvariant()
    public bool Equals(CatalogChecksum other)
    public override bool Equals(object obj)
    public override int GetHashCode()
    public override string ToString() => Hex ?? string.Empty;
    public static bool operator ==(CatalogChecksum left, CatalogChecksum right)
    public static bool operator !=(CatalogChecksum left, CatalogChecksum right)
}
```

### 4.2 `BalanceCatalog.cs` (`namespace LastSignal.CoopZombies.Domain`)
* **Enumlar:**
  * `public enum ZombieArchetype { Shambler = 0, Runner = 1, Howler = 2, ArmoredRiot = 3, Stalker = 4, SignalHusk = 5 }`
  * `public enum PerkType { VanguardRig = 0, QuickHands = 1, FieldMedic = 2, Overdrive = 3, HollowPoint = 4, DeadEye = 5 }`
  * `public enum AmmoModType { None = 0, Incendiary = 1, CryoSlow = 2, ArcChain = 3, ArmorShred = 4 }`
  * `public enum OverclockTier { Tier0 = 0, Tier1 = 1, Tier2 = 2, Tier3 = 3 }`
* **Public Sabitler & Özellikler:**
  * `MaxBarricadePlanks = 6`, `BarricadeRepairSpReward = 15`, `BarricadeWaveSpCap = 150`, `SupplyBoxCostSp = 950`, `GeneratorActivationCostSp = 1500`, `AmmoModCostSp = 1500`, `AmmoModCostSalvage = 60`, `DefaultMaxPerkSlots = 4`, `ExpandedMaxPerkSlots = 6`, `DownedBleedoutSeconds = 45f`, `DownedGraceBeforeDecaySeconds = 15f`, `DownedPerkDecayIntervalSeconds = 10f`
  * `public IReadOnlyDictionary<ZombieArchetype, ZombieArchetypeSpec> Zombies { get; }`
  * `public IReadOnlyDictionary<WeaponId, WeaponSpec> Weapons { get; }`
  * `public IReadOnlyDictionary<PerkType, PerkSpec> Perks { get; }`
* **Public Metotlar (gerçek imzalar):**
  * `public void RegisterZombie(ZombieArchetypeSpec spec)`
  * `public void RegisterWeapon(WeaponSpec spec)`
  * `public void RegisterPerk(PerkSpec spec)`
  * `public static float GetOverclockDamageMultiplier(OverclockTier tier)`
  * `public static void GetOverclockCost(OverclockTier targetTier, out int costSp, out int costSalvage)`
  * `public static BalanceCatalog CreateDefaultV2()`
  * **`public CatalogChecksum ComputeChecksum()`** *(Not: dönüş tipi `string` değil `CatalogChecksum`’dır; `CultureInfo.InvariantCulture` kullanır. `SchemaVersion` veya `GetOverclockAmmoMultiplier` şu an `BalanceCatalog.cs` içinde YOKTUR.)*

### 4.3 `CoopEconomyEscrow.cs` (`namespace LastSignal.CoopZombies.Domain`)
* **`TransactionStatus` Tam Enum Üyeleri** *(Not: `DuplicateCommand` DEĞİL, **`DuplicateIgnored`**)*:
```csharp
public enum TransactionStatus
{
    Committed = 0,
    DuplicateIgnored = 1,
    InsufficientFunds = 2,
    PowerOffline = 3,
    AlreadyOwned = 4,
    PerkSlotsFull = 5,
    ZoneAlreadyUnlocked = 6,
    BarricadeFull = 7,
    InvalidState = 8
}
```
* **`CombatRewardType`:** `Hit = 0, BodyKill = 1, HeadshotKill = 2, MeleeKill = 3, ReviveTeammate = 4, RelayQuestStep = 5`
* **`TransactionResult`:** `TransactionResult(TransactionStatus status, int signalPointsDelta = 0, int salvageDelta = 0)` + `Status`, `SignalPointsDelta`, `SalvageDelta`, `Succeeded`
* **`PlayerMatchLedger`:** `PlayerMatchLedger(MatchPlayerId playerId, int startingSp = 500)`, `PlayerId`, `SignalPoints`, `Salvage`, `BarricadeSpEarnedThisWave`, `MaxPerkSlots`, `WeaponOverclockTier`, `WeaponAmmoMod`, `IsDowned`, `IsDead`, `DownedElapsedSeconds`, `PerksDecayedCount`, `ActivePerks`, `HasPerk(PerkType perk)`
* **`CoopEconomyEscrow` Constructor & Public Metot İmzaları** *(Not: `AdvanceDownedDecay` DEĞİL, **`TickDownedState`**)*:
  * `public CoopEconomyEscrow(BalanceCatalog catalog)`
  * `public bool PowerGridOnline { get; }`
  * `public IReadOnlyCollection<ZoneId> UnlockedZones { get; }`
  * `public PlayerMatchLedger RegisterPlayer(MatchPlayerId playerId, int startingSp = 500)`
  * `public PlayerMatchLedger GetPlayer(MatchPlayerId playerId)`
  * `public void RegisterBarricade(SocketId socketId, int initialPlanks = BalanceCatalog.MaxBarricadePlanks)`
  * `public int GetBarricadePlanks(SocketId socketId)`
  * `public bool DamageBarricade(SocketId socketId)`
  * `public void OnNewWave()`
  * `public TransactionResult AwardCombatAction(CommandId commandId, MatchPlayerId playerId, CombatRewardType rewardType, bool doubleSignalActive)`
  * `public void GrantSalvage(MatchPlayerId playerId, int amount)`
  * `public TransactionResult SpendSignalPoints(CommandId commandId, MatchPlayerId playerId, int costSp)`
  * `public TransactionResult RepairBarricade(CommandId commandId, MatchPlayerId playerId, SocketId socketId)`
  * `public TransactionResult UnlockZoneDoor(CommandId commandId, MatchPlayerId playerId, ZoneId zoneId, int costSp)`
  * `public TransactionResult ActivatePowerGrid(CommandId commandId, MatchPlayerId playerId, int costSp = BalanceCatalog.GeneratorActivationCostSp)`
  * `public TransactionResult PurchasePerk(CommandId commandId, MatchPlayerId playerId, PerkType perk)`
  * `public TransactionResult PurchaseOverclock(CommandId commandId, MatchPlayerId playerId, OverclockTier targetTier)`
  * `public TransactionResult PurchaseAmmoMod(CommandId commandId, MatchPlayerId playerId, AmmoModType mod)`
  * `public void EnterDownedState(MatchPlayerId playerId)`
  * **`public void TickDownedState(MatchPlayerId playerId, float deltaSeconds)`**
  * `public TransactionResult RevivePlayer(CommandId commandId, MatchPlayerId rescuerId, MatchPlayerId downedId)`

### 4.4 `MetaProfileStore.cs` (`namespace LastSignal.CoopZombies.Domain`)
* **Gerçek Dosya Adları** *(Not: `profile.json` / `profile.json.bak` DEĞİL)*:
  * Birincil: **`meta_profile.dat`**
  * Yedek: **`meta_profile.bak`**
  * Geçici atomik yazım: **`meta_profile.tmp`**
  * Karantina dizini: **`quarantine/corrupt_{yyyyMMddHHmmssfff}.dat`**
* **Yardımcı Tipler:**
  * `public sealed class MetaProfileData` (`SchemaVersion = 1`, `SteamId`, `Generation`, `AccountXp`, `AccountLevel`, `WeaponKills`, `MapHighestWave`, `MapExfilBadges`)
  * `public enum ProfileLoadStatus { LoadedPrimary = 0, RecoveredFromBackupQuarantinedPrimary = 1, CreatedFresh = 2 }`
  * `public readonly struct ProfileLoadResult` (`Status`, `Profile`, `QuarantinedFilePath`, ctor `ProfileLoadResult(ProfileLoadStatus status, MetaProfileData profile, string quarantinedFilePath = null)`)
* **`MetaProfileStore` Constructor & Public Metotlar:**
  * `public MetaProfileStore(string directoryPath)`
  * `public void SaveAtomic(MetaProfileData profile)`
  * `public ProfileLoadResult LoadOrRecover(SteamAccountId accountId)`
  * `public MetaProfileData FlushHostDropProgress(SteamAccountId accountId, long earnedXp, IReadOnlyDictionary<string, int> weaponKillsDelta)`

### 4.5 `WaveDirectorDomain.cs` (`namespace LastSignal.CoopZombies.Domain`)
* **Enum & Structlar:**
  * `public enum MatchPhase { Lobby = 0, Intermission = 1, Spawning = 2, Active = 3, BlackoutWave = 4, ExfilSiege = 5, VictoryExfil = 6, EndlessMode = 7, SquadWipe = 8 }`
  * `public readonly struct QueuedZombieEntry` (`Archetype`, `InitialHealth`, `RequeuedEntityId`, ctor `(ZombieArchetype archetype, float initialHealth, int requeuedEntityId = 0)`)
  * `public readonly struct WaveClearReward` (`ClearedWave`, `WasBlackoutWave`, `GrantMaxAmmo`, `BonusSalvagePerPlayer`, ctor `(int clearedWave, bool wasBlackoutWave, bool grantMaxAmmo, int bonusSalvagePerPlayer)`)
* **Sabitler & Özellikler:**
  * `MaxActiveCap = 40`, `ExfilUnlockWave = 15`, `BlackoutBonusSalvage = 100`
  * `Phase`, `CurrentWave`, `PlayerCount`, `ActiveCap`, `PendingInQueue`, `ActiveCount`, `RemainingTotal`, `IsBlackoutWave`, `CanStartExfil`
* **Constructor & Public Metotlar:**
  * `public WaveDirectorDomain(BalanceCatalog catalog, int playerCount)`
  * `public static int CalculateTotalZombies(int wave, int playerCount)`
  * `public static int CalculateActiveCap(int playerCount)`
  * `public static int CalculateZombieBaseHealth(int wave)`
  * `public void StartMatch()`
  * `public void BeginNextWave()`
  * `public bool TrySpawnNext(out int entityId, out QueuedZombieEntry entry)`
  * `public bool RequeueStrandedZombie(int entityId, ZombieArchetype archetype, float remainingHp)`
  * `public bool RegisterZombieKilled(int entityId, out WaveClearReward? clearReward)`
  * `public void OnPlayerDisconnected(int remainingPlayers)`
  * `public void BeginExfilSiege()`
  * `public void CompleteExfil(bool continueEndless)`
  * `public void TriggerSquadWipe()`

### 4.6 `CoopPolygonThemeCatalog.cs` (`namespace LastSignal.CoopZombies.Runtime`)
* **Yardımcı Struct** *(Not: `WeaponViewModelEntry` DEĞİL, **`PolygonWeaponViewEntry`**)*:
```csharp
[Serializable]
public struct PolygonWeaponViewEntry
{
    public string WeaponId;
    public GameObject Prefab;
}
```
* **Sınıf & Serialized Alanlar (`ScriptableObject`):**
  * `[CreateAssetMenu(menuName = "Last Signal/Coop Zombies/POLYGON Theme Catalog", fileName = "CoopPolygonThemeCatalog")]`
  * `public sealed class CoopPolygonThemeCatalog : ScriptableObject`
  * Zombie Prefab alanları: `ShamblerPrefab`, `RunnerPrefab`, `HowlerPrefab`, `ArmoredRiotPrefab`, `StalkerPrefab`, `SignalHuskPrefab` (`public GameObject`)
  * Arena Prop Prefab alanları: `BarricadePlankPrefab`, `SupplyBoxPrefab`, `PowerGeneratorPrefab`, `OverclockBenchPrefab`, `PerkMachinePrefab`, `WallBuyFramePrefab`, `ExfilRadioPrefab` (`public GameObject`)
  * Silahlar: `public PolygonWeaponViewEntry[] WeaponViewModels = Array.Empty<PolygonWeaponViewEntry>();`
  * Palet renkleri (`public Color`): `GroundColor`, `ConcreteColor`, `StructureDarkColor`, `WoodPlankColor`, `MetalAccentColor`, `EmergencyAmberColor`, `PowerActiveCyanColor`, `OverclockMagentaColor`, `ExfilGreenColor`
  * Public Metotlar: `GetZombiePrefab(ZombieArchetype archetype)`, `GetWeaponViewModel(WeaponId weaponId)`, `GetZombieColor(ZombieArchetype archetype)`, `public static Color GetPerkColor(PerkType perk)`, `public Material CreateRuntimeLitMaterial(Color baseColor, float smoothness = 0.18f, Color? emission = null)`

### 4.7 `CoopZombiesHud.cs` (`namespace LastSignal.CoopZombies.Runtime`, Üst 60 Satır Özeti)
* Sınıf imzası: `public sealed class CoopZombiesHud : MonoBehaviour`
* Serialized alanlar: `[SerializeField] private CoopZombieMatchController _match;`, `[SerializeField] private CoopPlayerController _player;`
* Girdi okuma: `using UnityEngine.InputSystem;` — `Update()` içinde `Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame` ile `_showNetcodeTelemetry` toggle’ı.

### 4.8 Mevcut Test Dosyaları & NUnit Yapısı (`Assets/LastSignal/Scripts/Tests/CoopZombies/`)
* **Tam Dosya Listesi (`7` `.cs` dosyası, toplam `25` `[Test]` metodu, `0` `[TestCase]`):**
  1. `CoopEconomyEscrowTests.cs` (`4` `[Test]`)
  2. `CoopWeaponLoadoutTests.cs` (`3` `[Test]`)
  3. `CoopZombiesArchitectureBoundaryTests.cs` (`4` `[Test]`)
  4. `LagCompensationBufferTests.cs` (`2` `[Test]`)
  5. `MetaProfileStoreTests.cs` (`3` `[Test]`)
  6. `NetcodeSpikeCodecTests.cs` (`2` `[Test]`)
  7. `WaveDirectorDomainTests.cs` (`7` `[Test]`)
* **Kullanılan NUnit / Öznitelik Deseni (`CoopEconomyEscrowTests.cs` örneği):**
  * `using LastSignal.CoopZombies.Domain;` + `using NUnit.Framework;`
  * Sınıf düzeyinde `[TestFixture]` özniteliği **kullanılmıyor** (`public sealed class CoopEconomyEscrowTests`).
  * Metot düzeyinde `[Test]` ve `Assert.That(..., Is.EqualTo(...))` / `Is.True` assertions kullanılıyor.
  * `LastSignal.CoopZombies.Tests.asmdef` `"noEngineReferences": true` ve `"references": ["LastSignal.CoopZombies.Domain"]` kuralına bağlıdır — yani `Tests` assembly’si içine `UnityEngine` bağımlı test yazılacaksa ayrı bir Runtime Test assembly açılmalı ya da Domain/Pure C# testleri `Tests` içinde tutulmalıdır.

---

## 5. Açık `S003` / `G0` Kalemleri & `S005` Köprü Risk Notu

### 5.1 `03_G0_Gate_Checklist.md` ve `urp_verification_audit.json` İçindeki Açık (`OWNER_PENDING`) Maddeler
1. **Unity Editor Derleme & `LastSignal.CoopZombies.Tests` (`OWNER_PENDING`):** Unity `6000.5.0f1` Editor Console üzerinde `0` compile hatası + `Window > General > Test Runner > EditMode > LastSignal.CoopZombies.Tests` (`25/25 PASS`).
2. **Oynanabilir Low-Poly Arena (`CZ_Arena_AshCreek.unity`) (`OWNER_PENDING`):** Unity > `Last Signal > Coop Zombies > 1. Build Playable Low-Poly Arena (Ash Creek)` + PlayMode smoke test + `0` pembe piksel / shader hatası (`urp_verification_audit.json` -> `"unityEditorArenaPlaytest": "OWNER_PENDING"`).
3. *Doküman Senkron Notu:* `03_G0_Gate_Checklist.md` henüz `version: 3.0.0` ve eski `S003_Combat_Reload_and_Audio_Bridge.md` linkini taşıyor (v4.0.0 planında `S003` = `S003_G0_Editor_Signoff_and_URP_Baseline.md`).

### 5.2 `cz-s002-verify.py` `LastSignal.Runtime` Yasağının `S004` ve `S005` Tasarımına Etkisi
* **Gerçek Kural:** `Tools/cz-s002-verify.py` şu an `LastSignal.CoopZombies.Runtime.asmdef` içindeki `references[]` listesinde `'LastSignal.Runtime'` görürse **`FAIL_S002_STATIC_AUDIT`** veriyor (`FORBIDDEN_RUNTIME_REFS`).
* **`S004` Tasarım Kısıtı (`ICoopWeaponDriver`, `ICoopZombieDriver`, `ICoopTelemetrySink`, `CoopPerfOverlayStub`):**
  * `ICoopTelemetrySink` → `LastSignal.CoopZombies.Domain` içinde saf C# (`0` UnityEngine referansı).
  * `ICoopWeaponDriver`, `ICoopZombieDriver`, `CoopPerfOverlayStub` → `LastSignal.CoopZombies.Runtime` içinde yer almalı ve **`LastSignal.Runtime` tiplerine/namespace’lerine kesinlikle referans vermemeli**, yalnızca `LastSignal.CoopZombies.Domain` + temel `UnityEngine` / `Unity.Profiling` tiplerini kullanmalıdır. Böylece `cz-s002-verify.py` `S004` sonunda da **`PASS_S002_STATIC_AUDIT`** kalır.
  * `LastSignal.CoopZombies.Tests.asmdef` `"noEngineReferences": true` ve yalnızca `"LastSignal.CoopZombies.Domain"` referanslı olduğu için, `CoopTelemetryStubTests` ve `tr-TR` / `en-US` `BalanceCatalog.ComputeChecksum()` testleri **Pure C# / Domain veya `Domain.Tests` sınıfı** olarak yazılmalıdır (`Runtime` monobehaviour’ları referans ederse derlenmez).
* **`S005` (*Hybrid Combat Bridge*) Mimari Seçeneği (Şimdiden Kararlaştırılmalı):**
  * `S005`’te gerçek `LastSignal.Runtime` (`WeaponController`, `ZombieController`, `ProductionAudio`) köprüsü yazılırken iki temiz yoldan biri seçilmelidir:
    1. **Önerilen Yol — Ayrı `LastSignal.CoopZombies.Bridge.asmdef`:** `LastSignal.CoopZombies.Bridge` hem `LastSignal.CoopZombies.Runtime` hem `LastSignal.Runtime`’a referans verir, `ICoopWeaponDriver` / `ICoopZombieDriver` arayüzlerini implemente eder. Böylece `CoopZombies.Runtime` içindeki temiz sınır (`FORBIDDEN_RUNTIME_REFS`) bozulmaz.
    2. **Alternatif Yol:** `LastSignal.CoopZombies.Runtime.asmdef` içine `LastSignal.Runtime` ekleyip `Tools/cz-s002-verify.py` içindeki `FORBIDDEN_RUNTIME_REFS` listesinden `'LastSignal.Runtime'`’ı bilinçli kaldırmak ve döngüsel bağımlılık (`LastSignal.Runtime` -> `CoopZombies.*` yasak) testi eklemek.
