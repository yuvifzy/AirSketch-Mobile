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

        public IReadOnlyList<WarningPoint> Warnings => _warnings;
        public LivePathBand Band { get; private set; }
        public float EstimatedEnergy { get; private set; }
        public float BatteryRemainingFraction { get; private set; }
        public bool HasCollision { get; private set; }
        public bool HasNearMiss { get; private set; }
        public bool LowBattery { get; private set; }

        public LiveFeedback(int initialWarningCapacity = 32)
        {
            _warnings = new List<WarningPoint>(initialWarningCapacity);
        }

        public void Clear()
        {
            _warnings.Clear();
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

            float nearRange = physics.DroneRadius + physics.NearMissSafeMargin;
            for (int i = 0; i < polyline.Count - 1; i++)
            {
                Vec2 a = polyline[i];
                Vec2 b = polyline[i + 1];
                Vec2 mid = (a + b) * 0.5f;

                if (grid.SegmentIntersectsHazard(a, b, physics.DroneRadius))
                {
                    HasCollision = true;
                    _warnings.Add(new WarningPoint(WarningKind.Collision, mid));
                }
                else if (grid.DistanceToNearestHazard(mid) < nearRange)
                {
                    HasNearMiss = true;
                    _warnings.Add(new WarningPoint(WarningKind.NearMiss, mid));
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
