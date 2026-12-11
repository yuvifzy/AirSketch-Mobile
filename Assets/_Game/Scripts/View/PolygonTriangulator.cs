using System;
using System.Collections.Generic;
using AirSketch.Sim.City;

namespace AirSketch.View
{
    /// <summary>
    /// Plain C# ear-clipping polygon triangulator with zero UnityEngine references.
    /// Handles concave simple polygons, open or closed rings, and either winding order.
    /// </summary>
    public static class PolygonTriangulator
    {
        private const double DuplicateEpsSq = 1e-12;
        private const double AreaEps = 1e-6;
        private const double CrossEps = 1e-9;

        /// <summary>
        /// Computes the signed 2D area of a polygon ring (positive = CCW, negative = CW).
        /// </summary>
        public static double ComputeSignedArea(IReadOnlyList<RealMapPoint> ring)
        {
            if (ring == null || ring.Count < 3) return 0d;

            int count = ring.Count;
            if (count > 3 && IsSamePoint(ring[0], ring[count - 1]))
                count--;

            if (count < 3) return 0d;

            double sum = 0d;
            for (int i = 0; i < count; i++)
            {
                RealMapPoint a = ring[i];
                RealMapPoint b = ring[(i + 1) % count];
                sum += a.X * b.Y - b.X * a.Y;
            }
            return sum * 0.5d;
        }

        /// <summary>
        /// Triangulates a simple polygon ring using ear clipping.
        /// Outputs cleaned CCW vertices in <paramref name="cleanedVertices"/> and
        /// CCW triangle index triples into <paramref name="triangleIndices"/>.
        /// Returns false if the ring is degenerate or cannot be triangulated.
        /// </summary>
        public static bool TryTriangulate(
            IReadOnlyList<RealMapPoint> ring,
            List<RealMapPoint> cleanedVertices,
            List<int> triangleIndices,
            out double absArea)
        {
            cleanedVertices.Clear();
            triangleIndices.Clear();
            absArea = 0d;

            if (ring == null || ring.Count < 3)
                return false;

            int rawCount = ring.Count;
            if (rawCount > 3 && IsSamePoint(ring[0], ring[rawCount - 1]))
                rawCount--;

            for (int i = 0; i < rawCount; i++)
            {
                RealMapPoint p = ring[i];
                if (cleanedVertices.Count == 0 || !IsSamePoint(cleanedVertices[cleanedVertices.Count - 1], p))
                    cleanedVertices.Add(p);
            }

            if (cleanedVertices.Count > 1 && IsSamePoint(cleanedVertices[0], cleanedVertices[cleanedVertices.Count - 1]))
                cleanedVertices.RemoveAt(cleanedVertices.Count - 1);

            if (cleanedVertices.Count < 3)
                return false;

            double signedArea = ComputeSignedArea(cleanedVertices);
            absArea = Math.Abs(signedArea);
            if (absArea < AreaEps)
                return false;

            // Normalize to CCW so ear-clipping orientation is consistent.
            if (signedArea < 0d)
                cleanedVertices.Reverse();

            int n = cleanedVertices.Count;
            if (n == 3)
            {
                triangleIndices.Add(0);
                triangleIndices.Add(1);
                triangleIndices.Add(2);
                return true;
            }

            var remaining = new List<int>(n);
            for (int i = 0; i < n; i++)
                remaining.Add(i);

            int guard = n * n * 2;
            int cursor = 0;

            while (remaining.Count > 3 && guard-- > 0)
            {
                int remCount = remaining.Count;
                bool clipped = false;

                for (int step = 0; step < remCount; step++)
                {
                    int idx = (cursor + step) % remCount;
                    int prevIdx = remaining[(idx - 1 + remCount) % remCount];
                    int currIdx = remaining[idx];
                    int nextIdx = remaining[(idx + 1) % remCount];

                    RealMapPoint a = cleanedVertices[prevIdx];
                    RealMapPoint b = cleanedVertices[currIdx];
                    RealMapPoint c = cleanedVertices[nextIdx];

                    if (Cross(a, b, c) <= CrossEps)
                        continue;

                    if (ContainsAnyVertex(a, b, c, prevIdx, currIdx, nextIdx, remaining, cleanedVertices))
                        continue;

                    triangleIndices.Add(prevIdx);
                    triangleIndices.Add(currIdx);
                    triangleIndices.Add(nextIdx);
                    remaining.RemoveAt(idx);
                    cursor = idx % remaining.Count;
                    clipped = true;
                    break;
                }

                if (!clipped)
                {
                    // Fallback pass allowing nearly-collinear ears (>= 0) before giving up.
                    for (int step = 0; step < remCount; step++)
                    {
                        int idx = (cursor + step) % remCount;
                        int prevIdx = remaining[(idx - 1 + remCount) % remCount];
                        int currIdx = remaining[idx];
                        int nextIdx = remaining[(idx + 1) % remCount];

                        RealMapPoint a = cleanedVertices[prevIdx];
                        RealMapPoint b = cleanedVertices[currIdx];
                        RealMapPoint c = cleanedVertices[nextIdx];

                        if (Cross(a, b, c) < -CrossEps)
                            continue;

                        if (ContainsAnyVertex(a, b, c, prevIdx, currIdx, nextIdx, remaining, cleanedVertices))
                            continue;

                        triangleIndices.Add(prevIdx);
                        triangleIndices.Add(currIdx);
                        triangleIndices.Add(nextIdx);
                        remaining.RemoveAt(idx);
                        cursor = idx % remaining.Count;
                        clipped = true;
                        break;
                    }

                    if (!clipped)
                    {
                        triangleIndices.Clear();
                        return false;
                    }
                }
            }

            if (remaining.Count == 3)
            {
                triangleIndices.Add(remaining[0]);
                triangleIndices.Add(remaining[1]);
                triangleIndices.Add(remaining[2]);
                return true;
            }

            triangleIndices.Clear();
            return false;
        }

        private static bool ContainsAnyVertex(
            RealMapPoint a,
            RealMapPoint b,
            RealMapPoint c,
            int iA,
            int iB,
            int iC,
            List<int> remaining,
            List<RealMapPoint> verts)
        {
            for (int i = 0; i < remaining.Count; i++)
            {
                int idx = remaining[i];
                if (idx == iA || idx == iB || idx == iC)
                    continue;

                if (PointInTriangle(verts[idx], a, b, c))
                    return true;
            }
            return false;
        }

        private static bool PointInTriangle(RealMapPoint p, RealMapPoint a, RealMapPoint b, RealMapPoint c)
        {
            double c1 = Cross(a, b, p);
            double c2 = Cross(b, c, p);
            double c3 = Cross(c, a, p);
            return c1 >= -CrossEps && c2 >= -CrossEps && c3 >= -CrossEps;
        }

        private static double Cross(RealMapPoint a, RealMapPoint b, RealMapPoint c)
            => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

        private static bool IsSamePoint(RealMapPoint a, RealMapPoint b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return dx * dx + dy * dy <= DuplicateEpsSq;
        }
    }
}
