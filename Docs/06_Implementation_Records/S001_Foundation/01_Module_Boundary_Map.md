---
doc_id: LS-S001-COUPLING
version: 3.0.0
date: 2026-12-02
status: ACTIVE_CLEAN_BOUNDARIES
---

# Modül Sınırları ve Mimari İzolasyon Haritası (`S001 / ADR-008`)

## 1. Üç Katmanlı İzole Kod Mimarisi (`118` Aktif Betik)

Co-op Zombies kod tabanı katmanlar arası bağımlılığı derleyici seviyesinde kilitler:

1. **Saf C# Domain Katmanı (`LastSignal.CoopZombies.Domain` — `9` Betik):**
   * `LastSignal.CoopZombies.Domain.asmdef` **`"noEngineReferences": true`** ve **`"references": []`** ile tamamen izoledir.
   * İçerik: `CoopIdentifiers`, `BalanceCatalog`, `WaveDirectorDomain`, `CoopEconomyEscrow`, `CoopWeaponLoadoutDomain`, `LagCompensationBuffer`, `NetcodeProtocol`, `ICoopNetworkTransport`, `MetaProfileStore`.
   * `CoopZombiesArchitectureBoundaryTests.cs` ve `cz-s001-verify.py` sıfır `UnityEngine` bağımlılığını sürekli denetler.
2. **Co-op Arena & Ağ Adaptör Katmanı (`LastSignal.CoopZombies.Runtime` & `.Editor` — `11` Betik):**
   * `CoopZombieMatchController`, `CoopPlayerController` (New Input System ONLY), `CoopZombieAgent`, `CoopInteractables`, `CoopZombiesHud`, `CoopPolygonThemeCatalog`, `ConditionalTransportAdapters` (`LS_HAS_NGO`), `CoopNetcodeSpikeHarness`, `ArtBenchmarkController` + `2` Editor sahne/katalog üreticisi.
3. **Ayrıştırılmış Savaş / AI / Gore / Ses Modülleri (`LastSignal.Runtime` — `91` Betik / `10` Klasör):**
   * `AI/` (`ZombieController`, `ZombieNavigation`, `ZombieHealth`, `ZombieDismemberment` / `OpenFracture`, `ZombieLocalizedWounds`, `ZombieAuditoryMemory`, `ZombieAudioPresenter`, `ZombieDefinition`)
   * `Combat/` (`WeaponController` 5-aşama reload, `WeaponDefinition`, `WeaponRuntimeState`, `WeaponAudioPresenter`, `MeleeAttackResolver`, `MeleeWeaponController`, `MeleeWeaponPresenter`, `PlayerCombatController`, `IDamageable`)
   * `Player/` & `Character/` (`PlayerInputReader`, `FirstPersonLook`, `PlayerLocomotionPresenter`, `FirstPersonWeaponGrip`, `CharacterWeaponRig`, `CharacterInspectionCamera`)
   * `Audio/` (`ProductionAudio`, `FootstepAudioPresenter`), `Noise/` (`GameplayNoiseSystem`), `Rendering/` (`RenderPipelineAdapter` — saf `URP 17.5.0`), `VFX/`, `Interaction/`, `Input/` (`UiFocus`).

## 2. Köprü Takvimi (`S003–S004`)

* **`S003`:** [CoopPlayerController](../../../Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs) ince adaptörlerle `LastSignal.Runtime/Combat/` & `Audio/` katmanına bağlanır.
* **`S004`:** [CoopZombieAgent](../../../Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs) `LastSignal.Runtime/AI/` & `VFX/` (`OpenFracture` Crawler) modüllerini çalıştırır.
* **Denetim:** `cz-s001-verify.py static-audit` ve `cz-s002-verify.py static-audit` (`0` yasak bağımlılık).
