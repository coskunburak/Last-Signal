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
    public sealed class CoopAnimSyncPlayModeTests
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
        public IEnumerator RemoteInterpolation_100msBuffer_ConvergesSmoothlyUnder120msRttAndPacketLoss()
        {
#if UNITY_EDITOR
            (CoopPlayerAnimNetSync sync, CoopThirdPersonRigController rig, _, _) = CreatePeer("RemotePeerInterp", isRemote: true);
            yield return null;

            // Push 30 Hz remote snapshots with a simulated packet drop at t=0.066s (2% loss resilience)
            double[] timestamps = { 0.000, 0.033, /* 0.066 dropped */ 0.100, 0.133, 0.166, 0.200 };
            for (int i = 0; i < timestamps.Length; i++)
            {
                float progress = (float)(timestamps[i] / 0.200);
                var state = new PlayerAnimNetState
                {
                    MoveXQuantized = PlayerAnimNetState.QuantizeAxis(0.80f * progress),
                    MoveYQuantized = PlayerAnimNetState.QuantizeAxis(0.40f * progress),
                    AimPitchCentideg = PlayerAnimNetState.QuantizePitch(-45f * progress),
                    WeaponSlot = 0,
                    ActionCounter = 0,
                    LastActionType = PlayerAnimNetState.ActionNone,
                    Flags = (ushort)(PlayerAnimFlags.Grounded | PlayerAnimFlags.Ads)
                };
                sync.PushSimulatedRemoteState(in state, timestamps[i]);
            }

            // Step 100ms-buffered interpolation forward smoothly across renderTime 0.10..0.40s
            for (int step = 0; step < 30; step++)
            {
                double renderTime = 0.100 + step * (1.0 / 60.0);
                sync.StepRemoteInterpolation(renderTime, 1f / 60f);
            }

            Assert.That(sync.CurrentInterpolatedMoveX, Is.EqualTo(0.80f).Within(0.03f));
            Assert.That(sync.CurrentInterpolatedMoveY, Is.EqualTo(0.40f).Within(0.03f));
            Assert.That(sync.CurrentInterpolatedAimPitch, Is.EqualTo(-45f).Within(1.5f));
            Assert.That(rig.CurrentClampedAimPitchDegrees, Is.EqualTo(-45f).Within(1.5f));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator MonotonicActionCounter_DispatchesFireReloadMeleeAndHandles255To0Wraparound()
        {
#if UNITY_EDITOR
            (CoopPlayerAnimNetSync sync, _, CoopThirdPersonVfxBridge vfxBridge, _) = CreatePeer("RemoteActionPeer", isRemote: true);
            yield return null;

            var s254 = new PlayerAnimNetState { WeaponSlot = 0, ActionCounter = 254, LastActionType = PlayerAnimNetState.ActionFire, Flags = (ushort)PlayerAnimFlags.Grounded };
            var s255 = new PlayerAnimNetState { WeaponSlot = 0, ActionCounter = 255, LastActionType = PlayerAnimNetState.ActionReload, Flags = (ushort)(PlayerAnimFlags.Grounded | PlayerAnimFlags.Reloading) };
            var s0   = new PlayerAnimNetState { WeaponSlot = 0, ActionCounter = 0, LastActionType = PlayerAnimNetState.ActionMelee, Flags = (ushort)PlayerAnimFlags.Grounded };
            var s1   = new PlayerAnimNetState { WeaponSlot = 4, ActionCounter = 1, LastActionType = PlayerAnimNetState.ActionFire, Flags = (ushort)PlayerAnimFlags.Grounded };

            sync.PushSimulatedRemoteState(in s254, 0.10);
            sync.PushSimulatedRemoteState(in s255, 0.13);
            sync.PushSimulatedRemoteState(in s0, 0.16);
            sync.PushSimulatedRemoteState(in s1, 0.20);
            // Duplicate & stale packets must NOT re-trigger
            sync.PushSimulatedRemoteState(in s1, 0.23);
            sync.PushSimulatedRemoteState(in s255, 0.24);
            sync.PushSimulatedRemoteState(in s0, 0.25);

            Assert.That(sync.ProcessedFireCount, Is.EqualTo(2));
            Assert.That(sync.ProcessedReloadCount, Is.EqualTo(1));
            Assert.That(sync.ProcessedMeleeCount, Is.EqualTo(1));
            Assert.That(vfxBridge.MuzzleFlashPlayCount, Is.EqualTo(2));
            Assert.That(vfxBridge.ActiveWeaponSlot, Is.EqualTo((byte)4));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ThirdPersonVfxBridge_SwapsWorldWeaponOnSlotChangeAndPlaysPooledMuzzleFlashWithZeroAlloc()
        {
#if UNITY_EDITOR
            (_, CoopThirdPersonRigController rig, CoopThirdPersonVfxBridge vfxBridge, _) = CreatePeer("VfxBridgePeer", isRemote: true);
            yield return null;

            // Warmup both slots and muzzle flash
            vfxBridge.SetEquippedWeaponSlot(0);
            vfxBridge.SetEquippedWeaponSlot(4);
            vfxBridge.PlayRemoteMuzzleFlash(4);
            vfxBridge.TickVfx(0.05f);

            int initialFlashCount = vfxBridge.MuzzleFlashPlayCount;

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                byte slot = (f % 20 < 10) ? (byte)0 : (byte)4;
                vfxBridge.SetEquippedWeaponSlot(slot);
                if (f % 15 == 0)
                    vfxBridge.PlayRemoteMuzzleFlash(slot);
                vfxBridge.TickVfx(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopThirdPersonVfxBridge slot swap + pooled 3P muzzle flash must allocate 0 B/frame.");
            Assert.That(vfxBridge.MuzzleFlashPlayCount, Is.EqualTo(initialFlashCount + 4));
            Assert.That(rig.AttachedWorldWeaponSockets, Is.SameAs(vfxBridge.ActiveWorldWeaponSockets));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator AnimNetSync_4PEquivalentSteadyStateTick_AllocatesZeroBytes()
        {
#if UNITY_EDITOR
            Assert.That(PlayerAnimNetState.WireSizeBytes, Is.LessThanOrEqualTo(16));

            (CoopPlayerAnimNetSync localSync, _, _, _) = CreatePeer("SquadP1_Local", isRemote: false);
            (CoopPlayerAnimNetSync remote2, _, _, _) = CreatePeer("SquadP2_Remote", isRemote: true);
            (CoopPlayerAnimNetSync remote3, _, _, _) = CreatePeer("SquadP3_Remote", isRemote: true);
            (CoopPlayerAnimNetSync remote4, _, _, _) = CreatePeer("SquadP4_Remote", isRemote: true);
            yield return null;

            var seedState = new PlayerAnimNetState
            {
                MoveXQuantized = 40,
                MoveYQuantized = 85,
                AimPitchCentideg = -1500,
                WeaponSlot = 0,
                ActionCounter = 1,
                LastActionType = PlayerAnimNetState.ActionFire,
                Flags = (ushort)(PlayerAnimFlags.Grounded | PlayerAnimFlags.Sprinting)
            };

            // Warmup all 4 peers
            localSync.PublishLocalState(0.5f, 0.9f, -15f, 0, PlayerAnimFlags.Grounded, 1f / 60f);
            localSync.RecordLocalAction(PlayerAnimNetState.ActionFire);
            remote2.PushSimulatedRemoteState(in seedState, 0.0);
            remote3.PushSimulatedRemoteState(in seedState, 0.0);
            remote4.PushSimulatedRemoteState(in seedState, 0.0);
            remote2.StepRemoteInterpolation(0.10, 1f / 60f);
            remote3.StepRemoteInterpolation(0.10, 1f / 60f);
            remote4.StepRemoteInterpolation(0.10, 1f / 60f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                double t = 0.10 + f * (1.0 / 60.0);
                float mx = Mathf.Sin(f * 0.1f);
                float my = Mathf.Cos(f * 0.1f);
                localSync.PublishLocalState(mx, my, -20f + f * 0.5f, 0, PlayerAnimFlags.Grounded, 1f / 60f);

                if ((f % 2) == 0)
                {
                    seedState.MoveXQuantized = PlayerAnimNetState.QuantizeAxis(mx);
                    seedState.MoveYQuantized = PlayerAnimNetState.QuantizeAxis(my);
                    seedState.AimPitchCentideg = PlayerAnimNetState.QuantizePitch(-20f + f * 0.5f);
                    remote2.PushSimulatedRemoteState(in seedState, t);
                    remote3.PushSimulatedRemoteState(in seedState, t);
                    remote4.PushSimulatedRemoteState(in seedState, t);
                }

                remote2.StepRemoteInterpolation(t + 0.10, 1f / 60f);
                remote3.StepRemoteInterpolation(t + 0.10, 1f / 60f);
                remote4.StepRemoteInterpolation(t + 0.10, 1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "4P Co-op equivalent CoopPlayerAnimNetSync steady-state tick must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator TeardownOnDisable_UnsubscribesReleasesPooledVfxAndResetsRigWithoutExceptions()
        {
#if UNITY_EDITOR
            (CoopPlayerAnimNetSync sync, CoopThirdPersonRigController rig, CoopThirdPersonVfxBridge vfxBridge, GameObject root) =
                CreatePeer("TeardownPeer", isRemote: true);
            yield return null;

            var fireState = new PlayerAnimNetState
            {
                WeaponSlot = 4,
                ActionCounter = 5,
                LastActionType = PlayerAnimNetState.ActionFire,
                Flags = (ushort)PlayerAnimFlags.Grounded
            };
            sync.PushSimulatedRemoteState(in fireState, 0.10);
            sync.StepRemoteInterpolation(0.20, 1f / 60f);

            Assert.That(vfxBridge.IsMuzzleFlashActive, Is.True);
            Assert.That(rig.AttachedWorldWeaponSockets, Is.Not.Null);

            root.SetActive(false);

            Assert.That(vfxBridge.IsMuzzleFlashActive, Is.False);
            Assert.That(rig.AttachedWorldWeaponSockets, Is.Null);
            Assert.That(sync.IsNetSubscribed, Is.False);
            Assert.That(sync.BufferedSampleCount, Is.EqualTo(0));
            Assert.That(rig.IkRig.weight, Is.EqualTo(0f).Within(0.001f));
#else
            yield return null;
#endif
        }

#if UNITY_EDITOR
        private (
            CoopPlayerAnimNetSync sync,
            CoopThirdPersonRigController rig,
            CoopThirdPersonVfxBridge vfxBridge,
            GameObject root) CreatePeer(string peerName, bool isRemote)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.ThirdPersonSurvivorPrefab, Is.Not.Null);

            var root = new GameObject(peerName);
            _spawned.Add(root);

            GameObject tpGo = UnityEngine.Object.Instantiate(catalog.ThirdPersonSurvivorPrefab, root.transform, false);
            var rig = tpGo.GetComponent<CoopThirdPersonRigController>();

            var vis = root.AddComponent<CoopCharacterVisibilityController>();
            vis.ConfigureReferences(null, null, null, null, tpGo.transform, null);
            vis.ConfigureForLocalOwner(!isRemote);

            var vfxBridge = root.AddComponent<CoopThirdPersonVfxBridge>();
            vfxBridge.Initialize(catalog, rig, vis, null);

            var sync = root.AddComponent<CoopPlayerAnimNetSync>();
            sync.ConfigureDependencies(rig, vfxBridge, vis);
            sync.SetSimulatedRemoteMode(isRemote);

            return (sync, rig, vfxBridge, root);
        }
#endif
    }
}
