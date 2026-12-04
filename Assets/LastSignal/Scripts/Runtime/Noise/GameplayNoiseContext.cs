using System;
using UnityEngine;

namespace LastSignal.Noise
{
    /// <summary>Explicit gameplay noise & audio seam carried by the player actor for Bind(player).</summary>
    [DisallowMultipleComponent]
    public sealed class GameplayNoiseContext : MonoBehaviour
    {
        private Func<double> _simulationClock;

        public GameplayNoiseSystem System { get; private set; }
        public Audio.ProductionAudio AudioDirector { get; private set; }
        public double SimulationTime => _simulationClock != null ? _simulationClock() : Time.timeAsDouble;

        public void Bind(GameplayNoiseSystem system, Func<double> simulationClock = null, Audio.ProductionAudio audioDirector = null)
        {
            System = system;
            _simulationClock = simulationClock;
            AudioDirector = audioDirector;
        }
    }
}
