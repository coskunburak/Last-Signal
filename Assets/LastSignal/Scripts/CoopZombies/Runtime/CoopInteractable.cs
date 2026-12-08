using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public abstract class CoopInteractable : MonoBehaviour, ICoopInteractable
    {
        public virtual int StationId => RuntimeHelpers.GetHashCode(this);
        public virtual InteractPriority Priority => InteractPriority.ArenaStation;
        public virtual float MaxRangeMeters => BalanceCatalog.StationInteractRangeMeters;
        public virtual Transform InteractionAnchor => transform;

        public virtual bool CanExecute(CoopZombieMatchController match, CoopPlayerController player) => true;

        public virtual InteractPromptState EvaluateForPlayer(CoopZombieMatchController match, CoopPlayerController player)
        {
            string prompt = GetPrompt(match, player);
            bool visible = !string.IsNullOrEmpty(prompt);
            return new InteractPromptState(
                visible,
                visible && CanExecute(match, player),
                Priority,
                StationId,
                0,
                0,
                InteractDeniedReason.None,
                prompt);
        }

        public abstract string GetPrompt(CoopZombieMatchController match, CoopPlayerController player);
        public abstract bool TryInteract(CoopZombieMatchController match, CoopPlayerController player);

        public virtual string GetSecondaryPrompt(CoopZombieMatchController match, CoopPlayerController player) => string.Empty;
        public virtual bool TrySecondaryInteract(CoopZombieMatchController match, CoopPlayerController player) => false;

        public virtual string GetTertiaryPrompt(CoopZombieMatchController match, CoopPlayerController player) => string.Empty;
        public virtual bool TryTertiaryInteract(CoopZombieMatchController match, CoopPlayerController player) => false;
    }
}
