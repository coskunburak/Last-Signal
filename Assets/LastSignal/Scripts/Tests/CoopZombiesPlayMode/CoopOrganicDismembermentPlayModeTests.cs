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
    public sealed class CoopOrganicDismembermentPlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoopGoreSettings.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            CoopGoreSettings.ResetForTests();
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        [UnityTest]
        public IEnumerator WoundRenderer_NearbyHitsMergeAndExpandRadius_WithoutLeakingMaterials()
        {
            var go = new GameObject("WoundRendererTestZombie");
            _spawned.Add(go);

            var bodyMesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            bodyMesh.transform.SetParent(go.transform, false);
            Renderer bodyRenderer = bodyMesh.GetComponent<Renderer>();
            Material initialSharedMat = bodyRenderer.sharedMaterial;

            var woundRenderer = go.AddComponent<CoopOrganicWoundRenderer>();
            woundRenderer.BindRenderers(new[] { bodyRenderer }, bodyMesh.transform);
            yield return null;

            int slot0 = woundRenderer.AddWoundLocal(new Vector3(0f, 1.2f, 0.1f), 0.11f, out bool merged0);
            Assert.That(slot0, Is.EqualTo(0));
            Assert.That(merged0, Is.False);
            Assert.That(woundRenderer.ActiveWoundCount, Is.EqualTo(1));

            // Hit within < 0.12m merges into slot 0 and adds +0.04m
            int slot1 = woundRenderer.AddWoundLocal(new Vector3(0.05f, 1.22f, 0.1f), 0.11f, out bool merged1);
            Assert.That(slot1, Is.EqualTo(0));
            Assert.That(merged1, Is.True);
            Assert.That(woundRenderer.ActiveWoundCount, Is.EqualTo(1));
            Assert.That(woundRenderer.GetWoundSphere(0).w, Is.EqualTo(0.15f).Within(0.0001f));

            // Repeated hits cap merged radius at 0.26m
            for (int i = 0; i < 6; i++)
                woundRenderer.AddWoundLocal(new Vector3(0.04f, 1.21f, 0.1f), 0.11f, out _);

            Assert.That(woundRenderer.GetWoundSphere(0).w, Is.EqualTo(0.26f).Within(0.0001f));
            Assert.That(ReferenceEquals(bodyRenderer.sharedMaterial, initialSharedMat), Is.True,
                "CoopOrganicWoundRenderer must never instantiate or leak renderer.material instances.");

            woundRenderer.ClearWounds();
            Assert.That(woundRenderer.ActiveWoundCount, Is.EqualTo(0));
            Assert.That(woundRenderer.GetWoundSphere(0), Is.EqualTo(Vector4.zero));
        }

        [UnityTest]
        public IEnumerator DismembermentController_TwoStageHeadProgression_ExtinguishesOneEyeThenBothAndAttachesStump()
        {
            var poolGo = new GameObject("JaggedStumpPoolTest");
            _spawned.Add(poolGo);
            var stumpPool = poolGo.AddComponent<CoopJaggedStumpPool>();
            stumpPool.EnsurePrewarmed();

            RigBundle rig = CreateSyntheticZombieRig(stumpPool);
            yield return null;

            Assert.That(rig.EyeGlow.LitEyeCount, Is.EqualTo(2));

            // 1st M9 headshot -> HeadMangled (1 eye extinguished, head bone still intact)
            LimbDamageResult first = rig.Controller.ApplyImpact(
                LimbZone.Head,
                rig.Head.position + new Vector3(-0.04f, 0f, 0.05f),
                damage: 70f,
                dismemberEnergy: OrganicDismembermentCalculator.M9BaseDismemberEnergy,
                distanceMeters: 5.0f,
                effectiveRangeMeters: OrganicDismembermentCalculator.M9EffectiveRangeMeters);

            Assert.That(first.EnteredHeadMangled, Is.True);
            Assert.That(first.EnteredHeadObliterated, Is.False);
            Assert.That(rig.EyeGlow.LitEyeCount, Is.EqualTo(1), "HeadMangled must extinguish exactly one glowing eye.");
            Assert.That(rig.Head.localScale, Is.EqualTo(Vector3.one));
            Assert.That(stumpPool.ActiveStumpCount, Is.EqualTo(0));

            // 2nd M9 headshot -> HeadObliterated (both eyes extinguished, head scaled to 0, neck stump attached)
            LimbDamageResult second = rig.Controller.ApplyImpact(
                LimbZone.Head,
                rig.Head.position,
                damage: 70f,
                dismemberEnergy: OrganicDismembermentCalculator.M9BaseDismemberEnergy,
                distanceMeters: 5.0f,
                effectiveRangeMeters: OrganicDismembermentCalculator.M9EffectiveRangeMeters);

            Assert.That(second.EnteredHeadObliterated, Is.True);
            Assert.That(rig.EyeGlow.LitEyeCount, Is.EqualTo(0));
            Assert.That(rig.Head.localScale, Is.EqualTo(Vector3.zero));
            Assert.That(stumpPool.ActiveStumpCount, Is.EqualTo(1));
            Assert.That(rig.Controller.GetAttachedStumpTransform(LimbZone.Head), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator LimbSeverAndPoolRecycle_ScalesBoneAttachesStump_AndRestores100PercentCleanState()
        {
            var poolGo = new GameObject("JaggedStumpPoolRecycleTest");
            _spawned.Add(poolGo);
            var stumpPool = poolGo.AddComponent<CoopJaggedStumpPool>();
            stumpPool.EnsurePrewarmed();

            RigBundle rig = CreateSyntheticZombieRig(stumpPool);
            yield return null;

            DismembermentMask lastEventFlags = DismembermentMask.None;
            DismembermentMask lastFullMask = DismembermentMask.None;
            LimbZone lastZone = LimbZone.Torso;
            rig.Controller.OnDismembermentChanged += (newly, full, zone) =>
            {
                lastEventFlags = newly;
                lastFullMask = full;
                lastZone = zone;
            };

            LimbDamageResult severResult = rig.Controller.ApplyImpact(
                LimbZone.LeftUpperArm,
                rig.LeftUpperArm.position,
                damage: 60f,
                dismemberEnergy: 60f,
                distanceMeters: 2.0f,
                effectiveRangeMeters: 12.0f);

            Assert.That((severResult.FullMask & DismembermentMask.LeftUpperArm) != 0, Is.True);
            Assert.That((severResult.FullMask & DismembermentMask.LeftForearm) != 0, Is.True);
            Assert.That((lastEventFlags & DismembermentMask.LeftUpperArm) != 0, Is.True);
            Assert.That(lastFullMask, Is.EqualTo(severResult.FullMask));
            Assert.That(lastZone, Is.EqualTo(LimbZone.LeftUpperArm));
            Assert.That(rig.LeftUpperArm.localScale, Is.EqualTo(Vector3.zero));
            Assert.That(stumpPool.ActiveStumpCount, Is.EqualTo(1));
            Assert.That(rig.WoundRenderer.ActiveWoundCount, Is.EqualTo(1));

            // Object pool recycle must restore 100% clean state
            rig.Controller.ResetForPool();

            Assert.That(rig.Controller.CurrentMask, Is.EqualTo(DismembermentMask.None));
            Assert.That(rig.LeftUpperArm.localScale, Is.EqualTo(Vector3.one));
            Assert.That(rig.Head.localScale, Is.EqualTo(Vector3.one));
            Assert.That(rig.WoundRenderer.ActiveWoundCount, Is.EqualTo(0));
            Assert.That(stumpPool.ActiveStumpCount, Is.EqualTo(0));
            Assert.That(rig.Controller.ActiveAttachedStumpCount, Is.EqualTo(0));
            Assert.That(rig.EyeGlow.LitEyeCount, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator SteadyState_ImpactsAndPoolRecycle_AllocateZeroBytesPerFrame()
        {
            var poolGo = new GameObject("JaggedStumpPoolZeroGcTest");
            _spawned.Add(poolGo);
            var stumpPool = poolGo.AddComponent<CoopJaggedStumpPool>();
            stumpPool.EnsurePrewarmed();

            RigBundle rig = CreateSyntheticZombieRig(stumpPool);
            yield return null;

            // Warm up JIT & caches
            rig.Controller.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);
            rig.Controller.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);
            rig.Controller.ResetForPool();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10)
                    rig.Controller.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);
                else if (f == 20)
                    rig.Controller.ApplyImpact(LimbZone.LeftUpperArm, rig.LeftUpperArm.position, 60f, 60f, 2f, 12f);
                else if (f == 30)
                    rig.Controller.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);
                else if (f == 45)
                    rig.Controller.ResetForPool();
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Organic dismemberment impact, wound MPB, stump pooling, and ResetForPool must allocate 0 B/frame GC.");
        }

        private struct RigBundle
        {
            public CoopOrganicDismembermentController Controller;
            public CoopOrganicWoundRenderer WoundRenderer;
            public CoopZombieEyeGlowController EyeGlow;
            public Transform Head;
            public Transform LeftUpperArm;
        }

        private RigBundle CreateSyntheticZombieRig(CoopJaggedStumpPool stumpPool)
        {
            var root = new GameObject("OrganicDismemberTestZombie");
            _spawned.Add(root);

            var bodyMesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            bodyMesh.name = "BodyMesh";
            bodyMesh.transform.SetParent(root.transform, false);

            var neck = new GameObject("B-neck").transform;
            neck.SetParent(root.transform, false);
            neck.localPosition = new Vector3(0f, 1.45f, 0f);

            var head = new GameObject("B-head").transform;
            head.SetParent(neck, false);
            head.localPosition = new Vector3(0f, 0.16f, 0f);

            var leftEye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            leftEye.name = "LeftEyeGlow";
            leftEye.transform.SetParent(head, false);
            leftEye.transform.localPosition = new Vector3(-0.04f, 0.03f, 0.08f);

            var rightEye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rightEye.name = "RightEyeGlow";
            rightEye.transform.SetParent(head, false);
            rightEye.transform.localPosition = new Vector3(0.04f, 0.03f, 0.08f);

            var leftUpperArm = new GameObject("B-upper_arm.L").transform;
            leftUpperArm.SetParent(root.transform, false);
            leftUpperArm.localPosition = new Vector3(-0.28f, 1.32f, 0f);

            var leftForearm = new GameObject("B-forearm.L").transform;
            leftForearm.SetParent(leftUpperArm, false);
            leftForearm.localPosition = new Vector3(-0.22f, 0f, 0f);

            var rightUpperArm = new GameObject("B-upper_arm.R").transform;
            rightUpperArm.SetParent(root.transform, false);
            rightUpperArm.localPosition = new Vector3(0.28f, 1.32f, 0f);

            var rightForearm = new GameObject("B-forearm.R").transform;
            rightForearm.SetParent(rightUpperArm, false);
            rightForearm.localPosition = new Vector3(0.22f, 0f, 0f);

            var leftLeg = new GameObject("B-thigh.L").transform;
            leftLeg.SetParent(root.transform, false);
            leftLeg.localPosition = new Vector3(-0.12f, 0.80f, 0f);

            var rightLeg = new GameObject("B-thigh.R").transform;
            rightLeg.SetParent(root.transform, false);
            rightLeg.localPosition = new Vector3(0.12f, 0.80f, 0f);

            var eyeGlow = root.AddComponent<CoopZombieEyeGlowController>();
            eyeGlow.BindEyeRenderers(new[] { leftEye.GetComponent<Renderer>(), rightEye.GetComponent<Renderer>() });
            eyeGlow.ConfigureForArchetype(ZombieArchetype.Shambler);

            var woundRenderer = root.AddComponent<CoopOrganicWoundRenderer>();
            woundRenderer.BindRenderers(new[] { bodyMesh.GetComponent<Renderer>() }, bodyMesh.transform);

            var controller = root.AddComponent<CoopOrganicDismembermentController>();
            controller.BindRigForTesting(
                head,
                neck,
                leftUpperArm,
                leftForearm,
                rightUpperArm,
                rightForearm,
                leftLeg,
                rightLeg,
                woundRenderer,
                eyeGlow,
                stumpPool);
            controller.ConfigureArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            return new RigBundle
            {
                Controller = controller,
                WoundRenderer = woundRenderer,
                EyeGlow = eyeGlow,
                Head = head,
                LeftUpperArm = leftUpperArm
            };
        }
    }
}
