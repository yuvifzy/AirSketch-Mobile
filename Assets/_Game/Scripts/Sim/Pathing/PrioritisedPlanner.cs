using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;

namespace AirSketch.Sim.Pathing
{
    /// <summary>
    /// Prioritised multi-drone path planner (Blueprint §8.4).
    /// Plans drone 0 with <see cref="AStar"/>, then plans each subsequent drone while
    /// treating earlier drones' sampled space-time positions (at fixed speed and dt = 0.02 s)
    /// as moving obstacles with separation <see cref="PhysicsConfig.DroneSeparation"/>.
    /// </summary>
    public static class PrioritisedPlanner
    {
        public const float FixedDt = 0.02f;
        private const int MaxConflictIterations = 32;

        /// <summary>
        /// Plans collision-free, space-time separated polylines for all drones in <paramref name="city"/>.
        /// Returns null if any drone is unsolvable.
        /// </summary>
        public static List<List<Vec2>> Plan(
            CityData city,
            PhysicsConfig physics,
            float safetyMargin = 0.4f)
            => PlanAtMargin(city, physics, safetyMargin);

        /// <summary>
        /// Plans all drones with a shared weather margin, retrying at half and then zero
        /// wind margin if the requested clearance makes the city unsolvable.
        /// </summary>
        public static List<List<Vec2>> Plan(
            CityData city,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            float safetyMargin = 0.4f)
            => Plan(city, physics, safetyMargin, weather, out _);

        public static List<List<Vec2>> Plan(
            CityData city,
            PhysicsConfig physics,
            float safetyMargin,
            PhysicsConfig.WeatherPreset weather,
            out float usedWindMargin)
        {
            usedWindMargin = 0f;
            float windMargin = PhysicsConfig.WindMargin(weather);
            int attempts = windMargin > 0f ? 3 : 1;

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                float marginForAttempt = attempt == 0
                    ? windMargin
                    : attempt == 1
                        ? windMargin * 0.5f
                        : 0f;
                List<List<Vec2>> paths = PlanAtMargin(
                    city, physics, safetyMargin + marginForAttempt);
                if (paths != null)
                {
                    usedWindMargin = marginForAttempt;
                    return paths;
                }
            }

            return null;
        }

        private static List<List<Vec2>> PlanAtMargin(
            CityData city,
            PhysicsConfig physics,
            float safetyMargin)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (physics == null) throw new ArgumentNullException(nameof(physics));

            int droneCount = city.Drones != null ? city.Drones.Count : 0;
            var paths = new List<List<Vec2>>(droneCount);
            if (droneCount == 0)
                return paths;

            var baseGrid = new HazardGrid(city);
            var sampledTrajectories = new List<List<Vec2>>(droneCount);

            for (int d = 0; d < droneCount; d++)
            {
                DroneSpec spec = city.Drones[d];
                List<Vec2> planned = PlanSingleWithPriorities(
                    city, baseGrid, spec, physics, safetyMargin, sampledTrajectories, out List<Vec2> samples);
                if (planned == null)
                    return null;

                paths.Add(planned);
                sampledTrajectories.Add(samples);
            }

            return paths;
        }

        private static List<Vec2> PlanSingleWithPriorities(
            CityData city,
            HazardGrid baseGrid,
            DroneSpec spec,
            PhysicsConfig physics,
            float safetyMargin,
            List<List<Vec2>> priorTrajectories,
            out List<Vec2> outSamples)
        {
            outSamples = null;

            if (priorTrajectories.Count == 0)
            {
                List<Vec2> raw = AStar.FindPath(
                    city, baseGrid, spec.Start.Center, spec.Goal.Center, physics, safetyMargin);
                if (raw == null) return null;

                List<Vec2> smoothed = PathSmoother.StringPull(raw, baseGrid, safetyMargin);
                outSamples = SampleTrajectory(smoothed, physics, FixedDt);
                return smoothed;
            }

            var tempZones = new List<NoFlyZone>(city.Zones != null ? city.Zones.Count + MaxConflictIterations : MaxConflictIterations);
            if (city.Zones != null)
                tempZones.AddRange(city.Zones);

            float desiredRadius = MathF.Max(0.25f, physics.DroneSeparation - safetyMargin + 0.15f);

            for (int iter = 0; iter < MaxConflictIterations; iter++)
            {
                var tempCity = new CityData(
                    city.MapSize,
                    city.Buildings,
                    tempZones,
                    city.Drones,
                    city.WindDirection,
                    city.WindStrength);
                var tempGrid = new HazardGrid(tempCity);

                List<Vec2> raw = AStar.FindPath(
                    tempCity, tempGrid, spec.Start.Center, spec.Goal.Center, physics, safetyMargin);
                if (raw == null)
                    return null;

                List<Vec2> candidate = PathSmoother.StringPull(raw, tempGrid, safetyMargin);
                List<Vec2> candSamples = SampleTrajectory(candidate, physics, FixedDt);

                if (!FindEarliestConflict(candSamples, priorTrajectories, physics.DroneSeparation, out Vec2 conflictPos))
                {
                    outSamples = candSamples;
                    return candidate;
                }

                float maxStartR = Vec2.Distance(conflictPos, spec.Start.Center) - safetyMargin - 0.05f;
                float maxGoalR = Vec2.Distance(conflictPos, spec.Goal.Center) - safetyMargin - 0.05f;
                float r = MathF.Min(desiredRadius, MathF.Min(maxStartR, maxGoalR));
                if (r <= 0.1f)
                    return null;

                tempZones.Add(new NoFlyZone(conflictPos, r, typeId: -1));
            }

            return null;
        }

        private static bool FindEarliestConflict(
            List<Vec2> candSamples,
            List<List<Vec2>> priorTrajectories,
            float minSep,
            out Vec2 conflictPos)
        {
            float minSepSq = minSep * minSep;
            int earliestStep = int.MaxValue;
            Vec2 earliestPos = Vec2.Zero;

            for (int p = 0; p < priorTrajectories.Count; p++)
            {
                List<Vec2> prior = priorTrajectories[p];
                int overlap = Math.Min(candSamples.Count, prior.Count);
                for (int k = 0; k < overlap && k < earliestStep; k++)
                {
                    if ((candSamples[k] - prior[k]).LengthSq < minSepSq)
                    {
                        earliestStep = k;
                        earliestPos = prior[k];
                        break;
                    }
                }
            }

            conflictPos = earliestPos;
            return earliestStep < int.MaxValue;
        }

        private static List<Vec2> SampleTrajectory(IReadOnlyList<Vec2> path, PhysicsConfig physics, float dt)
        {
            var samples = new List<Vec2>();
            if (path == null || path.Count < 2)
                return samples;

            float speed = physics.CruiseSpeed;
            float turnThreshold = physics.TurnThresholdDeg;
            float turnCost = physics.TurnTimeCost;

            var segStarts = new List<Vec2>(path.Count);
            var segEnds = new List<Vec2>(path.Count);
            var segT0 = new List<float>(path.Count);
            var segT1 = new List<float>(path.Count);

            float t = 0f;
            Vec2 prevDir = Vec2.Zero;
            bool hasPrev = false;

            for (int i = 0; i < path.Count - 1; i++)
            {
                Vec2 a = path[i];
                Vec2 b = path[i + 1];
                Vec2 delta = b - a;
                float len = delta.Length;
                if (len < 1e-6f) continue;

                Vec2 dir = delta / len;
                if (hasPrev && Vec2.AngleDegrees(prevDir, dir) > turnThreshold)
                    t += turnCost;

                float dur = len / speed;
                segStarts.Add(a);
                segEnds.Add(b);
                segT0.Add(t);
                segT1.Add(t + dur);

                t += dur;
                prevDir = dir;
                hasPrev = true;
            }

            if (segStarts.Count == 0)
                return samples;

            float totalTime = segT1[segT1.Count - 1];
            for (float cur = 0f; cur <= totalTime + 1e-5f; cur += dt)
            {
                Vec2 pos = segEnds[segEnds.Count - 1];
                for (int s = 0; s < segStarts.Count; s++)
                {
                    if (cur <= segT1[s])
                    {
                        if (cur <= segT0[s])
                        {
                            pos = segStarts[s];
                        }
                        else
                        {
                            float u = (cur - segT0[s]) / (segT1[s] - segT0[s]);
                            pos = segStarts[s] + (segEnds[s] - segStarts[s]) * u;
                        }
                        break;
                    }
                }
                samples.Add(pos);
            }

            return samples;
        }
    }
}
