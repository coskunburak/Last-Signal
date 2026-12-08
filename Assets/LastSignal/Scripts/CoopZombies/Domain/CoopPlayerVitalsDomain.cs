using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct ZombieHitResolution
    {
        public readonly float RawDamage;
        public readonly float ArmorAbsorbed;
        public readonly float HealthDamage;
        public readonly bool ArmorBroke;
        public readonly bool BleedTriggered;
        public readonly bool EnteredDowned;
        public readonly bool IgnoredByInvulnerability;

        public ZombieHitResolution(
            float rawDamage,
            float armorAbsorbed,
            float healthDamage,
            bool armorBroke,
            bool bleedTriggered,
            bool enteredDowned,
            bool ignoredByInvulnerability)
        {
            RawDamage = rawDamage;
            ArmorAbsorbed = armorAbsorbed;
            HealthDamage = healthDamage;
            ArmorBroke = armorBroke;
            BleedTriggered = bleedTriggered;
            EnteredDowned = enteredDowned;
            IgnoredByInvulnerability = ignoredByInvulnerability;
        }
    }

    /// <summary>
    /// Deterministic three-layer survivability stack (LS-DOC-09):
    /// 100/175 HP + 50%-mitigating 0..100 Armor Plates + -2 HP/s Tactical Bleeding cured by [H] 1.5s Bandage.
    /// </summary>
    public sealed class PlayerVitalsState
    {
        private bool _lastVanguardRig;

        public float CurrentHp { get; private set; } = BalanceCatalog.BaseMaxHp;
        public float MaxHp { get; private set; } = BalanceCatalog.BaseMaxHp;
        public float CurrentArmor { get; private set; }
        public float MaxArmor => BalanceCatalog.MaxArmorPoints;
        public bool IsBleeding { get; private set; }
        public bool IsBandaging { get; private set; }
        public float BandageElapsedSeconds { get; private set; }
        public float BandageProgress01 => IsBandaging && BalanceCatalog.BandageDurationSeconds > 0f
            ? Math.Max(0f, Math.Min(1f, BandageElapsedSeconds / BalanceCatalog.BandageDurationSeconds))
            : 0f;
        public float TimeSinceLastDamage { get; private set; } = 99f;
        public float PostReviveInvulnRemaining { get; private set; }
        public bool IsInvulnerable => PostReviveInvulnRemaining > 0f;
        public float MoveSpeedMultiplier => IsBandaging ? BalanceCatalog.BandageMoveSpeedMultiplier : 1.0f;

        public void Reset(bool hasVanguardRig = false)
        {
            _lastVanguardRig = hasVanguardRig;
            MaxHp = hasVanguardRig ? BalanceCatalog.VanguardRigMaxHp : BalanceCatalog.BaseMaxHp;
            CurrentHp = MaxHp;
            CurrentArmor = 0f;
            IsBleeding = false;
            IsBandaging = false;
            BandageElapsedSeconds = 0f;
            TimeSinceLastDamage = 99f;
            PostReviveInvulnRemaining = 0f;
        }

        public void SyncVanguardRig(bool hasVanguardRig)
        {
            if (hasVanguardRig == _lastVanguardRig)
                return;

            float prevMax = MaxHp;
            float newMax = hasVanguardRig ? BalanceCatalog.VanguardRigMaxHp : BalanceCatalog.BaseMaxHp;
            _lastVanguardRig = hasVanguardRig;
            MaxHp = newMax;

            if (newMax > prevMax)
                CurrentHp = Math.Min(newMax, CurrentHp + (newMax - prevMax));
            else
                CurrentHp = Math.Min(newMax, CurrentHp);
        }

        public void SetArmor(float armorPoints)
        {
            if (float.IsNaN(armorPoints) || float.IsInfinity(armorPoints))
                return;
            CurrentArmor = Math.Max(0f, Math.Min(MaxArmor, armorPoints));
        }

        public float AddArmor(float amount)
        {
            if (float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
                return 0f;

            float prev = CurrentArmor;
            CurrentArmor = Math.Min(MaxArmor, prev + amount);
            return CurrentArmor - prev;
        }

        public void ApplyBleed()
        {
            IsBleeding = true;
        }

        public void ClearBleed()
        {
            IsBleeding = false;
            IsBandaging = false;
            BandageElapsedSeconds = 0f;
        }

        public void SetHealthDirect(float hp)
        {
            if (float.IsNaN(hp) || float.IsInfinity(hp))
                return;
            CurrentHp = Math.Max(0f, Math.Min(MaxHp, hp));
        }

        public bool ApplyDirectDamage(float amount)
        {
            if (float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
                return false;

            CurrentHp = Math.Max(0f, CurrentHp - amount);
            if (CurrentHp <= 0f)
            {
                ClearBleed();
                return true;
            }
            return false;
        }

        public void RegenerateHealth(float amount)
        {
            if (float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
                return;
            CurrentHp = Math.Min(MaxHp, CurrentHp + amount);
        }

        public void ApplyZombieHit(
            float rawDamage,
            ZombieArchetype attackerArchetype,
            BalanceCatalog catalog,
            uint bleedRollSeed,
            out ZombieHitResolution resolution)
        {
            if (float.IsNaN(rawDamage) || float.IsInfinity(rawDamage) || rawDamage <= 0f)
            {
                resolution = default;
                return;
            }

            if (IsInvulnerable)
            {
                resolution = new ZombieHitResolution(rawDamage, 0f, 0f, false, false, false, true);
                return;
            }

            TimeSinceLastDamage = 0f;
            float armorBefore = CurrentArmor;
            float absorbed = 0f;
            float hpDamage = rawDamage;
            bool armorBroke = false;
            bool bleedTriggered = false;

            if (armorBefore > 0f)
            {
                absorbed = Math.Min(armorBefore, rawDamage * BalanceCatalog.ArmorMeleeMitigationRatio);
                CurrentArmor = Math.Max(0f, armorBefore - absorbed);
                hpDamage = Math.Max(0f, rawDamage - absorbed);
                armorBroke = CurrentArmor <= 0f;
            }
            else if (ArchetypeBleedProcEvaluator.EvaluateBleedProc(attackerArchetype, catalog, 0f, bleedRollSeed))
            {
                IsBleeding = true;
                bleedTriggered = true;
            }

            CurrentHp = Math.Max(0f, CurrentHp - hpDamage);
            bool enteredDowned = CurrentHp <= 0f;
            if (enteredDowned)
            {
                // Entering Downed clears bleeding; non-lethal hits intentionally do NOT interrupt active Bandage (LS-DOC-09).
                ClearBleed();
            }

            resolution = new ZombieHitResolution(
                rawDamage,
                absorbed,
                hpDamage,
                armorBroke,
                bleedTriggered,
                enteredDowned,
                ignoredByInvulnerability: false);
        }

        public bool TickBandage(float dt, bool holdBandage, bool isSprinting, bool isDownedOrDead, out bool bandageCompleted)
        {
            bandageCompleted = false;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                return IsBandaging;

            if (!IsBleeding || isDownedOrDead || !holdBandage || isSprinting)
            {
                IsBandaging = false;
                BandageElapsedSeconds = 0f;
                return false;
            }

            IsBandaging = true;
            BandageElapsedSeconds += dt;
            if (BandageElapsedSeconds >= BalanceCatalog.BandageDurationSeconds)
            {
                IsBleeding = false;
                IsBandaging = false;
                BandageElapsedSeconds = 0f;
                bandageCompleted = true;
                return false;
            }

            return true;
        }

        public void TickVitals(
            float dt,
            bool hasVanguardRig,
            bool hasFieldMedic,
            bool isDownedOrDead,
            out bool downedByBleed)
        {
            downedByBleed = false;
            SyncVanguardRig(hasVanguardRig);

            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            if (PostReviveInvulnRemaining > 0f)
                PostReviveInvulnRemaining = Math.Max(0f, PostReviveInvulnRemaining - dt);

            if (isDownedOrDead)
                return;

            TimeSinceLastDamage += dt;

            if (IsBleeding)
            {
                CurrentHp = Math.Max(0f, CurrentHp - BalanceCatalog.BleedDamagePerSecond * dt);
                if (CurrentHp <= 0f)
                {
                    ClearBleed();
                    downedByBleed = true;
                }
                return;
            }

            float regenDelay = hasFieldMedic
                ? BalanceCatalog.HpRegenDelayFieldMedicSeconds
                : BalanceCatalog.HpRegenDelayBaseSeconds;
            if (TimeSinceLastDamage >= regenDelay && CurrentHp < MaxHp)
                CurrentHp = Math.Min(MaxHp, CurrentHp + BalanceCatalog.HpRegenRatePerSecond * dt);
        }

        public void CompleteRevive(bool hasVanguardRig)
        {
            SyncVanguardRig(hasVanguardRig);
            CurrentHp = MaxHp;
            CurrentArmor = 0f;
            ClearBleed();
            TimeSinceLastDamage = 99f;
            PostReviveInvulnRemaining = BalanceCatalog.PostReviveInvulnerabilitySeconds;
        }
    }
}
