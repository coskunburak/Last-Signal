using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopNetworkEntityCategory : byte
    {
        Player = 0,
        Zombie = 1,
        Projectile = 2,
        PowerUp = 3
    }

    /// <summary>
    /// Metadata marker on NGO NetworkPrefabs resolving visual assets strictly through CoopPolygonThemeCatalog (D-001 / S019).
    /// </summary>
    public sealed class CoopNetworkEntityMarker : MonoBehaviour
    {
        [SerializeField] private CoopNetworkEntityCategory _category;
        [SerializeField] private string _entityKey = string.Empty;
        [SerializeField] private ZombieArchetype _archetype = ZombieArchetype.Shambler;
        [SerializeField] private PowerUpType _powerUp = PowerUpType.MaxAmmo;
        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;

        public CoopNetworkEntityCategory Category => _category;
        public string EntityKey => _entityKey;
        public ZombieArchetype Archetype => _archetype;
        public PowerUpType PowerUp => _powerUp;
        public CoopPolygonThemeCatalog ThemeCatalog => _themeCatalog;

        public void Configure(
            CoopNetworkEntityCategory category,
            string entityKey,
            CoopPolygonThemeCatalog themeCatalog,
            ZombieArchetype archetype = ZombieArchetype.Shambler,
            PowerUpType powerUp = PowerUpType.MaxAmmo)
        {
            _category = category;
            _entityKey = entityKey ?? string.Empty;
            _themeCatalog = themeCatalog;
            _archetype = archetype;
            _powerUp = powerUp;
        }

        public GameObject ResolveVisualPrefab()
        {
            if (_themeCatalog == null)
                return null;

            switch (_category)
            {
                case CoopNetworkEntityCategory.Player:
                    return _themeCatalog.NetworkPlayerPrefab;
                case CoopNetworkEntityCategory.Zombie:
                    return _themeCatalog.GetZombiePrefab(_archetype);
                case CoopNetworkEntityCategory.PowerUp:
                    return _themeCatalog.GetPowerUpPrefab(_powerUp);
                case CoopNetworkEntityCategory.Projectile:
                    if (string.Equals(_entityKey, "frag_grenade", System.StringComparison.OrdinalIgnoreCase))
                        return _themeCatalog.FragGrenadePrefab;
                    if (string.Equals(_entityKey, "molotov", System.StringComparison.OrdinalIgnoreCase))
                        return _themeCatalog.MolotovPrefab;
                    if (string.Equals(_entityKey, "noise_decoy", System.StringComparison.OrdinalIgnoreCase))
                        return _themeCatalog.NoiseDecoyPrefab;
                    if (string.Equals(_entityKey, "arc_bolt", System.StringComparison.OrdinalIgnoreCase))
                        return _themeCatalog.ArcBoltPrefab;
                    return null;
                default:
                    return null;
            }
        }
    }
}
