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
    public sealed class CoopActiveReloadPlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<ScriptableObject> _spawnedAssets = new List<ScriptableObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();

            for (int i = 0; i < _spawnedAssets.Count; i++)
            {
                if (_spawnedAssets[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawnedAssets[i]);
            }
            _spawnedAssets.Clear();
        }

        [UnityTest]
        public IEnumerator ActiveReload_PerfectHit_ShortensReloadTriggersFlashAndResetsOnDisable()
        {
            (CoopActiveReloadController reloadCtrl, _, CoopLowAmmoAcousticCue _) = CreateActiveReloadRig();
            yield return null;

            reloadCtrl.BeginReload(totalDurationSec: 2.0f, initialNormalizedProgress: 0.70f);
            Assert.That(reloadCtrl.IsReloadActive, Is.True);

            ActiveReloadOutcome outcome = reloadCtrl.TryActiveReloadInput();
            Assert.That(outcome, Is.EqualTo(ActiveReloadOutcome.Perfect));
            Assert.That(reloadCtrl.PerfectCount, Is.EqualTo(1));
            Assert.That(reloadCtrl.NormalizedProgress, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(reloadCtrl.FlashOutcome, Is.EqualTo(ActiveReloadOutcome.Perfect));
            Assert.That(reloadCtrl.FlashAlpha01, Is.GreaterThan(0.9f));

            // OnDisable must clear active reload & flash state cleanly
            reloadCtrl.gameObject.SetActive(false);
            Assert.That(reloadCtrl.IsReloadActive, Is.False);
            Assert.That(reloadCtrl.AttemptConsumed, Is.False);
            Assert.That(reloadCtrl.FumblePenaltyRemainingSec, Is.EqualTo(0f));
            Assert.That(reloadCtrl.FlashAlpha01, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator ActiveReload_FumbleHit_PausesProgressFor035SecondsThenResumes()
        {
            (CoopActiveReloadController reloadCtrl, _, _) = CreateActiveReloadRig();
            yield return null;

            reloadCtrl.BeginReload(totalDurationSec: 2.0f, initialNormalizedProgress: 0.40f);
            ActiveReloadOutcome outcome = reloadCtrl.TryActiveReloadInput();

            Assert.That(outcome, Is.EqualTo(ActiveReloadOutcome.Fumble));
            Assert.That(reloadCtrl.FumbleCount, Is.EqualTo(1));
            Assert.That(reloadCtrl.IsFumblePaused, Is.True);
            Assert.That(reloadCtrl.FlashOutcome, Is.EqualTo(ActiveReloadOutcome.Fumble));

            float frozenElapsed = reloadCtrl.ElapsedSec;
            for (int i = 0; i < 7; i++)
            {
                reloadCtrl.StepForTesting(0.05f);
                Assert.That(reloadCtrl.ElapsedSec, Is.EqualTo(frozenElapsed).Within(0.001f));
            }

            Assert.That(reloadCtrl.IsFumblePaused, Is.False);
            reloadCtrl.StepForTesting(0.05f);
            Assert.That(reloadCtrl.ElapsedSec, Is.GreaterThan(frozenElapsed));
        }

        [UnityTest]
        public IEnumerator LowAmmoAcousticCue_LastThreeRounds_RampsPitchCleanly()
        {
            (_, _, CoopLowAmmoAcousticCue lowAmmo) = CreateActiveReloadRig();
            yield return null;

            Assert.That(lowAmmo.NotifyLocalShotFired(4, 15), Is.False);
            Assert.That(lowAmmo.PingCount, Is.EqualTo(0));

            Assert.That(lowAmmo.NotifyLocalShotFired(3, 15), Is.True);
            float p3 = lowAmmo.LastPitchPlayed;
            Assert.That(lowAmmo.NotifyLocalShotFired(2, 15), Is.True);
            float p2 = lowAmmo.LastPitchPlayed;
            Assert.That(lowAmmo.NotifyLocalShotFired(1, 15), Is.True);
            float p1 = lowAmmo.LastPitchPlayed;
            Assert.That(lowAmmo.NotifyLocalShotFired(0, 15), Is.True);
            float p0 = lowAmmo.LastPitchPlayed;

            Assert.That(lowAmmo.PingCount, Is.EqualTo(4));
            Assert.That(p3, Is.EqualTo(1.00f).Within(0.001f));
            Assert.That(p2, Is.EqualTo(1.12f).Within(0.001f));
            Assert.That(p1, Is.EqualTo(1.26f).Within(0.001f));
            Assert.That(p0, Is.EqualTo(1.38f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator SteadyState_ActiveReloadAndLowAmmoCue_AllocateZeroBytesPerFrame()
        {
            (CoopActiveReloadController reloadCtrl, CoopProceduralViewModelAnimator vmAnim, CoopLowAmmoAcousticCue lowAmmo) =
                CreateActiveReloadRig();
            yield return null;

            // Warmup JIT & procedural clips
            reloadCtrl.BeginReload(2.0f, 0.70f);
            reloadCtrl.TryActiveReloadInput();
            reloadCtrl.StepForTesting(1f / 60f);
            lowAmmo.NotifyLocalShotFired(2, 15);
            reloadCtrl.ResetState();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10)
                    reloadCtrl.BeginReload(2.0f, 0.0f);
                if (f == 48)
                    reloadCtrl.TryActiveReloadInput();
                if (f == 50)
                    lowAmmo.NotifyLocalShotFired(1, 15);

                reloadCtrl.StepForTesting(1f / 60f);
                vmAnim.TickProceduralMotion(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopActiveReloadController and CoopLowAmmoAcousticCue steady-state ticks must allocate 0 B/frame GC.");
        }

        private (
            CoopActiveReloadController reloadCtrl,
            CoopProceduralViewModelAnimator vmAnim,
            CoopLowAmmoAcousticCue lowAmmo) CreateActiveReloadRig()
        {
            var root = new GameObject("SFeel07ActiveReloadRig");
            _spawned.Add(root);

            var weaponPivot = new GameObject("WeaponPivot").transform;
            weaponPivot.SetParent(root.transform, false);

            var profile = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            _spawnedAssets.Add(profile);

            var vmAnim = root.AddComponent<CoopProceduralViewModelAnimator>();
            vmAnim.ConfigureBindings(weaponPivot, null, null);
            vmAnim.SetProfile(profile, null);

            var reloadCtrl = root.AddComponent<CoopActiveReloadController>();
            reloadCtrl.Configure(null, vmAnim);

            var lowAmmo = root.AddComponent<CoopLowAmmoAcousticCue>();
            lowAmmo.Configure(null);

            return (reloadCtrl, vmAnim, lowAmmo);
        }
    }
}
