# ADR-XXX — [Karar Başlığı] (v3.0 Co-op Zombies)

- **Durum:** `PROPOSED` | `CONFIRMED` | `REJECTED`
- **Tarih:** YYYY-AA-GG · **Sahip:** Burak Coşkun
- **İlişkili Sprint / Kapı:** `S0xx` / `Gx`

## Bağlam
*(Mevcut `LastSignal.CoopZombies` / `LastSignal.Runtime` C# modülleri veya gözlemlenen MPPM/Windows ölçümü)*

## Karar ve Kapsam Koruması
- Yalnızca **1–4P Co-op Round-Based Zombies (`URP 17.5.0`, New Input System)** kapsamındaki sistemler eklenir (`ADR-009`).
- Yalnızca ilgili `BL-CZ-*` veya `REQ-*` anahtarları güncellenir.

## Doğrulama Yöntemi
- `.NET 9` / EditMode / PlayMode / MPPM / Owner Windows Build kanıt yolu:
