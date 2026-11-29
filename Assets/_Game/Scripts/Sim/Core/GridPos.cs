using System;
using System.Runtime.CompilerServices;

namespace AirSketch.Sim.Core
{
    /// <summary>
    /// Integer grid coordinate. Column = X, Row = Y.
    /// All map cell addressing uses GridPos; floating-point positions use Vec2.
    /// </summary>
    public readonly struct GridPos : IEquatable<GridPos>
    {
        public readonly int X;  // column
        public readonly int Y;  // row

        public GridPos(int x, int y) { X = x; Y = y; }

        // ── Arithmetic ────────────────────────────────────────────────────────
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static GridPos operator +(GridPos a, GridPos b) => new GridPos(a.X + b.X, a.Y + b.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static GridPos operator -(GridPos a, GridPos b) => new GridPos(a.X - b.X, a.Y - b.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator ==(GridPos a, GridPos b) => a.X == b.X && a.Y == b.Y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator !=(GridPos a, GridPos b) => !(a == b);

        // ── Conversions ───────────────────────────────────────────────────────

        /// <summary>Centre of this cell as a floating-point world position (cells).</summary>
        public Vec2 Centre => new Vec2(X + 0.5f, Y + 0.5f);

        /// <summary>Top-left corner of this cell as a world position.</summary>
        public Vec2 Origin => new Vec2(X, Y);

        /// <summary>Manhattan distance between two grid positions.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ManhattanDistance(GridPos a, GridPos b) =>
            Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

        /// <summary>Chebyshev (8-directional) distance.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ChebyshevDistance(GridPos a, GridPos b) =>
            Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

        // ── IEquatable / Object overrides ─────────────────────────────────────
        public bool Equals(GridPos other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is GridPos g && Equals(g);
        public override int GetHashCode() => HashCode.Combine(X, Y);
        public override string ToString() => $"[{X},{Y}]";
    }
}
