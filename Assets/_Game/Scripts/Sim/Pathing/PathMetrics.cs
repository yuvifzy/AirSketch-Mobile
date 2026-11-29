using System;
using System.Collections.Generic;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;

namespace AirSketch.Sim.Pathing
{
    /// <summary>
    /// Measured path metrics (L, N, T, E) for a single drone polyline.
    /// Matches PRD_v2 §5–6 and Blueprint §7–8.1.
    /// </summary>
    public readonly struct PathMetrics
    {
        public readonly float Length;
        public readonly int Turns;
        public readonly float Time;
        public readonly float Energy;

        public PathMetrics(float length, int turns, float time, float energy)
        {
            Length = length;
            Turns = turns;
            Time = time;
            Energy = energy;
        }

        /// <summary>
        /// Measure L, N, T, E for <paramref name="polyline"/> under the given
        /// <paramref name="physics"/> config, <paramref name="windDirection"/>, and <paramref name="weather"/> preset.
        /// </summary>
        public static PathMetrics Measure(
            IReadOnlyList<Vec2> polyline,
            PhysicsConfig physics,
            Vec2 windDirection,
            PhysicsConfig.WeatherPreset weather)
            => Measure(polyline, physics, windDirection, weather.WindStrength, weather.EnergyMultiplier);

        /// <summary>
        /// Measure L, N, T, E for <paramref name="polyline"/> under the given
        /// <paramref name="physics"/> config, <paramref name="windDirection"/>,
        /// <paramref name="windStrength"/>, and <paramref name="weatherMultiplier"/>.
        /// </summary>
        public static PathMetrics Measure(
            IReadOnlyList<Vec2> polyline,
            PhysicsConfig physics,
            Vec2 windDirection,
            float windStrength,
            float weatherMultiplier)
        {
            if (physics == null) throw new ArgumentNullException(nameof(physics));
            if (polyline == null || polyline.Count < 2)
                return new PathMetrics(0f, 0, 0f, 0f);

            Vec2 windUnit = windDirection.LengthSq > 1e-10f
                ? windDirection.Normalized
                : Vec2.Zero;
            bool hasWind = windStrength > 0f && windUnit.LengthSq > 0f;

            float length = 0f;
            int turns = 0;
            float energy = 0f;

            bool hasPrevHeading = false;
            Vec2 prevHeading = Vec2.Zero;
            Vec2 prevPoint = polyline[0];

            for (int i = 1; i < polyline.Count; i++)
            {
                Vec2 currPoint = polyline[i];
                Vec2 delta = currPoint - prevPoint;
                float d = delta.Length;
                if (d < 1e-6f)
                    continue;

                length += d;
                Vec2 heading = delta / d;

                float tailwind = hasWind ? Vec2.Dot(heading, windUnit) : 0f;
                energy += SegmentEnergy(heading, d, physics, windUnit, windStrength, weatherMultiplier);

                if (hasPrevHeading)
                {
                    float turnDeg = Vec2.AngleDegrees(prevHeading, heading);
                    if (turnDeg > physics.TurnThresholdDeg)
                    {
                        turns++;
                        energy += physics.TurnEnergy(turnDeg);
                    }
                }

                prevHeading = heading;
                hasPrevHeading = true;
                prevPoint = currPoint;
            }

            float time = length / physics.CruiseSpeed + turns * physics.TurnTimeCost;
            return new PathMetrics(length, turns, time, energy);
        }

        /// <summary>
        /// Shared segment energy helper used by both <see cref="Measure"/> and the step simulator
        /// so wind/weather energy math lives in one place.
        /// </summary>
        public static float SegmentEnergy(
            Vec2 unitHeading,
            float distance,
            PhysicsConfig physics,
            Vec2 windUnit,
            float windStrength,
            float weatherMultiplier)
        {
            float tailwind = (windStrength > 0f && windUnit.LengthSq > 0f)
                ? Vec2.Dot(unitHeading, windUnit)
                : 0f;
            return physics.SegmentEnergy(distance, windStrength, tailwind, weatherMultiplier);
        }
    }
}
