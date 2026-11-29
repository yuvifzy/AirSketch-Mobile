using System;
using System.Collections.Generic;
using AirSketch.Sim.Core;

namespace AirSketch.Sim.Pathing
{
    /// <summary>
    /// Ramer-Douglas-Peucker polyline simplifier (Blueprint §5.3 / §8.4).
    /// </summary>
    public static class PathSimplifier
    {
        /// <summary>Default RDP tolerance in map cells (Blueprint §5.3).</summary>
        public const float DefaultTolerance = 0.5f;

        /// <summary>
        /// Simplifies <paramref name="path"/> using Ramer-Douglas-Peucker with perpendicular
        /// distance <paramref name="tolerance"/> (cells). Preserves start and end points.
        /// </summary>
        public static List<Vec2> Rdp(IReadOnlyList<Vec2> path, float tolerance = DefaultTolerance)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));

            int n = path.Count;
            if (n == 0)
                return new List<Vec2>();

            if (n <= 2)
            {
                var copy = new List<Vec2>(n);
                for (int i = 0; i < n; i++)
                    copy.Add(path[i]);
                return copy;
            }

            var keep = new bool[n];
            keep[0] = true;
            keep[n - 1] = true;

            // Iterative stack of (start, end) index pairs avoids recursion overflow on long strokes.
            var stack = new int[n * 2];
            int sp = 0;
            stack[sp++] = 0;
            stack[sp++] = n - 1;

            float tolSq = tolerance * tolerance;

            while (sp > 0)
            {
                int end = stack[--sp];
                int start = stack[--sp];

                if (end - start <= 1)
                    continue;

                Vec2 a = path[start];
                Vec2 b = path[end];

                int maxIdx = -1;
                float maxDistSq = -1f;

                for (int i = start + 1; i < end; i++)
                {
                    float dSq = PerpendicularDistanceSq(path[i], a, b);
                    if (dSq > maxDistSq)
                    {
                        maxDistSq = dSq;
                        maxIdx = i;
                    }
                }

                if (maxIdx >= 0 && maxDistSq > tolSq)
                {
                    keep[maxIdx] = true;
                    stack[sp++] = start;
                    stack[sp++] = maxIdx;
                    stack[sp++] = maxIdx;
                    stack[sp++] = end;
                }
            }

            var result = new List<Vec2>(n);
            for (int i = 0; i < n; i++)
            {
                if (keep[i])
                    result.Add(path[i]);
            }

            return result;
        }

        private static float PerpendicularDistanceSq(Vec2 p, Vec2 a, Vec2 b)
        {
            float abx = b.X - a.X;
            float aby = b.Y - a.Y;
            float lenSq = abx * abx + aby * aby;
            if (lenSq < 1e-12f)
            {
                float dx = p.X - a.X;
                float dy = p.Y - a.Y;
                return dx * dx + dy * dy;
            }

            float t = ((p.X - a.X) * abx + (p.Y - a.Y) * aby) / lenSq;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;

            float cx = a.X + t * abx - p.X;
            float cy = a.Y + t * aby - p.Y;
            return cx * cx + cy * cy;
        }
    }
}
