using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Coordinates 2-phase weapon swapping (Sheathe -> Unsheathe with firing lock during swap)
    /// and Misc world interaction animations (Pickup R, Radio/Perk L, Heal/Revive Dual, Prone variants).
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopWeaponSwapAndMiscDriver : MonoBehaviour
    {
        public const float DefaultSheathePhaseSeconds = 0.14f;
        public const float DefaultUnsheathePhaseSeconds = 0.22f;

        private float _swapRemainingSeconds;
        private float _unsheatheDelayRemaining;
        private byte _pendingUnsheatheId;
        private bool _pendingProneUnsheathe;
        private SoldierWeaponType _lastWeaponType = SoldierWeaponType.Sidearm;

        private CoopThirdPersonBodyController _bodyController;
        private CoopPlayerAnimatorDriver _animatorDriver;

        public bool IsSwapping => _swapRemainingSeconds > 0f;
        public float SwapRemainingSeconds => _swapRemainingSeconds;

        public void Configure(
            CoopThirdPersonBodyController bodyController,
            CoopPlayerAnimatorDriver animatorDriver = null)
        {
            _bodyController = bodyController;
            _animatorDriver = animatorDriver;
        }

        private void OnDisable()
        {
            ResetState();
        }

        public void ResetState()
        {
            _swapRemainingSeconds = 0f;
            _unsheatheDelayRemaining = 0f;
            _pendingUnsheatheId = 0;
            _pendingProneUnsheathe = false;
        }

        public void TickSwap(float dt)
        {
            if (_swapRemainingSeconds <= 0f)
                return;

            float safeDt = Mathf.Max(0f, dt);
            _swapRemainingSeconds = Mathf.Max(0f, _swapRemainingSeconds - safeDt);

            if (_pendingUnsheatheId > 0)
            {
                _unsheatheDelayRemaining -= safeDt;
                if (_unsheatheDelayRemaining <= 0f)
                {
                    byte id = _pendingUnsheatheId;
                    bool prone = _pendingProneUnsheathe;
                    _pendingUnsheatheId = 0;
                    _pendingProneUnsheathe = false;

                    if (prone)
                        _bodyController?.TriggerMisc(id);
                    else
                        _bodyController?.TriggerEquip(id);
                }
            }
        }

        public void NotifyWeaponSwap(SoldierWeaponType nextWeaponType, bool isProne, float totalSwapDurationSeconds = 0.36f)
        {
            SoldierCombatVariantDomain.ResolveEquipActionIds(
                _lastWeaponType,
                nextWeaponType,
                out byte sheatheId,
                out byte unsheatheId);

            _lastWeaponType = nextWeaponType;
            float clampedTotal = Mathf.Max(0.20f, totalSwapDurationSeconds);
            _swapRemainingSeconds = clampedTotal;

            if (isProne)
            {
                _pendingUnsheatheId = 0;
                _bodyController?.TriggerMisc(4); // Prone01_UnsheatheGeneral01_R
                _animatorDriver?.TriggerWeaponSwap();
                return;
            }

            if (sheatheId > 0)
            {
                _bodyController?.TriggerEquip(sheatheId);
                _pendingUnsheatheId = unsheatheId;
                _pendingProneUnsheathe = false;
                _unsheatheDelayRemaining = Mathf.Min(DefaultSheathePhaseSeconds, clampedTotal * 0.4f);
            }
            else if (unsheatheId > 0)
            {
                _pendingUnsheatheId = 0;
                _bodyController?.TriggerEquip(unsheatheId);
            }

            _animatorDriver?.TriggerWeaponSwap();
        }

        public void TriggerPickupMisc(bool isProne = false)
        {
            // 1 = UnsheatheGeneral01_R, 4 = Prone01_UnsheatheGeneral01_R
            _bodyController?.TriggerMisc(isProne ? 4 : 1);
        }

        public void TriggerRadioOrPerkMisc(bool isProne = false)
        {
            // 2 = UnsheatheGeneral01_L, 5 = Prone01_UnsheatheGeneral01_L
            _bodyController?.TriggerMisc(isProne ? 5 : 2);
        }

        public void TriggerHealOrReviveMisc(bool isProne = false)
        {
            // 3 = UnsheatheGeneral01_Dual, 6 = Prone01_UnsheatheGeneral01_Dual
            _bodyController?.TriggerMisc(isProne ? 6 : 3);
        }
    }
}
