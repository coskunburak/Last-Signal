---
doc_id: LS-G0-CHECKLIST
version: 3.0.0
date: 2026-12-02
status: IN_PROGRESS_OWNER_UNITY_SIGNOFF
---

# `G0` Çıkış Kapısı Kontrol Listesi (`S001–S002` Çekirdek & Mimari Kilidi)

| Kontrol Maddesi | Kanıt / Araç | Durum |
|---|---|---|
| Modüler Hibrit Kod Tabanı (`ADR-008`) | `Assets/` `1.7 GB`, `91` `LastSignal.Runtime` + `24` `CoopZombies` + `9` Test = `124` betik; saf `URP 17.5.0` & New Input System | **`DONE`** |
| Pure C# Domain (`noEngineReferences: true`) & Birim Testler | `.NET 9` `CzDomainVerify` (`30/30 PASS`) — Wave, Escrow, 2-Slot Loadout, Supply Box, LagComp (`<=200ms`), Binary Codec (`531B`), `MetaProfileStore`, Locale Checksum & Telemetry Stub | **`PASS (OFFLINE)`** |
| Statik Sınır & URP/Input Denetimi (`S001` & `S002`) | `Tools/cz-s001-verify.py static-audit` + `Tools/cz-s002-verify.py static-audit` | **`PASS (0 ISSUES)`** |
| `D-001` Sanat Kilidi | **KİLİTLENDİ:** `Low-Poly POLYGON (URP 17.5.0)` + `CoopPolygonThemeCatalog` (satın alma `S009` / `G3` sonrası) | **`LOCKED`** |
| `D-002` Netcode Kilidi | **KİLİTLENDİ:** `Unity NGO 2.x` + Steam P2P (`ICoopNetworkTransport` / `LS_HAS_NGO`) | **`LOCKED`** |
| Unity Editor Derleme & `LastSignal.CoopZombies.Tests` | Unity `6000.5.0f1` `-batchmode` (`0` derleme hatası, `6/6` `S004` `.meta` üretildi, EditMode `30/30 PASS`) — [G0_EditMode_Results.xml](../S003_G0_Evidence/G0_EditMode_Results.xml) | **`PASS (BATCHMODE 30/30)`** |
| Oynanabilir Low-Poly Arena (`CZ_Arena_AshCreek.unity`) | Headless `BuildPlayableArena` `0` hata ([G0_ArenaBuild.log](../S003_G0_Evidence/G0_ArenaBuild.log)); etkileşimli görsel PlayMode duman testi (`WASD`/Fare/`F3`/`F4`/`0` pembe piksel) bekliyor | **`PARTIAL (BATCHMODE BUILD PASS · PLAYMODE OWNER_PENDING)`** |

**`G0` Kapanış Kuralı:** Headless derleme, `.meta` üretimi, `30/30` EditMode testi ve `CZ_Arena_AshCreek.unity` sahne inşası batchmode ile doğrulandı; sahip Unity Editor içinde `CZ_Arena_AshCreek.unity` PlayMode görsel duman testini yeşil gördüğünde [S003_G0_Editor_Signoff_and_URP_Baseline.md](../../05_Production_Plan/sprints/S003_G0_Editor_Signoff_and_URP_Baseline.md) (*G0 Unity Editor Sign-Off, EditMode TestRunner & URP 17.5.0 Baseline Lock*) ile `P00 / G0` tamamen kapatılır.
