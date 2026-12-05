using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Host-authoritative runtime wrapper around <see cref="ZombieAttackTokenState"/> (S016).
    /// Gates simultaneous multi-zombie melee hits per player slot to prevent single-frame burst one-shots.
    /// </summary>
    public sealed class ZombieAttackTokenArbitrator
    {
        public const float PerPlayerHitCooldownSeconds = BalanceCatalog.AttackTokenCooldownSeconds;

        private readonly ZombieAttackTokenState _state;

        public int GrantedCount => _state.GrantedCount;
        public int DeniedCount => _state.DeniedCount;

        public ZombieAttackTokenArbitrator(float cooldownSeconds = PerPlayerHitCooldownSeconds)
        {
            _state = new ZombieAttackTokenState(cooldownSeconds);
        }

        public bool TryAcquireAttackToken(int playerSlot, float currentTime) =>
            _state.TryAcquireAttackToken(playerSlot, currentTime);

        public bool TryAcquireAttackToken(MatchPlayerId playerId, float currentTime) =>
            _state.TryAcquireAttackToken(playerId, currentTime);

        public float GetCooldownRemaining(int playerSlot, float currentTime) =>
            _state.GetCooldownRemaining(playerSlot, currentTime);

        public float GetCooldownRemaining(MatchPlayerId playerId, float currentTime) =>
            _state.GetCooldownRemaining(playerId, currentTime);

        public void Reset() => _state.Reset();

        public void ResetPlayer(int playerSlot) => _state.ResetPlayer(playerSlot);

        public void ResetPlayer(MatchPlayerId playerId) => _state.ResetPlayer(playerId);
    }
}
