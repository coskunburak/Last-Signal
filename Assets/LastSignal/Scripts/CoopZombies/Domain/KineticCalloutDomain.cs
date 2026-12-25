using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum CalloutPriority : byte
    {
        KillStreak = 1,
        PowerUp = 2,
        RelayQuest = 3,
        WaveTransition = 4,
        ExfilCritical = 5
    }

    public enum KineticTextStyle : byte
    {
        Plain = 0,
        ImpactShake = 1,
        SignalWave = 2,
        RadioTypewriter = 3,
        PunchPop = 4
    }

    public static class KineticCalloutTemplateId
    {
        public const int Wave = 100;

        public const int PowerUpMaxAmmo = 200;
        public const int PowerUpInstaDismember = 201;
        public const int PowerUpDoubleSignal = 202;
        public const int PowerUpPowerSurge = 203;
        public const int PowerUpCarpenter = 204;

        public const int RelayNodeOnline = 300;
        public const int RelayPowerRestored = 301;

        public const int ExfilSiegeActive = 400;
        public const int ExfilExtractNow = 401;

        public const int KillStreakDouble = 500;
        public const int KillStreakTriple = 501;
        public const int KillStreakOverkill = 502;
        public const int KillStreakHeadshot = 503;

        public static int GetPowerUpTemplateId(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.MaxAmmo: return PowerUpMaxAmmo;
                case PowerUpType.InstaDismember: return PowerUpInstaDismember;
                case PowerUpType.DoubleSignal: return PowerUpDoubleSignal;
                case PowerUpType.PowerSurge: return PowerUpPowerSurge;
                case PowerUpType.Carpenter: return PowerUpCarpenter;
                default: return PowerUpMaxAmmo;
            }
        }

        public static KineticTextStyle GetPowerUpStyle(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.InstaDismember: return KineticTextStyle.ImpactShake;
                case PowerUpType.MaxAmmo:
                case PowerUpType.Carpenter:
                    return KineticTextStyle.PunchPop;
                case PowerUpType.DoubleSignal:
                case PowerUpType.PowerSurge:
                    return KineticTextStyle.SignalWave;
                default:
                    return KineticTextStyle.PunchPop;
            }
        }

        public static int GetKillStreakTemplateId(int streakCount)
        {
            if (streakCount <= 2) return KillStreakDouble;
            if (streakCount == 3) return KillStreakTriple;
            return KillStreakOverkill;
        }

        public static KineticTextStyle GetKillStreakStyle(int templateId)
        {
            if (templateId == KillStreakOverkill || templateId == KillStreakHeadshot)
                return KineticTextStyle.ImpactShake;
            return KineticTextStyle.PunchPop;
        }
    }

    public readonly struct CalloutRequest
    {
        public readonly CalloutPriority Priority;
        public readonly KineticTextStyle Style;
        public readonly int TemplateId;
        public readonly int NumericArg;
        public readonly float HoldSeconds;

        public CalloutRequest(
            CalloutPriority priority,
            KineticTextStyle style,
            int templateId,
            int numericArg = 0,
            float holdSeconds = KineticCalloutDomain.DefaultHoldSeconds)
        {
            Priority = priority;
            Style = style;
            TemplateId = templateId;
            NumericArg = numericArg;
            HoldSeconds = (float.IsNaN(holdSeconds) || float.IsInfinity(holdSeconds) || holdSeconds <= 0f)
                ? KineticCalloutDomain.DefaultHoldSeconds
                : holdSeconds;
        }
    }

    /// <summary>
    /// Fixed-capacity (4-slot) priority callout arbitrator preventing overlapping HUD banners.
    /// Higher CalloutPriority preempts immediately; equal/lower priority queues cleanly (FIFO).
    /// </summary>
    public sealed class KineticCalloutDomain
    {
        public const int QueueCapacity = 4;
        public const float DefaultHoldSeconds = 1.6f;

        private readonly CalloutRequest[] _queue = new CalloutRequest[QueueCapacity];
        private readonly ulong[] _queueOrder = new ulong[QueueCapacity];
        private int _queueCount;
        private bool _hasActive;
        private CalloutRequest _active;
        private float _activeRemaining;
        private ulong _nextSequenceOrder;
        private ulong _activationVersion;

        public bool HasActive => _hasActive;
        public CalloutRequest Active => _active;
        public float ActiveRemainingSeconds => _activeRemaining;
        public int QueuedCount => _queueCount;
        public ulong ActivationVersion => _activationVersion;

        public CalloutRequest GetQueuedAt(int index)
        {
            if (index < 0 || index >= _queueCount)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _queue[index];
        }

        public bool Enqueue(in CalloutRequest request)
        {
            if (!_hasActive)
            {
                Activate(in request);
                return true;
            }

            if (request.Priority > _active.Priority)
            {
                CalloutRequest interrupted = _active;
                Activate(in request);

                if (interrupted.Priority != CalloutPriority.KillStreak)
                    InsertIntoQueue(in interrupted);

                return true;
            }

            return InsertIntoQueue(in request);
        }

        public bool Step(float dt, out CalloutRequest newlyActivated)
        {
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;

            if (!_hasActive)
            {
                if (_queueCount > 0)
                {
                    CalloutRequest next = PopFront();
                    Activate(in next);
                    newlyActivated = next;
                    return true;
                }

                newlyActivated = default;
                return false;
            }

            _activeRemaining -= safeDt;
            if (_activeRemaining <= 0f)
            {
                if (_queueCount > 0)
                {
                    CalloutRequest next = PopFront();
                    Activate(in next);
                    newlyActivated = next;
                    return true;
                }

                _hasActive = false;
                _active = default;
                _activeRemaining = 0f;
                newlyActivated = default;
                return false;
            }

            newlyActivated = default;
            return false;
        }

        public void Clear()
        {
            _hasActive = false;
            _active = default;
            _activeRemaining = 0f;
            _queueCount = 0;
            for (int i = 0; i < QueueCapacity; i++)
            {
                _queue[i] = default;
                _queueOrder[i] = 0UL;
            }
        }

        private void Activate(in CalloutRequest request)
        {
            _hasActive = true;
            _active = request;
            _activeRemaining = request.HoldSeconds;
            _activationVersion++;
        }

        private CalloutRequest PopFront()
        {
            CalloutRequest front = _queue[0];
            for (int i = 1; i < _queueCount; i++)
            {
                _queue[i - 1] = _queue[i];
                _queueOrder[i - 1] = _queueOrder[i];
            }

            _queueCount--;
            _queue[_queueCount] = default;
            _queueOrder[_queueCount] = 0UL;
            return front;
        }

        private bool InsertIntoQueue(in CalloutRequest request)
        {
            if (request.Priority == CalloutPriority.KillStreak)
            {
                for (int i = 0; i < _queueCount; i++)
                {
                    if (_queue[i].Priority == CalloutPriority.KillStreak)
                    {
                        if (request.TemplateId >= _queue[i].TemplateId || request.NumericArg > _queue[i].NumericArg)
                        {
                            _queue[i] = request;
                            _queueOrder[i] = ++_nextSequenceOrder;
                        }
                        return true;
                    }
                }
            }

            ulong order = ++_nextSequenceOrder;
            int insertIndex = FindInsertIndex(request.Priority, order);

            if (_queueCount < QueueCapacity)
            {
                for (int i = _queueCount; i > insertIndex; i--)
                {
                    _queue[i] = _queue[i - 1];
                    _queueOrder[i] = _queueOrder[i - 1];
                }

                _queue[insertIndex] = request;
                _queueOrder[insertIndex] = order;
                _queueCount++;
                return true;
            }

            int lastIndex = QueueCapacity - 1;
            if (request.Priority <= _queue[lastIndex].Priority)
                return false;

            if (insertIndex > lastIndex)
                insertIndex = lastIndex;

            for (int i = lastIndex; i > insertIndex; i--)
            {
                _queue[i] = _queue[i - 1];
                _queueOrder[i] = _queueOrder[i - 1];
            }

            _queue[insertIndex] = request;
            _queueOrder[insertIndex] = order;
            return true;
        }

        private int FindInsertIndex(CalloutPriority priority, ulong order)
        {
            for (int i = 0; i < _queueCount; i++)
            {
                if (priority > _queue[i].Priority)
                    return i;
                if (priority == _queue[i].Priority && order < _queueOrder[i])
                    return i;
            }

            return _queueCount;
        }
    }
}
