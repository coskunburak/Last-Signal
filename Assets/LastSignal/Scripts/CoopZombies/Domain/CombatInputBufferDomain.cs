namespace LastSignal.CoopZombies.Domain
{
    public enum BufferedCombatAction : byte
    {
        None = 0,
        Fire = 1,
        AimDownSights = 2,
        QuickMelee = 3,
        Reload = 4,
        WeaponSwap = 5
    }

    public enum WeaponCancelReason : byte
    {
        None = 0,
        QuickMeleeInterrupt = 1,
        WeaponSwapInterrupt = 2,
        SprintInterrupt = 3,
        FireWithChamberedRound = 4,
        AdsEmergencyCancel = 5
    }

    /// <summary>
    /// Fixed-size zero-allocation combat input buffer with priority preemption.
    /// Priority order: QuickMelee > WeaponSwap > Fire > AimDownSights > Reload.
    /// </summary>
    public sealed class CombatInputBufferDomain
    {
        private const int ActionSlotCount = 6;

        private readonly float[] _expiryTimes = new float[ActionSlotCount];
        private readonly int[] _payloads = new int[ActionSlotCount];

        private static readonly BufferedCombatAction[] PriorityOrder = new BufferedCombatAction[]
        {
            BufferedCombatAction.QuickMelee,
            BufferedCombatAction.WeaponSwap,
            BufferedCombatAction.Fire,
            BufferedCombatAction.AimDownSights,
            BufferedCombatAction.Reload
        };

        public CombatInputBufferDomain()
        {
            ClearAll();
        }

        public void PushAction(BufferedCombatAction action, float simTime, float windowSeconds, int payload = 0)
        {
            int idx = (int)action;
            if (action == BufferedCombatAction.None || idx <= 0 || idx >= _expiryTimes.Length)
                return;
            if (float.IsNaN(simTime) || float.IsNaN(windowSeconds) || windowSeconds < 0f)
                return;

            _expiryTimes[idx] = simTime + windowSeconds;
            _payloads[idx] = payload;
        }

        public bool TryConsume(BufferedCombatAction action, float simTime, out int payload)
        {
            int idx = (int)action;
            if (idx > 0 && idx < _expiryTimes.Length && !float.IsNaN(simTime) && _expiryTimes[idx] >= simTime)
            {
                _expiryTimes[idx] = float.NegativeInfinity;
                payload = _payloads[idx];
                _payloads[idx] = 0;
                return true;
            }

            payload = 0;
            return false;
        }

        public bool HasBuffered(BufferedCombatAction action, float simTime)
        {
            int idx = (int)action;
            return action != BufferedCombatAction.None
                && idx > 0
                && idx < _expiryTimes.Length
                && !float.IsNaN(simTime)
                && _expiryTimes[idx] >= simTime;
        }

        public BufferedCombatAction PeekHighestPriority(float simTime)
        {
            if (float.IsNaN(simTime))
                return BufferedCombatAction.None;

            for (int i = 0; i < PriorityOrder.Length; i++)
            {
                BufferedCombatAction candidate = PriorityOrder[i];
                if (_expiryTimes[(int)candidate] >= simTime)
                    return candidate;
            }

            return BufferedCombatAction.None;
        }

        public bool TryConsumeHighestPriority(float simTime, out BufferedCombatAction action, out int payload)
        {
            action = PeekHighestPriority(simTime);
            if (action == BufferedCombatAction.None)
            {
                payload = 0;
                return false;
            }

            return TryConsume(action, simTime, out payload);
        }

        public bool HasHigherPriorityBuffered(BufferedCombatAction action, float simTime)
        {
            if (float.IsNaN(simTime))
                return false;

            for (int i = 0; i < PriorityOrder.Length; i++)
            {
                BufferedCombatAction candidate = PriorityOrder[i];
                if (candidate == action)
                    return false;
                if (_expiryTimes[(int)candidate] >= simTime)
                    return true;
            }

            return false;
        }

        public void Clear(BufferedCombatAction action)
        {
            int idx = (int)action;
            if (idx > 0 && idx < _expiryTimes.Length)
            {
                _expiryTimes[idx] = float.NegativeInfinity;
                _payloads[idx] = 0;
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < _expiryTimes.Length; i++)
            {
                _expiryTimes[i] = float.NegativeInfinity;
                _payloads[i] = 0;
            }
        }

        public static (bool shouldCancel, bool commitReloadAmmo, WeaponCancelReason reason) EvaluateReloadCancel(
            bool isReloading,
            float reloadProgress01,
            int ammoInMag,
            bool isShellByShell,
            in WeaponResponsivenessSpec spec,
            bool quickMeleePressed,
            bool weaponSwapPressed,
            bool firePressed,
            bool adsPressed,
            bool sprintPressed)
        {
            if (!isReloading)
                return (false, false, WeaponCancelReason.None);

            bool commitMag = !isShellByShell && reloadProgress01 >= spec.ReloadCancelThreshold01;

            if (quickMeleePressed)
                return (true, commitMag, WeaponCancelReason.QuickMeleeInterrupt);

            if (weaponSwapPressed)
                return (true, commitMag, WeaponCancelReason.WeaponSwapInterrupt);

            if (firePressed && ammoInMag > 0)
                return (true, commitMag, WeaponCancelReason.FireWithChamberedRound);

            if (adsPressed && (ammoInMag > 0 || commitMag))
                return (true, commitMag, WeaponCancelReason.AdsEmergencyCancel);

            if (sprintPressed)
                return (true, commitMag, WeaponCancelReason.SprintInterrupt);

            return (false, false, WeaponCancelReason.None);
        }
    }
}
