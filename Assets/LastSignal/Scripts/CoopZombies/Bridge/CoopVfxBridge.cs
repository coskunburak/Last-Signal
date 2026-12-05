using LastSignal.CoopZombies.Runtime;
using UnityEngine;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// S012 Bridge between Coop Zombies presentation pools/gore settings and LastSignal.Runtime VFX systems.
    /// Keeps CoopGoreSettings.ReducedGoreEnabled and ZombieGorePreference.GraphicGoreEnabled synchronized
    /// and resets both VFX sessions cleanly on match transitions.
    /// </summary>
    public sealed class CoopVfxBridge : MonoBehaviour, ICoopVfxSessionResettable
    {
        [SerializeField] private CoopVfxPoolManager _vfxPoolManager;

        private bool _isSyncing;
        private bool _isSubscribed;

        public void Configure(CoopVfxPoolManager vfxPoolManager)
        {
            _vfxPoolManager = vfxPoolManager;
        }

        private void Awake()
        {
            if (_vfxPoolManager == null)
                _vfxPoolManager = GetComponent<CoopVfxPoolManager>();

            SyncCoopToLegacy();
        }

        private void OnEnable()
        {
            if (_vfxPoolManager == null)
                _vfxPoolManager = GetComponent<CoopVfxPoolManager>();

            Subscribe();
            SyncCoopToLegacy();
        }

        private void OnDisable()
        {
            SyncCoopToLegacy();
            Unsubscribe();
        }

        public void ResetAllVfxSessions()
        {
            CoopVfxPoolManager pool = _vfxPoolManager != null
                ? _vfxPoolManager
                : FindAnyObjectByType<CoopVfxPoolManager>();

            if (pool != null)
                pool.ResetAllPools();

            ZombieBloodVfxPool.ResetSession();
            ZombieLocalizedWounds.ClearSession();
            CoopSeveredLimbPool.Instance?.ClearAllLimbs();
            ZombieDetachedPartPool.HideAll();
        }

        private void Subscribe()
        {
            if (_isSubscribed)
                return;

            CoopGoreSettings.ReducedGoreChanged += OnCoopReducedGoreChanged;
            ZombieGorePreference.Changed += OnLegacyGraphicGoreChanged;
            _isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed)
                return;

            CoopGoreSettings.ReducedGoreChanged -= OnCoopReducedGoreChanged;
            ZombieGorePreference.Changed -= OnLegacyGraphicGoreChanged;
            _isSubscribed = false;
        }

        private void SyncCoopToLegacy()
        {
            if (_isSyncing)
                return;

            _isSyncing = true;
            try
            {
                bool expectedGraphicGore = !CoopGoreSettings.ReducedGoreEnabled;
                if (ZombieGorePreference.GraphicGoreEnabled != expectedGraphicGore)
                    ZombieGorePreference.SetGraphicGoreEnabled(expectedGraphicGore);
            }
            finally
            {
                _isSyncing = false;
            }
        }

        private void OnCoopReducedGoreChanged(bool reducedGoreEnabled)
        {
            if (_isSyncing)
                return;

            _isSyncing = true;
            try
            {
                if (reducedGoreEnabled)
                    CoopSeveredLimbPool.Instance?.ClearAllLimbs();

                bool expectedGraphicGore = !reducedGoreEnabled;
                if (ZombieGorePreference.GraphicGoreEnabled != expectedGraphicGore)
                    ZombieGorePreference.SetGraphicGoreEnabled(expectedGraphicGore);
            }
            finally
            {
                _isSyncing = false;
            }
        }

        private void OnLegacyGraphicGoreChanged(bool graphicGoreEnabled)
        {
            if (_isSyncing)
                return;

            _isSyncing = true;
            try
            {
                if (!graphicGoreEnabled)
                    CoopSeveredLimbPool.Instance?.ClearAllLimbs();

                bool expectedReducedGore = !graphicGoreEnabled;
                if (CoopGoreSettings.ReducedGoreEnabled != expectedReducedGore)
                    CoopGoreSettings.SetReducedGore(expectedReducedGore, persist: false);
            }
            finally
            {
                _isSyncing = false;
            }
        }
    }
}
