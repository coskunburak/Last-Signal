using System;
using System.Collections;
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
    [TestFixture]
    public sealed class P2_S03_VolumetricBeamShader_PlayModeTests
    {
        private GameObject _rigGo;
        private GameObject _cameraGo;
        private Camera _camera;
        private GameObject _fpSocket;
        private GameObject _tpSocket;
        private CoopTacticalFlashlightController _controller;
        private CoopDualRigFlashlightRouter _router;

        [SetUp]
        public void SetUp()
        {
            _rigGo = new GameObject("P2_S03_PlayerRig");
            _cameraGo = new GameObject("P2_S03_PlayerCamera");
            _cameraGo.transform.SetParent(_rigGo.transform, false);
            _camera = _cameraGo.AddComponent<Camera>();

            _fpSocket = new GameObject("FP_FlashlightSocket");
            _fpSocket.transform.SetParent(_cameraGo.transform, false);

            _tpSocket = new GameObject("TP_FlashlightSocket");
            _tpSocket.transform.SetParent(_rigGo.transform, false);

            _controller = _rigGo.AddComponent<CoopTacticalFlashlightController>();
            _controller.Configure(_camera);

            _router = _rigGo.AddComponent<CoopDualRigFlashlightRouter>();
            _router.Configure(_controller, _controller.SpotLight, _fpSocket.transform, _tpSocket.transform);
        }

        [TearDown]
        public void TearDown()
        {
            if (_rigGo != null)
                UnityEngine.Object.DestroyImmediate(_rigGo);
        }

        [UnityTest]
        public IEnumerator FlashlightConeShader_CompilesAndSupportsSRPBatcherProperties()
        {
            yield return null;

            Shader shader = Shader.Find("LastSignal/FlashlightCone");
            Assert.IsNotNull(shader, "Shader 'LastSignal/FlashlightCone' must exist.");
            Assert.IsTrue(shader.isSupported, "Shader 'LastSignal/FlashlightCone' must compile cleanly and be supported on current GPU.");

#if UNITY_EDITOR
            string[] matPaths =
            {
                "Assets/LastSignal/Materials/M_FlashlightVolumetricBeam.mat",
                "Assets/LastSignal/Materials/M_FlashlightVolumetricCone.mat"
            };

            string[] requiredFloatProps =
            {
                "_Intensity",
                "_FirstPersonIntensityScale",
                "_FresnelPower",
                "_LengthFadePower",
                "_OriginStartUv",
                "_OriginFadeEndUv",
                "_NearFadeDistance",
                "_SoftDepthRange",
                "_AxialFadeStrength",
                "_NoiseScale",
                "_NoiseStrength",
                "_NoiseScrollSpeed",
                "_IsFirstPerson",
                "_BeamClampUvMax"
            };

            for (int m = 0; m < matPaths.Length; m++)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPaths[m]);
                Assert.IsNotNull(mat, $"Missing material at {matPaths[m]}.");
                Assert.AreEqual(shader, mat.shader, $"{matPaths[m]} must use LastSignal/FlashlightCone.");

                for (int p = 0; p < requiredFloatProps.Length; p++)
                    Assert.IsTrue(mat.HasFloat(requiredFloatProps[p]), $"{matPaths[m]} missing property {requiredFloatProps[p]}.");

                Assert.LessOrEqual(mat.GetFloat("_Intensity"), 0.35f);
                Assert.GreaterOrEqual(mat.GetFloat("_FresnelPower"), 2.2f);
            }
#endif
        }

        [UnityTest]
        public IEnumerator DualRigRouter_SetsIsFirstPersonPropertyBlock_WithoutCloningSharedMaterial()
        {
            MeshRenderer fpCone = _router.FpVolumetricCone;
            MeshRenderer tpCone = _router.TpVolumetricCone;
            Assert.IsNotNull(fpCone);
            Assert.IsNotNull(tpCone);

            Material originalFpMat = fpCone.sharedMaterial;
            Material originalTpMat = tpCone.sharedMaterial;
            var mpb = new MaterialPropertyBlock();

            var fpPlan = new DualRigVisibilityPlan(
                fpRigActive: true,
                fpShadowPolicy: RigShadowPolicy.Off,
                tpRigActive: true,
                tpUseLocalHiddenLayer: true,
                tpShadowPolicy: RigShadowPolicy.ShadowsOnly,
                activeFlashlightSource: FlashlightSocketSource.FirstPersonMuzzle,
                fpConeMeshActive: true,
                tpConeMeshActive: false);

            _router.ApplyVisibilityPlan(in fpPlan, isFlashlightEnabled: true);
            yield return null;
            _router.TickRouterImmediate();

            fpCone.GetPropertyBlock(mpb);
            Assert.AreEqual(1.0f, mpb.GetFloat("_IsFirstPerson"), 0.0001f);
            Assert.IsTrue(ReferenceEquals(fpCone.sharedMaterial, originalFpMat));

            var tpPlan = new DualRigVisibilityPlan(
                fpRigActive: false,
                fpShadowPolicy: RigShadowPolicy.Off,
                tpRigActive: true,
                tpUseLocalHiddenLayer: false,
                tpShadowPolicy: RigShadowPolicy.On,
                activeFlashlightSource: FlashlightSocketSource.ThirdPersonWeaponMuzzle,
                fpConeMeshActive: false,
                tpConeMeshActive: true);

            _router.ApplyVisibilityPlan(in tpPlan, isFlashlightEnabled: true);
            yield return null;
            _router.TickRouterImmediate();

            tpCone.GetPropertyBlock(mpb);
            Assert.AreEqual(0.0f, mpb.GetFloat("_IsFirstPerson"), 0.0001f);
            Assert.IsTrue(ReferenceEquals(tpCone.sharedMaterial, originalTpMat));
        }

        [UnityTest]
        public IEnumerator UnifiedConeMesh_HasSmoothUnitAnalyticNormals_AndValidLength()
        {
            yield return null;

            Mesh mesh = CoopTacticalFlashlightController.BuildVolumetricConeMesh();
            try
            {
                Assert.IsNotNull(mesh);
                Assert.AreEqual(231, mesh.vertexCount);

                Vector3[] normals = mesh.normals;
                Vector2[] uvs = mesh.uv;
                Assert.AreEqual(231, normals.Length);
                Assert.AreEqual(231, uvs.Length);

                float minV = float.MaxValue;
                float maxV = float.MinValue;
                for (int i = 0; i < normals.Length; i++)
                {
                    Assert.AreEqual(1.0f, normals[i].magnitude, 0.001f);
                    if (uvs[i].y < minV) minV = uvs[i].y;
                    if (uvs[i].y > maxV) maxV = uvs[i].y;
                }

                Assert.AreEqual(0.0f, minV, 0.0001f);
                Assert.AreEqual(1.0f, maxV, 0.0001f);
                Assert.That(mesh.bounds.size.z, Is.InRange(7.9f, 8.1f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [UnityTest]
        public IEnumerator VolumetricConeMPBUpdates_AllocateZeroBytesPerFrame()
        {
            var fpPlan = new DualRigVisibilityPlan(
                fpRigActive: true,
                fpShadowPolicy: RigShadowPolicy.Off,
                tpRigActive: true,
                tpUseLocalHiddenLayer: true,
                tpShadowPolicy: RigShadowPolicy.ShadowsOnly,
                activeFlashlightSource: FlashlightSocketSource.FirstPersonMuzzle,
                fpConeMeshActive: true,
                tpConeMeshActive: false);

            _router.ApplyVisibilityPlan(in fpPlan, isFlashlightEnabled: true);
            yield return null;

            for (int i = 0; i < 10; i++)
            {
                _controller.TickFlashlight(0.016f);
                _router.TickRouterImmediate();
            }

            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                _controller.TickFlashlight(0.016f);
                _router.TickRouterImmediate();
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before,
                "Volumetric cone MaterialPropertyBlock updates must allocate 0 B/frame.");
        }
    }
}
