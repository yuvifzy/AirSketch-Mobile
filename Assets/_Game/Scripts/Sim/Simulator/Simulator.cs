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
        private const float PathSampleStep = 0.5f;

        private readonly CityData _city;
        private readonly HazardGrid _grid;
        private readonly PhysicsConfig _physics;
        private readonly Vec2 _windUnit;
        private readonly float _windStrength;
        private readonly float _weatherMultiplier;
        private readonly Vec2 _driftWindUnit;
        private readonly float _driftWindSpeed;
        private readonly float _gustAmplitude;
        private readonly float _gustPeriod;
        private readonly DroneState[] _drones;
        private readonly SimResult[] _results;
        private readonly List<SimEvent> _events;
        private readonly bool[] _pairInNearMiss;
        private readonly bool[][] _pathCongested;

        private int _totalFlightSteps;
        private int _congestedSteps;

        public IReadOnlyList<DroneState> Drones => _drones;
        public IReadOnlyList<SimEvent> Events => _events;
        public float ElapsedTime { get; private set; }
        public int NearMissCount { get; private set; }
        public float CongestionIndex => _totalFlightSteps > 0 ? (float)_congestedSteps / _totalFlightSteps : 0f;

        public Simulator(
            CityData city,
            IReadOnlyList<IReadOnlyList<Vec2>> polylines,
            IReadOnlyList<float> batteryCapacities,
            IReadOnlyList<float> launchDelays,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather)
            : this(city, polylines, batteryCapacities, launchDelays, physics,
                   weather.WindStrength, weather.EnergyMultiplier,
                   weather.WindSpeed, weather.WindDirection,
                   weather.GustAmplitude, weather.GustPeriod)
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
            : this(city, polylines, batteryCapacities, launchDelays, physics,
                   windStrength, weatherMultiplier, 0f, Vec2.Zero, 0f, 0f)
        {
        }

        private Simulator(
            CityData city,
            IReadOnlyList<IReadOnlyList<Vec2>> polylines,
            IReadOnlyList<float> batteryCapacities,
            IReadOnlyList<float> launchDelays,
            PhysicsConfig physics,
            float windStrength,
            float weatherMultiplier,
            float driftWindSpeed,
            Vec2 driftWindDirection,
            float gustAmplitude,
            float gustPeriod)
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

            _city = city;
            _grid = new HazardGrid(city);
            _physics = physics;
            _windUnit = city.WindDirection.LengthSq > 1e-10f
                ? city.WindDirection.Normalized
                : Vec2.Zero;
            _windStrength = windStrength;
            _weatherMultiplier = weatherMultiplier;
            _driftWindUnit = driftWindDirection.LengthSq > 1e-10f
                ? driftWindDirection.Normalized
                : Vec2.Zero;
            _driftWindSpeed = driftWindSpeed;
            _gustAmplitude = gustAmplitude;
            _gustPeriod = gustPeriod;

            _drones = new DroneState[count];
            _results = new SimResult[count];
            _events = new List<SimEvent>(256);
            _pairInNearMiss = new bool[count * count];

            for (int i = 0; i < count; i++)
            {
                float delay = launchDelays != null ? launchDelays[i] : 0f;
                var gustRng = new Rng((ulong)(uint)city.Seed, (ulong)i);
                float gustPhase = gustPeriod > 0f ? gustRng.NextFloat(0f, gustPeriod) : 0f;
                _drones[i] = new DroneState(polylines[i], batteryCapacities[i], delay, gustPhase);
            }

            _pathCongested = PrecomputePathProximityCongestion(_drones, _physics);
        }

        /// <summary>
        /// Advance all drones by one fixed timestep (<see cref="FixedDt"/>).
        /// Returns true if any drone is still Waiting or Flying.
        /// </summary>
        public bool Step()
        {
            ElapsedTime += FixedDt;

            for (int i = 0; i < _drones.Length; i++)
                StepDrone(i, _drones[i], FixedDt);

            EvaluateHazardsAndPairs();
            EvaluateCongestion();

            bool anyActive = false;
            for (int i = 0; i < _drones.Length; i++)
            {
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
                d.FailReason,
                d.MaxDrift);
        }

        private void StepDrone(int droneId, DroneState d, float dt)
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
                    _events.Add(new SimEvent(SimEventKind.Arrived, ElapsedTime, d.Position, droneId));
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
                    DroneState.Segment pausedSegment = d.Segments[d.SegIndex];
                    UpdatePositionWithDrift(
                        d,
                        pausedSegment,
                        pausedSegment.Start + pausedSegment.Dir * d.SegProgress,
                        pause);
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
                UpdatePositionWithDrift(
                    d,
                    seg,
                    seg.Start + seg.Dir * d.SegProgress,
                    moveDt);
                d.Heading = seg.Dir;

                UpdateBattery(d);

                bool segDone = d.SegProgress >= seg.Length - 1e-6f;
                bool isLastSeg = d.SegIndex == d.Segments.Length - 1;

                if (d.EnergyUsed >= d.BatteryCapacity && !(segDone && isLastSeg && d.EnergyUsed <= d.BatteryCapacity + 1e-5f))
                {
                    FailDrone(droneId, d, FailReason.BatteryDepleted, SimEventKind.BatteryDepleted);
                    d.BatteryFraction = 0f;
                    return;
                }

                if (segDone)
                {
                    d.Position = seg.End + d.DriftOffset;
                    if (isLastSeg)
                    {
                        d.Status = DroneStatus.Arrived;
                        _events.Add(new SimEvent(SimEventKind.Arrived, ElapsedTime, d.Position, droneId));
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
                            FailDrone(droneId, d, FailReason.BatteryDepleted, SimEventKind.BatteryDepleted);
                            d.BatteryFraction = 0f;
                            return;
                        }

                        d.TurnPauseRemaining = _physics.TurnTimeCost;
                    }
                }
            }
        }

        private void UpdatePositionWithDrift(
            DroneState drone,
            DroneState.Segment segment,
            Vec2 pathPosition,
            float dt)
        {
            if (dt <= 0f || _driftWindSpeed <= 0f && _gustAmplitude <= 0f || _driftWindUnit == Vec2.Zero)
            {
                drone.Position = pathPosition;
                return;
            }

            Vec2 lateral = new Vec2(-segment.Dir.Y, segment.Dir.X);
            float gust = 0f;
            if (_gustAmplitude > 0f && _gustPeriod > 0f)
            {
                float phase = 2f * MathF.PI * ((ElapsedTime + drone.GustPhase) / _gustPeriod);
                gust = _gustAmplitude * MathF.Sin(phase);
            }

            float lateralSpeed = Vec2.Dot(_driftWindUnit, lateral) * (_driftWindSpeed + gust);
            drone.DriftOffset += lateral * (lateralSpeed * dt);
            float correction = MathF.Exp(-_physics.WindPathCorrectionGain * dt);
            drone.DriftOffset *= correction;
            drone.Position = pathPosition + drone.DriftOffset;

            if (drone.DriftOffset.Length > drone.MaxDrift)
            {
                float drift = DistanceToDrawnPath(drone, drone.Position);
                if (drift > drone.MaxDrift)
                    drone.MaxDrift = drift;
            }
        }

        private static float DistanceToDrawnPath(DroneState drone, Vec2 position)
        {
            float minDistanceSq = float.MaxValue;
            for (int i = 0; i < drone.Segments.Length; i++)
            {
                DroneState.Segment segment = drone.Segments[i];
                float projection = Vec2.Dot(position - segment.Start, segment.Dir);
                if (projection < 0f) projection = 0f;
                if (projection > segment.Length) projection = segment.Length;

                Vec2 closestPoint = segment.Start + segment.Dir * projection;
                float distanceSq = (position - closestPoint).LengthSq;
                if (distanceSq < minDistanceSq)
                    minDistanceSq = distanceSq;
            }

            return minDistanceSq < float.MaxValue ? MathF.Sqrt(minDistanceSq) : 0f;
        }

        private void EvaluateHazardsAndPairs()
        {
            float nearMargin = _physics.DroneRadius + _physics.NearMissSafeMargin;
            float droneColDistSq = (2f * _physics.DroneRadius) * (2f * _physics.DroneRadius);
            float droneSepSq = _physics.DroneSeparation * _physics.DroneSeparation;

            for (int i = 0; i < _drones.Length; i++)
            {
                DroneState d = _drones[i];
                if (d.Status != DroneStatus.Flying)
                    continue;

                if (_grid.IsBlocked(d.Position, _physics.DroneRadius))
                {
                    FailReason reason = ClassifyStaticCollision(d.Position);
                    SimEventKind evKind = reason == FailReason.NoFlyZone
                        ? SimEventKind.NoFlyZone
                        : SimEventKind.BuildingCollision;
                    FailDrone(i, d, reason, evKind);
                    continue;
                }

                float distToHazard = _grid.DistanceToNearestHazard(d.Position);
                if (distToHazard < nearMargin)
                {
                    if (!d.InHazardNearMiss)
                    {
                        d.InHazardNearMiss = true;
                        NearMissCount++;
                        _events.Add(new SimEvent(SimEventKind.NearMissHazard, ElapsedTime, d.Position, i));
                    }
                }
                else
                {
                    d.InHazardNearMiss = false;
                }
            }

            int n = _drones.Length;
            for (int i = 0; i < n; i++)
            {
                DroneState a = _drones[i];
                if (a.Status != DroneStatus.Flying) continue;

                for (int j = i + 1; j < n; j++)
                {
                    DroneState b = _drones[j];
                    if (b.Status != DroneStatus.Flying) continue;

                    float distSq = (a.Position - b.Position).LengthSq;
                    if (distSq < droneColDistSq)
                    {
                        FailDrone(i, a, FailReason.DroneCollision, SimEventKind.DroneCollision);
                        FailDrone(j, b, FailReason.DroneCollision, SimEventKind.DroneCollision);
                        break;
                    }

                    int pairIdx = i * n + j;
                    if (distSq < droneSepSq)
                    {
                        if (!_pairInNearMiss[pairIdx])
                        {
                            _pairInNearMiss[pairIdx] = true;
                            NearMissCount++;
                            _events.Add(new SimEvent(SimEventKind.NearMissDrone, ElapsedTime, a.Position, i));
                        }
                    }
                    else
                    {
                        _pairInNearMiss[pairIdx] = false;
                    }
                }
            }
        }

        private void EvaluateCongestion()
        {
            int flyingCount = 0;
            for (int i = 0; i < _drones.Length; i++)
            {
                if (_drones[i].Status == DroneStatus.Flying)
                    flyingCount++;
            }

            if (flyingCount == 0)
                return;

            _totalFlightSteps++;
            if (_drones.Length < 2)
                return;

            bool congested = false;
            int blockSize = _physics.CongestionBlockSize;

            // (a) >= 2 flying drones in the same 8x8-cell block
            for (int i = 0; i < _drones.Length && !congested; i++)
            {
                DroneState a = _drones[i];
                if (a.Status != DroneStatus.Flying) continue;

                int sampleIdx = (int)(a.DistanceTravelled / PathSampleStep);
                bool[] samples = _pathCongested[i];
                if (sampleIdx >= 0 && sampleIdx < samples.Length && samples[sampleIdx])
                {
                    congested = true;
                    break;
                }

                int ax = (int)MathF.Floor(a.Position.X / blockSize);
                int ay = (int)MathF.Floor(a.Position.Y / blockSize);

                int inSameBlock = 1;
                for (int j = i + 1; j < _drones.Length; j++)
                {
                    DroneState b = _drones[j];
                    if (b.Status != DroneStatus.Flying) continue;

                    int bx = (int)MathF.Floor(b.Position.X / blockSize);
                    int by = (int)MathF.Floor(b.Position.Y / blockSize);
                    if (ax == bx && ay == by)
                    {
                        inSameBlock++;
                        if (inSameBlock >= _physics.CongestionDroneCount)
                        {
                            congested = true;
                            break;
                        }
                    }
                }
            }

            if (congested)
                _congestedSteps++;
        }

        private void FailDrone(int droneId, DroneState d, FailReason reason, SimEventKind eventKind)
        {
            d.Status = DroneStatus.Failed;
            d.FailReason = reason;
            _events.Add(new SimEvent(eventKind, ElapsedTime, d.Position, droneId));
        }

        private FailReason ClassifyStaticCollision(Vec2 pos)
        {
            HazardKind kind = _grid.HazardKindAt(pos);
            if (kind == HazardKind.NoFlyZone) return FailReason.NoFlyZone;
            if (kind == HazardKind.Building) return FailReason.BuildingCollision;

            float rSq = _physics.DroneRadius * _physics.DroneRadius;
            if (_city.Zones != null)
            {
                for (int i = 0; i < _city.Zones.Count; i++)
                {
                    NoFlyZone z = _city.Zones[i];
                    if (z.IsCircle)
                    {
                        float sum = z.Radius + _physics.DroneRadius;
                        if ((pos - z.Center).LengthSq <= sum * sum)
                            return FailReason.NoFlyZone;
                    }
                    else if (PointDistSqToRect(pos, z.Rect.Min, z.Rect.Max) <= rSq)
                    {
                        return FailReason.NoFlyZone;
                    }
                }
            }

            return FailReason.BuildingCollision;
        }

        private static float PointDistSqToRect(Vec2 p, Vec2 min, Vec2 max)
        {
            float dx = p.X < min.X ? min.X - p.X : p.X > max.X ? p.X - max.X : 0f;
            float dy = p.Y < min.Y ? min.Y - p.Y : p.Y > max.Y ? p.Y - max.Y : 0f;
            return dx * dx + dy * dy;
        }

        private static bool[][] PrecomputePathProximityCongestion(DroneState[] drones, PhysicsConfig physics)
        {
            int n = drones.Length;
            var result = new bool[n][];
            if (n < 2)
                return result;

            var sampledPts = new Vec2[n][];
            for (int i = 0; i < n; i++)
            {
                sampledPts[i] = SamplePolyline(drones[i]);
                result[i] = new bool[sampledPts[i].Length];
            }

            float proxSq = physics.CongestionPathProximity * physics.CongestionPathProximity;
            int minRunSamples = (int)MathF.Ceiling(physics.CongestionRunLength / PathSampleStep);

            for (int i = 0; i < n; i++)
            {
                Vec2[] ptsI = sampledPts[i];
                int run = 0;
                for (int s = 0; s < ptsI.Length; s++)
                {
                    bool nearOther = false;
                    for (int j = 0; j < n && !nearOther; j++)
                    {
                        if (i == j) continue;
                        Vec2[] ptsJ = sampledPts[j];
                        for (int k = 0; k < ptsJ.Length; k++)
                        {
                            if ((ptsI[s] - ptsJ[k]).LengthSq <= proxSq)
                            {
                                nearOther = true;
                                break;
                            }
                        }
                    }

                    if (nearOther)
                    {
                        run++;
                        if (run >= minRunSamples)
                        {
                            for (int back = s - run + 1; back <= s; back++)
                                result[i][back] = true;
                        }
                    }
                    else
                    {
                        run = 0;
                    }
                }
            }

            return result;
        }

        private static Vec2[] SamplePolyline(DroneState d)
        {
            float totalLen = 0f;
            for (int i = 0; i < d.Segments.Length; i++)
                totalLen += d.Segments[i].Length;

            int count = (int)MathF.Floor(totalLen / PathSampleStep) + 1;
            var pts = new Vec2[count];
            int segIdx = 0;
            float segStartDist = 0f;

            for (int s = 0; s < count; s++)
            {
                float target = s * PathSampleStep;
                while (segIdx < d.Segments.Length - 1 && target > segStartDist + d.Segments[segIdx].Length)
                {
                    segStartDist += d.Segments[segIdx].Length;
                    segIdx++;
                }

                if (d.Segments.Length == 0)
                {
                    pts[s] = d.Polyline[0];
                }
                else
                {
                    DroneState.Segment seg = d.Segments[segIdx];
                    float local = target - segStartDist;
                    if (local > seg.Length) local = seg.Length;
                    pts[s] = seg.Start + seg.Dir * local;
                }
            }

            return pts;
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
