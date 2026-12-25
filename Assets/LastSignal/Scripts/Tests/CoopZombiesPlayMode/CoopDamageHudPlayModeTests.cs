using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopDamageHudPlayModeTests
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
        public IEnumerator DamageArcHud_TriggersCyanForArmorOnlyAndCrimsonForHp_AndTracksCameraTurn()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopDirectionalDamageArcHud arcHud, _, _, Transform heading) =
                CreateHudTestRig();
            yield return null;

            // 1. Armor-only hit from Front -> Cyan (#5CE1FF) at ~0 deg
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, 5f), 20f, 20f, 0f, 1.0f, false);
            arcHud.TickArcs(0.05f);

            Assert.That(arcHud.ActiveArcCount, Is.EqualTo(1));
            DamageArcSlot armorSlot = arcHud.GetSlotState(0);
            Assert.That(armorSlot.IsArmorOnly, Is.True);
            Assert.That(armorSlot.CurrentUiRotationZDeg, Is.EqualTo(0f).Within(0.5f));
            Image armorImg = arcHud.GetSlotImage(0);
            Assert.That(armorImg.enabled, Is.True);
            Assert.That(armorImg.color.b, Is.GreaterThan(armorImg.color.r));

            // Turn player +90 deg right -> attacker at +Z is now on player's Left (+90 deg UI rotation)
            heading.rotation = Quaternion.Euler(0f, 90f, 0f);
            arcHud.TickArcs(0.02f);
            Assert.That(arcHud.GetSlotState(0).CurrentUiRotationZDeg, Is.EqualTo(90f).Within(0.5f));

            // 2. Direct HP hit from Rear -> Crimson (#FF2424)
            bridge.ReportAuthoritativeDamage(new Vector3(-5f, 0f, 0f), 30f, 0f, 30f, 0.70f, false);
            arcHud.TickArcs(0.05f);
            Assert.That(arcHud.ActiveArcCount, Is.EqualTo(2));
            DamageArcSlot hpSlot = arcHud.GetSlotState(1);
            Assert.That(hpSlot.IsArmorOnly, Is.False);
            Image hpImg = arcHud.GetSlotImage(1);
            Assert.That(hpImg.color.r, Is.GreaterThan(hpImg.color.b));
        }

        [UnityTest]
        public IEnumerator DamageArcHud_SeventhHit_RecyclesOldestSlotWithoutAllocating()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopDirectionalDamageArcHud arcHud, _, _, _) = CreateHudTestRig();
            yield return null;

            for (int i = 0; i < 6; i++)
            {
                bridge.ReportAuthoritativeDamage(new Vector3(i + 1, 0f, 5f), 15f, 0f, 15f, 0.85f, false);
                arcHud.TickArcs(0.05f);
            }
            Assert.That(arcHud.ActiveArcCount, Is.EqualTo(6));

            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -6f), 25f, 0f, 25f, 0.60f, false);
            arcHud.TickArcs(0.05f);
            Assert.That(arcHud.ActiveArcCount, Is.EqualTo(6));
            Assert.That(Mathf.Abs(arcHud.GetSlotState(0).CurrentUiRotationZDeg), Is.EqualTo(180f).Within(0.5f));
        }

        [UnityTest]
        public IEnumerator ScreenClawSlash_FlashesOnHpDamage_SkipsArmorOnly_AndRespectsReducedMotion()
        {
            (CoopPlayerDamageFeedbackBridge bridge, _, CoopScreenClawSlashHud clawHud, _, _) = CreateHudTestRig();
            yield return null;

            // Armor-only hit must NOT trigger claw slash
            bridge.ReportAuthoritativeDamage(new Vector3(-4f, 0f, 0f), 20f, 20f, 0f, 1.0f, false);
            clawHud.TickClawSlash(0.03f);
            Assert.That(clawHud.GetSectorAlpha(DamageDirectionSector.Left), Is.EqualTo(0f));

            // HP hit triggers Left claw slash
            clawHud.SetReducedMotion(false);
            bridge.ReportAuthoritativeDamage(new Vector3(-4f, 0f, 0f), 25f, 0f, 25f, 0.75f, false);
            clawHud.TickClawSlash(0.03f);
            float fullAlpha = clawHud.GetSectorAlpha(DamageDirectionSector.Left);
            Assert.That(fullAlpha, Is.GreaterThan(0.5f));

            clawHud.ClearAll();
            clawHud.SetReducedMotion(true);
            bridge.ReportAuthoritativeDamage(new Vector3(-4f, 0f, 0f), 25f, 0f, 25f, 0.50f, false);
            clawHud.TickClawSlash(0.03f);
            float reducedAlpha = clawHud.GetSectorAlpha(DamageDirectionSector.Left);
            Assert.That(reducedAlpha, Is.EqualTo(fullAlpha * DamageHudDomain.ReducedMotionClawAlphaScale).Within(0.05f));
        }

        [UnityTest]
        public IEnumerator DamagePostProcessDriver_ActivatesOnHitAndLowHp_ResetsOnHealAndOnDisable()
        {
            (CoopPlayerDamageFeedbackBridge bridge, _, _, CoopDamagePostProcessDriver ppDriver, _) = CreateHudTestRig();
            yield return null;

            Assert.That(ppDriver.RuntimeVolume, Is.Not.Null);
            Assert.That(ppDriver.RuntimeVolume.isGlobal, Is.True);
            Assert.That(ppDriver.RuntimeVolume.priority, Is.EqualTo(CoopDamagePostProcessDriver.RuntimeVolumePriority));
            Assert.That(ppDriver.RuntimeProfile, Is.Not.Null);

            // Hit flash at 20% HP -> active volume, chromatic aberration spike, critical low HP
            ppDriver.SetHealthRatio(0.20f);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -4f), 30f, 0f, 30f, 0.20f, false);
            ppDriver.TickPostProcess(0.02f);

            Assert.That(ppDriver.RuntimeVolume.weight, Is.GreaterThan(0.5f));
            Assert.That(ppDriver.CurrentOutput.IsCriticalLowHp, Is.True);
            Assert.That(ppDriver.CurrentOutput.ChromaticAberration, Is.GreaterThan(0.15f));
            Assert.That(ppDriver.CurrentOutput.SaturationOffset, Is.LessThan(-5f));

            // Reduced motion clamps ChromaticAberration <= 0.08
            ppDriver.SetReducedMotion(true);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -4f), 30f, 0f, 30f, 0.20f, false);
            ppDriver.TickPostProcess(0.01f);
            Assert.That(ppDriver.CurrentOutput.ChromaticAberration, Is.LessThanOrEqualTo(DamageHudDomain.ReducedMotionChromaticAberrationMax + 0.001f));

            // Heal above 35% -> fades back to 0 cleanly
            ppDriver.SetHealthRatio(0.85f);
            for (int i = 0; i < 40; i++)
                ppDriver.TickPostProcess(0.03f);
            Assert.That(ppDriver.CurrentOutput.IsCriticalLowHp, Is.False);
            Assert.That(ppDriver.RuntimeVolume.weight, Is.EqualTo(0f).Within(0.01f));

            // OnDisable resets active effects immediately
            ppDriver.SetHealthRatio(0.15f);
            ppDriver.TickPostProcess(0.03f);
            Assert.That(ppDriver.RuntimeVolume.weight, Is.GreaterThan(0f));
            ppDriver.gameObject.SetActive(false);
            Assert.That(ppDriver.RuntimeVolume.weight, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator DamageHudPipeline_RemotePlayer_NeverTriggersLocalArcsClawOrPostProcess()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopDirectionalDamageArcHud arcHud, CoopScreenClawSlashHud clawHud, CoopDamagePostProcessDriver ppDriver, _) =
                CreateHudTestRig();
            yield return null;

            bridge.SetSimulatedRemoteForTesting(true);
            ppDriver.SetHealthRatio(0.20f);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -4f), 35f, 0f, 35f, 0.20f, false);

            arcHud.TickArcs(0.03f);
            clawHud.TickClawSlash(0.03f);
            ppDriver.TickPostProcess(0.03f);

            Assert.That(arcHud.ActiveArcCount, Is.EqualTo(0));
            Assert.That(clawHud.GetSectorAlpha(DamageDirectionSector.Rear), Is.EqualTo(0f));
            Assert.That(ppDriver.RuntimeVolume.weight, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator DamageHudPipeline_SteadyStateUpdateAndLateUpdate_AllocatesZeroBytesPerFrame()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopDirectionalDamageArcHud arcHud, CoopScreenClawSlashHud clawHud, CoopDamagePostProcessDriver ppDriver, Transform heading) =
                CreateHudTestRig();
            yield return null;

            // Warmup JIT & caches
            ppDriver.SetHealthRatio(0.25f);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -4f), 25f, 0f, 25f, 0.25f, false);
            ppDriver.TickPostProcess(1f / 60f);
            arcHud.TickArcs(1f / 60f);
            clawHud.TickClawSlash(1f / 60f);
            arcHud.ClearAll();
            clawHud.ClearAll();
            ppDriver.ResetEffects();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                heading.rotation = Quaternion.Euler(0f, f * 3f, 0f);
                if (f == 10)
                    bridge.ReportAuthoritativeDamage(new Vector3(-3f, 0f, 1f), 22f, 22f, 0f, 0.30f, false);
                if (f == 25)
                    bridge.ReportAuthoritativeDamage(new Vector3(3f, 0f, -2f), 28f, 0f, 28f, 0.18f, false);

                ppDriver.TickPostProcess(1f / 60f);
                arcHud.TickArcs(1f / 60f);
                clawHud.TickClawSlash(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "S-FEEL-02 HUD arcs, claw slash, and URP post-process steady state must allocate 0 B/frame.");
        }

        private (
            CoopPlayerDamageFeedbackBridge bridge,
            CoopDirectionalDamageArcHud arcHud,
            CoopScreenClawSlashHud clawHud,
            CoopDamagePostProcessDriver ppDriver,
            Transform heading) CreateHudTestRig()
        {
            var root = new GameObject("SFeel02HudRig");
            root.transform.position = Vector3.zero;
            root.transform.rotation = Quaternion.identity;
            _spawned.Add(root);

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();

            var canvasGo = new GameObject("TestHudCanvas", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(root.transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            RectTransform canvasRt = canvasGo.GetComponent<RectTransform>();

            var bridge = root.AddComponent<CoopPlayerDamageFeedbackBridge>();
            var arcHud = root.AddComponent<CoopDirectionalDamageArcHud>();
            var clawHud = root.AddComponent<CoopScreenClawSlashHud>();
            var ppDriver = root.AddComponent<CoopDamagePostProcessDriver>();

            arcHud.Configure(canvasRt, bridge, root.transform);
            clawHud.Configure(canvasRt, bridge, root.transform);
            ppDriver.Configure(bridge, null, cam);

            return (bridge, arcHud, clawHud, ppDriver, root.transform);
        }
    }
}
