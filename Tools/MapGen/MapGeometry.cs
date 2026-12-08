using System;
using System.Collections.Generic;

namespace AirSketch.Tools.MapGen
{
    public readonly struct GeoCoordinate
    {
        public double Latitude { get; }
        public double Longitude { get; }

        public GeoCoordinate(double latitude, double longitude)
        {
            Latitude = latitude;
            Longitude = longitude;
        }
    }

    public readonly struct MapPoint
    {
        public double X { get; }
        public double Y { get; }

        public MapPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public readonly struct MapProjection
    {
        public const double EarthRadiusMeters = 6371008.8d;

        private readonly GeoCoordinate _centre;
        private readonly double _longitudeScale;

        public MapProjection(GeoCoordinate centre)
        {
            _centre = centre;
            _longitudeScale = Math.Cos(centre.Latitude * Math.PI / 180d);
        }

        public MapPoint Project(GeoCoordinate coordinate)
        {
            double x = (coordinate.Longitude - _centre.Longitude)
                * Math.PI / 180d * EarthRadiusMeters * _longitudeScale;
            double y = (coordinate.Latitude - _centre.Latitude)
                * Math.PI / 180d * EarthRadiusMeters;
            return new MapPoint(x, y);
        }

        public GeoCoordinate Unproject(MapPoint point)
        {
            double latitude = _centre.Latitude
                + point.Y / EarthRadiusMeters * 180d / Math.PI;
            double longitude = _centre.Longitude
                + point.X / (EarthRadiusMeters * _longitudeScale) * 180d / Math.PI;
            return new GeoCoordinate(latitude, longitude);
        }
    }

    public static class MapGeometry
    {
        private enum ClipEdge
        {
            Left,
            Right,
            Bottom,
            Top,
        }

        public static List<MapPoint> ClipRing(
            IReadOnlyList<MapPoint> ring,
            double widthMeters,
            double heightMeters)
        {
            var points = RemoveClosingPoint(ring);
            double halfWidth = widthMeters * 0.5d;
            double halfHeight = heightMeters * 0.5d;
            points = ClipAgainst(points, ClipEdge.Left, -halfWidth);
            points = ClipAgainst(points, ClipEdge.Right, halfWidth);
            points = ClipAgainst(points, ClipEdge.Bottom, -halfHeight);
            points = ClipAgainst(points, ClipEdge.Top, halfHeight);

            if (points.Count < 3)
                return new List<MapPoint>();

            points.Add(points[0]);
            return points;
        }

        public static List<List<MapPoint>> ClipPolyline(
            IReadOnlyList<MapPoint> points,
            double widthMeters,
            double heightMeters)
        {
            var result = new List<List<MapPoint>>();
            if (points == null || points.Count < 2)
                return result;

            double halfWidth = widthMeters * 0.5d;
            double halfHeight = heightMeters * 0.5d;
            List<MapPoint> current = null;

            for (int i = 0; i < points.Count - 1; i++)
            {
                if (ClipSegment(
                    points[i],
                    points[i + 1],
                    -halfWidth,
                    halfWidth,
                    -halfHeight,
                    halfHeight,
                    out MapPoint start,
                    out MapPoint end))
                {
                    if (current == null || !SamePoint(current[current.Count - 1], start))
                    {
                        if (current != null && current.Count >= 2)
                            result.Add(current);
                        current = new List<MapPoint> { start };
                    }

                    if (!SamePoint(current[current.Count - 1], end))
                        current.Add(end);
                }
                else if (current != null)
                {
                    if (current.Count >= 2)
                        result.Add(current);
                    current = null;
                }
            }

            if (current != null && current.Count >= 2)
                result.Add(current);
            return result;
        }

        public static List<MapPoint> SimplifyPolyline(IReadOnlyList<MapPoint> points, double toleranceMeters)
        {
            return SimplifyOpenLine(points, toleranceMeters);
        }

        public static List<MapPoint> SimplifyRing(IReadOnlyList<MapPoint> ring, double toleranceMeters)
        {
            var open = RemoveClosingPoint(ring);
            if (open.Count <= 3)
            {
                if (open.Count > 0)
                    open.Add(open[0]);
                return open;
            }

            int farthest = 1;
            double farthestDistance = -1d;
            for (int i = 1; i < open.Count; i++)
            {
                double distance = DistanceSquared(open[0], open[i]);
                if (distance > farthestDistance)
                {
                    farthestDistance = distance;
                    farthest = i;
                }
            }

            var firstArc = new List<MapPoint>(farthest + 1);
            for (int i = 0; i <= farthest; i++)
                firstArc.Add(open[i]);

            var secondArc = new List<MapPoint>(open.Count - farthest + 1);
            for (int i = farthest; i < open.Count; i++)
                secondArc.Add(open[i]);
            secondArc.Add(open[0]);

            List<MapPoint> simplifiedFirst = SimplifyOpenLine(firstArc, toleranceMeters);
            List<MapPoint> simplifiedSecond = SimplifyOpenLine(secondArc, toleranceMeters);
            var result = new List<MapPoint>(simplifiedFirst.Count + simplifiedSecond.Count);
            result.AddRange(simplifiedFirst);
            for (int i = 1; i < simplifiedSecond.Count - 1; i++)
                result.Add(simplifiedSecond[i]);

            if (result.Count < 3)
                return new List<MapPoint>();
            result.Add(result[0]);
            return result;
        }

        public static double PolygonArea(IReadOnlyList<MapPoint> ring)
        {
            if (ring == null || ring.Count < 3)
                return 0d;

            double twiceArea = 0d;
            for (int i = 0; i < ring.Count; i++)
            {
                MapPoint current = ring[i];
                MapPoint next = ring[(i + 1) % ring.Count];
                twiceArea += current.X * next.Y - next.X * current.Y;
            }
            return Math.Abs(twiceArea) * 0.5d;
        }

        public static bool IsClosedRing(IReadOnlyList<MapPoint> points)
        {
            return points != null && points.Count >= 4 && SamePoint(points[0], points[points.Count - 1]);
        }

        public static List<MapPoint> RoundPoints(IReadOnlyList<MapPoint> points, int decimals = 2)
        {
            var result = new List<MapPoint>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                result.Add(new MapPoint(
                    Math.Round(points[i].X, decimals, MidpointRounding.AwayFromZero),
                    Math.Round(points[i].Y, decimals, MidpointRounding.AwayFromZero)));
            }
            return result;
        }

        public static bool SamePoint(MapPoint first, MapPoint second)
        {
            return Math.Abs(first.X - second.X) < 1e-6d
                && Math.Abs(first.Y - second.Y) < 1e-6d;
        }

        private static List<MapPoint> RemoveClosingPoint(IReadOnlyList<MapPoint> ring)
        {
            var result = ring == null ? new List<MapPoint>() : new List<MapPoint>(ring);
            if (result.Count > 1 && SamePoint(result[0], result[result.Count - 1]))
                result.RemoveAt(result.Count - 1);
            return result;
        }

        private static List<MapPoint> ClipAgainst(List<MapPoint> input, ClipEdge edge, double boundary)
        {
            var output = new List<MapPoint>();
            if (input.Count == 0)
                return output;

            MapPoint previous = input[input.Count - 1];
            bool previousInside = IsInside(previous, edge, boundary);
            for (int i = 0; i < input.Count; i++)
            {
                MapPoint current = input[i];
                bool currentInside = IsInside(current, edge, boundary);
                if (currentInside)
                {
                    if (!previousInside)
                        output.Add(Intersection(previous, current, edge, boundary));
                    output.Add(current);
                }
                else if (previousInside)
                {
                    output.Add(Intersection(previous, current, edge, boundary));
                }

                previous = current;
                previousInside = currentInside;
            }
            return output;
        }

        private static bool IsInside(MapPoint point, ClipEdge edge, double boundary)
        {
            switch (edge)
            {
                case ClipEdge.Left: return point.X >= boundary;
                case ClipEdge.Right: return point.X <= boundary;
                case ClipEdge.Bottom: return point.Y >= boundary;
                default: return point.Y <= boundary;
            }
        }

        private static MapPoint Intersection(MapPoint start, MapPoint end, ClipEdge edge, double boundary)
        {
            if (edge == ClipEdge.Left || edge == ClipEdge.Right)
            {
                double t = (boundary - start.X) / (end.X - start.X);
                return new MapPoint(boundary, start.Y + t * (end.Y - start.Y));
            }

            double yT = (boundary - start.Y) / (end.Y - start.Y);
            return new MapPoint(start.X + yT * (end.X - start.X), boundary);
        }

        private static bool ClipSegment(
            MapPoint start,
            MapPoint end,
            double minX,
            double maxX,
            double minY,
            double maxY,
            out MapPoint clippedStart,
            out MapPoint clippedEnd)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double enter = 0d;
            double exit = 1d;

            if (!ClipTest(-dx, start.X - minX, ref enter, ref exit)
                || !ClipTest(dx, maxX - start.X, ref enter, ref exit)
                || !ClipTest(-dy, start.Y - minY, ref enter, ref exit)
                || !ClipTest(dy, maxY - start.Y, ref enter, ref exit))
            {
                clippedStart = default;
                clippedEnd = default;
                return false;
            }

            clippedStart = new MapPoint(start.X + enter * dx, start.Y + enter * dy);
            clippedEnd = new MapPoint(start.X + exit * dx, start.Y + exit * dy);
            return true;
        }

        private static bool ClipTest(double p, double q, ref double enter, ref double exit)
        {
            if (Math.Abs(p) < 1e-12d)
                return q >= 0d;

            double ratio = q / p;
            if (p < 0d)
            {
                if (ratio > exit) return false;
                if (ratio > enter) enter = ratio;
            }
            else
            {
                if (ratio < enter) return false;
                if (ratio < exit) exit = ratio;
            }
            return true;
        }

        private static List<MapPoint> SimplifyOpenLine(IReadOnlyList<MapPoint> points, double toleranceMeters)
        {
            if (points == null || points.Count <= 2 || toleranceMeters <= 0d)
                return points == null ? new List<MapPoint>() : new List<MapPoint>(points);

            var keep = new bool[points.Count];
            keep[0] = true;
            keep[points.Count - 1] = true;
            var stack = new Stack<(int Start, int End)>();
            stack.Push((0, points.Count - 1));
            double toleranceSquared = toleranceMeters * toleranceMeters;

            while (stack.Count > 0)
            {
                (int start, int end) = stack.Pop();
                double greatestDistance = toleranceSquared;
                int farthest = -1;
                for (int i = start + 1; i < end; i++)
                {
                    double distance = DistanceToSegmentSquared(points[i], points[start], points[end]);
                    if (distance > greatestDistance)
                    {
                        greatestDistance = distance;
                        farthest = i;
                    }
                }

                if (farthest >= 0)
                {
                    keep[farthest] = true;
                    stack.Push((start, farthest));
                    stack.Push((farthest, end));
                }
            }

            var result = new List<MapPoint>();
            for (int i = 0; i < points.Count; i++)
            {
                if (keep[i])
                    result.Add(points[i]);
            }
            return result;
        }

        private static double DistanceSquared(MapPoint first, MapPoint second)
        {
            double dx = first.X - second.X;
            double dy = first.Y - second.Y;
            return dx * dx + dy * dy;
        }

        private static double DistanceToSegmentSquared(MapPoint point, MapPoint start, MapPoint end)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double lengthSquared = dx * dx + dy * dy;
            if (lengthSquared < 1e-12d)
                return DistanceSquared(point, start);

            double t = ((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared;
            t = Math.Max(0d, Math.Min(1d, t));
            double nearestX = start.X + t * dx;
            double nearestY = start.Y + t * dy;
            double deltaX = point.X - nearestX;
            double deltaY = point.Y - nearestY;
            return deltaX * deltaX + deltaY * deltaY;
        }
    }
}
