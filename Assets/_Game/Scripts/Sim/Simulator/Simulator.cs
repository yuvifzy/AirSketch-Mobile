using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;

namespace AirSketch.Sim.Simulator
{
    /// <summary>
    /// Deterministic fixed-timestep (dt = 0.02 s) drone flight simulator.
    /// Zero allocations per step.
    /// </summary>
    public sealed class Simulator
    {
        public const float FixedDt = 0.02f;
        private const int MaxStepsSafety = 100_000;

        private readonly PhysicsConfig _physics;
        private readonly Vec2 _windUnit;
        private readonly float _windStrength;
        private readonly float _weatherMultiplier;
        private readonly DroneState[] _drones;
        private readonly SimResult[] _results;

        public IReadOnlyList<DroneState> Drones => _drones;
        public float ElapsedTime { get; private set; }

        public Simulator(
            CityData city,
            IReadOnlyList<IReadOnlyList<Vec2>> polylines,
            IReadOnlyList<float> batteryCapacities,
            IReadOnlyList<float> launchDelays,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather)
            : this(city, polylines, batteryCapacities, launchDelays, physics,
                   weather.WindStrength, weather.EnergyMultiplier)
        {
        }

        public Simulator(
            CityData city,
            IReadOnlyList<IReadOnlyList<Vec2>> polylines,
            IReadOnlyList<float> batteryCapacities,
            IReadOnlyList<float> launchDelays,
            PhysicsConfig physics,
            float windStrength,
            float weatherMultiplier)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (polylines == null) throw new ArgumentNullException(nameof(polylines));
            if (batteryCapacities == null) throw new ArgumentNullException(nameof(batteryCapacities));
            if (physics == null) throw new ArgumentNullException(nameof(physics));

            int count = polylines.Count;
            if (batteryCapacities.Count != count)
                throw new ArgumentException("batteryCapacities length must match polylines count.", nameof(batteryCapacities));
            if (launchDelays != null && launchDelays.Count != count)
                throw new ArgumentException("launchDelays length must match polylines count.", nameof(launchDelays));

            _physics = physics;
            _windUnit = city.WindDirection.LengthSq > 1e-10f
                ? city.WindDirection.Normalized
                : Vec2.Zero;
            _windStrength = windStrength;
            _weatherMultiplier = weatherMultiplier;

            _drones = new DroneState[count];
            _results = new SimResult[count];
            for (int i = 0; i < count; i++)
            {
                float delay = launchDelays != null ? launchDelays[i] : 0f;
                _drones[i] = new DroneState(polylines[i], batteryCapacities[i], delay);
            }
        }

        /// <summary>
        /// Advance all drones by one fixed timestep (<see cref="FixedDt"/>).
        /// Returns true if any drone is still Waiting or Flying.
        /// </summary>
        public bool Step()
        {
            ElapsedTime += FixedDt;
            bool anyActive = false;

            for (int i = 0; i < _drones.Length; i++)
            {
                StepDrone(_drones[i], FixedDt);
                DroneStatus s = _drones[i].Status;
                if (s == DroneStatus.Waiting || s == DroneStatus.Flying)
                    anyActive = true;
            }

            return anyActive;
        }

        /// <summary>
        /// Step until all drones reach Arrived or Failed, and return the cached results array.
        /// </summary>
        public IReadOnlyList<SimResult> RunToCompletion()
        {
            for (int s = 0; s < MaxStepsSafety; s++)
            {
                if (!Step())
                    break;
            }

            for (int i = 0; i < _drones.Length; i++)
                _results[i] = GetResult(i);

            return _results;
        }

        public SimResult GetResult(int droneIndex)
        {
            DroneState d = _drones[droneIndex];
            return new SimResult(
                d.DistanceTravelled,
                d.AirborneTime,
                d.TurnCount,
                d.EnergyUsed,
                d.Status,
                d.FailReason);
        }

        private void StepDrone(DroneState d, float dt)
        {
            if (d.Status == DroneStatus.Arrived || d.Status == DroneStatus.Failed)
                return;

            float remDt = dt;

            if (d.Status == DroneStatus.Waiting)
            {
                d.WaitRemaining -= remDt;
                if (d.WaitRemaining > 1e-6f)
                    return;

                remDt = -d.WaitRemaining;
                d.WaitRemaining = 0f;

                if (d.Segments.Length == 0)
                {
                    d.Status = DroneStatus.Arrived;
                    return;
                }

                d.Status = DroneStatus.Flying;
                if (remDt <= 1e-7f)
                    return;
            }

            while (d.Status == DroneStatus.Flying && remDt > 1e-7f)
            {
                if (d.TurnPauseRemaining > 0f)
                {
                    float pause = remDt < d.TurnPauseRemaining ? remDt : d.TurnPauseRemaining;
                    d.TurnPauseRemaining -= pause;
                    d.AirborneTime += pause;
                    remDt -= pause;
                    continue;
                }

                DroneState.Segment seg = d.Segments[d.SegIndex];
                float segRemaining = seg.Length - d.SegProgress;
                float maxMove = _physics.CruiseSpeed * remDt;
                float move = maxMove < segRemaining ? maxMove : segRemaining;
                float moveDt = move / _physics.CruiseSpeed;

                d.SegProgress += move;
                d.DistanceTravelled += move;
                d.AirborneTime += moveDt;
                remDt -= moveDt;

                d.EnergyUsed += PathMetrics.SegmentEnergy(
                    seg.Dir, move, _physics, _windUnit, _windStrength, _weatherMultiplier);
                d.Position = seg.Start + seg.Dir * d.SegProgress;
                d.Heading = seg.Dir;

                UpdateBattery(d);

                bool segDone = d.SegProgress >= seg.Length - 1e-6f;
                bool isLastSeg = d.SegIndex == d.Segments.Length - 1;

                if (d.EnergyUsed >= d.BatteryCapacity && !(segDone && isLastSeg && d.EnergyUsed <= d.BatteryCapacity + 1e-5f))
                {
                    d.Status = DroneStatus.Failed;
                    d.FailReason = FailReason.BatteryDepleted;
                    d.BatteryFraction = 0f;
                    return;
                }

                if (segDone)
                {
                    d.Position = seg.End;
                    if (isLastSeg)
                    {
                        d.Status = DroneStatus.Arrived;
                        return;
                    }

                    d.SegIndex++;
                    d.SegProgress = 0f;

                    DroneState.Segment nextSeg = d.Segments[d.SegIndex];
                    if (nextSeg.TurnDegAtStart > _physics.TurnThresholdDeg)
                    {
                        d.TurnCount++;
                        d.EnergyUsed += _physics.TurnEnergy(nextSeg.TurnDegAtStart);
                        UpdateBattery(d);

                        if (d.EnergyUsed >= d.BatteryCapacity)
                        {
                            d.Status = DroneStatus.Failed;
                            d.FailReason = FailReason.BatteryDepleted;
                            d.BatteryFraction = 0f;
                            return;
                        }

                        d.TurnPauseRemaining = _physics.TurnTimeCost;
                    }
                }
            }
        }

        private static void UpdateBattery(DroneState d)
        {
            if (d.BatteryCapacity <= 0f)
            {
                d.BatteryFraction = 0f;
                return;
            }

            float frac = 1f - d.EnergyUsed / d.BatteryCapacity;
            d.BatteryFraction = frac > 0f ? frac : 0f;
        }
    }
}
