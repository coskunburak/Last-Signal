using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopPowerGenerator : CoopInteractable
    {
        private static readonly string OnlinePrompt = "Power Grid: ONLINE";
        private static readonly string ActivatePrompt = $"[F] Activate Facility Power Grid  ({BalanceCatalog.GeneratorActivationCostSp} SP)";

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return string.Empty;
            return match.PowerGridOnline ? OnlinePrompt : ActivatePrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.TryActivatePower();
        }
    }
}
