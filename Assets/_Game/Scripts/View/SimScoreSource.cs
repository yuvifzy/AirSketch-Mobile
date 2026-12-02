using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;

namespace AirSketch.View
{
    /// <summary>
    /// Exact-Sim implementation of <see cref="IScoreSource"/> using preallocated buffers
    /// and <see cref="PathMetrics"/> / <see cref="CostFunction"/> (zero LINQ).
    /// </summary>
    public sealed class SimScoreSource : IScoreSource
    {
        private readonly CityData _city;
        private readonly HazardGrid _grid;
        private readonly ReferenceMetrics _refs;
        private readonly PhysicsConfig _physics;
        private readonly PhysicsConfig.WeatherPreset _weather;
        private readonly ScoreConfig _scoreConfig;
        private readonly float _batteryMargin;

        private readonly SimResult[] _simResults;
        private readonly DroneReferenceMetrics[] _refArray;

        public bool IsMachineLearning => false;

        public SimScoreSource(
            CityData city,
            ReferenceMetrics refs,
            float batteryMargin,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            ScoreConfig scoreConfig)
        {
            _city = city ?? throw new ArgumentNullException(nameof(city));
            _refs = refs ?? throw new ArgumentNullException(nameof(refs));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _weather = weather;
            _scoreConfig = scoreConfig ?? throw new ArgumentNullException(nameof(scoreConfig));
            _batteryMargin = batteryMargin;
            _grid = new HazardGrid(city);

            int n = refs.Count;
            _simResults = new SimResult[n];
            _refArray = new DroneReferenceMetrics[n];
            for (int i = 0; i < n; i++)
                _refArray[i] = refs[i];
        }

        public bool TryEstimateScore(
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            float[] launchDelays,
            out float efficiency,
            out float failRisk,
            bool forceInference = false)
        {
            efficiency = 0f;
            failRisk = 0f;

            if (paths == null || paths.Count != _refArray.Length)
                return false;

            bool anyValid = false;
            int nearMisses = 0;
            bool anyFail = false;
            float nearRange = _physics.DroneRadius + _physics.NearMissSafeMargin;

            for (int i = 0; i < paths.Count; i++)
            {
                IReadOnlyList<Vec2> poly = paths[i];
                if (poly == null || poly.Count < 2)
                {
                    _simResults[i] = new SimResult(
                        _refArray[i].Length, _refArray[i].Time, _refArray[i].Turns, _refArray[i].Energy,
                        DroneStatus.Arrived, FailReason.None);
                    continue;
                }

                anyValid = true;
                PathMetrics m = PathMetrics.Measure(poly, _physics, _city.WindDirection, _weather);
                float cap = _batteryMargin * _refArray[i].Energy;
                bool failed = m.Energy >= cap;

                for (int s = 0; s < poly.Count - 1; s++)
                {
                    if (_grid.SegmentIntersectsHazard(poly[s], poly[s + 1], _physics.DroneRadius))
                    {
                        failed = true;
                        break;
                    }
                    Vec2 mid = (poly[s] + poly[s + 1]) * 0.5f;
                    if (_grid.DistanceToNearestHazard(mid) < nearRange)
                        nearMisses++;
                }

                if (failed) anyFail = true;
                _simResults[i] = new SimResult(
                    m.Length, m.Time, m.Turns, m.Energy,
                    failed ? DroneStatus.Failed : DroneStatus.Arrived,
                    failed ? FailReason.BuildingCollision : FailReason.None);
            }

            if (!anyValid)
                return false;

            ScoreResult score = CostFunction.Evaluate(_simResults, _refArray, nearMisses, 0f, _scoreConfig);
            efficiency = score.Efficiency;
            failRisk = anyFail ? 1f : (nearMisses > 0 ? 0.35f : 0f);
            return true;
        }
    }
}
