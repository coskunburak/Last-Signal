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
    public sealed class CoopLightFeelPlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        [UnityTest]
        public IEnumerator MuzzleStrobe_OnFire_EnablesNonShadowPointLightAndAutoDisablesAfterDuration()
        {
            (CoopMuzzleStrobeController strobe, _, _, _, _) = CreateLightFeelRig();
            yield return null;

            Assert.That(strobe.StrobeLight, Is.Not.Null);
            Assert.That(strobe.StrobeLight.type, Is.EqualTo(LightType.Point));
            Assert.That(strobe.StrobeLight.shadows, Is.EqualTo(LightShadows.None));
            Assert.That(strobe.StrobeLight.enabled, Is.False);

            strobe.SetReducedFlash(false);
            strobe.TriggerMuzzleStrobe(new WeaponId("wpn_m870_pump"));
            strobe.TickStrobe(0.008f);

            Assert.That(strobe.StrobeLight.enabled, Is.True);
            Assert.That(strobe.StrobeLight.intensity, Is.EqualTo(MuzzleStrobeConfig.M870Pump.PeakIntensity).Within(0.1f));

            // Advance past 0.10s -> Light.enabled automatically becomes false
            strobe.TickStrobe(0.05f);
            strobe.TickStrobe(0.05f);
            Assert.That(strobe.StrobeLight.enabled, Is.False);
            Assert.That(strobe.StrobeLight.intensity, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator MuzzleStrobe_ReducedFlash_CapsPeakIntensityTo45Percent()
        {
            (CoopMuzzleStrobeController strobe, _, _, _, _) = CreateLightFeelRig();
            yield return null;

            strobe.SetReducedFlash(true);
            strobe.TriggerMuzzleStrobe(new WeaponId("wpn_m9_9mm"));
            strobe.TickStrobe(0.008f);

            Assert.That(strobe.StrobeLight.enabled, Is.True);
            Assert.That(strobe.StrobeLight.intensity, Is.EqualTo(MuzzleStrobeConfig.M9Tact9mm.PeakIntensity * 0.45f).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator FlashlightFlicker_OnDamage_ModulatesIntensityPlaysClickAndRecovers_AndOnDisableRestoresBase()
        {
            (_, CoopFlashlightFlickerController flicker, CoopPlayerDamageFeedbackBridge bridge, Light spotLight, _) =
                CreateLightFeelRig();
            yield return null;

            float baseIntensity = spotLight.intensity;
            Assert.That(baseIntensity, Is.GreaterThan(100f));

            flicker.SetReducedFlash(false);
            flicker.SetHealthRatio(0.80f);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 35f, 0f, 35f, 0.80f, false);
            flicker.TickFlicker(0.02f);

            Assert.That(flicker.ElectricalClickCount, Is.EqualTo(1));
            Assert.That(spotLight.intensity, Is.LessThan(baseIntensity * 0.65f));

            // Recover cleanly after 0.22s
            for (int i = 0; i < 12; i++)
                flicker.TickFlicker(0.02f);
            Assert.That(spotLight.intensity, Is.EqualTo(baseIntensity).Within(0.5f));

            // OnDisable mid-flicker immediately restores base intensity
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 35f, 0f, 35f, 0.50f, false);
            flicker.TickFlicker(0.02f);
            Assert.That(spotLight.intensity, Is.LessThan(baseIntensity * 0.65f));

            flicker.gameObject.SetActive(false);
            Assert.That(spotLight.intensity, Is.EqualTo(baseIntensity).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator FlashlightFlicker_RemotePlayer_NeverFlickersLocalFlashlight()
        {
            (_, CoopFlashlightFlickerController flicker, CoopPlayerDamageFeedbackBridge bridge, Light spotLight, _) =
                CreateLightFeelRig();
            yield return null;

            float baseIntensity = spotLight.intensity;
            bridge.SetSimulatedRemoteForTesting(true);
            flicker.SetHealthRatio(0.20f);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 35f, 0f, 35f, 0.20f, false);
            flicker.TickFlicker(0.02f);

            Assert.That(flicker.ElectricalClickCount, Is.EqualTo(0));
            Assert.That(spotLight.intensity, Is.EqualTo(baseIntensity).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator LightFeelControllers_SteadyStateUpdateAndLateUpdate_AllocatesZeroBytesPerFrame()
        {
            (CoopMuzzleStrobeController strobe, CoopFlashlightFlickerController flicker, CoopPlayerDamageFeedbackBridge bridge, _, _) =
                CreateLightFeelRig();
            yield return null;

            // Warmup JIT, strobe light, and procedural electrical click AudioClip
            flicker.SetHealthRatio(0.25f);
            strobe.TriggerMuzzleStrobe(new WeaponId("wpn_m9_9mm"));
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 30f, 0f, 30f, 0.25f, false);
            strobe.TickStrobe(1f / 60f);
            flicker.TickFlicker(1f / 60f);
            strobe.ResetStrobe();
            flicker.ResetFlicker();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10)
                    strobe.TriggerMuzzleStrobe(new WeaponId("wpn_m870_pump"));
                if (f == 20)
                    bridge.ReportAuthoritativeDamage(new Vector3(-2f, 0f, 0f), 28f, 0f, 28f, 0.20f, false);

                strobe.TickStrobe(1f / 60f);
                flicker.TickFlicker(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopMuzzleStrobeController and CoopFlashlightFlickerController steady-state ticks must allocate 0 B/frame.");
        }

        private (
            CoopMuzzleStrobeController strobe,
            CoopFlashlightFlickerController flicker,
            CoopPlayerDamageFeedbackBridge bridge,
            Light spotLight,
            Transform muzzleAnchor) CreateLightFeelRig()
        {
            var root = new GameObject("SFeel04LightRig");
            _spawned.Add(root);

            var muzzleGo = new GameObject("Muzzle");
            muzzleGo.transform.SetParent(root.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 1.5f, 0.5f);

            var spotGo = new GameObject("FlashlightSpot");
            spotGo.transform.SetParent(root.transform, false);
            var spotLight = spotGo.AddComponent<Light>();
            spotLight.type = LightType.Spot;
            spotLight.intensity = 210f;

            var bridge = root.AddComponent<CoopPlayerDamageFeedbackBridge>();
            var strobe = root.AddComponent<CoopMuzzleStrobeController>();
            strobe.SetMuzzleAnchor(muzzleGo.transform);

            var flicker = root.AddComponent<CoopFlashlightFlickerController>();
            flicker.Configure(bridge, null, null, spotLight, null);

            return (strobe, flicker, bridge, spotLight, muzzleGo.transform);
        }
    }
}
