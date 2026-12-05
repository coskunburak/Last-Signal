using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopZombieSpawnPoint : MonoBehaviour
    {
        [SerializeField] private string _zoneId = "courtyard";
        [SerializeField] private CoopBarricadeWindow _barricade;

        public ZoneId ZoneId => new ZoneId(_zoneId);
        public CoopBarricadeWindow Barricade => _barricade;

        public void Configure(string zoneId, CoopBarricadeWindow barricade)
        {
            _zoneId = zoneId;
            _barricade = barricade;
        }
    }
}
