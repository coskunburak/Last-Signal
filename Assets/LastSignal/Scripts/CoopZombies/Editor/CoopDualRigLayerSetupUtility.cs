using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Idempotent Editor provisioning and Scene View inspection utilities for S-CHAR-06.1 Dual-Rig isolation.
    /// </summary>
    public static class CoopDualRigLayerSetupUtility
    {
        private const string MenuVerify = "Last Signal/Dual-Rig/Verify Layers & Camera Stack";
        private const string MenuSceneHideFp = "Last Signal/Dual-Rig/Scene View: Hide FP_ViewModel Layer";
        private const int PreferredFpLayerIndex = 30;
        private const int PreferredTpLayerIndex = 31;

        [MenuItem(MenuVerify)]
        public static void VerifyAndProvisionLayersAndCameraStack()
        {
            int fpLayer = ProvisionLayerIfMissing(CoopDualRigLayers.FpViewModelLayerName, PreferredFpLayerIndex);
            int tpLayer = ProvisionLayerIfMissing(CoopDualRigLayers.TpLocalBodyLayerName, PreferredTpLayerIndex);
            CoopDualRigLayers.RefreshCache();

            CoopCameraStackConfigurator[] configurators = Object.FindObjectsByType<CoopCameraStackConfigurator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int reconfigured = 0;
            for (int i = 0; i < configurators.Length; i++)
            {
                CoopCameraStackConfigurator cfg = configurators[i];
                if (cfg != null && cfg.BaseCamera != null)
                {
                    cfg.Configure(cfg.BaseCamera, cfg.ViewModelCamera, null, cfg.BaseFovDegrees, isLocalOwner: true);
                    EditorUtility.SetDirty(cfg);
                    reconfigured++;
                }
            }

            CoopDualRigVisibilityController[] visControllers = Object.FindObjectsByType<CoopDualRigVisibilityController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < visControllers.Length; i++)
            {
                if (visControllers[i] != null)
                    visControllers[i].NotifyHierarchyChanged();
            }

            Debug.Log(
                $"[S-CHAR-06.1] Dual-Rig Layers verified: {CoopDualRigLayers.FpViewModelLayerName}={fpLayer}, " +
                $"{CoopDualRigLayers.TpLocalBodyLayerName}={tpLayer}, {CoopDualRigLayers.LegacyViewModelLayerName}={CoopDualRigLayers.LegacyViewModelLayer}. " +
                $"Scene camera stacks audited: {reconfigured}, visibility controllers refreshed: {visControllers.Length}.");
        }

        [MenuItem(MenuSceneHideFp)]
        public static void ToggleSceneViewHideFpViewModelLayer()
        {
            CoopDualRigLayers.RefreshCache();
            int mask = CoopDualRigLayers.FpViewModelMask | CoopDualRigLayers.LegacyViewModelMask;
            if (mask == 0)
            {
                Debug.LogWarning("[S-CHAR-06.1] FP_ViewModel layer is not provisioned yet. Run 'Last Signal/Dual-Rig/Verify Layers & Camera Stack' first.");
                return;
            }

            bool currentlyHidden = (Tools.visibleLayers & CoopDualRigLayers.FpViewModelMask) == 0;
            if (currentlyHidden)
                Tools.visibleLayers |= mask;
            else
                Tools.visibleLayers &= ~mask;

            Menu.SetChecked(MenuSceneHideFp, !currentlyHidden);
            SceneView.RepaintAll();
            Debug.Log($"[S-CHAR-06.1] Scene View FP_ViewModel visibility: {(!currentlyHidden ? "HIDDEN (3P Inspection Clean)" : "VISIBLE")}.");
        }

        [MenuItem(MenuSceneHideFp, true)]
        public static bool ValidateToggleSceneViewHideFpViewModelLayer()
        {
            CoopDualRigLayers.EnsureInitialized();
            bool isHidden = CoopDualRigLayers.FpViewModelMask != 0
                && (Tools.visibleLayers & CoopDualRigLayers.FpViewModelMask) == 0;
            Menu.SetChecked(MenuSceneHideFp, isHidden);
            return true;
        }

        private static int ProvisionLayerIfMissing(string layerName, int preferredIndex)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 8)
                return existing;

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
                return -1;

            var tagManager = new SerializedObject(assets[0]);
            SerializedProperty layersProp = tagManager.FindProperty("layers");
            if (layersProp == null || !layersProp.isArray)
                return -1;

            // 1. Check if preferred slot is empty
            if (preferredIndex >= 8 && preferredIndex < layersProp.arraySize)
            {
                SerializedProperty prefProp = layersProp.GetArrayElementAtIndex(preferredIndex);
                if (string.IsNullOrEmpty(prefProp.stringValue))
                {
                    prefProp.stringValue = layerName;
                    tagManager.ApplyModifiedProperties();
                    AssetDatabase.SaveAssets();
                    return preferredIndex;
                }
            }

            // 2. Otherwise take the first free User Layer slot in 8..31
            for (int i = 8; i < layersProp.arraySize; i++)
            {
                SerializedProperty slot = layersProp.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(slot.stringValue))
                {
                    slot.stringValue = layerName;
                    tagManager.ApplyModifiedProperties();
                    AssetDatabase.SaveAssets();
                    return i;
                }
            }

            Debug.LogError($"[S-CHAR-06.1] No free User Layer slots (8..31) remain in ProjectSettings/TagManager.asset for '{layerName}'.");
            return -1;
        }
    }
}
