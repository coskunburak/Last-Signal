using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class S035A_Active_Ragdoll_PlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private CoopActiveRagdollBudgetManager _budgetManager;

        [SetUp]
        public void SetUp()
        {
            _budgetManager = CoopActiveRagdollBudgetManager.EnsureInstance();
            _budgetManager.ResetAll();
            _spawned.Add(_budgetManager.gameObject);
        }

        [TearDown]
        public void TearDown()
        {
            if (_budgetManager != null)
                _budgetManager.ResetAll();

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }

            _spawned.Clear();
        }

        [UnityTest]
        public IEnumerator BudgetManager_EnforcesConcurrencyCap8_AndLethalStealsSlotWithin18m()
        {
            yield return null;

            CoopZombieActiveRagdollBridge[] bridges = new CoopZombieActiveRagdollBridge[9];
            for (int i = 0; i < 9; i++)
                bridges[i] = CreateTestZombieRig($"S035A_Zombie_{i}");

            for (int i = 0; i < 8; i++)
            {
                bool accepted = bridges[i].TryApplyHitReaction(
                    RagdollHitZone.LeftArm,
                    RagdollCaliberClass.Rifle,
                    Vector3.forward,
                    isLethal: false,
                    distanceToPlayerMeters: 6f + i,
                    nowOverride: 10f);
                Assert.IsTrue(accepted, $"Expected slot {i} to be accepted.");
            }

            Assert.AreEqual(8, _budgetManager.ActiveCount);

            bool nonLethal9th = bridges[8].TryApplyHitReaction(
                RagdollHitZone.Chest,
                RagdollCaliberClass.Shotgun,
                Vector3.forward,
                isLethal: false,
                distanceToPlayerMeters: 4f,
                nowOverride: 10f);

            Assert.IsFalse(nonLethal9th, "Non-lethal 9th ragdoll must be rejected when budget is full.");
            Assert.AreEqual(8, _budgetManager.ActiveCount);

            bool lethalSteal = bridges[8].TryApplyHitReaction(
                RagdollHitZone.Head,
                RagdollCaliberClass.Shotgun,
                Vector3.forward,
                isLethal: true,
                distanceToPlayerMeters: 12f,
                nowOverride: 10.1f);

            Assert.IsTrue(lethalSteal, "Lethal hit within 18m should steal an active slot.");
            Assert.LessOrEqual(_budgetManager.ActiveCount, ActiveRagdollReactionDomain.MaxConcurrentActiveRagdolls);
            Assert.AreEqual(8, _budgetManager.ActiveCount);
            Assert.IsTrue(bridges[8].IsLethalRagdollActive);
            Assert.IsFalse(bridges[7].IsPartialRagdollActive, "Farthest non-lethal partial ragdoll should be retired.");
        }

        [UnityTest]
        public IEnumerator Bridge_ClampsImpulseTo42_EnforcesSoftJointLimits_AndRecoversWithoutStoppingNavMesh()
        {
            yield return null;

            CoopZombieActiveRagdollBridge bridge = CreateTestZombieRig("S035A_ImpulseRecoveryZombie");
            NavMeshAgent navAgent = bridge.GetComponent<NavMeshAgent>();
            Assert.IsNotNull(navAgent);
            Assert.IsTrue(navAgent.enabled);
            Assert.IsTrue(bridge.HasSoftJointLimitsEnforced);
            Assert.Greater(bridge.MinConfiguredLimitSpring, 0f);

            bool applied = bridge.TryApplyHitReaction(
                RagdollHitZone.LeftArm,
                RagdollCaliberClass.Explosive,
                new Vector3(1f, 0.25f, 1f),
                isLethal: false,
                distanceToPlayerMeters: 5f,
                nowOverride: 20f);

            Assert.IsTrue(applied);
            Assert.LessOrEqual(bridge.LastAppliedImpulse, ActiveRagdollReactionDomain.MaxImpulseClamp);
            Assert.IsTrue(bridge.IsPartialRagdollActive);
            Assert.IsTrue(navAgent.enabled, "Partial ragdoll hit must not disable NavMeshAgent.");

            for (int i = 0; i < 6; i++)
                bridge.TickReaction(0.1f);

            Assert.IsFalse(bridge.IsPartialRagdollActive);
            Assert.AreEqual(0f, bridge.CurrentBlendAlpha, 0.0001f);
            Assert.IsTrue(navAgent.enabled);
        }

        [UnityTest]
        public IEnumerator BudgetManager_PutsSettledLethalRagdollToSleep_After3Point5Seconds()
        {
            yield return null;

            CoopZombieActiveRagdollBridge bridge = CreateTestZombieRig("S035A_LethalSleepZombie");
            bool applied = bridge.TryApplyHitReaction(
                RagdollHitZone.Head,
                RagdollCaliberClass.Shotgun,
                Vector3.back,
                isLethal: true,
                distanceToPlayerMeters: 5f,
                nowOverride: 30f);

            Assert.IsTrue(applied);
            Assert.IsTrue(bridge.IsLethalRagdollActive);
            Assert.AreEqual(1, _budgetManager.ActiveCount);

            _budgetManager.TickBudget(3.4f, 33.4f);
            Assert.IsFalse(bridge.IsRagdollSleeping);
            Assert.AreEqual(1, _budgetManager.ActiveCount);

            _budgetManager.TickBudget(0.15f, 33.55f);
            Assert.IsTrue(bridge.IsRagdollSleeping);
            Assert.IsFalse(bridge.IsLethalRagdollActive);
            Assert.AreEqual(0, _budgetManager.ActiveCount);
            Assert.AreEqual(1, _budgetManager.TotalSleptRagdolls);
        }

        [UnityTest]
        public IEnumerator SecondaryMotionBinder_ExcludesAimingAndMuzzleBones_AndDrivesCharmSway()
        {
            yield return null;

            GameObject weaponRoot = new GameObject("S035A_WeaponRoot");
            _spawned.Add(weaponRoot);

            GameObject muzzle = new GameObject("MuzzleTip");
            muzzle.transform.SetParent(weaponRoot.transform, false);
            GameObject ironSight = new GameObject("IronSight_Rear");
            ironSight.transform.SetParent(weaponRoot.transform, false);
            GameObject opticAds = new GameObject("Optic_ADS_Anchor");
            opticAds.transform.SetParent(weaponRoot.transform, false);
            GameObject charm = new GameObject("WeaponCharm_Root");
            charm.transform.SetParent(weaponRoot.transform, false);

            CoopWeaponSecondaryMotionBinder binder = weaponRoot.AddComponent<CoopWeaponSecondaryMotionBinder>();
            int bound = binder.BindTransforms(
                new[] { muzzle.transform, ironSight.transform, opticAds.transform, charm.transform },
                SecondaryMotionProfileKind.WeaponCharm);

            Assert.AreEqual(1, bound);
            Assert.AreEqual(3, binder.RejectedBoneCount);
            Assert.IsTrue(binder.HasActiveJobBuffers);

            Quaternion muzzleInitial = muzzle.transform.localRotation;
            Quaternion charmInitial = charm.transform.localRotation;

            weaponRoot.transform.position = new Vector3(1.25f, 0.35f, -0.5f);
            binder.TickSecondaryMotion(0.016f);
            binder.TickSecondaryMotion(0.016f);

            Assert.AreEqual(muzzleInitial, muzzle.transform.localRotation);
            Assert.Greater(Quaternion.Angle(charmInitial, charm.transform.localRotation), 0.01f);
        }

        [UnityTest]
        public IEnumerator SteadyStateTick_AllocatesZeroBytes_ForRagdollBudgetAndSecondaryMotion()
        {
            yield return null;

            CoopZombieActiveRagdollBridge bridge = CreateTestZombieRig("S035A_ZeroGcZombie");
            bridge.TryApplyHitReaction(
                RagdollHitZone.Chest,
                RagdollCaliberClass.Rifle,
                Vector3.forward,
                isLethal: false,
                distanceToPlayerMeters: 4f,
                nowOverride: 100f);

            GameObject charmHolder = new GameObject("S035A_ZeroGcCharmHolder");
            _spawned.Add(charmHolder);
            GameObject charmBone = new GameObject("Charm_Chain_01");
            charmBone.transform.SetParent(charmHolder.transform, false);
            CoopWeaponSecondaryMotionBinder binder = charmHolder.AddComponent<CoopWeaponSecondaryMotionBinder>();
            binder.BindTransforms(new[] { charmBone.transform }, SecondaryMotionProfileKind.WeaponCharm);

            for (int i = 0; i < 4; i++)
            {
                bridge.TickReaction(0.016f);
                _budgetManager.TickBudget(0.016f, 100f + (i * 0.016f));
                binder.TickSecondaryMotion(0.016f);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                bridge.TickReaction(0.002f);
                _budgetManager.TickBudget(0.002f, 101f + (i * 0.002f));
                charmHolder.transform.position = new Vector3(i * 0.001f, 0f, 0f);
                binder.TickSecondaryMotion(0.016f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;

            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B steady-state GC across 120 ticks, got {allocated} B.");
        }

        private CoopZombieActiveRagdollBridge CreateTestZombieRig(string name)
        {
            GameObject root = new GameObject(name);
            _spawned.Add(root);

            NavMeshAgent nav = root.AddComponent<NavMeshAgent>();
            nav.enabled = true;

            GameObject chest = new GameObject("Chest");
            chest.transform.SetParent(root.transform, false);
            Rigidbody chestRb = chest.AddComponent<Rigidbody>();
            chestRb.isKinematic = true;
            ConfigurableJoint chestJoint = chest.AddComponent<ConfigurableJoint>();

            GameObject leftArm = new GameObject("LeftArm");
            leftArm.transform.SetParent(chest.transform, false);
            Rigidbody armRb = leftArm.AddComponent<Rigidbody>();
            armRb.isKinematic = true;
            ConfigurableJoint armJoint = leftArm.AddComponent<ConfigurableJoint>();
            armJoint.connectedBody = chestRb;

            GameObject head = new GameObject("Head");
            head.transform.SetParent(chest.transform, false);
            Rigidbody headRb = head.AddComponent<Rigidbody>();
            headRb.isKinematic = true;
            ConfigurableJoint headJoint = head.AddComponent<ConfigurableJoint>();
            headJoint.connectedBody = chestRb;

            CoopZombieActiveRagdollBridge bridge = root.AddComponent<CoopZombieActiveRagdollBridge>();
            bridge.InitializeRig();
            bridge.ConfigureZoneBone(RagdollHitZone.Chest, chestRb, chestJoint);
            bridge.ConfigureZoneBone(RagdollHitZone.LeftArm, armRb, armJoint);
            bridge.ConfigureZoneBone(RagdollHitZone.Head, headRb, headJoint);
            return bridge;
        }
    }
}
