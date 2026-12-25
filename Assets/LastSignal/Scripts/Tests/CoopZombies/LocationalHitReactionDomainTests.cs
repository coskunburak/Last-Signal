using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class LocationalHitReactionDomainTests
    {
        [Test]
        public void ApplyHit_HeadshotAndLegs_AccumulateFasterThanTorso()
        {
            ZombieStaggerArchetypeConfig cfg = ZombieStaggerArchetypeConfig.Standard;

            var torsoState = new ZombieHitReactionState();
            torsoState.ApplyHit(in cfg, ZombieHitZone.Torso, ZombieHitReactionState.M9StaggerPower, new Float3(0f, 0f, 1f));

            var legState = new ZombieHitReactionState();
            legState.ApplyHit(in cfg, ZombieHitZone.Legs, ZombieHitReactionState.M9StaggerPower, new Float3(0f, 0f, 1f));

            var headState = new ZombieHitReactionState();
            headState.ApplyHit(in cfg, ZombieHitZone.Head, ZombieHitReactionState.M9StaggerPower, new Float3(0f, 0f, 1f));

            Assert.That(torsoState.StaggerAccumulated, Is.EqualTo(22.0f).Within(0.001f));
            Assert.That(legState.StaggerAccumulated, Is.EqualTo(29.7f).Within(0.001f));
            Assert.That(headState.StaggerAccumulated, Is.EqualTo(36.3f).Within(0.001f));
            Assert.That(headState.StaggerAccumulated, Is.GreaterThan(legState.StaggerAccumulated));
            Assert.That(legState.StaggerAccumulated, Is.GreaterThan(torsoState.StaggerAccumulated));
        }

        [Test]
        public void ApplyHit_CrossingThreshold_TriggersStaggerInterrupt_AppliesSpeedSlow_AndEnforcesCooldown()
        {
            ZombieStaggerArchetypeConfig cfg = ZombieStaggerArchetypeConfig.Standard; // 55 threshold, 0.65s dur, 0.35x speed, 1.80s cd
            var state = new ZombieHitReactionState();

            // First M9 headshot: 22 * 1.65 = 36.3 (< 55)
            HitReactionImpulseResult first = state.ApplyHit(in cfg, ZombieHitZone.Head, ZombieHitReactionState.M9StaggerPower, new Float3(0f, 0f, 1f));
            Assert.That(first.TriggeredStaggerInterrupt, Is.False);
            Assert.That(state.IsStaggered, Is.False);
            Assert.That(state.Step(in cfg, 0f), Is.EqualTo(1.0f));

            // Second M9 headshot: 72.6 >= 55 -> stagger!
            HitReactionImpulseResult second = state.ApplyHit(in cfg, ZombieHitZone.Head, ZombieHitReactionState.M9StaggerPower, new Float3(0f, 0f, 1f));
            Assert.That(second.TriggeredStaggerInterrupt, Is.True);
            Assert.That(state.IsStaggered, Is.True);
            Assert.That(state.StaggerAccumulated, Is.EqualTo(0f));
            Assert.That(state.StaggerRemainingSec, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(state.StaggerCooldownRemainingSec, Is.EqualTo(1.80f).Within(0.001f));
            Assert.That(state.Step(in cfg, 0.02f), Is.EqualTo(0.35f).Within(0.001f));

            // Let stagger finish (0.63s more via 0.05s steps), cooldown still active (~1.15s left)
            for (int i = 0; i < 13; i++)
                state.Step(in cfg, 0.05f);

            Assert.That(state.IsStaggered, Is.False);
            Assert.That(state.Step(in cfg, 0f), Is.EqualTo(1.0f));
            Assert.That(state.StaggerCooldownRemainingSec, Is.GreaterThan(0.5f));

            // Heavy shotgun blast during anti-permastagger cooldown must NOT re-trigger stagger
            HitReactionImpulseResult blocked = state.ApplyHit(in cfg, ZombieHitZone.Head, 100.0f, new Float3(0f, 0f, 1f));
            Assert.That(blocked.TriggeredStaggerInterrupt, Is.False);
            Assert.That(state.IsStaggered, Is.False);

            // Drain remaining cooldown and stagger buildup, then allow fresh stagger
            for (int i = 0; i < 160; i++)
                state.Step(in cfg, 0.05f);

            Assert.That(state.StaggerCooldownRemainingSec, Is.EqualTo(0f));
            Assert.That(state.StaggerAccumulated, Is.EqualTo(0f));

            HitReactionImpulseResult allowed = state.ApplyHit(in cfg, ZombieHitZone.Torso, 60.0f, new Float3(0f, 0f, 1f));
            Assert.That(allowed.TriggeredStaggerInterrupt, Is.True);
            Assert.That(state.IsStaggered, Is.True);
        }

        [Test]
        public void ArchetypePresets_AndM870PelletBurst_BehaveDeterministically()
        {
            Assert.That(ZombieStaggerArchetypeConfig.FromArchetype(ZombieArchetype.Shambler, false).StaggerThreshold, Is.EqualTo(55.0f));
            Assert.That(ZombieStaggerArchetypeConfig.FromArchetype(ZombieArchetype.Stalker, false).StaggerThreshold, Is.EqualTo(40.0f));
            Assert.That(ZombieStaggerArchetypeConfig.FromArchetype(ZombieArchetype.ArmoredRiot, false).StaggerThreshold, Is.EqualTo(140.0f));
            Assert.That(ZombieStaggerArchetypeConfig.FromArchetype(ZombieArchetype.Shambler, true).StaggerThreshold, Is.EqualTo(35.0f));

            // M870 Pump: 16/pellet * 4 torso pellets = 64 >= 55 -> single blast staggers Standard zombie, but NOT Brute (140)
            ZombieStaggerArchetypeConfig std = ZombieStaggerArchetypeConfig.Standard;
            ZombieStaggerArchetypeConfig brute = ZombieStaggerArchetypeConfig.Brute;
            var stdState = new ZombieHitReactionState();
            var bruteState = new ZombieHitReactionState();

            bool stdTriggered = false;
            bool bruteTriggered = false;
            for (int p = 0; p < 4; p++)
            {
                if (stdState.ApplyHit(in std, ZombieHitZone.Torso, ZombieHitReactionState.M870PelletStaggerPower, new Float3(0f, 0f, 1f)).TriggeredStaggerInterrupt)
                    stdTriggered = true;
                if (bruteState.ApplyHit(in brute, ZombieHitZone.Torso, ZombieHitReactionState.M870PelletStaggerPower, new Float3(0f, 0f, 1f)).TriggeredStaggerInterrupt)
                    bruteTriggered = true;
            }

            Assert.That(stdTriggered, Is.True);
            Assert.That(bruteTriggered, Is.False);
            Assert.That(bruteState.StaggerAccumulated, Is.EqualTo(64.0f).Within(0.001f));
        }

        [Test]
        public void ApplyHit_DirectionalImpulses_MatchLocationalZonesAndClampWithin35Degrees()
        {
            ZombieStaggerArchetypeConfig cfg = ZombieStaggerArchetypeConfig.Standard;
            var state = new ZombieHitReactionState();

            HitReactionImpulseResult head = state.ApplyHit(in cfg, ZombieHitZone.Head, 10f, new Float3(0f, 0f, 1f));
            Assert.That(head.HeadRotImpulseDeg.X, Is.EqualTo(-26f).Within(0.01f));
            Assert.That(head.SpineRotImpulseDeg.X, Is.EqualTo(-8f).Within(0.01f));

            state.Reset();
            HitReactionImpulseResult rightArm = state.ApplyHit(in cfg, ZombieHitZone.RightArm, 10f, new Float3(0f, 0f, 1f));
            Assert.That(rightArm.SpineRotImpulseDeg.Y, Is.EqualTo(18f).Within(0.01f));
            Assert.That(rightArm.SpineRotImpulseDeg.X, Is.EqualTo(-7f).Within(0.01f));

            state.Reset();
            HitReactionImpulseResult leftArm = state.ApplyHit(in cfg, ZombieHitZone.LeftArm, 10f, new Float3(0f, 0f, 1f));
            Assert.That(leftArm.SpineRotImpulseDeg.Y, Is.EqualTo(-18f).Within(0.01f));
            Assert.That(leftArm.SpineRotImpulseDeg.X, Is.EqualTo(-7f).Within(0.01f));

            state.Reset();
            HitReactionImpulseResult legs = state.ApplyHit(in cfg, ZombieHitZone.Legs, 10f, new Float3(0f, 0f, 1f));
            Assert.That(legs.SpineRotImpulseDeg.X, Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void Step_InvalidDtAndNanInputs_ProduceZeroNanOrInfinity_AndDecaySmoothly()
        {
            ZombieStaggerArchetypeConfig cfg = ZombieStaggerArchetypeConfig.Standard;
            var state = new ZombieHitReactionState
            {
                StaggerAccumulated = float.NaN,
                StaggerRemainingSec = float.PositiveInfinity,
                StaggerCooldownRemainingSec = float.NegativeInfinity
            };

            HitReactionImpulseResult nanHit = state.ApplyHit(
                in cfg,
                ZombieHitZone.Torso,
                float.NaN,
                new Float3(float.NaN, float.PositiveInfinity, -1f));

            Assert.That(nanHit.SpineRotImpulseDeg.IsFinite, Is.True);
            Assert.That(nanHit.HeadRotImpulseDeg.IsFinite, Is.True);
            Assert.That(float.IsNaN(state.StaggerAccumulated), Is.False);

            // Accumulate 20, then step with huge dt spike (1.0s) -> clamped to 0.05s => decays 25 * 0.05 = 1.25
            state.Reset();
            state.ApplyHit(in cfg, ZombieHitZone.Torso, 20.0f, new Float3(0f, 0f, 1f));
            float speedMult = state.Step(in cfg, 1.0f);
            Assert.That(speedMult, Is.EqualTo(1.0f));
            Assert.That(state.StaggerAccumulated, Is.EqualTo(18.75f).Within(0.001f));

            // NaN & negative dt do nothing and stay finite
            Assert.That(state.Step(in cfg, float.NaN), Is.EqualTo(1.0f));
            Assert.That(state.Step(in cfg, -0.25f), Is.EqualTo(1.0f));
            Assert.That(state.StaggerAccumulated, Is.EqualTo(18.75f).Within(0.001f));
        }
    }
}
