using System;
using System.Runtime.CompilerServices;

namespace AirSketch.Sim.Core
{
    /// <summary>
    /// Immutable 2-D vector using cells as the unit. No UnityEngine dependency.
    /// </summary>
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public readonly float X;
        public readonly float Y;

        public Vec2(float x, float y) { X = x; Y = y; }

        // ── Arithmetic ────────────────────────────────────────────────────────
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec2 operator *(Vec2 v, float s) => new Vec2(v.X * s, v.Y * s);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec2 operator *(float s, Vec2 v) => new Vec2(v.X * s, v.Y * s);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec2 operator /(Vec2 v, float s) => new Vec2(v.X / s, v.Y / s);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec2 operator -(Vec2 v) => new Vec2(-v.X, -v.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator ==(Vec2 a, Vec2 b) => a.X == b.X && a.Y == b.Y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator !=(Vec2 a, Vec2 b) => !(a == b);

        // ── Geometric operations ──────────────────────────────────────────────

        /// <summary>Dot product of two vectors.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;

        /// <summary>Euclidean length.</summary>
        public float Length => MathF.Sqrt(X * X + Y * Y);

        /// <summary>Squared length (avoids sqrt).</summary>
        public float LengthSq => X * X + Y * Y;

        /// <summary>Unit vector in the same direction. Returns Vec2.Zero if length is zero.</summary>
        public Vec2 Normalized
        {
            get
            {
                float len = Length;
                return len < 1e-10f ? Zero : new Vec2(X / len, Y / len);
            }
        }

        /// <summary>Euclidean distance between two points.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;

        /// <summary>
        /// Angle between two vectors in degrees [0, 180].
        /// Returns 0 if either vector is zero-length.
        /// </summary>
        public static float AngleDegrees(Vec2 a, Vec2 b)
        {
            float lenA = a.Length;
            float lenB = b.Length;
            if (lenA < 1e-10f || lenB < 1e-10f) return 0f;

            float cosTheta = Dot(a, b) / (lenA * lenB);
            // clamp to [-1, 1] to guard against floating-point overshoot
            cosTheta = cosTheta < -1f ? -1f : cosTheta > 1f ? 1f : cosTheta;
            return MathF.Acos(cosTheta) * (180f / MathF.PI);
        }

        /// <summary>
        /// Turn angle (degrees) at a polyline vertex: the supplement of the angle
        /// between the incoming direction and the outgoing direction.
        /// <c>prev → curr → next</c> → returns angle in [0, 180].
        /// </summary>
        public static float TurnAngleDegrees(Vec2 prev, Vec2 curr, Vec2 next)
        {
            Vec2 incoming = (curr - prev).Normalized;
            Vec2 outgoing = (next - curr).Normalized;
            return AngleDegrees(incoming, outgoing);
        }

        // ── Constants ─────────────────────────────────────────────────────────
        public static readonly Vec2 Zero  = new Vec2(0f, 0f);
        public static readonly Vec2 One   = new Vec2(1f, 1f);
        public static readonly Vec2 Right = new Vec2(1f, 0f);
        public static readonly Vec2 Up    = new Vec2(0f, 1f);

        // ── IEquatable / Object overrides ─────────────────────────────────────
        public bool Equals(Vec2 other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is Vec2 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(X, Y);
        public override string ToString() => $"({X:F4}, {Y:F4})";
    }
}
