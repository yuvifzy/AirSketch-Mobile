using System;
using System.Collections.Generic;
using AirSketch.Sim.Core;

namespace AirSketch.Sim.Simulator
{
    /// <summary>
    /// Mutable per-drone simulation state with preallocated segment arrays (zero per-step allocations).
    /// </summary>
    public sealed class DroneState
    {
        internal readonly struct Segment
        {
            public readonly Vec2 Start;
            public readonly Vec2 End;
            public readonly Vec2 Dir;
            public readonly float Length;
            public readonly float TurnDegAtStart;

            public Segment(Vec2 start, Vec2 end, Vec2 dir, float length, float turnDegAtStart)
            {
                Start = start;
                End = end;
                Dir = dir;
                Length = length;
                TurnDegAtStart = turnDegAtStart;
            }
        }

        public readonly IReadOnlyList<Vec2> Polyline;
        public readonly float LaunchDelay;
        public readonly float BatteryCapacity;

        internal readonly Segment[] Segments;

        public float DistanceTravelled { get; internal set; }
        public Vec2 Position { get; internal set; }
        public float MaxDrift { get; internal set; }
        public Vec2 Heading { get; internal set; }
        internal Vec2 DriftOffset;
        internal float GustPhase;
        public float EnergyUsed { get; internal set; }
        public float BatteryFraction { get; internal set; }
        public float AirborneTime { get; internal set; }
        public int TurnCount { get; internal set; }
        public DroneStatus Status { get; internal set; }
        public FailReason FailReason { get; internal set; }

        internal int SegIndex;
        internal float SegProgress;
        internal float WaitRemaining;
        internal float TurnPauseRemaining;
        internal bool InHazardNearMiss;

        public DroneState(
            IReadOnlyList<Vec2> polyline,
            float batteryCapacity,
            float launchDelay,
            float gustPhase = 0f)
        {
            if (polyline == null || polyline.Count == 0)
                throw new ArgumentException("Drone polyline must have at least 1 point.", nameof(polyline));

            Polyline = polyline;
            BatteryCapacity = batteryCapacity;
            LaunchDelay = launchDelay < 0f ? 0f : launchDelay > 5f ? 5f : launchDelay;
            GustPhase = gustPhase;

            Segments = BuildSegments(polyline);
            Reset();
        }

        internal void Reset()
        {
            DistanceTravelled = 0f;
            MaxDrift = 0f;
            DriftOffset = Vec2.Zero;
            EnergyUsed = 0f;
            BatteryFraction = BatteryCapacity > 0f ? 1f : 0f;
            AirborneTime = 0f;
            TurnCount = 0;
            FailReason = FailReason.None;
            SegIndex = 0;
            SegProgress = 0f;
            TurnPauseRemaining = 0f;
            InHazardNearMiss = false;

            Position = Polyline[0];
            Heading = Segments.Length > 0 ? Segments[0].Dir : Vec2.Right;

            if (LaunchDelay > 0f)
            {
                WaitRemaining = LaunchDelay;
                Status = DroneStatus.Waiting;
            }
            else if (Segments.Length == 0)
            {
                WaitRemaining = 0f;
                Status = DroneStatus.Arrived;
            }
            else
            {
                WaitRemaining = 0f;
                Status = DroneStatus.Flying;
            }
        }

        private static Segment[] BuildSegments(IReadOnlyList<Vec2> polyline)
        {
            int max = polyline.Count - 1;
            if (max <= 0)
                return Array.Empty<Segment>();

            var temp = new Segment[max];
            int count = 0;
            Vec2 prevPoint = polyline[0];
            Vec2 prevDir = Vec2.Zero;
            bool hasPrevDir = false;

            for (int i = 1; i < polyline.Count; i++)
            {
                Vec2 curr = polyline[i];
                Vec2 delta = curr - prevPoint;
                float len = delta.Length;
                if (len < 1e-6f)
                    continue;

                Vec2 dir = delta / len;
                float turnDeg = hasPrevDir ? Vec2.AngleDegrees(prevDir, dir) : 0f;
                temp[count++] = new Segment(prevPoint, curr, dir, len, turnDeg);

                prevPoint = curr;
                prevDir = dir;
                hasPrevDir = true;
            }

            if (count == max)
                return temp;

            var trimmed = new Segment[count];
            Array.Copy(temp, trimmed, count);
            return trimmed;
        }
    }
}
