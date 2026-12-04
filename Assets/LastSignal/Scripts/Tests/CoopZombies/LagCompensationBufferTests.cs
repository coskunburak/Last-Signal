using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class LagCompensationBufferTests
    {
        [Test]
        public void ValidateShot_Rewinds120msToConfirmHeadshotOnMovingRunner()
        {
            var buffer = new LagCompensationBuffer(16);
            const float tickDelta = 1f / 30f; // ~33.33ms per tick

            // Runner moves along +X at 6 m/s (0.2m per tick) from tick 100 to tick 105
            for (int tick = 100; tick <= 105; tick++)
            {
                float x = (tick - 100) * 0.2f;
                var frames = new List<ZombieHitboxFrame>
                {
                    new ZombieHitboxFrame(7, new Vec3(x, 0.9f, 10f), 0.35f, new Vec3(x, 1.65f, 10f), 0.18f)
                };
                buffer.RecordTick(tick, frames);
            }

            // At server tick 105, a 133ms-ping client fires aiming at where the zombie's head was at tick 101 (x = 0.2f)
            // Without rewind (at tick 105, x = 1.0f), this shot would miss completely!
            LagCompHitResult result = buffer.ValidateShot(
                clientTick: 101,
                currentServerTick: 105,
                tickDeltaSeconds: tickDelta,
                rayOrigin: new Vec3(0.2f, 1.65f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);

            Assert.That(result.Hit, Is.True);
            Assert.That(result.EntityId, Is.EqualTo(7));
            Assert.That(result.IsHeadshot, Is.True);
            Assert.That(result.RewoundServerTick, Is.EqualTo(101));
        }

        [Test]
        public void ValidateShot_ClampsRewindTo200msCeiling()
        {
            var buffer = new LagCompensationBuffer(24);
            const float tickDelta = 1f / 30f; // 6 ticks = 200ms

            for (int tick = 100; tick <= 112; tick++)
            {
                float x = (tick - 100) * 0.5f;
                buffer.RecordTick(tick, new List<ZombieHitboxFrame>
                {
                    new ZombieHitboxFrame(9, new Vec3(x, 0.9f, 10f), 0.35f, new Vec3(x, 1.65f, 10f), 0.18f)
                });
            }

            // Client claims tick 100 (400ms old) at server tick 112 -> must clamp to tick 106 (minAllowed = 112 - 6)
            LagCompHitResult clampedMiss = buffer.ValidateShot(
                clientTick: 100,
                currentServerTick: 112,
                tickDeltaSeconds: tickDelta,
                rayOrigin: new Vec3(0f, 1.65f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);

            Assert.That(clampedMiss.Hit, Is.False);
            Assert.That(clampedMiss.RewoundServerTick, Is.EqualTo(106));

            // 60Hz float precision check: 0.200f / (1f / 60f) must clamp to 12 ticks (220 - 12 = 208)
            var buffer60Hz = new LagCompensationBuffer(24);
            const float tickDelta60Hz = 1f / 60f;
            for (int tick = 200; tick <= 220; tick++)
            {
                float x = (tick - 200) * 0.25f;
                buffer60Hz.RecordTick(tick, new List<ZombieHitboxFrame>
                {
                    new ZombieHitboxFrame(11, new Vec3(x, 0.9f, 10f), 0.35f, new Vec3(x, 1.65f, 10f), 0.18f)
                });
            }

            LagCompHitResult clamped60Hz = buffer60Hz.ValidateShot(
                clientTick: 200,
                currentServerTick: 220,
                tickDeltaSeconds: tickDelta60Hz,
                rayOrigin: new Vec3(0f, 1.65f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);

            Assert.That(clamped60Hz.Hit, Is.False);
            Assert.That(clamped60Hz.RewoundServerTick, Is.EqualTo(208));
        }
    }
}
