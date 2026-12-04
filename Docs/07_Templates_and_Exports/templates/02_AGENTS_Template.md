# AGENTS.md Şablonu — Last Signal v3.0 (Co-op Round-Based Zombies)

- **Motor:** Unity `6000.5.0f1` + `URP 17.5.0` + **New Input System (`activeInputHandler: 1`)**.
- **Mimari:** Pure C# Domain (`noEngineReferences: true`) + Modüler `LastSignal.Runtime` (`91` betik) + Listen-Server (`Unity NGO 2.x`).
- **Yetkili Belgeler:** `Docs/00_README.md` altındaki `01_Governance_and_Vision/`, `02_Game_Design/`, `03_Technical_Architecture/`, `04_Art_and_Audio/` ve `Docs/05_Production_Plan/00_MASTER_PLAN.md` (`S001–S012`).
- **Kurallar:** Oyun tamamen kapalı arena Co-op Zombies döngüsüne odaklanır; `S001–S008` süresince ücretli POLYGON asset bağımlılığı oluşturulmaz; `Assets/ThirdParty/` içine yeni proje kodu yazılmaz.
- **Doğrulama:** Çalıştırılmayan Unity/MPPM/Windows testi `PASS` yazılamaz (`REQ-GOV-001`).
