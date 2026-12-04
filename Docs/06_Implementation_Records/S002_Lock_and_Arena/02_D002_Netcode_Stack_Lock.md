---
doc_id: LS-S002-D002
version: 3.0.0
date: 2026-12-02
status: LOCKED_UNITY_NGO_2_STEAM_COMPATIBLE
---

# `D-002` Netcode Stack Kilidi — KİLİTLENDİ (`Unity NGO 2.x`)

> **Sahip Kararı (`2026-12-02`):** Co-op 1–4P Listen-Server ağı için **`Unity Netcode for GameObjects (NGO 2.x)` + Steam P2P/Relay uyumlu transport** seçildi ve `ICoopNetworkTransport` arkasına kilitlendi.
> **Bağlı Sözleşme:** [Co-op Ağ Mimarisi](../../03_Technical_Architecture/03_Coop_Netcode_Architecture.md) (`REQ-NET-001`, `REQ-NET-002`).

## 1. Kilitli Mimari & Planlanan Faz

* **Aktif Varsayılan (`S002–S004`):** `LocalLoopbackTransportAdapter` (`30Hz` ikili `CoopSnapshotCodec` ölçümü: `531 byte`, `~15.56 KB/s <= 80 KB/s`) ile tam tek oyunculu / lokal doğrulama çalışır.
* **Otomatik NGO Aktivasyonu (`LS_HAS_NGO` — `S005` Hedefi):** [LastSignal.CoopZombies.Runtime.asmdef](../../../Assets/LastSignal/Scripts/CoopZombies/Runtime/LastSignal.CoopZombies.Runtime.asmdef) içinde `com.unity.netcode.gameobjects >= 2.0.0` → `LS_HAS_NGO` `versionDefine` tanımlıdır.
* **Planlı Üretim Fazı (`P02 / S005–S006`):** `com.unity.netcode.gameobjects` kurulumu, `NgoTransportAdapter`, Client-Side Prediction, `LagCompensationBuffer` (`<= 200ms`) sunucu vuruş doğrulaması, otoriter `CoopEconomyEscrow` RPC’leri, ağ üzerinden Downed/Revive ve disconnect ölçekleme `S005–S006` içinde tamamlanır (0 ücretli asset gerektirir).
