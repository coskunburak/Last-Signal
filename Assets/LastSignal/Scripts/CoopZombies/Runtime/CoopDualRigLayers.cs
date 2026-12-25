using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Cached Dual-Rig User Layer indices and bitmasks for zero-allocation runtime assignment.
    /// Populated once on subsystem/scene load and never calls LayerMask.NameToLayer inside tick loops.
    /// </summary>
    public static class CoopDualRigLayers
    {
        public const string FpViewModelLayerName = "FP_ViewModel";
        public const string TpLocalBodyLayerName = "TP_LocalBody";
        public const string LegacyViewModelLayerName = "ViewModel";
        public const int DefaultWorldLayer = 0;

        private static bool _initialized;
        private static int _fpViewModelLayer = -1;
        private static int _tpLocalBodyLayer = -1;
        private static int _legacyViewModelLayer = -1;
        private static int _fpViewModelMask;
        private static int _tpLocalBodyMask;
        private static int _legacyViewModelMask;
        private static bool _missingLayerLogged;

        public static int FpViewModelLayer
        {
            get
            {
                EnsureInitialized();
                return _fpViewModelLayer;
            }
        }

        public static int TpLocalBodyLayer
        {
            get
            {
                EnsureInitialized();
                return _tpLocalBodyLayer;
            }
        }

        public static int LegacyViewModelLayer
        {
            get
            {
                EnsureInitialized();
                return _legacyViewModelLayer;
            }
        }

        public static int FpViewModelMask
        {
            get
            {
                EnsureInitialized();
                return _fpViewModelMask;
            }
        }

        public static int TpLocalBodyMask
        {
            get
            {
                EnsureInitialized();
                return _tpLocalBodyMask;
            }
        }

        public static int LegacyViewModelMask
        {
            get
            {
                EnsureInitialized();
                return _legacyViewModelMask;
            }
        }

        public static bool IsValid
        {
            get
            {
                EnsureInitialized();
                return _fpViewModelLayer >= 8
                    && _tpLocalBodyLayer >= 8
                    && _fpViewModelLayer != _tpLocalBodyLayer;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeOnLoad()
        {
            RefreshCache();
        }

        public static void EnsureInitialized()
        {
            if (!_initialized)
                RefreshCache();
        }

        /// <summary>
        /// Re-queries TagManager layers once (startup, editor utility, or tests) and logs explicitly if missing.
        /// </summary>
        public static void RefreshCache()
        {
            _initialized = true;
            _fpViewModelLayer = LayerMask.NameToLayer(FpViewModelLayerName);
            _tpLocalBodyLayer = LayerMask.NameToLayer(TpLocalBodyLayerName);
            _legacyViewModelLayer = LayerMask.NameToLayer(LegacyViewModelLayerName);

            _fpViewModelMask = _fpViewModelLayer >= 0 ? (1 << _fpViewModelLayer) : 0;
            _tpLocalBodyMask = _tpLocalBodyLayer >= 0 ? (1 << _tpLocalBodyLayer) : 0;
            _legacyViewModelMask = _legacyViewModelLayer >= 0 ? (1 << _legacyViewModelLayer) : 0;

            if ((_fpViewModelLayer < 8 || _tpLocalBodyLayer < 8 || _fpViewModelLayer == _tpLocalBodyLayer) && !_missingLayerLogged)
            {
                _missingLayerLogged = true;
                Debug.LogError(
                    $"[S-CHAR-06.1] Missing or invalid Dual-Rig User Layers in ProjectSettings/TagManager.asset " +
                    $"('{FpViewModelLayerName}'={_fpViewModelLayer}, '{TpLocalBodyLayerName}'={_tpLocalBodyLayer}). " +
                    "Run 'Last Signal/Dual-Rig/Verify Layers & Camera Stack' to provision dedicated User Layers 30 and 31.");
            }
            else if (_fpViewModelLayer >= 8 && _tpLocalBodyLayer >= 8 && _fpViewModelLayer != _tpLocalBodyLayer)
            {
                _missingLayerLogged = false;
            }
        }

        /// <summary>
        /// Assigns a validated layer recursively across active and inactive children with 0 B heap allocation.
        /// </summary>
        public static void ApplyLayerRecursive(Transform root, int layer)
        {
            if (root == null)
                return;

            if (layer < 0 || layer > 31)
            {
                Debug.LogError($"[S-CHAR-06.1] Refusing to apply invalid layer index {layer} to '{root.name}'.");
                return;
            }

            if (root.gameObject.layer != layer)
                root.gameObject.layer = layer;

            int count = root.childCount;
            for (int i = 0; i < count; i++)
                ApplyLayerRecursive(root.GetChild(i), layer);
        }
    }
}
