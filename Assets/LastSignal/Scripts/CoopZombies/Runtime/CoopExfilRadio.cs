using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopExfilRadio : CoopInteractable
    {
        private static readonly string LockedPrompt = $"Exfil Radio (Unlocks at Wave {WaveDirectorDomain.ExfilUnlockWave})";
        private const string ReadyPrompt = "[E] Call Emergency Exfil Chopper (60s Siege)";

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.Phase != MatchPhase.ExfilSiege && match.CurrentWave >= WaveDirectorDomain.ExfilUnlockWave;
        }

        private int _cachedExfilSeconds = int.MinValue;
        private string _cachedSiegePrompt = string.Empty;

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return string.Empty;
            if (match.Phase == MatchPhase.ExfilSiege)
            {
                int roundedSec = Mathf.Max(0, Mathf.RoundToInt(match.ExfilRemainingSeconds));
                if (_cachedExfilSeconds != roundedSec)
                {
                    _cachedExfilSeconds = roundedSec;
                    _cachedSiegePrompt = $"EXFIL INBOUND — Hold Courtyard ({roundedSec}s)";
                }
                return _cachedSiegePrompt;
            }
            if (match.CurrentWave < WaveDirectorDomain.ExfilUnlockWave)
                return LockedPrompt;
            return ReadyPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.TryStartExfil();
        }
    }
}
