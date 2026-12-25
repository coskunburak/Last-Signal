using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopDamageFeelPlayModeTests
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
        public IEnumerator DamageFeedback_CalibrationAsset_LoadsFromConfigAndThemeCatalog()
        {
#if UNITY_EDITOR
            DamageFeedbackProfile profile = AssetDatabase.LoadAssetAtPath<DamageFeedbackProfile>(
                "Assets/LastSignal/Config/Combat/DFP_DefaultPlayerDamageFeedback.asset");
            Assert.That(profile, Is.Not.Null, "DFP_DefaultPlayerDamageFeedback.asset must exist.");
            Assert.That(profile.HitSlowMultiplier, Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(profile.HitSlowMinFloorMultiplier, Is.EqualTo(0.68f).Within(0.001f));

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.DefaultDamageFeedbackProfile, Is.SameAs(profile));
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator DamageFeedback_RearLeftRight_DeflectsHeadBobAndViewModelAndSettlesCleanly()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopFirstPersonCameraBob camBob, CoopProceduralViewModelAnimator vmAnim, _) =
                CreateFeedbackRig();
            yield return null;

            // 1. Rear attack -> +Pitch forward nod, +Z forward shove
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 30f, 0f, 30f, 0.70f, false);
            camBob.TickCameraBob(1f / 60f);
            vmAnim.TickProceduralMotion(1f / 60f);

            Assert.That(camBob.CurrentDamagePunchEulerDegrees.x, Is.GreaterThan(0.5f),
                "Rear hit must deflect HeadBobPivot pitch positively (forward nod).");
            Assert.That(camBob.CurrentDamagePunchPosition.z, Is.GreaterThan(0.002f),
                "Rear hit must jolt HeadBobPivot forward (+Z).");
            Assert.That(vmAnim.CurrentDamageFlinchEulerDegrees.sqrMagnitude, Is.GreaterThan(0.1f),
                "Rear hit must flinch ViewModel.");

            // Settle back to neutral
            for (int i = 0; i < 60; i++)
            {
                camBob.TickCameraBob(1f / 60f);
                vmAnim.TickProceduralMotion(1f / 60f);
            }
            Assert.That(camBob.CurrentDamagePunchEulerDegrees.magnitude, Is.LessThan(0.05f));
            Assert.That(vmAnim.CurrentDamageFlinchEulerDegrees.magnitude, Is.LessThan(0.05f));

            // 2. Left attack -> Right-ward roll (-Z)
            bridge.ReportAuthoritativeDamage(new Vector3(-3f, 0f, 0f), 30f, 0f, 30f, 0.40f, false);
            camBob.TickCameraBob(1f / 60f);
            Assert.That(camBob.CurrentDamagePunchEulerDegrees.z, Is.LessThan(-0.5f),
                "Left flank hit must roll HeadBobPivot right (-Z).");

            bridge.ResetFeedbackState();

            // 3. Right attack -> Left-ward roll (+Z)
            bridge.ReportAuthoritativeDamage(new Vector3(3f, 0f, 0f), 30f, 0f, 30f, 0.20f, false);
            camBob.TickCameraBob(1f / 60f);
            Assert.That(camBob.CurrentDamagePunchEulerDegrees.z, Is.GreaterThan(0.5f),
                "Right flank hit must roll HeadBobPivot left (+Z).");
        }

        [UnityTest]
        public IEnumerator DamageFeedback_ReducedCameraShake_ScalesCameraPunchToQuarter()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopFirstPersonCameraBob camBob, _, _) = CreateFeedbackRig();
            yield return null;

            camBob.SetReducedCameraShake(false);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 35f, 0f, 35f, 0.65f, false);
            camBob.TickCameraBob(1f / 60f);
            float fullPitch = Mathf.Abs(camBob.CurrentDamagePunchEulerDegrees.x);

            bridge.ResetFeedbackState();
            camBob.SetReducedCameraShake(true);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 35f, 0f, 35f, 0.30f, false);
            camBob.TickCameraBob(1f / 60f);
            float reducedPitch = Mathf.Abs(camBob.CurrentDamagePunchEulerDegrees.x);

            Assert.That(fullPitch, Is.GreaterThan(0.5f));
            Assert.That(reducedPitch, Is.EqualTo(fullPitch * CoopFirstPersonCameraBob.ReducedCameraShakeScale).Within(0.05f));
        }

        [UnityTest]
        public IEnumerator DamageFeedback_ViewModelFlinch_ScalesDownDuringAdsWithoutLockingAim()
        {
            (CoopPlayerDamageFeedbackBridge bridge, _, CoopProceduralViewModelAnimator vmAnim, _) = CreateFeedbackRig();
            yield return null;

            vmAnim.SetAdsState(false);
            for (int i = 0; i < 30; i++)
                vmAnim.TickProceduralMotion(1f / 60f);
            bridge.ReportAuthoritativeDamage(new Vector3(-3f, 0f, 0f), 35f, 0f, 35f, 0.65f, false);
            vmAnim.TickProceduralMotion(1f / 60f);
            float hipFlinchDeg = vmAnim.CurrentDamageFlinchEulerDegrees.magnitude;

            bridge.ResetFeedbackState();
            vmAnim.SetAdsState(true);
            for (int i = 0; i < 60; i++)
                vmAnim.TickProceduralMotion(1f / 60f);
            bridge.ReportAuthoritativeDamage(new Vector3(-3f, 0f, 0f), 35f, 0f, 35f, 0.30f, false);
            vmAnim.TickProceduralMotion(1f / 60f);
            float adsFlinchDeg = vmAnim.CurrentDamageFlinchEulerDegrees.magnitude;

            Assert.That(hipFlinchDeg, Is.GreaterThan(0.5f));
            Assert.That(adsFlinchDeg, Is.EqualTo(hipFlinchDeg * 0.5f).Within(0.15f));
        }

        [UnityTest]
        public IEnumerator DamageFeedback_RemotePlayer_NeverReceivesLocalPunchHitSlowOrHaptics()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopFirstPersonCameraBob camBob, CoopProceduralViewModelAnimator vmAnim, CoopDamageHapticsDriver haptics) =
                CreateFeedbackRig();
            yield return null;

            int eventCount = 0;
            bridge.OnLocalPlayerDamaged += _ => eventCount++;
            bridge.SetSimulatedRemoteForTesting(true);

            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 35f, 0f, 35f, 0.65f, true);
            camBob.TickCameraBob(1f / 60f);
            vmAnim.TickProceduralMotion(1f / 60f);
            bridge.TickFeedback(1f / 60f);

            Assert.That(eventCount, Is.EqualTo(0));
            Assert.That(camBob.CurrentDamagePunchEulerDegrees, Is.EqualTo(Vector3.zero));
            Assert.That(vmAnim.CurrentDamageFlinchEulerDegrees, Is.EqualTo(Vector3.zero));
            Assert.That(bridge.GetHitSlowSpeedMultiplier(), Is.EqualTo(1.0f));
            Assert.That(haptics.IsRumbling, Is.False);
        }

        [UnityTest]
        public IEnumerator DamageFeedback_SteadyStateUpdateAndLateUpdate_AllocatesZeroBytesPerFrame()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopFirstPersonCameraBob camBob, CoopProceduralViewModelAnimator vmAnim, CoopDamageHapticsDriver haptics) =
                CreateFeedbackRig();
            yield return null;

            int eventCount = 0;
            Action<PlayerDamageHitEvent> handler = _ => eventCount++;
            bridge.OnLocalPlayerDamaged += handler;

            // Warmup JIT & caches
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 25f, 0f, 25f, 0.75f, false);
            bridge.TickFeedback(1f / 60f);
            haptics.TickHaptics(1f / 60f);
            camBob.TickCameraBob(1f / 60f);
            vmAnim.TickProceduralMotion(1f / 60f);
            bridge.ResetFeedbackState();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10)
                    bridge.ReportAuthoritativeDamage(new Vector3(-2f, 0f, -2f), 28f, 10f, 18f, 0.57f, false);
                if (f == 30)
                    bridge.ReportAuthoritativeDamage(new Vector3(2f, 0f, 1f), 35f, 15f, 20f, 0.37f, true);

                bridge.TickFeedback(1f / 60f);
                haptics.TickHaptics(1f / 60f);
                camBob.TickCameraBob(1f / 60f);
                vmAnim.TickProceduralMotion(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            bridge.OnLocalPlayerDamaged -= handler;

            Assert.That(eventCount, Is.EqualTo(2));
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Damage feedback tick and dispatch path must allocate 0 B/frame in steady state.");
        }

        [UnityTest]
        public IEnumerator DamageFeedback_ResetAndOnDisable_ClearsSpringsHitSlowAndHaptics()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopFirstPersonCameraBob camBob, CoopProceduralViewModelAnimator vmAnim, CoopDamageHapticsDriver haptics) =
                CreateFeedbackRig();
            yield return null;

            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 35f, 0f, 35f, 0.65f, false);
            camBob.TickCameraBob(1f / 60f);
            vmAnim.TickProceduralMotion(1f / 60f);

            Assert.That(bridge.GetHitSlowSpeedMultiplier(), Is.LessThan(1.0f));
            Assert.That(haptics.IsRumbling, Is.True);

            bridge.gameObject.SetActive(false);

            Assert.That(bridge.GetHitSlowSpeedMultiplier(), Is.EqualTo(1.0f));
            Assert.That(camBob.CurrentDamagePunchEulerDegrees, Is.EqualTo(Vector3.zero));
            Assert.That(vmAnim.CurrentDamageFlinchEulerDegrees, Is.EqualTo(Vector3.zero));
            Assert.That(haptics.IsRumbling, Is.False);
        }

        private (
            CoopPlayerDamageFeedbackBridge bridge,
            CoopFirstPersonCameraBob camBob,
            CoopProceduralViewModelAnimator vmAnim,
            CoopDamageHapticsDriver haptics) CreateFeedbackRig()
        {
            var root = new GameObject("SFeel01TestRig");
            root.transform.position = Vector3.zero;
            root.transform.rotation = Quaternion.identity;
            _spawned.Add(root);

            var pitchPivot = new GameObject("CameraPitchPivot");
            pitchPivot.transform.SetParent(root.transform, false);

            var bobPivot = new GameObject("HeadBobPivot");
            bobPivot.transform.SetParent(pitchPivot.transform, false);

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(bobPivot.transform, false);
            camGo.AddComponent<Camera>();

            var weaponPivot = new GameObject("WeaponHolder");
            weaponPivot.transform.SetParent(camGo.transform, false);

            var camBob = bobPivot.AddComponent<CoopFirstPersonCameraBob>();
            camBob.Configure(bobPivot.transform);

            var vmProfile = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            _spawnedAssets.Add(vmProfile);
            var vmAnim = root.AddComponent<CoopProceduralViewModelAnimator>();
            vmAnim.ConfigureBindings(weaponPivot.transform, camGo.transform, null);
            vmAnim.SetProfile(vmProfile, null);

            var haptics = root.AddComponent<CoopDamageHapticsDriver>();
            var damageProfile = ScriptableObject.CreateInstance<DamageFeedbackProfile>();
            _spawnedAssets.Add(damageProfile);
            var bridge = root.AddComponent<CoopPlayerDamageFeedbackBridge>();
            bridge.Configure(damageProfile, camBob, vmAnim, haptics, root.transform);

            return (bridge, camBob, vmAnim, haptics);
        }
    }
}
