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
    public sealed class CoopZombiePhysicsAndExplosiveGorePlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        private bool _originalGraphicGore;

        [SetUp]
        public void SetUp()
        {
            _originalGraphicGore = ZombieGorePreference.GraphicGoreEnabled;
            CoopGoreSettings.ResetForTests();
            ZombieGorePreference.SetGraphicGoreEnabled(true);
            CoopGoreSettings.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            CoopZombieDeathCorpsePool.Instance?.ClearAll();
            CoopSeveredLimbPool.Instance?.ClearAllLimbs();
            CoopBallisticGibPool.Instance?.ClearAll();
            CoopGoreSettings.ResetForTests();

            if (ZombieGorePreference.GraphicGoreEnabled != _originalGraphicGore)
                ZombieGorePreference.SetGraphicGoreEnabled(_originalGraphicGore);

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
                _spawned.Add(obj);
            return obj;
        }

        private static GameObject CreateSyntheticSyntySkeleton(string rootName)
        {
            var root = new GameObject(rootName);

            var hips = new GameObject("B-hips").transform;
            hips.SetParent(root.transform, false);
            hips.localPosition = new Vector3(0f, 0.92f, 0f);

            var chest = new GameObject("B-chest").transform;
            chest.SetParent(hips, false);
            chest.localPosition = new Vector3(0f, 0.35f, 0f);

            var neck = new GameObject("B-neck").transform;
            neck.SetParent(chest, false);
            neck.localPosition = new Vector3(0f, 0.30f, 0f);

            var head = new GameObject("B-head").transform;
            head.SetParent(neck, false);
            head.localPosition = new Vector3(0f, 0.14f, 0f);

            var armL = new GameObject("B-upper_arm.L").transform;
            armL.SetParent(chest, false);
            armL.localPosition = new Vector3(-0.22f, 0.24f, 0f);

            var forearmL = new GameObject("B-forearm.L").transform;
            forearmL.SetParent(armL, false);
            forearmL.localPosition = new Vector3(0f, -0.26f, 0f);

            var armR = new GameObject("B-upper_arm.R").transform;
            armR.SetParent(chest, false);
            armR.localPosition = new Vector3(0.22f, 0.24f, 0f);

            var forearmR = new GameObject("B-forearm.R").transform;
            forearmR.SetParent(armR, false);
            forearmR.localPosition = new Vector3(0f, -0.26f, 0f);

            var thighL = new GameObject("B-thigh.L").transform;
            thighL.SetParent(hips, false);
            thighL.localPosition = new Vector3(-0.11f, -0.08f, 0f);

            var shinL = new GameObject("B-shin.L").transform;
            shinL.SetParent(thighL, false);
            shinL.localPosition = new Vector3(0f, -0.40f, 0f);

            var thighR = new GameObject("B-thigh.R").transform;
            thighR.SetParent(hips, false);
            thighR.localPosition = new Vector3(0.11f, -0.08f, 0f);

            var shinR = new GameObject("B-shin.R").transform;
            shinR.SetParent(thighR, false);
            shinR.localPosition = new Vector3(0f, -0.40f, 0f);

            return root;
        }

        [Test]
        public void ExplosivePhysicsDomain_EvaluateZombieBlast_LaunchesOutwardWithUpwardLiftAndMultiLimbMask()
        {
            var center = new Float3(0f, 0.1f, 0f);
            var zombiePos = new Float3(0.8f, 0f, 0.6f);

            ZombieBlastEvaluation eval = ExplosivePhysicsDomain.EvaluateZombieBlast(
                in zombiePos,
                1.75f,
                in center,
                maxDamage: 240f,
                blastRadiusMeters: 6.5f,
                maxLaunchSpeedMps: ExplosivePhysicsDomain.DefaultFragMaxLaunchSpeedMps,
                deterministicSeed: 42u);

            Assert.That(eval.InRadius, Is.True);
            Assert.That(eval.IsFatalOverkill, Is.True);
            Assert.That(eval.LaunchVelocity.X, Is.GreaterThan(0f));
            Assert.That(eval.LaunchVelocity.Z, Is.GreaterThan(0f));
            Assert.That(eval.LaunchVelocity.Y, Is.GreaterThan(3.0f));
            Assert.That(eval.LaunchVelocity.Magnitude, Is.LessThanOrEqualTo(ExplosivePhysicsDomain.MaxSafeLaunchSpeedMps + 0.01f));
            Assert.That((eval.SeverMask & DismembermentMask.HeadObliterated) != 0, Is.True);
            Assert.That((eval.SeverMask & DismembermentMask.LeftLeg) != 0, Is.True);
            Assert.That((eval.SeverMask & DismembermentMask.RightLeg) != 0, Is.True);
        }

        [Test]
        public void ExplosivePhysicsDomain_ComputeLiveHitKnockback_ScalesByCaliberAndArchetype()
        {
            var hitDir = new Float3(0f, 0f, 1f);
            LiveHitKnockbackResult shotgunOnRunner = ExplosivePhysicsDomain.ComputeLiveHitKnockback(
                in hitDir,
                damage: 90f,
                caliberBaseSpeedMps: 11.5f,
                HitZoneKind.Torso,
                ZombieArchetype.Runner);
            LiveHitKnockbackResult pistolOnArmored = ExplosivePhysicsDomain.ComputeLiveHitKnockback(
                in hitDir,
                damage: 25f,
                caliberBaseSpeedMps: 4.5f,
                HitZoneKind.ArmorVest,
                ZombieArchetype.ArmoredRiot);

            Assert.That(shotgunOnRunner.PeakStaggerSpeedMps, Is.GreaterThan(pistolOnArmored.PeakStaggerSpeedMps * 2.0f));
            Assert.That(shotgunOnRunner.PeakStaggerSpeedMps, Is.LessThanOrEqualTo(ExplosivePhysicsDomain.MaxLiveKnockbackSpeedMps + 0.001f));
        }

        [Test]
        public void ZombieRagdollBuilder_BuildsElevenBoneRigAndSkipsDummyGameObjects()
        {
            var dummy = Track(new GameObject("DummyMinimalGO"));
            bool dummyBuilt = CoopZombieRagdollBuilder.EnsureRagdollRig(dummy, out bool dummyModified);
            Assert.That(dummyBuilt, Is.False);
            Assert.That(dummyModified, Is.False);

            GameObject skeleton = Track(CreateSyntheticSyntySkeleton("SyntyZombieRigTest"));
            bool built = CoopZombieRagdollBuilder.EnsureRagdollRig(skeleton, out bool modifiedFirst);
            Assert.That(built, Is.True);
            Assert.That(modifiedFirst, Is.True);

            Rigidbody[] bodies = skeleton.GetComponentsInChildren<Rigidbody>(true);
            Assert.That(bodies.Length, Is.EqualTo(CoopZombieRagdollBuilder.ExpectedBoneCount));
            for (int i = 0; i < bodies.Length; i++)
            {
                Assert.That(bodies[i].isKinematic, Is.True, "Ragdoll bones must start kinematic while alive.");
                Assert.That(bodies[i].gameObject.layer, Is.EqualTo(CoopZombieRagdollBuilder.ZombieRagdollLayer));
                Collider col = bodies[i].GetComponent<Collider>();
                Assert.That(col, Is.Not.Null);
                Assert.That(col.enabled, Is.False, "Ragdoll bone colliders must remain disabled while alive.");
            }

            // Idempotent re-run must not report modifications
            bool second = CoopZombieRagdollBuilder.EnsureRagdollRig(skeleton, out bool modifiedSecond);
            Assert.That(second, Is.True);
            Assert.That(modifiedSecond, Is.False);
        }

        [Test]
        public void HitReactionPresenter_DisableAndRestoreColliders_PreservesRagdollColliders()
        {
            GameObject zombie = Track(CreateSyntheticSyntySkeleton("PresenterGuardZombie"));
            CoopZombieRagdollBuilder.EnsureRagdollRig(zombie, out _);

            var hitboxGo = new GameObject("Hitbox_Head");
            hitboxGo.layer = CoopZombieRagdollBuilder.EnemyHitRegionLayer;
            hitboxGo.transform.SetParent(zombie.transform, false);
            BoxCollider hitboxCol = hitboxGo.AddComponent<BoxCollider>();
            hitboxGo.AddComponent<CoopZombieHitbox>();

            var presenter = zombie.AddComponent<CoopZombieHitReactionPresenter>();
            var ragdoll = zombie.AddComponent<CoopRegionalRagdollController>();
            ragdoll.EnsureInitialized();

            // Activate blast ragdoll so bone colliders turn ON
            bool activated = ragdoll.ActivateExplosiveBlastRagdoll(
                LimbZone.Head,
                DismembermentMask.None,
                zombie.transform.position - Vector3.forward,
                new Vector3(0f, 5.5f, 8.5f),
                new Vector3(120f, 180f, 90f));
            Assert.That(activated, Is.True);

            // Disabling living hitboxes on death must NOT turn off ZombieRagdoll bone colliders
            presenter.DisableAllColliders();
            Assert.That(hitboxCol.enabled, Is.False);

            Rigidbody[] ragBodies = zombie.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < ragBodies.Length; i++)
            {
                Collider col = ragBodies[i].GetComponent<Collider>();
                Assert.That(col.enabled, Is.True, "Ragdoll bone collider was disabled by DisableAllColliders().");
            }

            // Restoring colliders on pool respawn must keep ragdoll bone colliders OFF while alive
            ragdoll.ResetForPool();
            presenter.RestoreCollidersForSpawn();
            Assert.That(hitboxCol.enabled, Is.True);
            for (int i = 0; i < ragBodies.Length; i++)
            {
                Collider col = ragBodies[i].GetComponent<Collider>();
                Assert.That(col.enabled, Is.False, "Ragdoll bone collider leaked enabled after pool respawn.");
            }
        }

        [UnityTest]
        public IEnumerator SeveredLimbPool_UsesRealDynamicRigidbodyAndRespondsToSecondaryExplosion()
        {
            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);

            var poolGo = Track(new GameObject("ExplosiveLimbPoolTest"));
            var limbPool = poolGo.AddComponent<CoopSeveredLimbPool>();
            limbPool.Initialize(null);
            yield return null;

            bool spawned = limbPool.TrySpawnSeveredLimb(
                DismemberFlags.LLeg,
                new Vector3(0f, 0.2f, 0f),
                Quaternion.identity,
                Vector3.forward,
                Color.gray,
                12f,
                out GameObject chunkRoot);

            Assert.That(spawned, Is.True);
            Assert.That(chunkRoot, Is.Not.Null);
            Rigidbody rb = chunkRoot.GetComponent<Rigidbody>();
            Collider col = chunkRoot.GetComponent<Collider>();
            Assert.That(rb, Is.Not.Null);
            Assert.That(rb.isKinematic, Is.False);
            Assert.That(col.enabled, Is.True);
            Assert.That(col.isTrigger, Is.False);

            // Simulate settling then blast it again with a grenade shockwave
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;

            int reblasted = limbPool.ApplyExplosionImpulse(
                new Vector3(0f, 0f, -1.5f),
                blastRadiusMeters: 6.5f,
                maxLaunchSpeedMps: ExplosivePhysicsDomain.CorpseSecondaryLaunchCapMps);

            Assert.That(reblasted, Is.EqualTo(1));
            Assert.That(rb.isKinematic, Is.False);
            Assert.That(rb.linearVelocity.y, Is.GreaterThan(2.5f));
            Assert.That(rb.linearVelocity.z, Is.GreaterThan(2.5f));
        }

        [UnityTest]
        public IEnumerator BallisticGibPool_BouncesOffVerticalWallCollider_WithZeroSteadyStateGc()
        {
            var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 1.2f);
            wall.transform.localScale = new Vector3(8f, 4f, 0.4f);

            Track(CoopGoreCrunchAudioController.EnsureInstance().gameObject);

            if (CoopBallisticGibPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopBallisticGibPool.Instance.gameObject);

            var poolGo = Track(new GameObject("WallBounceGibPoolTest"));
            var gibPool = poolGo.AddComponent<CoopBallisticGibPool>();
            gibPool.EnsurePrewarmed();
            yield return null;

            int count = gibPool.SpawnGibBurst(
                new Vector3(0f, 1.5f, 0.2f),
                Vector3.forward,
                isHeadPop: true,
                baseSpeedMps: 9.0f,
                floorY: 0f,
                seed: 123u);
            Assert.That(count, Is.GreaterThanOrEqualTo(4));

            for (int step = 0; step < 30; step++)
                gibPool.StepPool(0.016f);

            Assert.That(gibPool.TotalBouncePlopsTriggered, Is.GreaterThanOrEqualTo(1),
                "Gibs flying forward into a wall collider should trigger wall bounce + plop.");

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int step = 0; step < 20; step++)
                gibPool.StepPool(0.016f);
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L));
        }

        [UnityTest]
        public IEnumerator ExplosiveBlast_OnRealShamblerPrefab_WithSeveredLegsAndHead_FliesFreeAndLandsOnFloor_NeverHangsMidAir()
        {
#if UNITY_EDITOR
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_Shambler.prefab");
            Assert.That(prefab, Is.Not.Null, "PF_Zombie_Shambler.prefab must exist.");

            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);

            GameObject zombie = Track(UnityEngine.Object.Instantiate(prefab, new Vector3(0f, 0f, 2f), Quaternion.identity));
            CoopRegionalRagdollController ragdoll = zombie.GetComponent<CoopRegionalRagdollController>()
                ?? zombie.AddComponent<CoopRegionalRagdollController>();
            ragdoll.EnsureInitialized();
            Assert.That(ragdoll.RagdollBoneCount, Is.EqualTo(CoopZombieRagdollBuilder.ExpectedBoneCount));

            Transform hips = zombie.transform.Find("B-hips") ?? ragdoll.GetComponentsInChildren<Rigidbody>(true)[0].transform;
            Transform chest = null;
            Transform head = null;
            Transform thighL = null;
            Transform thighR = null;
            Transform shinL = null;
            Transform upperArmL = null;
            Transform[] allBones = zombie.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allBones.Length; i++)
            {
                string n = allBones[i].name;
                if (n == "B-hips") hips = allBones[i];
                else if (n == "B-chest") chest = allBones[i];
                else if (n == "B-head") head = allBones[i];
                else if (n == "B-thigh.L") thighL = allBones[i];
                else if (n == "B-thigh.R") thighR = allBones[i];
                else if (n == "B-shin.L") shinL = allBones[i];
                else if (n == "B-upper_arm.L") upperArmL = allBones[i];
            }
            Assert.That(hips, Is.Not.Null);
            Assert.That(chest, Is.Not.Null);

            Vector3 startHipsPos = hips.position;
            Vector3 blastCenter = new Vector3(0f, 0.25f, 0.8f);
            DismembermentMask blastMask = DismembermentMask.HeadObliterated
                | DismembermentMask.LeftLeg
                | DismembermentMask.RightLeg
                | DismembermentMask.LeftUpperArm;

            bool launched = ragdoll.ActivateExplosiveBlastRagdoll(
                LimbZone.Head,
                blastMask,
                blastCenter,
                new Vector3(0.4f, 6.8f, 9.2f),
                new Vector3(280f, 190f, -220f));
            Assert.That(launched, Is.True);

            // Severed bones & their children must immediately detach their CharacterJoints and colliders
            Assert.That(head.GetComponent<CharacterJoint>().connectedBody, Is.Null);
            Assert.That(head.GetComponent<Collider>().enabled, Is.False);
            Assert.That(thighL.GetComponent<CharacterJoint>().connectedBody, Is.Null);
            Assert.That(thighL.GetComponent<Collider>().enabled, Is.False);
            Assert.That(thighR.GetComponent<CharacterJoint>().connectedBody, Is.Null);
            Assert.That(thighR.GetComponent<Collider>().enabled, Is.False);
            Assert.That(shinL.GetComponent<CharacterJoint>().connectedBody, Is.Null);
            Assert.That(shinL.GetComponent<Collider>().enabled, Is.False);
            Assert.That(upperArmL.GetComponent<CharacterJoint>().connectedBody, Is.Null);
            Assert.That(upperArmL.GetComponent<Collider>().enabled, Is.False);

            // Simulate ~2.0 seconds of real PhysX ticks (FixedUpdate)
            float peakY = startHipsPos.y;
            int fixedSteps = Mathf.CeilToInt(2.0f / Time.fixedDeltaTime);
            for (int step = 0; step < fixedSteps; step++)
            {
                yield return new WaitForFixedUpdate();
                if (hips.position.y > peakY)
                    peakY = hips.position.y;
            }

            Vector3 finalHipsPos = hips.position;
            float horizDist = Vector2.Distance(
                new Vector2(startHipsPos.x, startHipsPos.z),
                new Vector2(finalHipsPos.x, finalHipsPos.z));

            Assert.That(peakY, Is.GreaterThan(1.15f), $"Blasted zombie hips must arc airborne (peakY={peakY:F3}m).");
            Assert.That(horizDist, Is.GreaterThan(1.20f), $"Blasted zombie must travel outward (dist={horizDist:F3}m).");
            Assert.That(finalHipsPos.y, Is.LessThan(0.45f), $"Blasted zombie must fall onto floor and NEVER hang mid-air (finalY={finalHipsPos.y:F3}m).");

            // Pool reset must cleanly reconnect every CharacterJoint and return all bones kinematic
            ragdoll.ResetForPool();
            Assert.That(head.GetComponent<CharacterJoint>().connectedBody, Is.Not.Null);
            Assert.That(thighL.GetComponent<CharacterJoint>().connectedBody, Is.Not.Null);
            Assert.That(shinL.GetComponent<CharacterJoint>().connectedBody, Is.Not.Null);
            Assert.That(upperArmL.GetComponent<CharacterJoint>().connectedBody, Is.Not.Null);
            Rigidbody[] allBodies = zombie.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < allBodies.Length; i++)
                Assert.That(allBodies[i].isKinematic, Is.True);
#else
            yield return null;
#endif
        }

        [Test]
        public void BallisticKillRagdoll_ShotgunPointBlankBlastsHarderThanPistol_AndTriggersHeavySevering()
        {
            var dir = new Float3(0f, 0f, 1f);

            BallisticKillRagdollPlan m870Close = ExplosivePhysicsDomain.EvaluateBallisticKillRagdoll(
                "wpn_m870_pump",
                isMelee: false,
                LimbZone.Head,
                in dir,
                distanceMeters: 3.0f,
                ZombieArchetype.Shambler,
                deterministicSeed: 77u);

            BallisticKillRagdollPlan m9 = ExplosivePhysicsDomain.EvaluateBallisticKillRagdoll(
                "wpn_m9_9mm",
                isMelee: false,
                LimbZone.Torso,
                in dir,
                distanceMeters: 3.0f,
                ZombieArchetype.Shambler,
                deterministicSeed: 77u);

            BallisticKillRagdollPlan mk14Leg = ExplosivePhysicsDomain.EvaluateBallisticKillRagdoll(
                "wpn_mk14_scout",
                isMelee: false,
                LimbZone.LeftLeg,
                in dir,
                distanceMeters: 10.0f,
                ZombieArchetype.Runner,
                deterministicSeed: 77u);

            Assert.That(m870Close.WholeBodyVelocity.Magnitude, Is.GreaterThan(m9.WholeBodyVelocity.Magnitude * 2.0f));
            Assert.That(m870Close.WholeBodyVelocity.Y, Is.GreaterThan(1.1f));
            Assert.That(m870Close.WholeBodyVelocity.Y, Is.LessThan(2.2f));
            Assert.That(m870Close.SuppressHeadlessStumble, Is.True);
            Assert.That((m870Close.GuaranteedSeverMask & DismembermentMask.HeadObliterated) != 0, Is.True);
            Assert.That((mk14Leg.GuaranteedSeverMask & DismembermentMask.LeftLeg) != 0, Is.True);
            Assert.That(m9.GuaranteedSeverMask, Is.EqualTo(DismembermentMask.None));
        }

        [UnityTest]
        public IEnumerator ShotgunPointBlankKill_OnRealShamblerPrefab_LaunchesAirborneSeversHeadAndLandsCleanlyOnFloor()
        {
#if UNITY_EDITOR
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_Shambler.prefab");
            Assert.That(prefab, Is.Not.Null);

            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);

            GameObject zombie = Track(UnityEngine.Object.Instantiate(prefab, new Vector3(0f, 0f, 2f), Quaternion.identity));
            CoopRegionalRagdollController ragdoll = zombie.GetComponent<CoopRegionalRagdollController>()
                ?? zombie.AddComponent<CoopRegionalRagdollController>();
            ragdoll.EnsureInitialized();

            Transform hips = null;
            Transform head = null;
            Transform[] allBones = zombie.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allBones.Length; i++)
            {
                if (allBones[i].name == "B-hips") hips = allBones[i];
                else if (allBones[i].name == "B-head") head = allBones[i];
            }
            Assert.That(hips, Is.Not.Null);
            Assert.That(head, Is.Not.Null);

            Vector3 startHips = hips.position;
            var hitDir = new Float3(0f, 0.1f, 1f);
            BallisticKillRagdollPlan plan = ExplosivePhysicsDomain.EvaluateBallisticKillRagdoll(
                "wpn_m870_pump",
                isMelee: false,
                LimbZone.Head,
                in hitDir,
                distanceMeters: 2.5f,
                ZombieArchetype.Shambler,
                deterministicSeed: 99u);

            bool activated = ragdoll.ActivateWeaponKillRagdoll(
                LimbZone.Head,
                plan.GuaranteedSeverMask,
                head.position,
                new Vector3(plan.WholeBodyVelocity.X, plan.WholeBodyVelocity.Y, plan.WholeBodyVelocity.Z),
                new Vector3(plan.StruckBoneExtraVelocity.X, plan.StruckBoneExtraVelocity.Y, plan.StruckBoneExtraVelocity.Z),
                new Vector3(plan.AngularSpinDegPerSec.X, plan.AngularSpinDegPerSec.Y, plan.AngularSpinDegPerSec.Z),
                plan.MaxBoneSpeedCapMps,
                plan.AutoSleepTimeoutSec);

            Assert.That(activated, Is.True);
            Assert.That(head.GetComponent<CharacterJoint>().connectedBody, Is.Null);
            Assert.That(head.GetComponent<Collider>().enabled, Is.False);

            float peakY = startHips.y;
            int fixedSteps = Mathf.CeilToInt(2.0f / Time.fixedDeltaTime);
            for (int step = 0; step < fixedSteps; step++)
            {
                yield return new WaitForFixedUpdate();
                if (hips.position.y > peakY)
                    peakY = hips.position.y;
            }

            Vector3 finalHips = hips.position;
            float horizDist = Vector2.Distance(
                new Vector2(startHips.x, startHips.z),
                new Vector2(finalHips.x, finalHips.z));

            Assert.That(peakY, Is.LessThan(1.65f), $"Grounded M870 kill should not launch zombie sky-high (peakY={peakY:F3}m).");
            Assert.That(horizDist, Is.GreaterThan(0.85f), $"Close M870 kill should knock zombie >0.85m backward (dist={horizDist:F3}m).");
            Assert.That(finalHips.y, Is.LessThan(0.45f), $"Shotgun ragdoll must settle cleanly on floor (finalY={finalHips.y:F3}m).");
#else
            yield return null;
#endif
        }
    }
}
