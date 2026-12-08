using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Runtime bridge for the three-layer combat survivability stack (S017 WP-06, LS-DOC-09):
    /// 100/175 HP + 50% melee-mitigating Armor Plates + -2 HP/s Tactical Bleeding cured by [H] 1.5s Bandage.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopPlayerHealthController : MonoBehaviour
    {
        private readonly PlayerVitalsState _state = new PlayerVitalsState();

        private CoopZombieMatchController _match;
        private CoopPriorityAudioDirector _audioDirector;
        private uint _bleedRollSeed = 101u;
        private bool _wasBandaging;

        public PlayerVitalsState State => _state;
        public float CurrentHealth => _state.CurrentHp;
        public float MaxHealth => _state.MaxHp;
        public float CurrentArmor => _state.CurrentArmor;
        public float MaxArmor => _state.MaxArmor;
        public bool IsBleeding => _state.IsBleeding;
        public bool IsBandaging => _state.IsBandaging;
        public float BandageProgress01 => _state.BandageProgress01;
        public bool IsInvulnerable => _state.IsInvulnerable;
        public float MoveSpeedMultiplier => _state.MoveSpeedMultiplier;

        public void Initialize(CoopZombieMatchController match, CoopPriorityAudioDirector audioDirector = null, bool hasVanguardRig = false)
        {
            _match = match;
            if (audioDirector != null)
                _audioDirector = audioDirector;
            _state.Reset(hasVanguardRig);
            _bleedRollSeed = 101u;
            _wasBandaging = false;
        }

        public void SetAudioDirector(CoopPriorityAudioDirector audioDirector)
        {
            _audioDirector = audioDirector;
        }

        public void SyncVanguardRig(bool hasVanguardRig)
        {
            _state.SyncVanguardRig(hasVanguardRig);
        }

        public void SetArmor(float armorPoints)
        {
            _state.SetArmor(armorPoints);
        }

        public float AddArmor(float amount)
        {
            float added = _state.AddArmor(amount);
            if (added > 0f)
                ResolveAudioDirector()?.PlayArmorPlatePickup(transform.position);
            return added;
        }

        public void ApplyBleed() => _state.ApplyBleed();
        public void ClearBleed()
        {
            _state.ClearBleed();
            _wasBandaging = false;
        }

        public bool ApplyDirectDamage(float amount) => _state.ApplyDirectDamage(amount);
        public void RegenerateHealth(float amount) => _state.RegenerateHealth(amount);

        public ZombieHitResolution ApplyZombieHit(
            float rawDamage,
            ZombieArchetype attackerArchetype,
            BalanceCatalog catalog)
        {
            _state.ApplyZombieHit(rawDamage, attackerArchetype, catalog, ++_bleedRollSeed, out ZombieHitResolution res);
            if (res.ArmorBroke)
                ResolveAudioDirector()?.PlayArmorBreak(transform.position);
            return res;
        }

        public void TickBandage(float dt, bool holdBandage, bool isSprinting, bool isDownedOrDead, out bool completed)
        {
            bool bandaging = _state.TickBandage(dt, holdBandage, isSprinting, isDownedOrDead, out completed);
            if (bandaging && !_wasBandaging)
                ResolveAudioDirector()?.PlayBandageApply(transform.position);
            if (completed)
                ResolveAudioDirector()?.PlayBandageComplete(transform.position);
            _wasBandaging = bandaging;
        }

        public void TickVitals(
            float dt,
            bool hasVanguardRig,
            bool hasFieldMedic,
            bool isDownedOrDead,
            out bool downedByBleed)
        {
            _state.TickVitals(dt, hasVanguardRig, hasFieldMedic, isDownedOrDead, out downedByBleed);
        }

        public void CompleteRevive(bool hasVanguardRig)
        {
            _state.CompleteRevive(hasVanguardRig);
            _wasBandaging = false;
            ResolveAudioDirector()?.PlayReviveComplete(transform.position);
        }

        private CoopPriorityAudioDirector ResolveAudioDirector()
        {
            if (_audioDirector == null)
                _audioDirector = GetComponent<CoopPriorityAudioDirector>() ?? FindAnyObjectByType<CoopPriorityAudioDirector>();
            return _audioDirector;
        }
    }
}
