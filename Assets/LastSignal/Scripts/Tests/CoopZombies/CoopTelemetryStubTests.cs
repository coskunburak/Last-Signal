using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class CoopTelemetryStubTests
    {
        [Test]
        public void InMemorySink_RingBufferOverwritesOldest_PreservingOrderAndCount()
        {
            Assert.That(() => new InMemoryCoopTelemetrySink(0), Throws.TypeOf<ArgumentOutOfRangeException>());

            var sink = new InMemoryCoopTelemetrySink(capacity: 4);
            for (int i = 1; i <= 6; i++)
            {
                sink.RecordEvent($"EV_{i}", wave: i, playerSlot: ((i - 1) % 4) + 1, value: i * 10);
            }

            Assert.That(sink.Capacity, Is.EqualTo(4));
            Assert.That(sink.Count, Is.EqualTo(4));
            Assert.That(sink.TotalRecorded, Is.EqualTo(6));

            CoopTelemetryEvent oldest = sink.GetAt(0);
            CoopTelemetryEvent newest = sink.GetAt(3);
            Assert.That(oldest.Sequence, Is.EqualTo(3));
            Assert.That(oldest.EventCode, Is.EqualTo("EV_3"));
            Assert.That(newest.Sequence, Is.EqualTo(6));
            Assert.That(newest.EventCode, Is.EqualTo("EV_6"));

            Assert.That(() => sink.GetAt(-1), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => sink.GetAt(4), Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void InMemorySink_Clear_ResetsCountAndAllowsReuse()
        {
            var sink = new InMemoryCoopTelemetrySink(capacity: 4);
            sink.RecordEvent("WAVE_START", wave: 1, playerSlot: 1, value: 1);
            sink.RecordEvent("DOOR_OPEN", wave: 1, playerSlot: 2, value: 750);
            sink.RecordEvent("POWER_ON", wave: 2, playerSlot: 1, value: 1500);

            sink.Clear();
            Assert.That(sink.Count, Is.EqualTo(0));
            Assert.That(sink.TotalRecorded, Is.EqualTo(3));

            sink.RecordEvent("PERK_BUY", wave: 2, playerSlot: 3, value: 2000);
            Assert.That(sink.Count, Is.EqualTo(1));
            Assert.That(sink.TotalRecorded, Is.EqualTo(4));
            Assert.That(sink.GetAt(0).Sequence, Is.EqualTo(4));
            Assert.That(sink.GetAt(0).EventCode, Is.EqualTo("PERK_BUY"));
        }

        [Test]
        public void NullSink_DoesNotThrow_OnNullOrEmptyEventCode()
        {
            Assert.DoesNotThrow(() =>
            {
                NullCoopTelemetrySink.Instance.RecordEvent(null, wave: 1, playerSlot: 1, value: 0);
                NullCoopTelemetrySink.Instance.RecordEvent(string.Empty, wave: 0, playerSlot: 0, value: -1);
            });

            var sink = new InMemoryCoopTelemetrySink(capacity: 2);
            sink.RecordEvent(null, wave: 1, playerSlot: 1, value: 42);
            Assert.That(sink.Count, Is.EqualTo(1));
            Assert.That(sink.GetAt(0).EventCode, Is.EqualTo(string.Empty));
        }
    }
}
