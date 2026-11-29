using System;
using System.Collections.Generic;
using AirSketch.Sim.Core;

namespace AirSketch.Sim.City
{
    /// <summary>
    /// 1-cell spatial hash over static city hazards (buildings and no-fly zones).
    /// All query methods are read-only and allocate zero bytes.
    /// </summary>
    public sealed class HazardGrid
    {
        private readonly struct HazardEntry
        {
            public readonly bool IsCircle;
            public readonly bool IsZone;
            public readonly int ZoneTypeId;
            public readonly Vec2 Min;
            public readonly Vec2 Max;
            public readonly Vec2 Center;
            public readonly float Radius;

            public HazardEntry(RectF rect, bool isZone = false, int zoneTypeId = -1)
            {
                IsCircle = false;
                IsZone = isZone;
                ZoneTypeId = zoneTypeId;
                Min = rect.Min;
                Max = rect.Max;
                Center = default;
                Radius = 0f;
            }

            public HazardEntry(Vec2 center, float radius, int zoneTypeId)
            {
                IsCircle = true;
                IsZone = true;
                ZoneTypeId = zoneTypeId;
                Min = new Vec2(center.X - radius, center.Y - radius);
                Max = new Vec2(center.X + radius, center.Y + radius);
                Center = center;
                Radius = radius;
            }
        }

        private readonly int _width;
        private readonly int _height;
        private readonly HazardEntry[] _hazards;
        private readonly int[] _cellOffsets;
        private readonly int[] _cellHazards;

        public HazardGrid(CityData city)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));

            _width = city.MapSize.X;
            _height = city.MapSize.Y;

            int buildingCount = city.Buildings != null ? city.Buildings.Count : 0;
            int zoneCount = city.Zones != null ? city.Zones.Count : 0;
            int totalHazards = buildingCount + zoneCount;

            _hazards = new HazardEntry[totalHazards];
            int idx = 0;

            for (int i = 0; i < buildingCount; i++)
                _hazards[idx++] = new HazardEntry(city.Buildings[i]);

            for (int i = 0; i < zoneCount; i++)
            {
                NoFlyZone z = city.Zones[i];
                _hazards[idx++] = z.IsCircle
                    ? new HazardEntry(z.Center, z.Radius, z.TypeId)
                    : new HazardEntry(z.Rect, isZone: true, zoneTypeId: z.TypeId);
            }

            int cellCount = _width * _height;
            _cellOffsets = new int[cellCount + 1];

            // Pass 1: count hazard overlaps per cell.
            for (int h = 0; h < totalHazards; h++)
            {
                GetCellBounds(_hazards[h].Min, _hazards[h].Max, out int x0, out int y0, out int x1, out int y1);
                for (int y = y0; y <= y1; y++)
                {
                    int row = y * _width;
                    for (int x = x0; x <= x1; x++)
                        _cellOffsets[row + x + 1]++;
                }
            }

            // Prefix sum to compute CSR offsets.
            for (int c = 1; c <= cellCount; c++)
                _cellOffsets[c] += _cellOffsets[c - 1];

            _cellHazards = new int[_cellOffsets[cellCount]];
            var writeCursor = new int[cellCount];
            Array.Copy(_cellOffsets, writeCursor, cellCount);

            // Pass 2: populate flat CSR hazard index array.
            for (int h = 0; h < totalHazards; h++)
            {
                GetCellBounds(_hazards[h].Min, _hazards[h].Max, out int x0, out int y0, out int x1, out int y1);
                for (int y = y0; y <= y1; y++)
                {
                    int row = y * _width;
                    for (int x = x0; x <= x1; x++)
                    {
                        int cell = row + x;
                        _cellHazards[writeCursor[cell]++] = h;
                    }
                }
            }
        }

        /// <summary>
        /// Returns true if a circle at <paramref name="point"/> with <paramref name="radius"/>
        /// overlaps any building, no-fly zone, or map boundary.
        /// Points lying exactly on a building or zone boundary count as blocked.
        /// </summary>
        public bool IsBlocked(Vec2 point, float radius)
        {
            if (IsOutsideMap(point, radius))
                return true;

            if (_hazards.Length == 0)
                return false;

            var min = new Vec2(point.X - radius, point.Y - radius);
            var max = new Vec2(point.X + radius, point.Y + radius);
            GetCellBounds(min, max, out int x0, out int y0, out int x1, out int y1);

            float rSq = radius * radius;
            for (int y = y0; y <= y1; y++)
            {
                int row = y * _width;
                for (int x = x0; x <= x1; x++)
                {
                    int cell = row + x;
                    int start = _cellOffsets[cell];
                    int end = _cellOffsets[cell + 1];
                    for (int i = start; i < end; i++)
                    {
                        if (PointOverlapsHazard(point, radius, rSq, _hazards[_cellHazards[i]]))
                            return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Returns the hazard kind at <paramref name="point"/> (zero allocations).
        /// Points on a building or zone boundary count as inside that hazard.
        /// </summary>
        public HazardKind HazardKindAt(Vec2 point)
            => HazardKindAt(point, out _);

        /// <summary>
        /// Returns the hazard kind at <paramref name="point"/> and outputs the no-fly zone
        /// <paramref name="zoneTypeId"/> when returning <see cref="HazardKind.NoFlyZone"/> (-1 otherwise).
        /// Points on a building or zone boundary count as inside that hazard.
        /// </summary>
        public HazardKind HazardKindAt(Vec2 point, out int zoneTypeId)
        {
            zoneTypeId = -1;

            if (IsOutsideMap(point, 0f))
                return HazardKind.OutOfBounds;

            if (_hazards.Length == 0)
                return HazardKind.None;

            int cx = ClampInt((int)MathF.Floor(point.X), 0, _width - 1);
            int cy = ClampInt((int)MathF.Floor(point.Y), 0, _height - 1);
            int cell = cy * _width + cx;
            int start = _cellOffsets[cell];
            int end = _cellOffsets[cell + 1];

            for (int i = start; i < end; i++)
            {
                ref readonly HazardEntry h = ref _hazards[_cellHazards[i]];
                if (PointOverlapsHazard(point, 0f, 0f, h))
                {
                    if (h.IsZone)
                    {
                        zoneTypeId = h.ZoneTypeId;
                        return HazardKind.NoFlyZone;
                    }

                    return HazardKind.Building;
                }
            }

            return HazardKind.None;
        }

        /// <summary>
        /// Returns the Euclidean distance (in cells) from <paramref name="point"/> to the
        /// nearest building, no-fly zone, or map boundary (0 if inside or on boundary).
        /// </summary>
        public float DistanceToNearestHazard(Vec2 point)
        {
            if (_width <= 0 || _height <= 0)
                return 0f;

            if (point.X <= 0f || point.X >= _width || point.Y <= 0f || point.Y >= _height)
                return 0f;

            float bestDist = MathF.Min(
                MathF.Min(point.X, _width - point.X),
                MathF.Min(point.Y, _height - point.Y));

            if (_hazards.Length == 0)
                return bestDist;

            int cx = ClampInt((int)MathF.Floor(point.X), 0, _width - 1);
            int cy = ClampInt((int)MathF.Floor(point.Y), 0, _height - 1);

            UpdateMinDistanceInCell(point, cx, cy, ref bestDist);

            for (int r = 1; ; r++)
            {
                float dxMin = MathF.Min(point.X - (cx - r + 1), (cx + r) - point.X);
                float dyMin = MathF.Min(point.Y - (cy - r + 1), (cy + r) - point.Y);
                if (MathF.Min(dxMin, dyMin) >= bestDist)
                    break;

                int xMin = cx - r;
                int xMax = cx + r;
                int yMin = cy - r;
                int yMax = cy + r;

                if (xMin < 0 && xMax >= _width && yMin < 0 && yMax >= _height)
                    break;

                int xClampedMin = ClampInt(xMin, 0, _width - 1);
                int xClampedMax = ClampInt(xMax, 0, _width - 1);

                if (yMin >= 0)
                {
                    for (int x = xClampedMin; x <= xClampedMax; x++)
                        UpdateMinDistanceInCell(point, x, yMin, ref bestDist);
                }

                if (yMax < _height)
                {
                    for (int x = xClampedMin; x <= xClampedMax; x++)
                        UpdateMinDistanceInCell(point, x, yMax, ref bestDist);
                }

                int yClampedMin = ClampInt(yMin + 1, 0, _height - 1);
                int yClampedMax = ClampInt(yMax - 1, 0, _height - 1);

                if (xMin >= 0)
                {
                    for (int y = yClampedMin; y <= yClampedMax; y++)
                        UpdateMinDistanceInCell(point, xMin, y, ref bestDist);
                }

                if (xMax < _width)
                {
                    for (int y = yClampedMin; y <= yClampedMax; y++)
                        UpdateMinDistanceInCell(point, xMax, y, ref bestDist);
                }
            }

            return bestDist;
        }

        /// <summary>
        /// Returns true if the swept circle (capsule) from <paramref name="a"/> to <paramref name="b"/>
        /// with <paramref name="radius"/> intersects any building, no-fly zone, or map boundary.
        /// </summary>
        public bool SegmentIntersectsHazard(Vec2 a, Vec2 b, float radius)
        {
            if (IsOutsideMap(a, radius) || IsOutsideMap(b, radius))
                return true;

            if (_hazards.Length == 0)
                return false;

            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            if (dx * dx + dy * dy < 1e-12f)
                return IsBlocked(a, radius);

            int cxMin = ClampInt((int)MathF.Floor(MathF.Min(a.X, b.X) - radius), 0, _width - 1);
            int cxMax = ClampInt((int)MathF.Floor(MathF.Max(a.X, b.X) + radius), 0, _width - 1);

            for (int cx = cxMin; cx <= cxMax; cx++)
            {
                float t0 = 0f;
                float t1 = 1f;

                if (MathF.Abs(dx) > 1e-6f)
                {
                    float invDx = 1f / dx;
                    float ta = (cx - radius - a.X) * invDx;
                    float tb = (cx + 1f + radius - a.X) * invDx;
                    if (ta > tb) { float tmp = ta; ta = tb; tb = tmp; }
                    if (ta > t0) t0 = ta;
                    if (tb < t1) t1 = tb;
                    if (t0 > t1) continue;
                }

                float y0 = a.Y + t0 * dy;
                float y1 = a.Y + t1 * dy;
                int cyMin = ClampInt((int)MathF.Floor(MathF.Min(y0, y1) - radius), 0, _height - 1);
                int cyMax = ClampInt((int)MathF.Floor(MathF.Max(y0, y1) + radius), 0, _height - 1);

                int colBase = cx;
                for (int cy = cyMin; cy <= cyMax; cy++)
                {
                    int cell = cy * _width + colBase;
                    int start = _cellOffsets[cell];
                    int end = _cellOffsets[cell + 1];
                    for (int i = start; i < end; i++)
                    {
                        if (SegmentIntersectsSingleHazard(a, b, radius, _hazards[_cellHazards[i]]))
                            return true;
                    }
                }
            }

            return false;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private bool IsOutsideMap(Vec2 point, float radius)
            => point.X - radius < 0f
            || point.X + radius > _width
            || point.Y - radius < 0f
            || point.Y + radius > _height;

        private void GetCellBounds(Vec2 min, Vec2 max, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = ClampInt((int)MathF.Floor(min.X), 0, _width - 1);
            y0 = ClampInt((int)MathF.Floor(min.Y), 0, _height - 1);
            x1 = ClampInt((int)MathF.Floor(max.X), 0, _width - 1);
            y1 = ClampInt((int)MathF.Floor(max.Y), 0, _height - 1);
        }

        private void UpdateMinDistanceInCell(Vec2 point, int cx, int cy, ref float bestDist)
        {
            int cell = cy * _width + cx;
            int start = _cellOffsets[cell];
            int end = _cellOffsets[cell + 1];
            for (int i = start; i < end; i++)
            {
                float d = PointDistanceToHazard(point, _hazards[_cellHazards[i]]);
                if (d < bestDist)
                    bestDist = d;
            }
        }

        private static bool PointOverlapsHazard(Vec2 p, float r, float rSq, in HazardEntry h)
        {
            if (h.IsCircle)
            {
                float dx = p.X - h.Center.X;
                float dy = p.Y - h.Center.Y;
                float sumR = h.Radius + r;
                return dx * dx + dy * dy <= sumR * sumR;
            }

            return PointDistanceSqToRect(p, h.Min, h.Max) <= rSq;
        }

        private static float PointDistanceToHazard(Vec2 p, in HazardEntry h)
        {
            if (h.IsCircle)
            {
                float d = Vec2.Distance(p, h.Center) - h.Radius;
                return d > 0f ? d : 0f;
            }

            return MathF.Sqrt(PointDistanceSqToRect(p, h.Min, h.Max));
        }

        private static bool SegmentIntersectsSingleHazard(Vec2 a, Vec2 b, float r, in HazardEntry h)
        {
            if (h.IsCircle)
            {
                float sumR = h.Radius + r;
                return SegmentDistanceSqToPoint(a, b, h.Center) <= sumR * sumR;
            }

            return SegmentDistanceSqToRect(a, b, h.Min, h.Max) <= r * r;
        }

        private static float PointDistanceSqToRect(Vec2 p, Vec2 min, Vec2 max)
        {
            float dx = 0f;
            if (p.X < min.X) dx = min.X - p.X;
            else if (p.X > max.X) dx = p.X - max.X;

            float dy = 0f;
            if (p.Y < min.Y) dy = min.Y - p.Y;
            else if (p.Y > max.Y) dy = p.Y - max.Y;

            return dx * dx + dy * dy;
        }

        private static float SegmentDistanceSqToPoint(Vec2 a, Vec2 b, Vec2 p)
        {
            float abx = b.X - a.X;
            float aby = b.Y - a.Y;
            float lenSq = abx * abx + aby * aby;
            if (lenSq < 1e-12f)
            {
                float dx0 = p.X - a.X;
                float dy0 = p.Y - a.Y;
                return dx0 * dx0 + dy0 * dy0;
            }

            float t = ((p.X - a.X) * abx + (p.Y - a.Y) * aby) / lenSq;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;

            float cx = a.X + t * abx - p.X;
            float cy = a.Y + t * aby - p.Y;
            return cx * cx + cy * cy;
        }

        private static float SegmentDistanceSqToRect(Vec2 a, Vec2 b, Vec2 min, Vec2 max)
        {
            if (SegmentClipIntersectsRect(a, b, min, max))
                return 0f;

            float d0 = PointDistanceSqToRect(a, min, max);
            float d1 = PointDistanceSqToRect(b, min, max);
            float best = d0 < d1 ? d0 : d1;

            float c0 = SegmentDistanceSqToPoint(a, b, min);
            float c1 = SegmentDistanceSqToPoint(a, b, new Vec2(max.X, min.Y));
            float c2 = SegmentDistanceSqToPoint(a, b, new Vec2(min.X, max.Y));
            float c3 = SegmentDistanceSqToPoint(a, b, max);

            if (c0 < best) best = c0;
            if (c1 < best) best = c1;
            if (c2 < best) best = c2;
            if (c3 < best) best = c3;
            return best;
        }

        private static bool SegmentClipIntersectsRect(Vec2 a, Vec2 b, Vec2 min, Vec2 max)
        {
            float t0 = 0f;
            float t1 = 1f;
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;

            if (!ClipAxis(a.X, dx, min.X, max.X, ref t0, ref t1)) return false;
            if (!ClipAxis(a.Y, dy, min.Y, max.Y, ref t0, ref t1)) return false;
            return t0 <= t1;
        }

        private static bool ClipAxis(float p0, float d, float min, float max, ref float t0, ref float t1)
        {
            if (MathF.Abs(d) < 1e-12f)
                return p0 >= min && p0 <= max;

            float invD = 1f / d;
            float ta = (min - p0) * invD;
            float tb = (max - p0) * invD;
            if (ta > tb) { float tmp = ta; ta = tb; tb = tmp; }
            if (ta > t0) t0 = ta;
            if (tb < t1) t1 = tb;
            return t0 <= t1;
        }

        private static int ClampInt(int v, int min, int max)
            => v < min ? min : v > max ? max : v;
    }
}
