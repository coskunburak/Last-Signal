---
doc_id: LS-HANDOFF-S008-GROUNDTRUTH
project: Project Last Signal
date: 2026-12-03
audit_mode: Read-Only Allowlist Ground-Truth Extraction
---

# `S008` (`P01` ViewModels, `FirstPersonWeaponGrip` & URP Overlay Rig) — Repo Ground-Truth Handoff

> **Amaç:** Gemini Neon'un (veya kodlayıcı ajanın) repo taraması yapmadan **%100 doğrulanmış dosya yolları, MRPoly prefab/materyal envanteri, `.asmdef` sınırları, URP `17.5.0` Overlay Camera kuralları ve gerçek C# imzalarıyla** `S008` (*MRPoly ViewModels, FirstPersonWeaponGrip & ADS/Sway/Kick Rigging*) için sıfır halüsinasyonlu, production-level bir **Master Execution Prompt** üretmesini sağlamak.

---

## 1. Ortam & Post-`S005–S007` Güncel Anlık Görüntüsü (`2026-12-03`)

| Bileşen | Gerçek Doğrulanmış Durum | Kaynak |
|---|---|---|
| **Unity Sürümü** | `6000.5.0f1 (88b47c5e7076)` (`/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity`) | `S005_S007_PlayMode.log` |
| **.NET SDK Sürümü** | `.NET SDK 9.0.306` (`osx-arm64`) | `dotnet --version` |
| **Unity Lock (`Temp/UnityLockfile`)** | `ABSENT` (Unity Editor şu an kapalı) | `test -f Temp/UnityLockfile` |
| **Render Pipeline & Renderer** | `URP 17.5.0` — `PC_RPAsset.asset` & `PC_Renderer.asset` (`OpaqueLayerMask: 4294967295`) | `Assets/LastSignal/Settings/Rendering/` |
| **Input Sistemi** | New Input System ONLY (`activeInputHandler: 1`) | `ProjectSettings/ProjectSettings.asset` |
| **Statik Denetimler (`cz-ci-run-all.py`)** | `cz-s001` → `PASS_STATIC_AUDIT` · `cz-s002` → `PASS_S002_STATIC_AUDIT` | `01_S005_S007_Completion_Report.md` |
| **`.NET 9` & EditMode (`CzDomainVerify` / `Tests`)** | **`41/41 PASS`** (`0` `error CS`, **`0` `LastSignal.*` uyarısı**) | `S005_S007_EditMode.xml` |
| **Unity PlayMode (`CoopZombiesPlayMode`)** | **`5/5 PASS`** (`0 B/frame` steady GC 60 atışta doğrulandı) | `S005_S007_PlayMode.xml` |

### Unity `6000.5.0f1` Zorunlu API Uyarıları (Son Derlemede Kanıtlandı)
- `UnityEngine.Object.GetInstanceID()` → **`error CS0619`** (derleme hatasıdır!). Gerekirse `System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj)` kullan.
- `Object.FindObjectsByType<T>(FindObjectsSortMode.None)` → **`warning CS0618`**. Parametresiz `FindObjectsByType<T>()` kullan.
- `Object.DestroyImmediate` / `Object.Destroy` → Aynı dosyada `using System;` varsa `UnityEngine.Object.DestroyImmediate(...)` şeklinde tam nitele (`CS0104` önlemi).

---

## 2. `.asmdef` Sınırları & URP Erişimi (`S008`)

Mevcut assembly grafiği strictly acyclic'tir ve **`LastSignal.CoopZombies.Runtime.asmdef`** halihazırda hem **`Unity.RenderPipelines.Core.Runtime`** hem de **`Unity.RenderPipelines.Universal.Runtime`** referanslarına **SAHİPTİR**! Dolayısıyla `UniversalAdditionalCameraData`, `CameraRenderType.Overlay` ve `cameraStack` doğrudan `LastSignal.CoopZombies.Runtime` içinde kullanılabilir (`LastSignal.Runtime` referansına gerek yoktur!).

| Assembly | `noEngineReferences` | Referanslar | Kural |
|---|---|---|---|
| `LastSignal.CoopZombies.Domain` | `true` | `[]` | `using UnityEngine;` YASAK |
| `LastSignal.CoopZombies.Runtime` | `false` | `Domain`, `Unity.InputSystem`, `Unity.RenderPipelines.Core.Runtime`, `Unity.RenderPipelines.Universal.Runtime` | `LastSignal.Runtime` YASAK (`cz-s002-verify.py`); `UnityEngine.Input.` alt-dizesi yorumlarda bile YASAK |
| `LastSignal.CoopZombies.Bridge` | `false` | `Domain`, `Runtime`, `LastSignal.Runtime`, `Unity.InputSystem` | `LastSignal.Runtime` adaptörleri burada yaşar |
| `LastSignal.CoopZombies.Editor` | `false` | `Domain`, `Runtime`, `Unity.RenderPipelines.Core.Runtime`, `Unity.RenderPipelines.Universal.Runtime` | `Editor` only |
| `LastSignal.CoopZombies.Tests` | `true` | `Domain` | `Tools/CzDomainVerify/CzDomainVerify.csproj` tarafından glob'lanır (`UnityEngine` YASAK!) |
| `LastSignal.CoopZombies.PlayModeTests` | `false` | `Domain`, `Runtime`, `Bridge`, `LastSignal.Runtime`, `Unity.InputSystem`, `TestRunner`, `nunit.framework.dll` | Tüm Unity/MonoBehaviour/Camera/PlayMode testleri burada |

---

## 3. Gerçek `Assets/ThirdParty/Weapons/` & `CoopPolygonThemeCatalog` Envanteri (Kritik!)

### 3.1 MRPoly Low Poly Weapons Set (Gerçek Disk Yolları)
`Assets/ThirdParty/Weapons/MRPoly/Low Poly Weapons Set/` altında **3 temel FBX** ve **16 renk varyantı prefab** bulunur (6 ayrı silah modeli değildir; 7 Co-op Zombies silahı bu 3 temel modelin farklı renk/ölçek varyantlarıyla deterministik eşlenir):

| Kategori | Gerçek Prefab Yolları (`Assets/ThirdParty/Weapons/MRPoly/Low Poly Weapons Set/Prefabs/...`) |
|---|---|
| **Tactical Pistol (5 prefab)** | `Tactical Pistol/Tactical Pistol (Black).prefab`, `Tactical Pistol (Blue).prefab`, `Tactical Pistol (Gold).prefab`, `Tactical Pistol (Grip Brown).prefab`, `Tactical Pistol (White).prefab` |
| **Pump Shotgun (4 prefab)** | `Pump Shotgun/Pump Shotgun (Black).prefab`, `Pump Shotgun (Blue).prefab`, `Pump Shotgun (Brown-Gold).prefab`, `Pump Shotgun (White-Gray).prefab` |
| **Assault Rifle (7 prefab)** | `Assault Rifle/Assault Rifle (Black).prefab`, `Assault Rifle (Black-Orange).prefab`, `Assault Rifle (Black-White).prefab`, `Assault Rifle (Blue).prefab`, `Assault Rifle (Brown-Gold).prefab`, `Assault Rifle (Red-Black).prefab`, `Assault Rifle (White).prefab` |

* **MRPoly Materyal / Shader Doğrulaması:** `Assets/ThirdParty/Weapons/MRPoly/Low Poly Weapons Set/Materials/` altındaki **`19/19`** `.mat` dosyasının tamamı **`m_Shader: {fileID: 4800000, guid: 933532a4fcc9baf4fa0491de14d08ed7, type: 3}` (`Universal Render Pipeline/Lit`)** kullanır — ek shader migrasyonu gerekmez ve **0 pembe piksel** garantilidir!
* **Önerilen 7 Co-op Silah ↔ MRPoly Prefab Eşlemesi (Görsel Ayırt Edicilik + Sıfır Ücretli Varlık):**
  1. `wpn_m9_9mm` → `Tactical Pistol (Black).prefab`
  2. `wpn_357_revolver` → `Tactical Pistol (Gold).prefab` (veya `Tactical Pistol (Grip Brown).prefab`)
  3. `wpn_compact_45` → `Assault Rifle (Black-White).prefab` (kompakt SMG ölçek normalize, ör. Z ölçek `0.78f`)
  4. `wpn_m870_pump` → `Pump Shotgun (Black).prefab`
  5. `wpn_ar556_carbine` → `Assault Rifle (Black-Orange).prefab`
  6. `wpn_mk14_scout` → `Assault Rifle (Brown-Gold).prefab` (uzun namlu/scout ölçek normalize, ör. Z ölçek `1.12f`)
  7. `wpn_arc_disruptor` → `Assault Rifle (Blue).prefab` (Wonder Weapon mavi/cyan profil)

### 3.2 `CrowbarLowPoly` Gerçek Disk Durumu (`ADR-012` Uyarısı!)
* `Assets/ThirdParty/Weapons/CrowbarLowPoly/source/Crowbar.zip` arşivi **açılmamıştır** — diskte `Crowbar.fbx` veya `Crowbar.prefab` **YOKTUR**! Yalnızca `textures/Crowbar- Texture.png` ve `textures/Rust.jpg` mevcuttur.
* **Kural:** `S008` içinde kesinlikle var olmayan bir `Crowbar.fbx` yoluna referans verme! `S009` (*Quick-Melee Crowbar*) için sıfır-kod değişim kapısı olarak `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_Crowbar_Proxy.prefab` (temiz URP Lit low-poly levye geometrisi + `CoopWeaponViewModelRig`) üret ve `CoopPolygonThemeCatalog.WeaponViewModels` içine `"wpn_crowbar_melee"` anahtarıyla kaydet.
* **Vendor Değişmezliği (`ADR-012` / `cz-s001`):** `Assets/ThirdParty/Weapons/` altına kesinlikle betik veya düzenlenmiş prefab kaydetme! Tüm normalize edilmiş sarmalayıcı prefab'ları **`Assets/LastSignal/Prefabs/CoopZombies/ViewModels/`** altında oluştur (içine MRPoly prefab'ını alt nesne olarak instantiate edip `CoopWeaponViewModelRig` + `MuzzleSocket` + `EjectionPort` + `AdsSightAnchor` + Layer `29` ekle).

---

## 4. Kritik Sınıf Çakışması & Mevcut Kod Referansları

### 4.1 `LastSignal.FirstPersonWeaponGrip` vs `CoopFirstPersonWeaponGrip`
* `Assets/LastSignal/Scripts/Runtime/Character/FirstPersonWeaponGrip.cs` (`namespace LastSignal`) **HALİHAZIRDA MEVCUTTUR** ve 285 satırlık tam Generic-rig 15 parmak IK bileşenidir (`ValidAuthoring` 15 sağ parmak + 15 sol parmak + `CharacterWeaponPoseProfile` + `CharacterWeaponSockets` zorunlu kılar; yoksa `"Incomplete FPS grip authoring."` hatası basıp kendini kapatır!).
* `CZ_Arena_AshCreek.unity` içindeki `CoopPlayer` henüz humanoid/generic kol iskeleti taşımaz (kol IK bağlaması `S046`'dadır).
* **Zorunlu Tasarım Kararı:** `S008` içinde `LastSignal.FirstPersonWeaponGrip`'i zorlamaya çalışmak yerine, **`LastSignal.CoopZombies.Runtime`** altında **`CoopWeaponViewModelRig.cs`** ve **`CoopFirstPersonWeaponGrip.cs`** sınıflarını yaz!
  * `WeaponViewPresenter.cs` (satır 121–130) içindeki **kanıtlanmış nişangah hizalama matematiğini** (`alignToSight`: `localSight = root.InverseTransformPoint(AdsSightAnchor.position)`, `localSightRot = Quaternion.Inverse(root.rotation) * AdsSightAnchor.rotation`, `alignedRot = Quaternion.Inverse(localSightRot)`, `alignedPos = new Vector3(0, 0, sightDistance) - alignedRot * Vector3.Scale(localSight, root.localScale)`) doğrudan `CoopFirstPersonWeaponGrip` içinde sıfır-GC olarak uygula!

### 4.2 `CoopPolygonThemeCatalog.cs` (`namespace LastSignal.CoopZombies.Runtime`)
* `WeaponViewModels` dizisi şu an `CoopPolygonThemeCatalog.asset` içinde boştur (`WeaponViewModels: []`).
* `GetWeaponViewModel(WeaponId weaponId)` metodu `string.Equals(WeaponViewModels[i].WeaponId, weaponId.Value, StringComparison.OrdinalIgnoreCase)` ile prefab döner.
* `Assets/LastSignal/Scripts/CoopZombies/Editor/` altında bir Editor authoring menüsü (`CoopS008ViewModelAuthoringMenu.cs` — `-executeMethod` ile headless çalışabilen!) yazarak:
  1. `Assets/LastSignal/Prefabs/CoopZombies/ViewModels/VM_<weaponId>.prefab` prefab'larını (7 ateşli silah + `VM_Crowbar_Proxy.prefab`) üret, collider'larını kaldır, mesh'leri Layer `29` (`FirstPersonViewmodel`) yap, `CoopWeaponViewModelRig` (`MuzzleSocket`, `EjectionPort`, `AdsSightAnchor`) ekle.
  2. `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset` içindeki `WeaponViewModels[]` dizisini bu 8 prefab ile doldurup `EditorUtility.SetDirty` + `AssetDatabase.SaveAssets()` yap!

### 4.3 `BalanceCatalog.cs` (`WeaponBallisticsSpec` Uzantısı)
* Mevcut `WeaponBallisticsSpec` constructor'ı (`Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`) 9 parametre alır:
  `WeaponBallisticsSpec(WeaponId weaponId, float hipfireSpreadDegrees, float adsSpreadDegrees, float recoilPitchDegrees, float recoilYawDegrees, float recoilRecoveryPerSecond, float maxRangeMeters, int pelletCount, int penetrationCount)`
* **Geriye Dönük Uyumlu Uzantı (`S008`):** Sona opsiyonel 10. parametre ekle: **`float adsDurationSeconds = 0.18f`** (aralık `0.14f–0.24f` arasında clamp'li, ör. `wpn_m9_9mm`: `0.14f`, `wpn_compact_45`: `0.15f`, `wpn_357_revolver`: `0.17f`, `wpn_ar556_carbine`: `0.19f`, `wpn_m870_pump`: `0.21f`, `wpn_arc_disruptor`: `0.20f`, `wpn_mk14_scout`: `0.24f`).
* Yardımcı metot: `public float GetEffectiveAdsDurationSeconds(bool hasDeadEye)` → `hasDeadEye ? AdsDurationSeconds * 0.70f : AdsDurationSeconds` (`DeadEye` `0.70x` ADS geçiş süresi!).
* `ComputeChecksum()` içindeki `"B:..."` satırına `{9:F4}` olarak `b.AdsDurationSeconds` değerini `CultureInfo.InvariantCulture` ile ekle (böylece `tr-TR` == `en-US` paritesi bozulmaz ve `BallisticsAndSpreadDomainTests` yeşil kalır).

### 4.4 URP `17.5.0` Dedicated ViewModel Overlay Camera & Layer `29`
* `ProjectSettings/TagManager.asset` içinde **Layer `29` = `FirstPersonViewmodel`** zaten tanımlıdır!
* **Anti-Wall-Clip URP Kurulumu (`CoopViewModelCameraRig.cs` veya `CoopPlayerController` / `CoopZombiesArenaAuthoringMenu`):**
  1. `Main Camera` (`Base` kamera): `cullingMask &= ~(1 << 29)` (silah viewmodel'ini ana dünyada çizmez).
  2. Child `ViewModelCamera` (`GameObject` under `Main Camera`, localPos `0,0,0`, localRot `identity`):
     - `Camera`: `nearClipPlane = 0.01f`, `farClipPlane = 10f`, `cullingMask = 1 << 29`, `fieldOfView = 62f` (veya Base camera `75°–105°` FOV ile senkron/clamped viewmodel FOV), `depth` kullanılmaz (URP Overlay stack'te sırayla çizilir).
     - `UniversalAdditionalCameraData`: `renderType = CameraRenderType.Overlay` (`renderShadows = false`, isteğe bağlı post-processing off).
     - `mainCam.GetUniversalAdditionalCameraData().cameraStack` içine `viewModelCam` eklenir (`!cameraStack.Contains(viewModelCam)` kontrolüyle idempotent).
  3. Bu sayede oyuncu duvarın dibine yapışsa bile viewmodel **ASLA duvarın içine gömülmez** (`0` wall clipping) ve `AdsSightAnchor` `75°–105°` FOV aralığında temiz hizalanır!

### 4.5 `CoopPlayerController.cs` (`RefreshEquippedViewModel` & `UpdateViewModelPose`)
* Mevcut `RefreshEquippedViewModel()` (`Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs#L524-L571`):
  - `_match?.ThemeCatalog?.GetWeaponViewModel(spec.Id)` varsa prefab'ı `_weaponHolder` altında instantiate eder.
  - `S008`'de: instantiate edilen prefab'ın tüm child `Renderer`/`Transform` katmanlarını Layer `29` (`FirstPersonViewmodel`) yap, `Collider`'ları devre dışı bırak/sil, varsa `CoopWeaponViewModelRig`'i al (yoksa procedural fallback üzerinde geçici `AdsSightAnchor` / `MuzzleSocket` kur), ve sahnedeki/player üzerindeki `CoopFirstPersonWeaponGrip` bileşenine (`BindRig(rig, spec.Id, ballisticsSpec, _weaponHolder)`) bağla!
  - `CoopPlayerController.Update()` içindeki gerçek yatay hız (`_cc.velocity`), `IsGrounded` / zıplama düşüş darbesi (`jumpDip`), `IsSprinting`, `IsAiming`, `IsReloading`, mouse look delta (`Mouse.current.delta.ReadValue()` — `UnityEngine.Input.` YASAK!), ve ateş geri tepmesi (`NotifyShotFired(recoilPitchDeg)`) `CoopFirstPersonWeaponGrip`'e sıfır-GC ile aktarılır (`0 B/frame` steady-state GC!).

---

## 5. Stale `S008.md` Tuzakları Tablosu (ASLA Kopyalama!)

| Stale `S008.md` İfadesi | Gerçek Repo Karşılığı |
|---|---|
| `FirstPersonWeaponGrip.cs` (yeni oluştur) | `LastSignal.Runtime` altında zaten 15-parmak IK sınıfı var! **`CoopFirstPersonWeaponGrip.cs`** (`LastSignal.CoopZombies.Runtime`) oluştur |
| "6 core MRPoly firearm prefabs + CrowbarLowPoly" | Diskte `3` MRPoly FBX (`16` renk varyantı prefab) var; `Crowbar.zip` açılmamış (`Crowbar.fbx` YOK -> `VM_Crowbar_Proxy.prefab` üret) |
| `CoopViewModelAdsPlayModeTests.cs` → `Tests/CoopZombies/` | **KIRILIR!** Tüm PlayMode testleri **`Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/`** (`LastSignal.CoopZombies.PlayModeTests.asmdef`) altına konmalı |
| `string checksumA = _catalog.ComputeChecksum()` | **`CatalogChecksum`** (`.Hex.Length == 64`) |
| `WaveDirectorDomain(_catalog)` / `ComputeActiveCap(4)` | **`new WaveDirectorDomain(_catalog, 4)`** / **`CalculateActiveCap(4)`** |
| `TransactionStatus.Success` / `DuplicateCommand` / `playerSlot: 0` | **`TransactionStatus.Committed`** / **`DuplicateIgnored`** / **`new MatchPlayerId(1)`** |
| `LayerMask("ZombieHitbox", "Environment", "Interactable")` | **YOK!** Gerçek layer'lar: `Default (0)`, `Ignore Raycast (2)`, `EnemyHitRegion (8)`, **`FirstPersonViewmodel (29)`** |

---

## 6. `S008` Net İş Paketleri Özeti

1. **Domain (`BalanceCatalog.cs`):** `WeaponBallisticsSpec.AdsDurationSeconds` (`0.14s–0.24s`), `GetEffectiveAdsDurationSeconds(bool hasDeadEye)` (`0.70x`), `ComputeChecksum()` (`CultureInfo.InvariantCulture`).
2. **Runtime ViewModel Rig & Grip (`CoopZombies/Runtime/`):**
   - `CoopWeaponViewModelRig.cs` (`MuzzleSocket`, `EjectionPort`, `AdsSightAnchor`, `BaseViewScale`, opsiyonel procedural fallback bağlayıcı).
   - `CoopFirstPersonWeaponGrip.cs` (`0 B/frame` steady-state GC, `AdsAmount` interpolasyonu `AdsDurationSeconds` + `DeadEye 0.70x`, `AdsSightAnchor` hizalama across `75°–105°` FOV, velocity-scaled walk bob, jump/land dip, sprint tilt, mouse sway, recoil kick/recovery, reload tilt).
   - `CoopViewModelCameraRig.cs` (Layer `29` URP Overlay Camera kurulumu, `nearClipPlane = 0.01f`, Base camera `75°–105°` FOV senkronu, zero wall clipping).
3. **Player & Arena Entegrasyonu:**
   - `CoopPlayerController.cs` + `CoopZombiesArenaAuthoringMenu.cs` güncellemeleri (`RefreshEquippedViewModel`, `CoopFirstPersonWeaponGrip` + `CoopViewModelCameraRig` + `WeaponRuntimeAdapter` bağlaması).
   - `CoopS008ViewModelAuthoringMenu.cs` (`Editor/`): `7` MRPoly wrapper prefab + `VM_Crowbar_Proxy.prefab` üretimi ve `CoopPolygonThemeCatalog.asset` kaydı (headless `-executeMethod` ile çalıştırılabilir).
4. **Çift Katmanlı Testler & Doğrulama:**
   - Pure C# Domain (`Tests/CoopZombies/WeaponAdsDurationDomainTests.cs`): `0.14s–0.24s` aralıkları, `DeadEye` `0.70x` ADS süresi, `tr-TR`/`en-US` checksum paritesi.
   - PlayMode (`Tests/CoopZombiesPlayMode/CoopViewModelAdsPlayModeTests.cs`): `7` silah + `wpn_crowbar_melee` `CoopPolygonThemeCatalog` yüklemesi, `75°–105°` FOV `AdsSightAnchor` hizalaması, `DeadEye` `0.70x` ADS geçiş hızı, Layer `29` URP Overlay Camera stack & `nearClipPlane == 0.01f`, `60` kare boyunca `0 B` GC (`GC.GetAllocatedBytesForCurrentThread()`).
   - Batchmode kanıtı: `CoopS008ViewModelAuthoringMenu.BuildAndRegisterAllViewModels` + `BuildPlayableArena` + EditMode + PlayMode XML'leri `Docs/06_Implementation_Records/S008_Evidence/` altında!
