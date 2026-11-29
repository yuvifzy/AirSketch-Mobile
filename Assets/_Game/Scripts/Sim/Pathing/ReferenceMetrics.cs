using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;

namespace AirSketch.Sim.Pathing
{
    /// <summary>
    /// Cached A* reference path and reference metrics (L_ref, T_ref, N_ref, E_ref)
    /// for a single drone (Blueprint §6.1 / §8.4).
    /// </summary>
    public readonly struct DroneReferenceMetrics
    {
        public readonly float Length;
        public readonly float Time;
        public readonly int Turns;
        public readonly float Energy;
        public readonly IReadOnlyList<Vec2> Path;

        public DroneReferenceMetrics(
            float length,
            float time,
            int turns,
            float energy,
            IReadOnlyList<Vec2> path)
        {
            Length = length;
            Time = time;
            Turns = turns;
            Energy = energy;
            Path = path;
        }
    }

    /// <summary>
    /// Computes and caches A* reference paths and metrics (L_ref, T_ref, N_ref, E_ref)
    /// for every drone in a <see cref="CityData"/>.
    /// </summary>
    public sealed class ReferenceMetrics
    {
        private readonly DroneReferenceMetrics[] _drones;

        private ReferenceMetrics(DroneReferenceMetrics[] drones)
        {
            _drones = drones;
        }

        public int Count => _drones.Length;

        public DroneReferenceMetrics this[int droneIndex] => _drones[droneIndex];

        /// <summary>
        /// Compute and cache reference metrics for all drones in <paramref name="city"/>.
        /// </summary>
        public static ReferenceMetrics Compute(
            CityData city,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            float safetyMargin = 0.4f)
            => Compute(city, physics, weather.WindStrength, weather.EnergyMultiplier, safetyMargin);

        /// <summary>
        /// Compute and cache reference metrics for all drones in <paramref name="city"/>.
        /// </summary>
        public static ReferenceMetrics Compute(
            CityData city,
            PhysicsConfig physics,
            float windStrength,
            float weatherMultiplier,
            float safetyMargin = 0.4f)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (physics == null) throw new ArgumentNullException(nameof(physics));

            int count = city.Drones != null ? city.Drones.Count : 0;
            var results = new DroneReferenceMetrics[count];
            var grid = new HazardGrid(city);

            for (int i = 0; i < count; i++)
            {
                DroneSpec spec = city.Drones[i];
                List<Vec2> raw = AStar.FindPath(
                    city, grid, spec.Start.Center, spec.Goal.Center, physics, safetyMargin);
                if (raw == null)
                {
                    throw new InvalidOperationException(
                        $"AStar could not find a reference path for drone {i}.");
                }

                List<Vec2> smoothed = PathSmoother.StringPull(raw, grid, safetyMargin);
                PathMetrics m = PathMetrics.Measure(
                    smoothed, physics, city.WindDirection, windStrength, weatherMultiplier);

                results[i] = new DroneReferenceMetrics(m.Length, m.Time, m.Turns, m.Energy, smoothed);
            }

            return new ReferenceMetrics(results);
        }
    }
}
