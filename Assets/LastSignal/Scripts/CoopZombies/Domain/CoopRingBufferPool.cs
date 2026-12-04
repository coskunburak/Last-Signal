using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Pre-allocated fixed-capacity ring buffer pool for zero-alloc VFX, tracers, decals, casings, and severed limbs (S012).
    /// </summary>
    public sealed class CoopRingBufferPool<T>
    {
        private readonly T[] _items;
        private readonly bool[] _active;
        private readonly float[] _expiryTimes;
        private readonly long[] _acquireSequences;
        private int _cursor;
        private long _sequenceCounter;

        public int Capacity => _items.Length;
        public int ActiveCount { get; private set; }
        public int TotalAcquired { get; private set; }
        public int EvictionCount { get; private set; }

        public CoopRingBufferPool(int capacity, Func<int, T> factory)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), "CoopRingBufferPool capacity must be positive.");
            if (factory == null)
                throw new ArgumentNullException(nameof(factory));

            _items = new T[capacity];
            _active = new bool[capacity];
            _expiryTimes = new float[capacity];
            _acquireSequences = new long[capacity];

            for (int i = 0; i < capacity; i++)
                _items[i] = factory(i);
        }

        public T AcquireNext(float nowSeconds, float lifetimeSeconds, out bool evictedOldest)
        {
            return AcquireNext(nowSeconds, lifetimeSeconds, out _, out evictedOldest);
        }

        public T AcquireNext(float nowSeconds, float lifetimeSeconds, out int slotIndex, out bool evictedOldest)
        {
            int cap = _items.Length;
            int chosen = -1;

            if (ActiveCount < cap)
            {
                for (int offset = 0; offset < cap; offset++)
                {
                    int idx = (_cursor + offset) % cap;
                    if (!_active[idx])
                    {
                        chosen = idx;
                        break;
                    }
                }
            }

            if (chosen >= 0)
            {
                evictedOldest = false;
                ActiveCount++;
            }
            else
            {
                chosen = FindOldestActiveSlotIndex();
                if (chosen < 0)
                    chosen = _cursor;
                evictedOldest = true;
                EvictionCount++;
            }

            float safeNow = (float.IsNaN(nowSeconds) || float.IsInfinity(nowSeconds)) ? 0f : nowSeconds;
            float safeLife = (float.IsNaN(lifetimeSeconds) || float.IsInfinity(lifetimeSeconds) || lifetimeSeconds < 0f)
                ? 0f
                : lifetimeSeconds;

            _active[chosen] = true;
            _expiryTimes[chosen] = safeNow + safeLife;
            _acquireSequences[chosen] = ++_sequenceCounter;
            _cursor = (chosen + 1) % cap;
            TotalAcquired++;

            slotIndex = chosen;
            return _items[chosen];
        }

        public void TickExpirations(float nowSeconds, Action<T> onExpired = null)
        {
            if (ActiveCount == 0 || float.IsNaN(nowSeconds) || float.IsInfinity(nowSeconds))
                return;

            for (int i = 0; i < _items.Length; i++)
            {
                if (!_active[i])
                    continue;

                if (nowSeconds >= _expiryTimes[i])
                {
                    _active[i] = false;
                    _acquireSequences[i] = 0;
                    ActiveCount--;
                    onExpired?.Invoke(_items[i]);
                }
            }
        }

        public T GetItem(int index)
        {
            ValidateIndex(index);
            return _items[index];
        }

        public bool IsSlotActive(int index)
        {
            ValidateIndex(index);
            return _active[index];
        }

        public float GetExpiry(int index)
        {
            ValidateIndex(index);
            return _expiryTimes[index];
        }

        public bool DeactivateSlot(int index)
        {
            ValidateIndex(index);
            if (!_active[index])
                return false;

            _active[index] = false;
            _acquireSequences[index] = 0;
            ActiveCount--;
            return true;
        }

        public bool DeactivateOldest(Action<T> onDeactivate = null)
        {
            if (ActiveCount == 0)
                return false;

            int oldestIndex = FindOldestActiveSlotIndex();
            if (oldestIndex < 0)
                return false;

            _active[oldestIndex] = false;
            _acquireSequences[oldestIndex] = 0;
            ActiveCount--;
            onDeactivate?.Invoke(_items[oldestIndex]);
            return true;
        }

        public void ClearAll(Action<T> onDeactivate = null)
        {
            for (int i = 0; i < _items.Length; i++)
            {
                if (_active[i])
                {
                    _active[i] = false;
                    onDeactivate?.Invoke(_items[i]);
                }
                _expiryTimes[i] = 0f;
                _acquireSequences[i] = 0;
            }

            ActiveCount = 0;
            _cursor = 0;
        }

        private int FindOldestActiveSlotIndex()
        {
            int oldestIndex = -1;
            long oldestSequence = long.MaxValue;
            for (int i = 0; i < _items.Length; i++)
            {
                if (_active[i] && _acquireSequences[i] < oldestSequence)
                {
                    oldestSequence = _acquireSequences[i];
                    oldestIndex = i;
                }
            }
            return oldestIndex;
        }

        private void ValidateIndex(int index)
        {
            if (index < 0 || index >= _items.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
        }
    }
}
