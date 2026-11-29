using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;

namespace AirSketch.Sim.Scoring
{
    public enum LivePathBand
    {
        Efficient,
        Costly,
        Failing
    }

    public enum WarningKind
    {
        Collision,
        ZoneEdge,
        NearMiss,
        LowBattery
    }

    public readonly struct WarningPoint
    {
        public readonly WarningKind Kind;
        public readonly Vec2 Position;

        public WarningPoint(WarningKind kind, Vec2 position)
        {
            Kind = kind;
            Position = position;
        }
    }

    /// <summary>
    /// Pure C# live drawing evaluator using the same Sim rules (HazardGrid, PhysicsConfig,
    /// PathMetrics) with preallocated warning storage and zero per-frame allocations.
    /// </summary>
    public sealed class LiveFeedback
    {
        private readonly List<WarningPoint> _warnings;
        private readonly List<LivePathBand> _segmentBands;

        public IReadOnlyList<WarningPoint> Warnings => _warnings;
        public IReadOnlyList<LivePathBand> SegmentBands => _segmentBands;
        public LivePathBand Band { get; private set; }
        public float EstimatedEnergy { get; private set; }
        public float BatteryRemainingFraction { get; private set; }
        public bool HasCollision { get; private set; }
        public bool HasNearMiss { get; private set; }
        public bool LowBattery { get; private set; }

        public LiveFeedback(int initialWarningCapacity = 32, int initialSegmentCapacity = 128)
        {
            _warnings = new List<WarningPoint>(initialWarningCapacity);
            _segmentBands = new List<LivePathBand>(initialSegmentCapacity);
        }

        public void Clear()
        {
            _warnings.Clear();
            _segmentBands.Clear();
            Band = LivePathBand.Efficient;
            EstimatedEnergy = 0f;
            BatteryRemainingFraction = 1f;
            HasCollision = false;
            HasNearMiss = false;
            LowBattery = false;
        }

        public void Evaluate(
            IReadOnlyList<Vec2> polyline,
            HazardGrid grid,
            PhysicsConfig physics,
            Vec2 windDirection,
            PhysicsConfig.WeatherPreset weather,
            float batteryCapacity,
            float referenceEnergy)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            if (physics == null) throw new ArgumentNullException(nameof(physics));

            _warnings.Clear();
            _segmentBands.Clear();
            HasCollision = false;
            HasNearMiss = false;
            LowBattery = false;

            if (polyline == null || polyline.Count < 2)
            {
                EstimatedEnergy = 0f;
                BatteryRemainingFraction = 1f;
                Band = LivePathBand.Efficient;
                return;
            }

            PathMetrics metrics = PathMetrics.Measure(polyline, physics, windDirection, weather);
            EstimatedEnergy = metrics.Energy;
            BatteryRemainingFraction = batteryCapacity > 0f
                ? MathF.Max(0f, 1f - metrics.Energy / batteryCapacity)
                : 0f;

            bool batteryExceeded = batteryCapacity > 0f && metrics.Energy >= batteryCapacity;
            LowBattery = BatteryRemainingFraction < 0.25f;

            Vec2 windUnit = windDirection.LengthSq > 1e-10f ? windDirection.Normalized : Vec2.Zero;
            float nearRange = physics.DroneRadius + physics.NearMissSafeMargin;
            bool hasPrevDir = false;
            Vec2 prevDir = Vec2.Zero;

            for (int i = 0; i < polyline.Count - 1; i++)
            {
                Vec2 a = polyline[i];
                Vec2 b = polyline[i + 1];
                Vec2 delta = b - a;
                float d = delta.Length;
                if (d < 1e-6f)
                {
                    _segmentBands.Add(LivePathBand.Efficient);
                    continue;
                }

                Vec2 dir = delta / d;
                float segE = PathMetrics.SegmentEnergy(
                    dir, d, physics, windUnit, weather.WindStrength, weather.EnergyMultiplier);

                if (hasPrevDir)
                {
                    float turnDeg = Vec2.AngleDegrees(prevDir, dir);
                    if (turnDeg > physics.TurnThresholdDeg)
                        segE += physics.TurnEnergy(turnDeg);
                }

                prevDir = dir;
                hasPrevDir = true;

                Vec2 mid = (a + b) * 0.5f;
                float baseE = physics.EnergyPerCell * d;
                float densityRatio = baseE > 1e-6f ? segE / baseE : 1f;

                bool hit = grid.SegmentIntersectsHazard(a, b, physics.DroneRadius);
                float nearestDist = grid.DistanceToNearestHazard(mid);
                bool nearHazard = !hit && nearestDist < nearRange;

                if (hit)
                {
                    HasCollision = true;
                    _warnings.Add(new WarningPoint(WarningKind.Collision, mid));
                    _segmentBands.Add(LivePathBand.Failing);
                }
                else if (nearHazard)
                {
                    HasNearMiss = true;
                    WarningKind kind = grid.HazardKindAt(mid) == HazardKind.NoFlyZone
                        ? WarningKind.ZoneEdge
                        : WarningKind.NearMiss;
                    _warnings.Add(new WarningPoint(kind, mid));
                    _segmentBands.Add(LivePathBand.Failing); // hazard proximity forces red
                }
                else if (densityRatio < 1.15f)
                {
                    _segmentBands.Add(LivePathBand.Efficient);
                }
                else if (densityRatio < 1.50f)
                {
                    _segmentBands.Add(LivePathBand.Costly);
                }
                else
                {
                    _segmentBands.Add(LivePathBand.Failing);
                }
            }

            if (LowBattery)
                _warnings.Add(new WarningPoint(WarningKind.LowBattery, polyline[polyline.Count - 1]));

            if (HasCollision || batteryExceeded)
                Band = LivePathBand.Failing;
            else if (HasNearMiss || LowBattery || (referenceEnergy > 0f && metrics.Energy > referenceEnergy * 1.25f))
                Band = LivePathBand.Costly;
            else
                Band = LivePathBand.Efficient;
        }
    }
}
