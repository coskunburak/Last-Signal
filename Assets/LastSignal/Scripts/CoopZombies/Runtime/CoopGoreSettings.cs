using System;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Presentation-only gore preference for Co-op Zombies (S012).
    /// Shares the device PlayerPrefs key with legacy ZombieGorePreference via CoopVfxBridge.
    /// </summary>
    public static class CoopGoreSettings
    {
        public const string PrefKey = "LastSignal.ReducedZombieGore";

        private static bool _reducedGoreEnabled;
        private static bool _loadedFromPrefs;

        public static bool ReducedGoreEnabled
        {
            get
            {
                if (!_loadedFromPrefs)
                    LoadFromPrefs();
                return _reducedGoreEnabled;
            }
        }

        public static event Action<bool> ReducedGoreChanged;

        public static void SetReducedGore(bool enabled, bool persist = false)
        {
            _loadedFromPrefs = true;
            bool changed = _reducedGoreEnabled != enabled;
            _reducedGoreEnabled = enabled;

            if (persist)
            {
                PlayerPrefs.SetInt(PrefKey, enabled ? 1 : 0);
                PlayerPrefs.Save();
            }

            if (changed)
                ReducedGoreChanged?.Invoke(enabled);
        }

        public static void LoadFromPrefs()
        {
            _loadedFromPrefs = true;
            bool prefEnabled = PlayerPrefs.GetInt(PrefKey, 0) != 0;
            bool changed = _reducedGoreEnabled != prefEnabled;
            _reducedGoreEnabled = prefEnabled;

            if (changed)
                ReducedGoreChanged?.Invoke(_reducedGoreEnabled);
        }

        /// <summary>
        /// Re-reads PlayerPrefs so cached ReducedGoreEnabled stays synchronized
        /// if ZombieGorePreference updated PlayerPrefs while no CoopVfxBridge was active.
        /// </summary>
        public static void RefreshFromPlayerPrefs()
        {
            LoadFromPrefs();
        }

        public static void ResetForTests()
        {
            _reducedGoreEnabled = false;
            _loadedFromPrefs = true;
            ReducedGoreChanged = null;
        }
    }
}
