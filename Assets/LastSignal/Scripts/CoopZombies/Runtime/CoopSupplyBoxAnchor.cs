using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Relocatable Mystery Supply Box anchor pad linked to an arena ZoneId.
    /// </summary>
    public sealed class CoopSupplyBoxAnchor : MonoBehaviour
    {
        [SerializeField] private string _zoneId = "courtyard";
        [SerializeField] private GameObject _activeBeaconVisual;
        [SerializeField] private GameObject _inactivePadVisual;

        public string ZoneIdString => _zoneId;
        public ZoneId ZoneId => new ZoneId(string.IsNullOrEmpty(_zoneId) ? "courtyard" : _zoneId);

        public void Configure(string zoneId, GameObject activeBeaconVisual = null, GameObject inactivePadVisual = null)
        {
            _zoneId = string.IsNullOrEmpty(zoneId) ? "courtyard" : zoneId;
            _activeBeaconVisual = activeBeaconVisual;
            _inactivePadVisual = inactivePadVisual;
        }

        public void SetAnchorActive(bool active)
        {
            if (_activeBeaconVisual != null)
                _activeBeaconVisual.SetActive(active);
            if (_inactivePadVisual != null)
                _inactivePadVisual.SetActive(!active);
        }
    }
}
