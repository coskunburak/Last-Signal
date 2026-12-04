---
doc_id: LS-HANDOFF-S005-S007-GROUNDTRUTH
project: Project Last Signal
date: 2026-12-02
audit_mode: Read-Only Allowlist Ground-Truth Extraction
---

# `S005` + `S006` + `S007` (`P01` Combat Core) — Repo Ground-Truth Handoff

> **Amaç:** Gemini Neon'un (veya bir sonraki kodlama ajanının) repo taraması yapmadan, **%100 gerçek ve doğrudan dosyadan okunmuş C# imzaları, `.asmdef` sınırları, LayerMask'lar, InputAction adları ve bilinen doküman tuzaklarıyla** `S005` (*Hybrid Combat Bridge*), `S006` (*5-Stage Mechanical Reload*) ve `S007` (*Dual-Raycast 0.45m Swarm Grace & Ballistics*) için sıfır halüsinasyonlu, production-level bir **Master Execution Prompt** üretmesini sağlamak.

---

## 1. Ortam & `P00 / Gate G0` Güncel Anlık Görüntüsü (`2026-12-02`)

| Bileşen | Gerçek Doğrulanmış Durum | Kaynak |
|---|---|---|
| **Unity Sürümü** | `6000.5.0f1 (88b47c5e7076)` (`/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity`) | `G0_EditMode.log` |
| **.NET SDK Sürümü** | `.NET SDK 9.0.306` (`osx-arm64`) | `dotnet --version` |
| **Unity Lock (`Temp/UnityLockfile`)** | `ABSENT` (Unity Editor şu an kapalı) | `test -f Temp/UnityLockfile` |
| **Render Pipeline & Input** | `URP 17.5.0` (`PC_RPAsset.asset`), `shaderErrors: 0`, `pinkPixelRatio: 0.0`, New Input System ONLY (`activeInputHandler: 1`) | `urp_verification_audit.json` |
| **Aktif C# Betik Sayısı** | **`124` betik** (`LastSignal.Runtime: 91`, `CoopZombies.Domain: 10`, `CoopZombies.Runtime: 12`, `CoopZombies.Editor: 2`, `CoopZombies.Tests: 9`) | `urp_verification_audit.json` |
| **Statik Denetimler (Bucket A)** | `cz-s001-verify.py static-audit` → `PASS_STATIC_AUDIT` (`0` issue) · `cz-s002-verify.py static-audit` → `PASS_S002_STATIC_AUDIT` (`0` issue) | `cz-ci-run-all.py` |
| **`.NET 9` Domain Testleri** | `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` → **`30/30 PASS`** (`25` S001/S002 + `5` S004) | `01_S004_Completion_and_G0_Handoff.md` |
| **Unity Batchmode (`S003 / G0`)** | EditMode TestRunner: **`30/30 PASS`**, `0` derleme hatası, `6/6` S004 `.meta` üretildi, `CZ_Arena_AshCreek.unity` headless inşa `PASS` | `Docs/06_Implementation_Records/S003_G0_Evidence/` |
| **Kalan `G0` Adımı** | Etkileşimli görsel PlayMode (`WASD`/Fare/`F3`/`F4`/`0` pembe piksel) → `BATCHMODE_BUILD_PASS_INTERACTIVE_PLAYMODE_PENDING` | `urp_verification_audit.json` |
| **Mevcut Derleme Uyarıları** | `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs` satır `545` ve `548` üzerinde `4` adet `CS0618` (`FindObjectsSortMode` / `FindObjectsByType` deprecation); yeni `S004` betiklerinde `0` uyarı | `G0_EditMode.log` |

---

## 2. Tam `.asmdef` Mimarisi & `S005–S007` Yeni Assembly Stratejisi

### 2.1 Mevcut `.asmdef` Dosyaları (Doğrulanmış Gerçek JSON'lar)

#### `Assets/LastSignal/Scripts/Runtime/LastSignal.Runtime.asmdef`
```json
{
  "name": "LastSignal.Runtime",
  "rootNamespace": "LastSignal",
  "references": [
    "Unity.InputSystem",
    "Unity.ugui",
    "Unity.RenderPipelines.Core.Runtime",
    "Unity.RenderPipelines.Universal.Runtime",
    "Unity.Collections"
  ],
  "includePlatforms": [],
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

#### `Assets/LastSignal/Scripts/CoopZombies/Domain/LastSignal.CoopZombies.Domain.asmdef`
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

#### `Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef`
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

#### `Assets/LastSignal/Scripts/Tests/CoopZombies/LastSignal.CoopZombies.Tests.asmdef`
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

### 2.2 `S005–S007` İçin Zorunlu İki Yeni `.asmdef` Kuralı

1. **Köprü Assembly (`LastSignal.CoopZombies.Bridge.asmdef`) — ZORUNLU (`S005`):**
   - `Tools/cz-s002-verify.py` içindeki `FORBIDDEN_RUNTIME_REFS` kuralı, `LastSignal.CoopZombies.Runtime.asmdef` içinde `'LastSignal.Runtime'` referansını **YASAKLAR** (`FAIL_S002_STATIC_AUDIT`).
   - Bu nedenle `WeaponRuntimeAdapter` gibi `LastSignal.Runtime` (`WeaponController`, `WeaponDefinition`, `PlayerInputReader`, `PlayerCombatController`, `WeaponRecoilController`) sınıflarına dokunan adaptörler **`Assets/LastSignal/Scripts/CoopZombies/Bridge/LastSignal.CoopZombies.Bridge.asmdef`** içinde yer almalıdır!
   - Önerilen `references`: `["LastSignal.CoopZombies.Domain", "LastSignal.CoopZombies.Runtime", "LastSignal.Runtime", "Unity.InputSystem"]`.
   - `LastSignal.Runtime` ASLA `LastSignal.CoopZombies.*` referansı almaz (sıfır döngüsel bağımlılık).
   - `CoopPlayerController` (`CoopZombies.Runtime` içinde) yalnızca `ICoopWeaponDriver` arayüzüne (`CoopZombies.Runtime`) konuşur; sahnede bağlı bir `ICoopWeaponDriver` (`WeaponRuntimeAdapter`) varsa onu kullanır, yoksa (mevcut sahne geriye dönük uyumluluğu) yerleşik fallback'i korur.

2. **PlayMode Test Assembly (`LastSignal.CoopZombies.PlayModeTests.asmdef`) — ZORUNLU (`S005–S007`):**
   - `Assets/LastSignal/Scripts/Tests/CoopZombies/` klasöründeki tüm `.cs` dosyaları hem `LastSignal.CoopZombies.Tests.asmdef` (`"noEngineReferences": true`, `"includePlatforms": ["Editor"]`, yalnızca `"LastSignal.CoopZombies.Domain"`) hem de `Tools/CzDomainVerify/CzDomainVerify.csproj` (`.NET 9`) tarafından **doğrudan glob ile derlenir**!
   - **UYARI:** `Assets/LastSignal/Scripts/Tests/CoopZombies/` içine `using UnityEngine;` veya `CoopZombies.Runtime` / `Bridge` kullanan herhangi bir test koyarsanız **`dotnet test` ANINDA KIRILIR!**
   - `CoopWeaponBridgePlayModeTests.cs`, `CoopReloadAndSwarmGracePlayModeTests.cs`, `CoopBallisticsPlayModeTests.cs` gibi tüm Unity `MonoBehaviour` / `UnityTest` / PlayMode testleri **ayrı klasörde** oluşturulmalıdır:
     - Klasör: `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/`
     - `.asmdef`: `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/LastSignal.CoopZombies.PlayModeTests.asmdef` (`"noEngineReferences": false`, `"includePlatforms": []` (tüm platformlarda PlayMode koşabilsin diye!), `"optionalUnityReferences": ["TestAssemblies"]`, `"defineConstraints": ["UNITY_INCLUDE_TESTS"]`, `"references": ["LastSignal.CoopZombies.Domain", "LastSignal.CoopZombies.Runtime", "LastSignal.CoopZombies.Bridge", "LastSignal.Runtime", "Unity.InputSystem", "UnityEngine.TestRunner", "UnityEditor.TestRunner"]`).
   - Pure C# Domain birim testleri (`MechanicalReloadStage` saf durum makinesi, deterministic `ShotId` shotgun spread matematiği, `BalanceCatalog` ballistics/checksum testleri) ise `Assets/LastSignal/Scripts/Tests/CoopZombies/` içinde yazılmalıdır ki hem `.NET 9` (`CzDomainVerify`) hem Unity EditMode'da çalışsın!

---

## 3. Statik Denetim & CI Kuralları (`cz-s001`, `cz-s002`, `cz-ci-run-all.py`)

* **`Tools/cz-s001-verify.py static-audit` (`PASS_STATIC_AUDIT`):**
  * Kök dizinde `*.xml`, `patch*.py`, `mono_crash.*`, `run_logic.cs`, `test_linecast.cs` yasak.
  * `CoopZombies/Domain/*.cs` içinde `using UnityEngine`, `using UnityEditor`, `LastSignal.Vehicles`, `LastSignal.WorldCells`, `LastSignal.Gathering`, `LastSignal.Forest`, `LastSignal.Regions`, `LastSignal.VisualSlice` yasak.
  * `Assets/LastSignal/Scripts/Runtime/**/*.cs` altında legacy open-world/loot/HDRP tokenları yasak (`LastSignal.Loot`, `MotionCore`, `UnityEngine.Rendering.HighDefinition`, vb.).
* **`Tools/cz-s002-verify.py static-audit` (`PASS_S002_STATIC_AUDIT`):**
  * `LastSignal.CoopZombies.Runtime.asmdef` içinde `'LastSignal.Runtime'`, `'LastSignal.MotionCore'`, `'MotionCore.Vehicle.Core'` yasak; `LS_HAS_NGO` `versionDefine` zorunlu.
  * `CoopZombies/Runtime/*.cs` ve `CoopZombies/Editor/*.cs` içinde **ham alt-dize aramasıyla** `'UnityEngine.Input.'` (yorum satırları dahil!) yasak! Yalnızca `UnityEngine.InputSystem` kullanılabilir.
  * S002 zorunlu 20 dosya eksiksiz bulunmalı.
* **`Tools/cz-ci-run-all.py`:**
  * Bucket A: `cz-s001-verify.py static-audit` + `cz-s002-verify.py static-audit` + `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo`.
  * Unity Editor kapalıyken `--run-unity-editmode` ile Unity EditMode `LastSignal.CoopZombies.Tests` çalıştırır.

---

## 4. Doğrulanmış Gerçek C# Sembol, İmza & Asset Sözlüğü (`S005–S007`)

### 4.1 `ICoopWeaponDriver.cs` (`Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopWeaponDriver.cs` — `S004`'te oluşturuldu!)
```csharp
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopHitFeedbackTier : byte
    {
        None = 0,
        Body = 1,
        ArmorDeflect = 2,
        CriticalHead = 3,
        KillOrDismember = 4
    }

    public readonly struct CoopWeaponShotResult
    {
        public readonly bool Fired;
        public readonly uint ShotId;
        public readonly Vector3 Origin;
        public readonly Vector3 Direction;
        public readonly CoopHitFeedbackTier HitTier;
        public readonly int HitZombieEntityId;

        public CoopWeaponShotResult(
            bool fired, uint shotId, Vector3 origin, Vector3 direction,
            CoopHitFeedbackTier hitTier, int hitZombieEntityId) { ... }
    }

    public interface ICoopWeaponDriver
    {
        WeaponId ActiveWeaponId { get; }
        bool IsReloading { get; }
        byte CurrentReloadStage { get; } // 0..4 (5-stage mechanical reload)
        void EquipWeapon(WeaponId weaponId, OverclockTier overclockTier, AmmoModType ammoMod, byte savedReloadStage);
        bool TryFire(uint shotId, Vector3 eyeOrigin, Vector3 eyeDirection, out CoopWeaponShotResult result);
        void BeginOrResumeReload(bool hasQuickHands);
        void InterruptReloadForAction();
        bool TryQuickMelee(Vector3 eyeOrigin, Vector3 eyeDirection, out int hitZombieEntityId);
    }
}
```
> **Kritik Not:** `ICoopWeaponDriver` **zaten mevcuttur**; `S005` `WeaponRuntimeAdapter` sınıfı bu tam arayüzü implemente etmeli, imzayı kırmamalıdır (ek bağlama gerekiyorsa `BindLoadout(CoopWeaponLoadout loadout, BalanceCatalog catalog, PlayerMatchLedger ledger = null)` gibi ayrı bir metot eklenebilir).

### 4.2 `CoopWeaponLoadoutDomain.cs` (`namespace LastSignal.CoopZombies.Domain`)
* `WeaponSlotState`:
  * `Spec` (`WeaponSpec`), `AmmoInMag` (`int`), `ReserveAmmo` (`int`), `OverclockTier` (`OverclockTier`), `AmmoMod` (`AmmoModType`), `IsEmpty` (`bool`).
  * `internal` mutator'lar: `Reset(WeaponSpec)`, `TryConsumeRound()`, `CanReload()`, `CompleteReload()`, `RefillFullAmmo()`, `SetOverclockTier(OverclockTier)`, `SetAmmoMod(AmmoModType)`.
  * **EKSİK (`S006`'da eklenecek):** Slot bazlı `MechanicalReloadStage` (`byte` / enum `0..4`), stage bazlı ilerleme / shotgun tek fişek (`LoadSingleShell()` veya `CompleteStageReload(...)`) desteği şu an **YOKTUR**.
* `CoopWeaponLoadout`:
  * `MaxWeaponSlots = 2`, `StarterWeaponId = new WeaponId("wpn_m9_9mm")`.
  * `ActiveSlotIndex` (`int`), `ActiveSlot` (`WeaponSlotState`), `GetSlot(int)`, `OwnsWeapon(WeaponId)`, `FindSlotIndex(WeaponId)`.
  * `EquipOrBuyWeapon(WeaponSpec, out int targetSlotIndex)`, `SwitchSlot(int)`, `CycleSlot()`, `TryConsumeRound()`, `CanReloadActive()`, `CompleteReloadActive()`, `GetEffectiveReloadSeconds(PlayerMatchLedger)` (`QuickHands` -> `0.60f`), `GetEffectiveDamage(bool isHeadshot, PlayerMatchLedger)` (`Overclock` + `HollowPoint` `1.25f`), `SetActiveOverclockTier(OverclockTier)`, `SetActiveAmmoMod(AmmoModType)`, `GrantMaxAmmo()`.

### 4.3 `BalanceCatalog.cs` (`namespace LastSignal.CoopZombies.Domain`)
* **7 Varsayılan Silah (`CreateDefaultV2()`):**
  1. `wpn_m9_9mm` — `"M9 Tact-9mm"`, `BodyDamage=32`, `Headshot=2.2f`, `Mag=15`, `Reserve=120`, `Reload=1.7f`, `Cost=0`, `Wonder=false`
  2. `wpn_357_revolver` — `"357 Signal Revolver"`, `BodyDamage=95`, `Headshot=2.8f`, `Mag=6`, `Reserve=60`, `Reload=2.4f`, `Cost=750`
  3. `wpn_compact_45` — `"Compact-45 SMG"`, `BodyDamage=28`, `Headshot=1.8f`, `Mag=32`, `Reserve=256`, `Reload=1.9f`, `Cost=1250`
  4. `wpn_m870_pump` — `"M870 Pump"`, `BodyDamage=192`, `Headshot=1.6f`, `Mag=8`, `Reserve=64`, `Reload=2.6f`, `Cost=1500`
  5. `wpn_ar556_carbine` — `"AR-556 Carbine"`, `BodyDamage=44`, `Headshot=2.1f`, `Mag=30`, `Reserve=240`, `Reload=2.1f`, `Cost=1750`
  6. `wpn_mk14_scout` — `"MK14 Scout"`, `BodyDamage=88`, `Headshot=2.5f`, `Mag=12`, `Reserve=96`, `Reload=2.3f`, `Cost=2000`
  7. `wpn_arc_disruptor` — `"Arc-Relay Disruptor"`, `BodyDamage=140`, `Headshot=2.0f`, `Mag=12`, `Reserve=72`, `Reload=2.5f`, `Cost=0`, `Wonder=true`
* **Önemli:** `WeaponSpec` şu an **hipfire spread, ADS spread, recoil, pellet count, veya penetration count** alanlarını **İÇERMİYOR** (`S007`'de `WeaponBallisticsSpec` veya `BalanceCatalog` uzantısı olarak eklenmeli; `ComputeChecksum()` `CultureInfo.InvariantCulture` ile deterministik kalmalı ve mevcut `BalanceCatalogChecksumLocaleTests` testlerini bozmamalıdır).

### 4.4 `CoopPlayerController.cs` (`namespace LastSignal.CoopZombies.Runtime`)
* Şu an doğrudan `Keyboard.current` / `Mouse.current` okur ve şu etkileşim tuşlarını kullanır: `W/A/S/D`, `Shift`, `Space`, `T` (El Feneri), `1/2/Q/Scroll` (Silah değiştirme — henüz swap cooldown yok!), `R` (Reload — tek aşamalı basit sayaç), `V` (Quick Melee — `Physics.SphereCast`), `RMB` (ADS), `LMB` (Fire — `Physics.Raycast` + `UnityEngine.Random.Range` pellet saçılması!), `F`/`H` (Interact / Secondary Interact).
* **`S005–S007` Köprü Riski:** `PlayerInputReader` (`LastSignal.Runtime`) vs `CoopPlayerController` (`CoopZombies.Runtime`)!
  * `Assets/LastSignal/Settings/Input/InputSystem_Actions.inputactions` dosyasındaki `Player` action map gerçek aksiyon listesi:
    `['Move', 'Look', 'Attack', 'Interact', 'Crouch', 'Jump', 'Previous', 'Next', 'Sprint', 'Pause', 'Aim', 'Reload', 'Inventory', 'MeleeSlot', 'FirearmSlot', 'Journal', 'SkipTutorial']`.
  * Dikkat: `InputSystem_Actions.inputactions` içinde `1`, `2`, `Q` (veya `QuickSwap`), `QuickMelee (V)`, `Flashlight (T)` aksiyonları **YOKTUR**; `Previous`/`Next` ise mevcuttur. `PlayerInputReader` ayrıca `GameplayActive` false ile başlar (`OnEnable -> SetGameplay(false)`) ve `neutralRequired` ile çalışır.
  * **Mimari Kural:** Köprü adaptörü `PlayerInputReader` mevcutsa (`SetGameplay(true)` veya aksiyonlar aktifse) `Move`, `Look`, `Attack`, `Aim`, `Reload`, `Sprint`, `Jump`, `Previous`/`Next` gibi event/state'leri okuyabilmeli, ama `InputSystem_Actions.inputactions` veya `PlayerInputReader` sahnede atanmamışsa (ör. mevcut `CZ_Arena_AshCreek.unity` içinde `PlayerInputReader` yok!) `CoopPlayerController`'ın mevcut `Keyboard.current` / `Mouse.current` akışı bozulmadan çalışmaya devam etmelidir!

### 4.5 `CoopZombieAgent.cs` & `CoopZombieHitbox` (`namespace LastSignal.CoopZombies.Runtime`)
* `CoopZombieHitbox : MonoBehaviour` → `Agent` (`CoopZombieAgent`), `IsHead` (`bool`), `Bind(CoopZombieAgent agent, bool isHead)`.
* **KRİTİK UYUMSUZLUK:** `CoopZombieHitbox` ve `CoopZombieAgent`, `LastSignal.Runtime`'daki `IDamageable` / `IDamageReceiptReceiver` arayüzlerini **IMPLEMENTE ETMİYOR**!
  * `CoopZombieAgent.ApplyDamage(int amount, bool isHeadshot, AmmoModType ammoMod, CoopPlayerController attacker)`
  * `CoopZombieAgent.ApplyMeleeDamage(int amount, CoopPlayerController attacker)`
  * Dolayısıyla `LastSignal.WeaponFireResolver.Resolve(...)` doğrudan `CoopZombieAgent`'a hasar veremez (`IDamageable` arar)! `S005`/`S007` köprüsünde ya `CoopZombieHitbox`/`WeaponRuntimeAdapter` tarafında köprü hasar iletimi ya da `CoopBallisticsResolver` üzerinden `CoopZombieHitbox` + `IDamageable` her ikisini de destekleyen sıfır-GC çözüm kurulmalıdır (`CoopZombieAgent` şu an `LastSignal.CoopZombies.Runtime` içinde olduğu için `LastSignal.IDamageable`'ı implemente edemez!).

### 4.6 `LastSignal.Runtime` İlgili Sınıfları (`namespace LastSignal`)
* **`WeaponDefinition`** (`ScriptableObject`):
  * Özellikler: `WeaponId`, `WeaponName`, `Category` (`WeaponCategory`), `MagazineCapacity`, `StartingMagazine`, `DefaultReserveAmmo`, `FireMode` (`SemiAutomatic`, `Automatic`), `RoundsPerMinute`, `FireCooldownSeconds`, `MuzzleObstructionRange`, `MaxRange`, `BaseDamage`, `TacticalReloadSeconds`, `EmptyReloadSeconds`, `ReloadCommitNormalized`, `EmptyReloadCommitNormalized`, `EquipSeconds`, `UnequipSeconds`, `AdsFovDegrees`, `AdsTransitionSeconds`, `AdsSensitivityMultiplier`, `RecoilVerticalDegrees`, `RecoilHorizontalRange`, `RecoilRecoverySpeed`, `AdsRecoilMultiplier`, `VisualRecoilKick`.
  * **Sadece `Assets/LastSignal/Data/Combat/WeaponDefinition_AssaultRifle.asset` mevcuttur!** 7 Co-op Zombies silahı (`wpn_m9_9mm` .. `wpn_arc_disruptor`) için `WeaponDefinition` asset'leri henüz yoktur; `S005` içinde kodla (`CreateInstance` / runtime profil eşlemesi veya Editor menüsüyle üretilen ScriptableObject asset'leri) `BalanceCatalog.WeaponSpec` -> `WeaponDefinition` / sürücü profili deterministik bağlanmalıdır.
* **`WeaponRuntimeState`** (`namespace LastSignal`):
  * `enum WeaponState { Holstered, Equipping, Ready, Reloading, Unequipping }`
  * `State`, `CurrentMagazine`, `Condition`, `ReserveAmmo`, `FireCooldownRemaining`, `StateTimer`, `AimAmount`, `IsEmptyReload`, `ReloadCommitted`, `FireRequestConsumed`.
  * **Önemli:** Mevcut `WeaponRuntimeState` yalnızca 2 fazlı (`TryBeginReload` → `TryCommitReload` → `TryCompleteReload`) çalışır ve `TryCancelReload` sadece `Ready`'ye döndürür. `S006`'daki 5 aşamalı (`ReserveLocked -> MagOut -> MagIn -> Chambered -> Ready`) kesilebilir reload ve aşama koruma mantığı `CoopZombies.Domain` içinde saf C# (`MechanicalReloadStateMachine` / `WeaponSlotState`) olarak modellenip `WeaponRuntimeAdapter` ile `WeaponRuntimeState` / `WeaponController` akışına bağlanmalıdır!
* **`WeaponController`** (`MonoBehaviour`), **`WeaponFireResolver`** (`static`), **`WeaponRecoilController`** (`MonoBehaviour`), **`PlayerCombatController`** (`MonoBehaviour`):
  * `WeaponController.Initialize(Transform camera, GameObject shooter, int magazine = -1, int condition = 1000)` — `definition` null ise `enabled = false` yapar ve hata basar!
  * `WeaponController` olayları: `StateChanged`, `ShotFired`, `ShotRejected`, `ReloadCommitted`, `StateTransitioned`, `AmmoChanged`.
  * `WeaponFireResolver.Resolve(...)`: `Physics.Raycast` + `Physics.Linecast` + `ZombieCorpseImpactReceiver.Raycast` kullanır (`RaycastNonAlloc` DEĞİLDİR — bu yüzden `S007` sıfır-GC balistik çözümleyicisi `CoopBallisticsResolver.cs` içinde `Physics.RaycastNonAlloc` ile yazılmalıdır!).

### 4.7 `ProjectSettings/TagManager.asset` Gerçek Physics Layer'ları
| Layer Index | Gerçek Layer Adı | Not |
|---|---|---|
| `0` | `Default` | Arena zemini/duvarları/CoopZombieAgent varsayılanı |
| `1` | `TransparentFX` | |
| `2` | `Ignore Raycast` | `WeaponController.hitMask = ~(1 << 2)` |
| `4` | `Water` | |
| `5` | `UI` | |
| `8` | `EnemyHitRegion` | Mevcut enemy hit layer'ı |
| `29` | `FirstPersonViewmodel` | Viewmodel layer'ı |

> **KRİTİK UYARI:** `S005.md` / `S006.md` / `S007.md` bölüm 10.2'de yazan `"ZombieHitbox"`, `"Environment"`, `"Interactable"` layer adları `TagManager.asset`'te **YOKTUR**! `LayerMask.GetMask("ZombieHitbox")` `0` döner ve raycast hiçbir şeye çarpmaz! Gerçek kodda `~(1 << 2) & ~(1 << 29)` (veya `Physics.DefaultRaycastLayers & ~(1 << 29)`) kullanılmalı ya da layer mask inspector'dan varsayılan güvenli maske ile başlatılmalıdır.

---

## 5. Sprint Planlarındaki (`S005.md`, `S006.md`, `S007.md`) Stale / Hatalı Sembol Uyarıları

`S005.md`, `S006.md`, `S007.md` dosyalarının Bölüm 11 ve 3.3 kısımlarında önceki taslaktan kalma **YANLIŞ** semboller vardır — Gemini Neon üreteceği promptta bunları **ASLA** kullanmamalıdır:

| Yanlış / Stale Doküman İfadesi | Gerçek Kod Tabanı Karşılığı |
|---|---|
| `LastSignal.CoopZombies.Runtime` → `LastSignal.Runtime` referansı | **YASAK!** `cz-s002-verify.py` `FORBIDDEN_RUNTIME_REFS` hatası verir → **`LastSignal.CoopZombies.Bridge.asmdef`** kullan! |
| PlayMode testlerini `Assets/LastSignal/Scripts/Tests/CoopZombies/` içine koymak | **KIRILIR!** Orası `"noEngineReferences": true` + `.NET 9` glob'udur → PlayMode testleri **`Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/`** altına ayrı `.asmdef` ile konmalı! |
| `string checksumA = _catalog.ComputeChecksum();` | Dönüş tipi **`CatalogChecksum`** (`checksumA.Hex.Length == 64`) |
| `new WaveDirectorDomain(_catalog); director.StartMatch(playerCount: 4);` | **`new WaveDirectorDomain(_catalog, playerCount: 4); director.StartMatch();`** |
| `WaveDirectorDomain.ComputeActiveCap(4)` | **`WaveDirectorDomain.CalculateActiveCap(4)`** |
| `escrow.RegisterPlayer(playerSlot: 0);` + `SpendSignalPoints(cmd, playerSlot: 0, amount: 250)` | **`new MatchPlayerId(1)`** (`1..4`), **`escrow.RegisterPlayer(p1)`**, **`escrow.SpendSignalPoints(cmd, p1, 250)`** |
| `TransactionStatus.Success` / `TransactionStatus.DuplicateCommand` | **`TransactionStatus.Committed`** / **`TransactionStatus.DuplicateIgnored`** |
| `[TestFixture]` + `Assert.AreEqual` (NUnit 2 stili) | Repo stili: **`public sealed class ...` (no `[TestFixture]`)** + **`Assert.That(..., Is.EqualTo(...))`** |
| `LayerMask("ZombieHitbox", "Environment", "Interactable")` | **YOK!** Gerçek layer'lar: `Default (0)`, `Ignore Raycast (2)`, `EnemyHitRegion (8)`, `FirstPersonViewmodel (29)` |

---

## 6. `S005` + `S006` + `S007` Birleşik Kapsam Özeti

1. **`S005` — Hybrid Combat Bridge:**
   - `LastSignal.CoopZombies.Bridge.asmdef` oluştur (`Domain`, `Runtime`, `LastSignal.Runtime`, `Unity.InputSystem`).
   - `WeaponRuntimeAdapter : MonoBehaviour, ICoopWeaponDriver` (`LastSignal.CoopZombies.Bridge`) implemente et; `BalanceCatalog.WeaponSpec` -> `WeaponRuntimeAdapter` profil eşlemesi (`7` Co-op silahı), `BindLoadout(CoopWeaponLoadout, BalanceCatalog, PlayerMatchLedger)` ve opsiyonel `PlayerInputReader` adaptörü (`CoopInputBridge.cs` veya `WeaponRuntimeAdapter` entegrasyonu, `PlayerInputReader` yoksa güvenli `Keyboard.current`/`Mouse.current` fallback).
   - `CoopPlayerController.cs` içine `ICoopWeaponDriver` delegasyonu + 2-slot silah değiştirme (`1/2/Q/Scroll`) **swap cooldown** (`0.22s–0.35s`) ekle; `CoopZombieMatchController.cs` satır `545`/`548` `CS0618` uyarılarını temizle (`0` uyarı hedefi).
2. **`S006` — 5-Stage Interruptible Mechanical Reload & QuickHands Parity:**
   - `LastSignal.CoopZombies.Domain` içinde Pure C# `MechanicalReloadStage : byte { Ready = 0, ReserveLocked = 1, MagOut = 2, MagIn = 3, Chambered = 4 }` ve slot bazlı reload aşama sürekliliği (`0% / 25% / 55% / 85% / 100%`) ekle (`WeaponSlotState` + deterministic tick/interrupt API).
   - Sprint ve Quick-Melee kesintisinde `MagOut (Stage 2)` / `MagIn (Stage 3)` aşamasını slot üzerinde koru ve tekrar `R`'ye basıldığında kaldığı aşamadan devam ettir.
   - **Tactical Reload** (şarjörde en az 1 mermi varken reload): `Chambered (Stage 4)` atlanır ve toplam süre `0.85x` (`-15%`).
   - **M870 Pump (`wpn_m870_pump`)** shell-by-shell yükleme + ateş (`Fire`) ile anında kesip ateş edebilme (fire-cancel).
   - **QuickHands Perk:** Aşama sürelerine `0.60x` çarpanı.
   - Pure C# `.NET 9` unit testleri + PlayMode testleri.
3. **`S007` — Dual-Raycast 0.45m Swarm Grace, Ballistics, Recoil & Spread Curves:**
   - `BalanceCatalog.cs` içinde `WeaponBallisticsSpec` (hipfire spread, ADS spread, recoil pitch/yaw/recovery, `PelletCount`, `PenetrationCount`) — `ComputeChecksum()` içine `CultureInfo.InvariantCulture` ile dahil et ve mevcut `tr-TR`/`en-US` testini yeşil tut!
   - `BallisticHitResult` struct'ı + **sıfır-alloc (`0 B/frame`)** `CoopBallisticsResolver.cs` (`Physics.RaycastNonAlloc` ön-ayrılmış `RaycastHit[16]` tamponu, kesinlikle `Physics.RaycastAll` veya per-shot `new` yok).
   - **Dual-Raycast (`0.45m` Swarm Grace):** 1. ışın `0.0m..0.45m` göz çıkışı (yakın sürü duvar klipleme koruması), 2. ışın `0.45m..MaxRange` balistik ışını (`~(1 << 2) & ~(1 << 29)` güvenli maske).
   - **Deterministik `ShotId`-Seeded 8-Pellet Shotgun Spread:** Saf C# deterministik PRNG (`SplitMix32` / `XorShift32` ile `uint shotId` tohumlu — `UnityEngine.Random` YASAK!) ile Host/Client deterministik 8 saçma paterni.
   - Hipfire/ADS recoil kick & recovery + `PerkType.DeadEye` **`0.65x`** spread çarpanı.
   - **`wpn_mk14_scout` ve `OverclockTier >= Tier2`** için **1 hedef delme (penetration)** desteği (aynı zombi entity'sinin birden fazla collider'ını dedup ederek en fazla 2 farklı zombiye isabet).
   - Tam otomatik sürekli atışta (`wpn_compact_45` / `wpn_ar556_carbine`) **`0 B/frame` steady-state GC** doğrulaması (Pure C# testler + PlayMode testleri).
