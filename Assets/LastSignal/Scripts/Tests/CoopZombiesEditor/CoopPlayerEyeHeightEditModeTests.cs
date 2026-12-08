using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopPlayerEyeHeightEditModeTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private (CoopPlayerController player, CharacterController cc, Camera cam) CreatePlayerRig(
            float startY,
            float startCenterY,
            float startCamLocalY)
        {
            var matchGo = new GameObject("EyeHeightTestMatch");
            _created.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("EyeHeightTestPlayer");
            _created.Add(playerGo);
            playerGo.transform.position = new Vector3(0f, startY, -4f);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, startCenterY, 0f);

            var visualCamRoot = new GameObject("VisualCameraRoot");
            visualCamRoot.transform.SetParent(playerGo.transform, false);

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(visualCamRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, startCamLocalY, 0f);
            var cam = camGo.AddComponent<Camera>();

            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, null);
            player.ConfigureVisualCameraRoot(visualCamRoot.transform);
            player.Initialize(match, BalanceCatalog.CreateDefaultV2());

            return (player, cc, cam);
        }

        [Test]
        public void LegacyZeroCenterAnd065Camera_SelfHealsToStandingEyeHeightOnInitialize()
        {
            var (player, cc, cam) = CreatePlayerRig(startY: 1.05f, startCenterY: 0f, startCamLocalY: 0.65f);

            Assert.AreEqual(CoopPlayerController.StandingColliderHeight, cc.height, 0.001f);
            Assert.AreEqual(CoopPlayerController.StandingColliderHeight * 0.5f, cc.center.y, 0.001f);
            Assert.AreEqual(CoopPlayerController.StandingEyeHeightMeters, cam.transform.localPosition.y, 0.001f);
            Assert.AreEqual(CoopPlayerController.StandingEyeHeightMeters, player.CurrentEyeHeightLocalY, 0.001f);
            Assert.AreEqual(0.15f, player.transform.position.y, 0.001f);
        }

        [Test]
        public void PostureTransitions_SyncCapsuleAndCameraBetweenStandingCrouchDownedAndRevive()
        {
            var (player, cc, cam) = CreatePlayerRig(
                startY: 0.05f,
                startCenterY: CoopPlayerController.StandingColliderHeight * 0.5f,
                startCamLocalY: CoopPlayerController.StandingEyeHeightMeters);

            // Crouch
            for (int i = 0; i < 60; i++)
                player.ApplyPostureCapsuleAndEyeHeight(downed: false, crouching: true, dt: 0.02f, instant: false);
            Assert.AreEqual(CoopPlayerController.CrouchingColliderHeight, cc.height, 0.01f);
            Assert.AreEqual(CoopPlayerController.CrouchingEyeHeightMeters, cam.transform.localPosition.y, 0.01f);

            // Downed
            for (int i = 0; i < 60; i++)
                player.ApplyPostureCapsuleAndEyeHeight(downed: true, crouching: false, dt: 0.02f, instant: false);
            Assert.AreEqual(CoopPlayerController.DownedColliderHeight, cc.height, 0.01f);
            Assert.AreEqual(CoopPlayerController.DownedEyeHeightMeters, cam.transform.localPosition.y, 0.01f);

            // Revived back to Standing
            for (int i = 0; i < 60; i++)
                player.ApplyPostureCapsuleAndEyeHeight(downed: false, crouching: false, dt: 0.02f, instant: false);
            Assert.AreEqual(CoopPlayerController.StandingColliderHeight, cc.height, 0.01f);
            Assert.AreEqual(CoopPlayerController.StandingEyeHeightMeters, cam.transform.localPosition.y, 0.01f);
        }
    }
}
