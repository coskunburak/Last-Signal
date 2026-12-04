---
doc_id: LS-IMPL-S003-BATCHMODE
sprint: S003
phase: P00
gate: G0
date: 2026-12-02
status: BATCHMODE_PASS_PLAYMODE_OWNER_PENDING
---

# `S003 / Gate G0` — Headless Unity `6000.5.0f1` Batchmode Doğrulama Özeti

## 1. Yürütülen Komutlar ve Çıkış Kodları

| Adım | Komut | Çıkış Kodu | Sonuç | Kanıt |
|---|---|---|---|---|
| Birleşik CI + EditMode | `python3 Tools/cz-ci-run-all.py --run-unity-editmode` | `0` | `PASS_STATIC_AUDIT`, `PASS_S002_STATIC_AUDIT`, `.NET 9 30/30`, Unity EditMode `PASS_OWNER_VERIFIED` (`30/30`) | [G0_EditMode_Results.xml](G0_EditMode_Results.xml), [G0_EditMode.log](G0_EditMode.log) |
| Arena Batchmode İnşası | `"/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity" -batchmode -nographics -quit -projectPath "/Users/burakcoskun/Last Signal" -executeMethod LastSignal.CoopZombies.Editor.CoopZombiesArenaAuthoringMenu.BuildPlayableArena -logFile "Docs/06_Implementation_Records/S003_G0_Evidence/G0_ArenaBuild.log"` | `0` | `[CoopZombies] Built playable Low-Poly POLYGON arena: Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity — Press PLAY in Unity to play Wave 1+!` | [G0_ArenaBuild.log](G0_ArenaBuild.log) |
| Statik Denetim Tekrarı | `python3 Tools/cz-s001-verify.py static-audit && python3 Tools/cz-s002-verify.py static-audit` | `0` | `issueCount: 0`, kökte sıfır artık XML/log | — |

## 2. Derleme, `.meta` ve TestRunner Bulguları

- **Unity Sürümü:** `6000.5.0f1 (88b47c5e7076)`
- **C# Derleme Hataları (`error CS`):** `0`
- **`LastSignal.*` Uyarıları:** Mevcut `CoopZombieMatchController.cs` (satır 545, 548) üzerinde 4 adet `CS0618` (`FindObjectsSortMode` / `FindObjectsByType` deprecation) uyarısı; `S004` ile eklenen 6 yeni betikte `0` uyarı.
- **EditMode TestRunner (`LastSignal.CoopZombies.Tests`):** `total="30"`, `passed="30"`, `failed="0"`, `skipped="0"`, `result="Passed"`.
- **Üretilen Canonical `.meta` Dosyaları (`6/6`):**
  - `Assets/LastSignal/Scripts/CoopZombies/Domain/ICoopTelemetrySink.cs.meta`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopWeaponDriver.cs.meta`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopZombieDriver.cs.meta`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPerfOverlayStub.cs.meta`
  - `Assets/LastSignal/Scripts/Tests/CoopZombies/BalanceCatalogChecksumLocaleTests.cs.meta`
  - `Assets/LastSignal/Scripts/Tests/CoopZombies/CoopTelemetryStubTests.cs.meta`
- **Arena Sahne Çıktısı:** `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity` (`390,977` byte) + `.meta` doğrulandı; `G0_ArenaBuild.log` içinde `error CS`, `Shader error` veya `Exception` bulunmadı.

## 3. Dürüst Kalan Kapsam (`REQ-GOV-001`)

- Headless `-nographics` batchmode çalıştırması derleme, `.meta` üretimi, `30/30` EditMode testi ve sahne inşasını kesin olarak kanıtlar; ancak **etkileşimli görsel PlayMode doğrulamasının** (`WASD`/Fare, Ateş/Reload, `1/2/Q`, `E`, `F3` HUD, `F4` `CoopPerfOverlayStub` ve `0` pembe piksel) yerini tutmaz.
- Sahip Unity Editor'de `CZ_Arena_AshCreek.unity` sahnesini PlayMode'da 1 dakikalık görsel duman testinden geçirip [urp_verification_audit.json](../URP_Baseline/urp_verification_audit.json) içindeki `"unityEditorArenaPlaytest"` alanını `"PASS_OWNER_VERIFIED"` olarak güncellediğinde `Gate G0` tam kapanır.
