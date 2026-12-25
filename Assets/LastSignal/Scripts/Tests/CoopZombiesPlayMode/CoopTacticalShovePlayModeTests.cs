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
    public sealed class CoopTacticalShovePlayModeTests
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
        public IEnumerator Shove_ZombieInWindup_CancelsWindupTriggersHitstopAndHeavyInterruptSfx()
        {
            (CoopTacticalShoveController shove, CoopProceduralViewModelAnimator vmAnim, _) = CreatePlayerShoveRig();
            CoopZombieAgent zombie = CreateMultiColliderZombie(new Vector3(0f, 0f, 1.5f), ZombieArchetype.Shambler);
            yield return null;

            ZombieMeleeStepResult startWindup = zombie.StepMeleeWindupForTesting(1.2f, targetAlive: true, dt: 0.05f);
            Assert.That(startWindup.StartedTelegraph, Is.True);
            Assert.That(zombie.MeleeWindupPhase, Is.EqualTo(ZombieMeleePhase.Windup));

            bool executed = shove.TryExecuteShove(Vector3.zero, Vector3.forward);
            Assert.That(executed, Is.True);
            Assert.That(shove.LastHitCount, Is.EqualTo(1));
            Assert.That(shove.LastInterruptedCount, Is.EqualTo(1));
            Assert.That(zombie.MeleeWindupPhase, Is.EqualTo(ZombieMeleePhase.Idle),
                "Tactical shove must immediately cancel ZombieMeleeWindupState.");
            Assert.That(shove.StockThudSfxCount, Is.EqualTo(1));
            Assert.That(shove.HeavyInterruptSfxCount, Is.EqualTo(1));
            Assert.That(vmAnim.IsMicroHitstopActive, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1.0f));
        }

        [UnityTest]
        public IEnumerator Shove_MultiColliderZombie_DeduplicatesHitToOncePerSwing()
        {
            (CoopTacticalShoveController shove, _, _) = CreatePlayerShoveRig();
            CreateMultiColliderZombie(new Vector3(0f, 0f, 1.4f), ZombieArchetype.Shambler);
            yield return null;

            bool executed = shove.TryExecuteShove(Vector3.zero, Vector3.forward);
            Assert.That(executed, Is.True);
            Assert.That(shove.LastHitCount, Is.EqualTo(1),
                "Multi-collider zombie (Torso + Head + Limbs) must be shoved strictly once per swing.");

            // Anti-spam cooldown blocks immediate second shove
            Assert.That(shove.TryExecuteShove(Vector3.zero, Vector3.forward), Is.False);
            Assert.That(shove.IsReady, Is.False);
            Assert.That(shove.NormalizedReadiness, Is.LessThan(1.0f));
        }

        [UnityTest]
        public IEnumerator ViewModelMicroHitstop_PausesViewModelWithoutChangingTimeScale_AndResumesCleanly()
        {
            (_, CoopProceduralViewModelAnimator vmAnim, Transform pivot) = CreatePlayerShoveRig();
            yield return null;

            vmAnim.TriggerMeleeStrike();
            vmAnim.TickProceduralMotion(0.02f);
            Vector3 frozenPos = pivot.localPosition;
            Quaternion frozenRot = pivot.localRotation;

            vmAnim.TriggerMicroHitstop(TacticalShoveDomain.MicroHitstopSeconds);
            Assert.That(vmAnim.IsMicroHitstopActive, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1.0f));

            // 20ms step inside 30ms hitstop -> ViewModel stays paused
            vmAnim.TickProceduralMotion(0.02f);
            Assert.That(pivot.localPosition, Is.EqualTo(frozenPos));
            Assert.That(pivot.localRotation, Is.EqualTo(frozenRot));
            Assert.That(Time.timeScale, Is.EqualTo(1.0f));

            // Finish remaining 10ms + 20ms motion -> resumes cleanly
            vmAnim.TickProceduralMotion(0.015f);
            vmAnim.TickProceduralMotion(0.025f);
            Assert.That(vmAnim.IsMicroHitstopActive, Is.False);
            Assert.That(Vector3.Distance(frozenPos, pivot.localPosition), Is.GreaterThan(0.001f));
        }

        [UnityTest]
        public IEnumerator SteadyState_ShoveAndCooldownStep_AllocatesZeroBytesPerFrame()
        {
            (CoopTacticalShoveController shove, CoopProceduralViewModelAnimator vmAnim, _) = CreatePlayerShoveRig();
            CreateMultiColliderZombie(new Vector3(0f, 0f, 1.4f), ZombieArchetype.Shambler);
            yield return null;

            // Warmup JIT, overlap sweep, audio clips & hitstop
            shove.TryExecuteShove(Vector3.zero, Vector3.forward);
            for (int w = 0; w < 20; w++)
            {
                shove.StepForTesting(0.05f);
                vmAnim.TickProceduralMotion(0.05f);
            }
            shove.ResetShoveState();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 5)
                    shove.TryExecuteShove(Vector3.zero, Vector3.forward);

                shove.StepForTesting(1f / 60f);
                vmAnim.TickProceduralMotion(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopTacticalShoveController and ViewModel hitstop steady-state ticks must allocate 0 B/frame GC.");
        }

        private (
            CoopTacticalShoveController shove,
            CoopProceduralViewModelAnimator vmAnim,
            Transform weaponPivot) CreatePlayerShoveRig()
        {
            var root = new GameObject("SFeel06PlayerRig");
            _spawned.Add(root);

            var bobPivot = new GameObject("HeadBobPivot").transform;
            bobPivot.SetParent(root.transform, false);
            var camBob = bobPivot.gameObject.AddComponent<CoopFirstPersonCameraBob>();
            camBob.Configure(bobPivot);

            var weaponPivot = new GameObject("WeaponPivot").transform;
            weaponPivot.SetParent(root.transform, false);

            var profile = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            _spawnedAssets.Add(profile);

            var vmAnim = root.AddComponent<CoopProceduralViewModelAnimator>();
            vmAnim.ConfigureBindings(weaponPivot, null, null);
            vmAnim.SetProfile(profile, null);

            var shove = root.AddComponent<CoopTacticalShoveController>();
            shove.Configure(null, vmAnim, camBob);
            return (shove, vmAnim, weaponPivot);
        }

        private CoopZombieAgent CreateMultiColliderZombie(Vector3 pos, ZombieArchetype archetype)
        {
            var root = new GameObject("SFeel06MultiColliderZombie");
            root.transform.position = pos;
            _spawned.Add(root);

            var agent = root.AddComponent<CoopZombieAgent>();
            agent.InitializeSpawn(88, archetype, 250f, 3.0f, pos);

            var torso = GameObject.CreatePrimitive(PrimitiveType.Cube);
            torso.name = "Hitbox_Torso";
            torso.transform.SetParent(root.transform, false);
            torso.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            torso.AddComponent<CoopZombieHitbox>();

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Hitbox_Head";
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            head.AddComponent<CoopZombieHitbox>();

            return agent;
        }
    }
}
