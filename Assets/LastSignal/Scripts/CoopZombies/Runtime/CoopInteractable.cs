using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public abstract class CoopInteractable : MonoBehaviour
    {
        public abstract string GetPrompt(CoopZombieMatchController match, CoopPlayerController player);
        public abstract bool TryInteract(CoopZombieMatchController match, CoopPlayerController player);

        public virtual string GetSecondaryPrompt(CoopZombieMatchController match, CoopPlayerController player) => string.Empty;
        public virtual bool TrySecondaryInteract(CoopZombieMatchController match, CoopPlayerController player) => false;

        public virtual string GetTertiaryPrompt(CoopZombieMatchController match, CoopPlayerController player) => string.Empty;
        public virtual bool TryTertiaryInteract(CoopZombieMatchController match, CoopPlayerController player) => false;
    }
}
