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
    public sealed class CoopRegionalRagdollPlayModeTests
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
        public IEnumerator RegionalRagdoll_ActivatesNonKinematic_ClampsVelocityTo9Point5_AndAutoSleepsAt3Point5Seconds()
        {
            ZombieRagdollBundle rig = CreateSyntheticZombieBundle();
            yield return null;

            Assert.That(rig.Ragdoll.IsRagdollActive, Is.False);
            Assert.That(rig.LeftArmRb.isKinematic, Is.True);

            // Apply huge localized impulse to LeftUpperArm
            Vector3 excessiveImpulse = new Vector3(-40f, 15f, 35f);
            bool activated = rig.Ragdoll.ActivateRagdoll(
                LimbZone.LeftUpperArm,
                rig.LeftUpperArm.position,
                excessiveImpulse);

            Assert.That(activated, Is.True);
            Assert.That(rig.Ragdoll.IsRagdollActive, Is.True);
            Assert.That(rig.Animator.enabled, Is.False);
            Assert.That(rig.LeftArmRb.isKinematic, Is.False);
            Assert.That(rig.LeftArmRb.interpolation, Is.EqualTo(RigidbodyInterpolation.Interpolate));
            Assert.That(rig.LeftArmRb.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.ContinuousSpeculative));
            Assert.That(ReferenceEquals(rig.Ragdoll.LastImpulsedRigidbody, rig.LeftArmRb), Is.True);
            Assert.That(rig.LeftArmRb.linearVelocity.magnitude, Is.LessThanOrEqualTo(RagdollImpulseCalculator.MaxRagdollBoneSpeedMps + 0.01f));

            // Step 3.6 seconds -> auto-sleep CPU guard must freeze ragdoll bones
            for (int i = 0; i < 72; i++)
                rig.Ragdoll.StepRagdollPhysics(0.05f);

            Assert.That(rig.Ragdoll.IsAutoSlept, Is.True);
            Assert.That(rig.LeftArmRb.isKinematic, Is.True);
            Assert.That(rig.ChestRb.isKinematic, Is.True);

            // Recycle restores kinematic state, initial local bone poses, and Animator
            rig.LeftUpperArm.localPosition = new Vector3(1.2f, 2.3f, 3.4f);
            rig.Ragdoll.ResetForPool();

            Assert.That(rig.Ragdoll.IsRagdollActive, Is.False);
            Assert.That(rig.Ragdoll.IsAutoSlept, Is.False);
            Assert.That(rig.Animator.enabled, Is.True);
            Assert.That(rig.LeftArmRb.isKinematic, Is.True);
            Assert.That(rig.LeftUpperArm.localPosition, Is.EqualTo(new Vector3(-0.28f, 1.32f, 0f)));
        }

        [UnityTest]
        public IEnumerator CrawlerTransition_LegSeverResizesCapsuleTo065_ScalesSpeedTo040_AndPoolRecycleRestoresStanding()
        {
            ZombieRagdollBundle rig = CreateSyntheticZombieBundle();
            yield return null;

            Assert.That(rig.Capsule.height, Is.EqualTo(1.80f).Within(0.001f));
            Assert.That(rig.Crawler.IsCrawlerActive, Is.False);

            rig.Dismemberment.ApplyImpact(
                LimbZone.LeftLeg,
                rig.LeftLeg.position,
                damage: 65f,
                dismemberEnergy: 75f,
                distanceMeters: 2.0f,
                effectiveRangeMeters: 12.0f);

            Assert.That(rig.Crawler.IsCrawlerActive, Is.True);
            Assert.That(rig.Crawler.MoveSpeedMultiplier, Is.EqualTo(0.40f).Within(0.001f));
            Assert.That(rig.Crawler.EffectiveMeleeReachMeters, Is.EqualTo(1.85f).Within(0.001f));
            Assert.That(rig.Capsule.height, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(rig.Capsule.center.y, Is.EqualTo(0.325f).Within(0.001f));

            rig.Crawler.ResetForPool();
            rig.Dismemberment.ResetForPool();

            Assert.That(rig.Crawler.IsCrawlerActive, Is.False);
            Assert.That(rig.Crawler.MoveSpeedMultiplier, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(rig.Capsule.height, Is.EqualTo(1.80f).Within(0.001f));
            Assert.That(rig.Capsule.center.y, Is.EqualTo(0.90f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator HeadlessBlindStumble_CancelsMelee_LurchesThenCollapsesIntoRagdoll()
        {
            ZombieRagdollBundle rig = CreateSyntheticZombieBundle();
            yield return null;

            rig.Crawler.ForcedStumbleModeForTesting = 1;
            rig.Crawler.SetLastImpactContext(
                rig.Head.position,
                Vector3.forward,
                "wpn_m9_9mm",
                distanceMeters: 5.0f,
                baseWalkSpeedMps: 2.5f);

            // Two M9 headshots at 5m (2 * 28.35 = 56.7 >= 55) -> HeadObliterated -> triggers Headless Blind-Stumble
            rig.Dismemberment.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);
            rig.Dismemberment.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);

            Assert.That(rig.Crawler.CanDealMeleeDamage, Is.False);
            Assert.That(rig.Crawler.IsHeadlessStumbling, Is.True);
            Assert.That(rig.Ragdoll.IsRagdollActive, Is.False);

            Vector3 startPos = rig.Root.transform.position;
            for (int i = 0; i < 40 && !rig.Ragdoll.IsRagdollActive; i++)
                rig.Crawler.StepStumble(0.05f);

            Assert.That(rig.Root.transform.position.z, Is.GreaterThan(startPos.z + 0.10f),
                "Headless blind-stumble must lurch forward before collapsing.");
            Assert.That(rig.Crawler.IsHeadlessStumbling, Is.False);
            Assert.That(rig.Ragdoll.IsRagdollActive, Is.True);
        }

        [UnityTest]
        public IEnumerator NetSync_5BytePayload_AppliesRemoteMaskInSoloLoopbackParity()
        {
            ZombieRagdollBundle hostRig = CreateSyntheticZombieBundle();
            ZombieRagdollBundle remoteRig = CreateSyntheticZombieBundle();
            yield return null;

            DismembermentMask mask = DismembermentMask.LeftUpperArm | DismembermentMask.LeftForearm | DismembermentMask.LeftLeg;
            bool published = hostRig.NetSync.PublishState(mask, new Vector3(-0.5f, 0.1f, 0.85f));
            Assert.That(published, Is.True);
            Assert.That(hostRig.NetSync.TotalBytesPublished, Is.EqualTo(5));

            DismembermentNetSnapshot snap = hostRig.NetSync.LastPublishedSnapshot;
            remoteRig.NetSync.ApplyRemoteSnapshot(in snap, LimbZone.LeftLeg);

            Assert.That(remoteRig.Dismemberment.CurrentMask, Is.EqualTo(mask));
            Assert.That(remoteRig.LeftUpperArm.localScale, Is.EqualTo(Vector3.zero));
            Assert.That(remoteRig.Crawler.IsCrawlerActive, Is.True);
            Assert.That(remoteRig.Capsule.height, Is.EqualTo(0.65f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator SteadyState_UpdateAndFixedUpdate_AllocateZeroBytesPerFrame()
        {
            ZombieRagdollBundle rig = CreateSyntheticZombieBundle();
            yield return null;

            // Warm up JIT & caches
            rig.Crawler.ForcedStumbleModeForTesting = 1;
            rig.Dismemberment.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);
            rig.Dismemberment.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);
            for (int i = 0; i < 40; i++)
            {
                rig.Crawler.StepStumble(0.05f);
                rig.Ragdoll.StepRagdollPhysics(0.05f);
            }
            rig.Crawler.ResetForPool();
            rig.Ragdoll.ResetForPool();
            rig.Dismemberment.ResetForPool();

            // Re-trigger active stumble + ragdoll loop and measure steady-state 0 B/frame GC
            rig.Dismemberment.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);
            rig.Dismemberment.ApplyImpact(LimbZone.Head, rig.Head.position, 70f, 28f, 5f, 20f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                rig.Crawler.StepStumble(0.03f);
                rig.Ragdoll.StepRagdollPhysics(0.03f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopZombieCrawlerTransition.StepStumble and CoopRegionalRagdollController.StepRagdollPhysics must allocate 0 B/frame GC.");
        }

        [UnityTest]
        public IEnumerator RegionalRagdoll_WithZeroBoneBodies_ReturnsFalseAndPreservesAnimator()
        {
            var root = new GameObject("ZeroBodyRagdollZombie");
            _spawned.Add(root);
            var animator = root.AddComponent<Animator>();
            var ragdoll = root.AddComponent<CoopRegionalRagdollController>();
            yield return null;

            Assert.That(ragdoll.HasRagdollBodies, Is.False);
            bool activated = ragdoll.ActivateRagdoll(LimbZone.Head, root.transform.position, Vector3.forward * 20f);
            Assert.That(activated, Is.False);
            Assert.That(ragdoll.IsRagdollActive, Is.False);
            Assert.That(animator.enabled, Is.True, "Animator must stay enabled on prefabs without physical ragdoll bodies.");
        }

        [UnityTest]
        public IEnumerator NonLethalHeadshot_WithGateDisabled_OnlyManglesAndNeverFreezesAnimator()
        {
            ZombieRagdollBundle rig = CreateSyntheticZombieBundle();
            yield return null;

            for (int i = 0; i < 4; i++)
            {
                LimbDamageResult res = rig.Dismemberment.ApplyImpact(
                    LimbZone.Head,
                    rig.Head.position,
                    damage: 70f,
                    dismemberEnergy: 28f,
                    distanceMeters: 5.0f,
                    effectiveRangeMeters: 20.0f,
                    allowFatalHeadObliteration: false);

                Assert.That(res.EnteredHeadObliterated, Is.False);
            }

            Assert.That(rig.Animator.enabled, Is.True);
            Assert.That(rig.Crawler.IsHeadlessStumbling, Is.False);
            Assert.That(rig.Ragdoll.IsRagdollActive, Is.False);
            Assert.That(rig.Head.localScale, Is.EqualTo(Vector3.one));
        }

        [UnityTest]
        public IEnumerator OrganicDismemberment_EnforceSeveredBoneScales_ReZeroesAnimatorOverwrittenBones()
        {
            ZombieRagdollBundle rig = CreateSyntheticZombieBundle();
            yield return null;

            rig.Dismemberment.ApplyImpact(LimbZone.LeftUpperArm, rig.LeftUpperArm.position, 60f, 60f, 2f, 12f);
            Assert.That(rig.LeftUpperArm.localScale, Is.EqualTo(Vector3.zero));

            // Simulate Animator resetting bone scale back to Vector3.one during Update
            rig.LeftUpperArm.localScale = Vector3.one;
            rig.Dismemberment.EnforceSeveredBoneScales();
            Assert.That(rig.LeftUpperArm.localScale, Is.EqualTo(Vector3.zero));
        }

        private struct ZombieRagdollBundle
        {
            public GameObject Root;
            public Animator Animator;
            public CapsuleCollider Capsule;
            public CoopOrganicDismembermentController Dismemberment;
            public CoopRegionalRagdollController Ragdoll;
            public CoopZombieCrawlerTransition Crawler;
            public CoopDismembermentNetSync NetSync;
            public Transform Head;
            public Transform LeftUpperArm;
            public Transform LeftLeg;
            public Rigidbody ChestRb;
            public Rigidbody LeftArmRb;
        }

        private ZombieRagdollBundle CreateSyntheticZombieBundle()
        {
            var poolGo = new GameObject("JaggedStumpPool_S02");
            _spawned.Add(poolGo);
            var stumpPool = poolGo.AddComponent<CoopJaggedStumpPool>();
            stumpPool.EnsurePrewarmed();

            var root = new GameObject("Gore02TestZombie");
            _spawned.Add(root);

            var animator = root.AddComponent<Animator>();
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.height = 1.80f;
            capsule.center = new Vector3(0f, 0.90f, 0f);
            capsule.radius = 0.32f;

            var chestGo = new GameObject("B-chest");
            chestGo.transform.SetParent(root.transform, false);
            chestGo.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            var chestRb = chestGo.AddComponent<Rigidbody>();
            var chestCol = chestGo.AddComponent<BoxCollider>();

            var neckGo = new GameObject("B-neck");
            neckGo.transform.SetParent(chestGo.transform, false);
            neckGo.transform.localPosition = new Vector3(0f, 0.30f, 0f);

            var headGo = new GameObject("B-head");
            headGo.transform.SetParent(neckGo.transform, false);
            headGo.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            var headRb = headGo.AddComponent<Rigidbody>();
            var headCol = headGo.AddComponent<SphereCollider>();

            var lUpperGo = new GameObject("B-upper_arm.L");
            lUpperGo.transform.SetParent(root.transform, false);
            lUpperGo.transform.localPosition = new Vector3(-0.28f, 1.32f, 0f);
            var lArmRb = lUpperGo.AddComponent<Rigidbody>();
            var lArmCol = lUpperGo.AddComponent<CapsuleCollider>();

            var lForearmGo = new GameObject("B-forearm.L");
            lForearmGo.transform.SetParent(lUpperGo.transform, false);
            lForearmGo.transform.localPosition = new Vector3(-0.22f, 0f, 0f);

            var rUpperGo = new GameObject("B-upper_arm.R");
            rUpperGo.transform.SetParent(root.transform, false);
            rUpperGo.transform.localPosition = new Vector3(0.28f, 1.32f, 0f);

            var rForearmGo = new GameObject("B-forearm.R");
            rForearmGo.transform.SetParent(rUpperGo.transform, false);
            rForearmGo.transform.localPosition = new Vector3(0.22f, 0f, 0f);

            var lLegGo = new GameObject("B-thigh.L");
            lLegGo.transform.SetParent(root.transform, false);
            lLegGo.transform.localPosition = new Vector3(-0.12f, 0.80f, 0f);
            var lLegRb = lLegGo.AddComponent<Rigidbody>();
            var lLegCol = lLegGo.AddComponent<CapsuleCollider>();

            var rLegGo = new GameObject("B-thigh.R");
            rLegGo.transform.SetParent(root.transform, false);
            rLegGo.transform.localPosition = new Vector3(0.12f, 0.80f, 0f);

            var woundRenderer = root.AddComponent<CoopOrganicWoundRenderer>();
            var dismember = root.AddComponent<CoopOrganicDismembermentController>();
            dismember.BindRigForTesting(
                headGo.transform,
                neckGo.transform,
                lUpperGo.transform,
                lForearmGo.transform,
                rUpperGo.transform,
                rForearmGo.transform,
                lLegGo.transform,
                rLegGo.transform,
                woundRenderer,
                null,
                stumpPool);
            dismember.ConfigureArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            var ragdoll = root.AddComponent<CoopRegionalRagdollController>();
            ragdoll.BindRagdollRigForTesting(
                animator,
                navAgent: null,
                new[] { chestRb, headRb, lArmRb, lLegRb },
                new Collider[] { chestCol, headCol, lArmCol, lLegCol });

            var crawler = root.AddComponent<CoopZombieCrawlerTransition>();
            crawler.BindDependenciesForTesting(dismember, ragdoll, capsule);

            var netSync = root.AddComponent<CoopDismembermentNetSync>();
            netSync.BindForTesting(dismember, crawler, ragdoll);

            return new ZombieRagdollBundle
            {
                Root = root,
                Animator = animator,
                Capsule = capsule,
                Dismemberment = dismember,
                Ragdoll = ragdoll,
                Crawler = crawler,
                NetSync = netSync,
                Head = headGo.transform,
                LeftUpperArm = lUpperGo.transform,
                LeftLeg = lLegGo.transform,
                ChestRb = chestRb,
                LeftArmRb = lArmRb
            };
        }
    }
}
