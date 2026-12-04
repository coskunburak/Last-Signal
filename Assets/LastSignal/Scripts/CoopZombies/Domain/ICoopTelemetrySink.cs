using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct CoopTelemetryEvent
    {
        public string EventCode { get; }
        public int Wave { get; }
        public int PlayerSlot { get; }
        public int Value { get; }
        public long Sequence { get; }

        public CoopTelemetryEvent(string eventCode, int wave, int playerSlot, int value, long sequence)
        {
            EventCode = eventCode ?? string.Empty;
            Wave = wave;
            PlayerSlot = playerSlot;
            Value = value;
            Sequence = sequence;
        }
    }

    public interface ICoopTelemetrySink
    {
        void RecordEvent(string eventCode, int wave, int playerSlot, int value);
    }

    public sealed class NullCoopTelemetrySink : ICoopTelemetrySink
    {
        public static readonly NullCoopTelemetrySink Instance = new NullCoopTelemetrySink();
        private NullCoopTelemetrySink() { }
        public void RecordEvent(string eventCode, int wave, int playerSlot, int value) { }
    }

    public sealed class InMemoryCoopTelemetrySink : ICoopTelemetrySink
    {
        private readonly CoopTelemetryEvent[] _buffer;
        private int _writeIndex;
        private int _count;
        private long _sequence;

        public int Capacity => _buffer.Length;
        public int Count => _count;
        public long TotalRecorded => _sequence;

        public InMemoryCoopTelemetrySink(int capacity = 256)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _buffer = new CoopTelemetryEvent[capacity];
        }

        public void RecordEvent(string eventCode, int wave, int playerSlot, int value)
        {
            _sequence++;
            _buffer[_writeIndex] = new CoopTelemetryEvent(eventCode, wave, playerSlot, value, _sequence);
            _writeIndex = (_writeIndex + 1) % _buffer.Length;
            if (_count < _buffer.Length) _count++;
        }

        public CoopTelemetryEvent GetAt(int logicalIndex)
        {
            if (logicalIndex < 0 || logicalIndex >= _count) throw new ArgumentOutOfRangeException(nameof(logicalIndex));
            int oldest = _count == _buffer.Length ? _writeIndex : 0;
            return _buffer[(oldest + logicalIndex) % _buffer.Length];
        }

        public void Clear()
        {
            Array.Clear(_buffer, 0, _buffer.Length);
            _writeIndex = 0;
            _count = 0;
        }
    }
}
