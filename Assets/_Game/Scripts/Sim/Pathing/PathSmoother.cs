using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;

namespace AirSketch.Sim.Pathing
{
    /// <summary>
    /// Greedy line-of-sight (string-pulling) path smoother using HazardGrid.
    /// </summary>
    public static class PathSmoother
    {
        /// <summary>
        /// Removes redundant intermediate waypoints from <paramref name="path"/> whenever
        /// a straight segment between two non-adjacent waypoints is clear of hazards
        /// within <paramref name="safetyMargin"/>.
        /// </summary>
        public static List<Vec2> StringPull(
            IReadOnlyList<Vec2> path,
            HazardGrid grid,
            float safetyMargin = 0.4f)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (grid == null) throw new ArgumentNullException(nameof(grid));

            int n = path.Count;
            var result = new List<Vec2>(n);
            if (n == 0)
                return result;

            result.Add(path[0]);
            if (n == 1)
                return result;

            int anchor = 0;
            while (anchor < n - 1)
            {
                int next = anchor + 1;
                for (int j = n - 1; j > anchor + 1; j--)
                {
                    if (!grid.SegmentIntersectsHazard(path[anchor], path[j], safetyMargin))
                    {
                        next = j;
                        break;
                    }
                }

                result.Add(path[next]);
                anchor = next;
            }

            return result;
        }
    }
}
