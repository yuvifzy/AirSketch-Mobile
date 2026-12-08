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

        private ReferenceMetrics(DroneReferenceMetrics[] drones, float usedWindMargin)
        {
            _drones = drones;
            UsedWindMargin = usedWindMargin;
        }

        public int Count => _drones.Length;

        public float UsedWindMargin { get; }

        public DroneReferenceMetrics this[int droneIndex] => _drones[droneIndex];

        /// <summary>
        /// Compute and cache reference metrics for all drones in <paramref name="city"/>.
        /// </summary>
        public static ReferenceMetrics Compute(
            CityData city,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            float safetyMargin = 0.4f)
            => ComputeCore(
                city,
                physics,
                weather.WindStrength,
                weather.EnergyMultiplier,
                safetyMargin,
                true,
                weather);

        /// <summary>
        /// Compute and cache reference metrics for all drones in <paramref name="city"/>.
        /// </summary>
        public static ReferenceMetrics Compute(
            CityData city,
            PhysicsConfig physics,
            float windStrength,
            float weatherMultiplier,
            float safetyMargin = 0.4f)
            => ComputeCore(
                city,
                physics,
                windStrength,
                weatherMultiplier,
                safetyMargin,
                false,
                default);

        private static ReferenceMetrics ComputeCore(
            CityData city,
            PhysicsConfig physics,
            float windStrength,
            float weatherMultiplier,
            float safetyMargin,
            bool useWeatherMargin,
            PhysicsConfig.WeatherPreset weather)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (physics == null) throw new ArgumentNullException(nameof(physics));

            int count = city.Drones != null ? city.Drones.Count : 0;
            var results = new DroneReferenceMetrics[count];
            if (count == 0)
                return new ReferenceMetrics(results, 0f);

            float usedWindMargin = 0f;
            List<List<Vec2>> paths = useWeatherMargin
                ? PrioritisedPlanner.Plan(city, physics, safetyMargin, weather, out usedWindMargin)
                : PrioritisedPlanner.Plan(city, physics, safetyMargin);
            if (paths == null || paths.Count != count)
                throw new InvalidOperationException("PrioritisedPlanner could not find reference paths for all drones.");

            for (int i = 0; i < count; i++)
            {
                List<Vec2> path = paths[i];
                PathMetrics m = PathMetrics.Measure(
                    path, physics, city.WindDirection, windStrength, weatherMultiplier);

                results[i] = new DroneReferenceMetrics(m.Length, m.Time, m.Turns, m.Energy, path);
            }

            return new ReferenceMetrics(results, usedWindMargin);
        }
    }
}
