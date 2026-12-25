using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class S035B_Combat_HFSM_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            CoopSpatialCameraImpulseDirector.ClearAllImpulses();
        }

        [TearDown]
        public void TearDown()
        {
            CoopSpatialCameraImpulseDirector.ClearAllImpulses();

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }

            _spawned.Clear();
        }

        [UnityTest]
        public IEnumerator WeaponDriver_ReloadCancel_Respects008sGraceWindow_AndFirePriorityOverSprint()
        {
            yield return null;

            GameObject go = new GameObject("S035B_WeaponDriver");
            _spawned.Add(go);

            CoopWeaponStateMachineDriver driver = go.AddComponent<CoopWeaponStateMachineDriver>();
            driver.EnsureInitialized();
            driver.ConfigureDurations(
                equipDuration: 0.20f,
                fireRecoveryDuration: 0.08f,
                meleeDuration: 0.25f,
                reloadDuration: 1.50f,
                magCapacity: 30);

            driver.SetInputs(false, true, false, false, ammoInMag: 10, reserveAmmo: 60);
            driver.Tick(0.016f);
            Assert.AreEqual(WeaponCycleState.Reloading, driver.CurrentState);
            Assert.AreEqual(WeaponHsmGroup.Combat, driver.CurrentGroup);

            // Within 0.08s grace window: sprint and fire must NOT cancel reload.
            driver.SetInputs(true, false, false, true, ammoInMag: 10, reserveAmmo: 60);
            driver.Tick(0.05f);
            Assert.AreEqual(WeaponCycleState.Reloading, driver.CurrentState);

            // Past 0.08s grace window with both fire and sprint buffered: fire-cancel beats sprint-cancel.
            driver.Tick(0.04f);
            Assert.AreEqual(WeaponCycleState.Firing, driver.CurrentState);
            Assert.AreEqual(1, driver.ReloadCanceledCount);

            // Re-enter Reloading and verify sprint-cancel transitions into Traversal/SprintLowered past 0.08s.
            driver.Tick(0.10f);
            driver.SetInputs(false, true, false, false, ammoInMag: 10, reserveAmmo: 60);
            driver.Tick(0.016f);
            Assert.AreEqual(WeaponCycleState.Reloading, driver.CurrentState);

            driver.SetInputs(false, false, false, true, ammoInMag: 10, reserveAmmo: 60);
            driver.Tick(0.09f);
            Assert.AreEqual(WeaponCycleState.SprintLowered, driver.CurrentState);
            Assert.AreEqual(WeaponHsmGroup.Traversal, driver.CurrentGroup);

            // Release sprint -> returns to Combat/Ready.
            driver.SetInputs(false, false, false, false, ammoInMag: 10, reserveAmmo: 60);
            driver.Tick(0.016f);
            Assert.AreEqual(WeaponCycleState.Ready, driver.CurrentState);
            Assert.AreEqual(WeaponHsmGroup.Combat, driver.CurrentGroup);

            // Empty mag reload cannot be sprint-canceled.
            driver.SetInputs(false, true, false, false, ammoInMag: 0, reserveAmmo: 60);
            driver.Tick(0.016f);
            Assert.AreEqual(WeaponCycleState.Reloading, driver.CurrentState);
            driver.SetInputs(true, false, false, true, ammoInMag: 0, reserveAmmo: 60);
            driver.Tick(0.20f);
            Assert.AreEqual(WeaponCycleState.Reloading, driver.CurrentState);
        }

        [UnityTest]
        public IEnumerator WeaponDriver_RapidInputSpam_NeverLocksState_AndSettlesToReady()
        {
            yield return null;

            GameObject go = new GameObject("S035B_WeaponSpamDriver");
            _spawned.Add(go);

            CoopWeaponStateMachineDriver driver = go.AddComponent<CoopWeaponStateMachineDriver>();
            driver.EnsureInitialized();
            driver.ConfigureDurations(
                equipDuration: 0.12f,
                fireRecoveryDuration: 0.06f,
                meleeDuration: 0.18f,
                reloadDuration: 0.40f,
                magCapacity: 30);

            driver.TriggerEquip();
            Assert.AreEqual(WeaponCycleState.Equip, driver.CurrentState);

            for (int i = 0; i < 240; i++)
            {
                bool fire = (i % 2) == 0;
                bool reload = (i % 3) == 0;
                bool melee = (i % 5) == 0;
                bool sprint = (i % 4) == 0;
                int ammo = (i % 7 == 0) ? 0 : 15;

                driver.SetInputs(fire, reload, melee, sprint, ammoInMag: ammo, reserveAmmo: 90);
                driver.Tick(0.035f);
                Assert.IsTrue(Enum.IsDefined(typeof(WeaponCycleState), driver.CurrentState));
            }

            driver.SetInputs(false, false, false, false, ammoInMag: 15, reserveAmmo: 90);
            for (int i = 0; i < 20; i++)
                driver.Tick(0.05f);

            Assert.AreEqual(WeaponCycleState.Ready, driver.CurrentState);
            Assert.AreEqual(WeaponHsmGroup.Combat, driver.CurrentGroup);
        }

        [UnityTest]
        public IEnumerator WeaponDriver_NotifiesViewModelRig_OnFireTransition()
        {
            yield return null;

            GameObject go = new GameObject("S035B_WeaponRigIntegration");
            _spawned.Add(go);

            GameObject bolt = new GameObject("Bolt");
            bolt.transform.SetParent(go.transform, false);

            CoopWeaponViewModelRig rig = go.AddComponent<CoopWeaponViewModelRig>();
            rig.BoltOrSlideTransform = bolt.transform;

            CoopWeaponStateMachineDriver driver = go.AddComponent<CoopWeaponStateMachineDriver>();
            driver.BindDependencies(rig, null);
            driver.EnsureInitialized();

            driver.SetInputs(true, false, false, false, ammoInMag: 20, reserveAmmo: 60);
            driver.Tick(0.016f);

            Assert.AreEqual(WeaponCycleState.Firing, driver.CurrentState);
            Assert.AreEqual(WeaponCycleState.Firing, rig.CurrentWeaponCycleState);
            Assert.IsTrue(rig.IsBoltBlowbackActive);
        }

        [UnityTest]
        public IEnumerator BossPhaseFsm_EnragesAtOrBelow40PercentHp_AndTriggersImpulseAndFlashlightSurge()
        {
            yield return null;

            GameObject directorGo = new GameObject("S035B_ImpulseDirector");
            _spawned.Add(directorGo);
            directorGo.AddComponent<CoopSpatialCameraImpulseDirector>();

            GameObject camGo = new GameObject("S035B_PlayerCamera");
            _spawned.Add(camGo);
            Camera cam = camGo.AddComponent<Camera>();

            GameObject lightGo = new GameObject("S035B_FlashlightSpot");
            _spawned.Add(lightGo);
            Light spotLight = lightGo.AddComponent<Light>();
            spotLight.type = LightType.Spot;

            CoopTacticalFlashlightController flashlight = lightGo.AddComponent<CoopTacticalFlashlightController>();
            flashlight.Configure(cam, existingSpotLight: spotLight);

            int impulseEvents = 0;
            Action<SpatialImpulseKind, Vector3> onImpulse = (kind, pos) => impulseEvents++;
            CoopSpatialCameraImpulseDirector.ImpulseTriggered += onImpulse;

            try
            {
                GameObject bossGo = new GameObject("S035B_Boss");
                _spawned.Add(bossGo);
                CoopBossPhaseStateMachine bossFsm = bossGo.AddComponent<CoopBossPhaseStateMachine>();
                bossFsm.Configure(BossArchetypeKind.SignalHusk);
                bossFsm.EnsureInitialized();

                Assert.AreEqual(BossPhaseState.Stalk, bossFsm.CurrentPhase);

                bossFsm.SetBossSignals(hpRatio01: 0.75f, inBarricadeRange: false, staggered: false, roarCooldownReady: true);
                bossFsm.Tick(0.016f);
                Assert.AreEqual(BossPhaseState.TelegraphRoar, bossFsm.CurrentPhase);
                Assert.GreaterOrEqual(impulseEvents, 1);
                Assert.GreaterOrEqual(bossFsm.RoarImpulseTriggerCount, 1);
                Assert.GreaterOrEqual(bossFsm.FlashlightSurgeTriggerCount, 1);

                bossFsm.SetBossSignals(hpRatio01: 0.40f, inBarricadeRange: false, staggered: false, roarCooldownReady: false);
                bossFsm.Tick(0.016f);
                Assert.AreEqual(BossPhaseState.EnragedRush, bossFsm.CurrentPhase);
                Assert.IsTrue(bossFsm.IsEnraged);
                Assert.AreEqual(1, bossFsm.EnrageTransitionCount);

                bossFsm.SetBossSignals(hpRatio01: 0.25f, inBarricadeRange: true, staggered: true, roarCooldownReady: true);
                bossFsm.Tick(0.016f);
                Assert.AreEqual(BossPhaseState.MicroStagger, bossFsm.CurrentPhase);

                bossFsm.SetBossSignals(hpRatio01: 0f, inBarricadeRange: true, staggered: true, roarCooldownReady: true);
                bossFsm.Tick(0.016f);
                Assert.AreEqual(BossPhaseState.Dead, bossFsm.CurrentPhase);
                Assert.AreEqual(BossHsmGroup.Dead, bossFsm.CurrentGroup);
            }
            finally
            {
                CoopSpatialCameraImpulseDirector.ImpulseTriggered -= onImpulse;
            }
        }

        [UnityTest]
        public IEnumerator BossPhaseFsm_IsNullSafe_WithoutImpulseDirectorOrFlashlight()
        {
            yield return null;

            GameObject bossGo = new GameObject("S035B_NullSafeBoss");
            _spawned.Add(bossGo);
            CoopBossPhaseStateMachine bossFsm = bossGo.AddComponent<CoopBossPhaseStateMachine>();
            bossFsm.Configure(BossArchetypeKind.Howler);
            bossFsm.EnsureInitialized();

            bossFsm.SetBossSignals(0.80f, false, false, true);
            bossFsm.Tick(0.016f);
            Assert.AreEqual(BossPhaseState.TelegraphRoar, bossFsm.CurrentPhase);

            bossFsm.SetBossSignals(0.35f, false, false, false);
            bossFsm.Tick(0.016f);
            Assert.AreEqual(BossPhaseState.EnragedRush, bossFsm.CurrentPhase);

            bossFsm.SetBossSignals(0f, false, false, false);
            bossFsm.Tick(0.016f);
            Assert.AreEqual(BossPhaseState.Dead, bossFsm.CurrentPhase);
        }

        [UnityTest]
        public IEnumerator PlayableUpperBodyMixer_CrossfadesClipsWithAvatarMask_AndDestroysGraphOnDestroy()
        {
            yield return null;

            GameObject go = new GameObject("S035B_UpperBodyMixerHost");
            _spawned.Add(go);
            go.AddComponent<Animator>();

            AvatarMask mask = new AvatarMask();
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
            _spawned.Add(mask);

            AnimationClip reloadClip = CreateDummyClip("S035B_ReloadClip", 1.2f);
            AnimationClip meleeClip = CreateDummyClip("S035B_MeleeClip", 0.5f);

            CoopPlayableUpperBodyMixer mixer = go.AddComponent<CoopPlayableUpperBodyMixer>();
            mixer.ConfigureClips(reloadClip, meleeClip, null, null, mask);
            Assert.IsTrue(mixer.EnsureGraphInitialized());
            Assert.IsTrue(mixer.IsGraphValid);
            Assert.AreSame(mask, mixer.UpperBodyMask);

            Assert.IsTrue(mixer.PlayReload(0.10f));
            mixer.TickMixer(0.05f);
            Assert.AreEqual(UpperBodyClipKind.Reload, mixer.ActiveClipKind);
            Assert.AreSame(reloadClip, mixer.ActiveClip);
            Assert.Greater(mixer.CurrentLayerWeight, 0f);

            Assert.IsTrue(mixer.PlayMeleeBash(0.08f));
            mixer.TickMixer(0.04f);
            Assert.AreEqual(UpperBodyClipKind.MeleeBash, mixer.ActiveClipKind);
            Assert.AreSame(meleeClip, mixer.ActiveClip);

            UnityEngine.Object.DestroyImmediate(go);
            Assert.IsFalse(mixer.IsGraphValid);
        }

        [UnityTest]
        public IEnumerator SteadyStateTick_AllocatesZeroBytes_ForWeaponFsmBossFsmAndPlayableMixer()
        {
            yield return null;

            GameObject weaponGo = new GameObject("S035B_ZeroGcWeapon");
            _spawned.Add(weaponGo);
            weaponGo.AddComponent<Animator>();

            AnimationClip reloadClip = CreateDummyClip("S035B_ZeroGcReload", 2.0f);
            AnimationClip meleeClip = CreateDummyClip("S035B_ZeroGcMelee", 1.0f);

            CoopPlayableUpperBodyMixer mixer = weaponGo.AddComponent<CoopPlayableUpperBodyMixer>();
            mixer.ConfigureClips(reloadClip, meleeClip, null, null);
            mixer.EnsureGraphInitialized();
            mixer.PlayReload(0.1f);

            CoopWeaponStateMachineDriver weaponDriver = weaponGo.AddComponent<CoopWeaponStateMachineDriver>();
            weaponDriver.BindDependencies(null, mixer);
            weaponDriver.EnsureInitialized();

            GameObject bossGo = new GameObject("S035B_ZeroGcBoss");
            _spawned.Add(bossGo);
            CoopBossPhaseStateMachine bossFsm = bossGo.AddComponent<CoopBossPhaseStateMachine>();
            bossFsm.EnsureInitialized();

            // Warm up all paths so Unity/Mono JIT & internal caches settle.
            weaponDriver.SetInputs(false, false, false, false, ammoInMag: 30, reserveAmmo: 90);
            bossFsm.SetBossSignals(0.9f, false, false, false);
            for (int i = 0; i < 4; i++)
            {
                weaponDriver.Tick(0.016f);
                bossFsm.Tick(0.016f);
                mixer.TickMixer(0.016f);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                bool sprint = (i % 30) >= 15;
                weaponDriver.SetInputs(false, false, false, sprint, ammoInMag: 30, reserveAmmo: 90);
                weaponDriver.Tick(0.016f);

                bool breach = (i % 40) >= 20;
                bossFsm.SetBossSignals(0.85f, breach, false, false);
                bossFsm.Tick(0.016f);

                mixer.TickMixer(0.016f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;

            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B steady-state GC across 120 ticks, got {allocated} B.");
        }

        private AnimationClip CreateDummyClip(string clipName, float durationSeconds)
        {
            AnimationClip clip = new AnimationClip { name = clipName };
            AnimationCurve curve = AnimationCurve.Linear(0f, 0f, durationSeconds, 1f);
            clip.SetCurve(string.Empty, typeof(Transform), "localPosition.x", curve);
            _spawned.Add(clip);
            return clip;
        }
    }
}
