using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopSupplyBox : CoopInteractable
    {
        private static readonly string SupplyBoxPrompt = $"[F] Mystery Supply Box  ({BalanceCatalog.SupplyBoxCostSp} SP)";

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            return SupplyBoxPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.TryRollSupplyBox(player);
        }
    }
}
