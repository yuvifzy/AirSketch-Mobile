using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;

namespace AirSketch.Sim.City
{
    /// <summary>
    /// Pure C# representation of a generated city level.
    /// </summary>
    public sealed class CityData
    {
        public readonly GridPos MapSize;
        public readonly List<RectF> Buildings;
        public readonly List<NoFlyZone> Zones;
        public readonly List<DroneSpec> Drones;
        public readonly Vec2 WindDirection;
        public readonly float WindStrength;
        public readonly int Seed;

        public CityData(
            GridPos mapSize,
            List<RectF> buildings,
            List<NoFlyZone> zones,
            List<DroneSpec> drones,
            Vec2 windDirection,
            float windStrength,
            int seed = 0)
        {
            MapSize = mapSize;
            Buildings = buildings;
            Zones = zones;
            Drones = drones;
            WindDirection = windDirection;
            WindStrength = windStrength;
            Seed = seed;
        }
    }

    public readonly struct RealMapPoint
    {
        public readonly double X;
        public readonly double Y;

        public RealMapPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public sealed class RealMapBuilding
    {
        public readonly string Id;
        public readonly IReadOnlyList<RealMapPoint> Ring;
        public readonly double HeightMeters;
        public readonly string HeightSource;

        public RealMapBuilding(string id, IReadOnlyList<RealMapPoint> ring, double heightMeters, string heightSource)
        {
            Id = id;
            Ring = ring;
            HeightMeters = heightMeters;
            HeightSource = heightSource;
        }
    }

    public sealed class RealMapRoad
    {
        public readonly string Id;
        public readonly string Class;
        public readonly double WidthMeters;
        public readonly IReadOnlyList<RealMapPoint> Points;

        public RealMapRoad(string id, string roadClass, double widthMeters, IReadOnlyList<RealMapPoint> points)
        {
            Id = id;
            Class = roadClass;
            WidthMeters = widthMeters;
            Points = points;
        }
    }

    public sealed class RealMapPart
    {
        public readonly IReadOnlyList<RealMapPoint> Ring;

        public RealMapPart(IReadOnlyList<RealMapPoint> ring)
        {
            Ring = ring;
        }
    }

    public sealed class RealMapShape
    {
        public readonly string Id;
        public readonly string GeometryType;
        public readonly IReadOnlyList<RealMapPart> Parts;

        public RealMapShape(string id, string geometryType, IReadOnlyList<RealMapPart> parts)
        {
            Id = id;
            GeometryType = geometryType;
            Parts = parts;
        }
    }

    public sealed class RealMapLoadResult
    {
        private readonly bool[] _buildingCells;
        private readonly int _width;

        public readonly string Slug;
        public readonly string Name;
        public readonly double CentreLatitude;
        public readonly double CentreLongitude;
        public readonly double WidthMeters;
        public readonly double HeightMeters;
        public readonly float CellSizeMeters;
        public readonly PhysicsConfig.WeatherPreset Weather;
        public readonly CityData City;
        public readonly IReadOnlyList<RealMapBuilding> Buildings;
        public readonly IReadOnlyList<RealMapRoad> Roads;
        public readonly IReadOnlyList<RealMapShape> Parks;
        public readonly IReadOnlyList<RealMapShape> Water;

        internal RealMapLoadResult(
            string slug,
            string name,
            double centreLatitude,
            double centreLongitude,
            double widthMeters,
            double heightMeters,
            float cellSizeMeters,
            PhysicsConfig.WeatherPreset weather,
            CityData city,
            IReadOnlyList<RealMapBuilding> buildings,
            IReadOnlyList<RealMapRoad> roads,
            IReadOnlyList<RealMapShape> parks,
            IReadOnlyList<RealMapShape> water,
            bool[] buildingCells)
        {
            Slug = slug;
            Name = name;
            CentreLatitude = centreLatitude;
            CentreLongitude = centreLongitude;
            WidthMeters = widthMeters;
            HeightMeters = heightMeters;
            CellSizeMeters = cellSizeMeters;
            Weather = weather;
            City = city;
            Buildings = buildings;
            Roads = roads;
            Parks = parks;
            Water = water;
            _buildingCells = buildingCells;
            _width = city.MapSize.X;
        }

        public bool IsBuildingCell(GridPos cell)
        {
            if (cell.X < 0 || cell.X >= City.MapSize.X || cell.Y < 0 || cell.Y >= City.MapSize.Y)
                throw new ArgumentOutOfRangeException(nameof(cell));
            return _buildingCells[cell.Y * _width + cell.X];
        }
    }

    public readonly struct RealMapLevelDefinition
    {
        public readonly int Id;
        public readonly string Slug;
        public readonly string DisplayName;
        public readonly string Weather;

        public RealMapLevelDefinition(int id, string slug, string displayName, string weather)
        {
            Id = id;
            Slug = slug;
            DisplayName = displayName;
            Weather = weather;
        }
    }

    public static class RealMapLevelCatalog
    {
        private static readonly RealMapLevelDefinition[] RegisteredLevels =
        {
            new RealMapLevelDefinition(11, "electronic-city", "Electronic City Phase 1", "windy"),
            new RealMapLevelDefinition(12, "hsr-layout", "HSR Layout", "windy"),
        };

        public static IReadOnlyList<RealMapLevelDefinition> Levels => RegisteredLevels;

        public static RealMapLevelDefinition GetById(int id)
        {
            for (int i = 0; i < RegisteredLevels.Length; i++)
                if (RegisteredLevels[i].Id == id)
                    return RegisteredLevels[i];

            throw new KeyNotFoundException($"No real-map level is registered with id {id}.");
        }

        public static RealMapLevelDefinition GetBySlug(string slug)
        {
            if (string.IsNullOrWhiteSpace(slug))
                throw new ArgumentException("A real-map slug is required.", nameof(slug));

            for (int i = 0; i < RegisteredLevels.Length; i++)
                if (string.Equals(RegisteredLevels[i].Slug, slug, StringComparison.OrdinalIgnoreCase))
                    return RegisteredLevels[i];

            throw new KeyNotFoundException($"No real-map level is registered with slug '{slug}'.");
        }
    }

    public static class RealMapLoader
    {
        public const int SupportedSchemaVersion = 1;
        public const float CellSizeMeters = 5f;
        public const float MinimumPadDistanceFraction = 0.6f;
        public const int MaximumParkZones = 3;

        private const double GeometryEpsilon = 1e-8;
        private static readonly int[] NeighbourX = { 1, 1, 0, -1, -1, -1, 0, 1 };
        private static readonly int[] NeighbourY = { 0, 1, 1, 1, 0, -1, -1, -1 };

        public static RealMapLoadResult LoadRegistered(
            int levelId,
            string projectRoot,
            int droneCount = 1,
            PhysicsConfig physics = null)
        {
            if (string.IsNullOrWhiteSpace(projectRoot))
                throw new ArgumentException("A project root directory is required.", nameof(projectRoot));

            RealMapLevelDefinition definition = RealMapLevelCatalog.GetById(levelId);
            string path = Path.Combine(projectRoot, "Assets", "_Game", "Levels", "Real", definition.Slug + ".json");
            string json = File.ReadAllText(path, Encoding.UTF8);
            return LoadJson(definition.Slug, json, definition.Weather, droneCount, physics);
        }

        public static RealMapLoadResult LoadJson(
            string slug,
            string json,
            string weatherName = null,
            int droneCount = 1,
            PhysicsConfig physics = null)
        {
            RealMapLevelDefinition definition = RealMapLevelCatalog.GetBySlug(slug);
            if (string.IsNullOrWhiteSpace(json))
                throw new ArgumentException("Real-map JSON cannot be null or empty.", nameof(json));
            if (droneCount < 1 || droneCount > 3)
                throw new ArgumentOutOfRangeException(nameof(droneCount), "Real-map levels support one to three drones.");

            if (physics == null)
                physics = new PhysicsConfig();

            PhysicsConfig.WeatherPreset weather = PhysicsConfig.GetPreset(
                string.IsNullOrWhiteSpace(weatherName) ? definition.Weather : weatherName);
            JsonValue root = JsonParser.Parse(json);
            int schemaVersion = ReadInt(root, "schemaVersion");
            if (schemaVersion != SupportedSchemaVersion)
                throw new InvalidDataException($"Unsupported real-map schema version {schemaVersion}.");

            string name = ReadString(root, "name");
            JsonValue centre = ReadObject(root, "centre");
            double centreLatitude = ReadNumber(centre, "lat");
            double centreLongitude = ReadNumber(centre, "lon");
            JsonValue size = ReadObject(root, "sizeMeters");
            double widthMeters = ReadNumber(size, "width");
            double heightMeters = ReadNumber(size, "height");
            if (widthMeters <= 0d || heightMeters <= 0d)
                throw new InvalidDataException("Real-map dimensions must be positive.");

            int width = (int)Math.Ceiling(widthMeters / CellSizeMeters);
            int height = (int)Math.Ceiling(heightMeters / CellSizeMeters);
            if (width <= 0 || height <= 0)
                throw new InvalidDataException("Real-map dimensions are too small to rasterize.");

            List<RealMapBuilding> realBuildings = ReadBuildings(root);
            List<RealMapRoad> roads = ReadRoads(root);
            List<RealMapShape> parks = ReadShapes(root, "parks");
            List<RealMapShape> water = ReadShapes(root, "water");

            bool[] buildingCells = new bool[width * height];
            for (int i = 0; i < realBuildings.Count; i++)
                RasterizePolygon(realBuildings[i].Ring, widthMeters, heightMeters, width, height, buildingCells);

            List<RectF> obstacleRuns = BuildObstacleRuns(width, height, buildingCells);
            List<NoFlyZone> zones = BuildParkZones(parks, widthMeters, heightMeters, width, height);
            int seed = HashSlug(slug);
            Vec2 windDirection = weather.WindDirection.LengthSq > 1e-10f
                ? weather.WindDirection
                : Vec2.Up;

            var calmCity = new CityData(
                new GridPos(width, height),
                obstacleRuns,
                zones,
                new List<DroneSpec>(),
                windDirection,
                0f,
                seed);
            List<DroneSpec> drones = ChoosePads(calmCity, droneCount, seed, weather, physics);

            var city = new CityData(
                new GridPos(width, height),
                obstacleRuns,
                zones,
                drones,
                windDirection,
                weather.WindStrength,
                seed);

            return new RealMapLoadResult(
                slug,
                name,
                centreLatitude,
                centreLongitude,
                widthMeters,
                heightMeters,
                CellSizeMeters,
                weather,
                city,
                realBuildings,
                roads,
                parks,
                water,
                buildingCells);
        }

        private static List<RealMapBuilding> ReadBuildings(JsonValue root)
        {
            List<JsonValue> values = ReadArray(root, "buildings");
            var result = new List<RealMapBuilding>(values.Count);
            for (int i = 0; i < values.Count; i++)
            {
                JsonValue item = values[i];
                List<RealMapPoint> ring = ReadPoints(item, "ring");
                if (ring.Count < 3)
                    throw new InvalidDataException($"Building at index {i} has fewer than three ring points.");

                double height = ReadNumber(item, "height");
                if (height < 0d)
                    throw new InvalidDataException($"Building at index {i} has a negative height.");

                result.Add(new RealMapBuilding(
                    ReadString(item, "id"),
                    ring,
                    height,
                    ReadString(item, "heightSource")));
            }

            return result;
        }

        private static List<RealMapRoad> ReadRoads(JsonValue root)
        {
            List<JsonValue> values = ReadArray(root, "roads");
            var result = new List<RealMapRoad>(values.Count);
            for (int i = 0; i < values.Count; i++)
            {
                JsonValue item = values[i];
                double width = ReadNumber(item, "widthMeters");
                if (width < 0d)
                    throw new InvalidDataException($"Road at index {i} has a negative width.");

                result.Add(new RealMapRoad(
                    ReadString(item, "id"),
                    ReadString(item, "class"),
                    width,
                    ReadPoints(item, "points")));
            }

            return result;
        }

        private static List<RealMapShape> ReadShapes(JsonValue root, string property)
        {
            List<JsonValue> values = ReadArray(root, property);
            var result = new List<RealMapShape>(values.Count);
            for (int i = 0; i < values.Count; i++)
            {
                JsonValue item = values[i];
                List<JsonValue> partValues = ReadArray(item, "parts");
                var parts = new List<RealMapPart>(partValues.Count);
                for (int partIndex = 0; partIndex < partValues.Count; partIndex++)
                {
                    List<RealMapPoint> ring = ReadPointArray(partValues[partIndex]);
                    if (ring.Count >= 3)
                        parts.Add(new RealMapPart(ring));
                }

                result.Add(new RealMapShape(
                    ReadString(item, "id"),
                    ReadString(item, "geometryType"),
                    parts));
            }

            return result;
        }

        private static List<RealMapPoint> ReadPoints(JsonValue item, string property)
            => ReadPointArray(ReadProperty(item, property));

        private static List<RealMapPoint> ReadPointArray(JsonValue value)
        {
            if (value.Kind != JsonKind.Array)
                throw new InvalidDataException("Expected an array of map points.");

            var points = new List<RealMapPoint>(value.Array.Count);
            for (int i = 0; i < value.Array.Count; i++)
            {
                JsonValue point = value.Array[i];
                points.Add(new RealMapPoint(ReadNumber(point, "x"), ReadNumber(point, "y")));
            }

            return points;
        }

        private static List<RectF> BuildObstacleRuns(int width, int height, bool[] occupied)
        {
            var runs = new List<RectF>();
            for (int y = 0; y < height; y++)
            {
                int x = 0;
                while (x < width)
                {
                    while (x < width && !occupied[y * width + x])
                        x++;
                    if (x == width)
                        break;

                    int start = x;
                    while (x < width && occupied[y * width + x])
                        x++;

                    runs.Add(new RectF(
                        new Vec2(start, y),
                        new Vec2(x, y + 1)));
                }
            }

            return runs;
        }

        private static void RasterizePolygon(
            IReadOnlyList<RealMapPoint> ring,
            double widthMeters,
            double heightMeters,
            int width,
            int height,
            bool[] occupied)
        {
            double minX = ring[0].X;
            double maxX = ring[0].X;
            double minY = ring[0].Y;
            double maxY = ring[0].Y;
            for (int i = 1; i < ring.Count; i++)
            {
                RealMapPoint point = ring[i];
                if (point.X < minX) minX = point.X;
                if (point.X > maxX) maxX = point.X;
                if (point.Y < minY) minY = point.Y;
                if (point.Y > maxY) maxY = point.Y;
            }

            if (!TryGetTouchedCellBounds(
                    minX, minY, maxX, maxY, widthMeters, heightMeters, width, height,
                    out int x0, out int y0, out int x1, out int y1))
                return;

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (CellTouchesPolygon(ring, x, y, widthMeters, heightMeters))
                        occupied[y * width + x] = true;
                }
            }
        }

        private static bool TryGetTouchedCellBounds(
            double minX,
            double minY,
            double maxX,
            double maxY,
            double widthMeters,
            double heightMeters,
            int width,
            int height,
            out int x0,
            out int y0,
            out int x1,
            out int y1)
        {
            double minGridX = (minX + widthMeters * 0.5d) / CellSizeMeters;
            double maxGridX = (maxX + widthMeters * 0.5d) / CellSizeMeters;
            double minGridY = (minY + heightMeters * 0.5d) / CellSizeMeters;
            double maxGridY = (maxY + heightMeters * 0.5d) / CellSizeMeters;
            if (maxGridX < 0d || maxGridY < 0d || minGridX > width || minGridY > height)
            {
                x0 = y0 = x1 = y1 = 0;
                return false;
            }

            x0 = LowerTouchedCell(minGridX, width);
            y0 = LowerTouchedCell(minGridY, height);
            x1 = ClampCell((int)Math.Floor(maxGridX), width);
            y1 = ClampCell((int)Math.Floor(maxGridY), height);
            return x0 <= x1 && y0 <= y1;
        }

        private static int LowerTouchedCell(double gridCoordinate, int limit)
        {
            int cell = (int)Math.Floor(gridCoordinate);
            if (Math.Abs(gridCoordinate - Math.Round(gridCoordinate)) <= GeometryEpsilon)
                cell--;
            return cell < 0 ? 0 : cell >= limit ? limit - 1 : cell;
        }

        private static int ClampCell(int cell, int limit)
            => cell < 0 ? 0 : cell >= limit ? limit - 1 : cell;

        private static bool CellTouchesPolygon(
            IReadOnlyList<RealMapPoint> ring,
            int cellX,
            int cellY,
            double widthMeters,
            double heightMeters)
        {
            double minX = cellX * CellSizeMeters - widthMeters * 0.5d;
            double maxX = (cellX + 1) * CellSizeMeters - widthMeters * 0.5d;
            double minY = cellY * CellSizeMeters - heightMeters * 0.5d;
            double maxY = (cellY + 1) * CellSizeMeters - heightMeters * 0.5d;

            for (int i = 0; i < ring.Count; i++)
            {
                RealMapPoint point = ring[i];
                if (point.X >= minX - GeometryEpsilon && point.X <= maxX + GeometryEpsilon
                    && point.Y >= minY - GeometryEpsilon && point.Y <= maxY + GeometryEpsilon)
                    return true;
            }

            if (PointInPolygon(minX, minY, ring) || PointInPolygon(maxX, minY, ring)
                || PointInPolygon(maxX, maxY, ring) || PointInPolygon(minX, maxY, ring))
                return true;

            for (int i = 0; i < ring.Count; i++)
            {
                RealMapPoint a = ring[i];
                RealMapPoint b = ring[(i + 1) % ring.Count];
                if (SegmentIntersectsRect(a.X, a.Y, b.X, b.Y, minX, minY, maxX, maxY))
                    return true;
            }

            return false;
        }

        private static bool PointInPolygon(double x, double y, IReadOnlyList<RealMapPoint> ring)
        {
            bool inside = false;
            int previous = ring.Count - 1;
            for (int current = 0; current < ring.Count; current++)
            {
                RealMapPoint a = ring[previous];
                RealMapPoint b = ring[current];
                if (PointOnSegment(x, y, a.X, a.Y, b.X, b.Y))
                    return true;

                if ((a.Y > y) != (b.Y > y))
                {
                    double crossX = (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X;
                    if (x < crossX)
                        inside = !inside;
                }
                previous = current;
            }

            return inside;
        }

        private static bool PointOnSegment(double x, double y, double ax, double ay, double bx, double by)
        {
            double cross = (x - ax) * (by - ay) - (y - ay) * (bx - ax);
            if (Math.Abs(cross) > GeometryEpsilon)
                return false;
            return x >= Math.Min(ax, bx) - GeometryEpsilon && x <= Math.Max(ax, bx) + GeometryEpsilon
                && y >= Math.Min(ay, by) - GeometryEpsilon && y <= Math.Max(ay, by) + GeometryEpsilon;
        }

        private static bool SegmentIntersectsRect(
            double x0,
            double y0,
            double x1,
            double y1,
            double minX,
            double minY,
            double maxX,
            double maxY)
        {
            double t0 = 0d;
            double t1 = 1d;
            return ClipAxis(x0, x1 - x0, minX, maxX, ref t0, ref t1)
                && ClipAxis(y0, y1 - y0, minY, maxY, ref t0, ref t1);
        }

        private static bool ClipAxis(double origin, double delta, double min, double max, ref double t0, ref double t1)
        {
            if (Math.Abs(delta) < 1e-12d)
                return origin >= min - GeometryEpsilon && origin <= max + GeometryEpsilon;

            double near = (min - origin) / delta;
            double far = (max - origin) / delta;
            if (near > far)
            {
                double swap = near;
                near = far;
                far = swap;
            }

            if (near > t0) t0 = near;
            if (far < t1) t1 = far;
            return t0 <= t1 + GeometryEpsilon;
        }

        private static List<NoFlyZone> BuildParkZones(
            IReadOnlyList<RealMapShape> parks,
            double widthMeters,
            double heightMeters,
            int width,
            int height)
        {
            var candidates = new List<ParkZoneCandidate>();
            for (int parkIndex = 0; parkIndex < parks.Count; parkIndex++)
            {
                RealMapShape park = parks[parkIndex];
                for (int partIndex = 0; partIndex < park.Parts.Count; partIndex++)
                {
                    RealMapPart part = park.Parts[partIndex];
                    double area = PolygonArea(part.Ring);
                    if (area > 0d)
                        candidates.Add(new ParkZoneCandidate(park.Id, partIndex, area, part));
                }
            }

            candidates.Sort();
            var zones = new List<NoFlyZone>(Math.Min(MaximumParkZones, candidates.Count));
            for (int i = 0; i < candidates.Count && zones.Count < MaximumParkZones; i++)
            {
                IReadOnlyList<RealMapPoint> ring = candidates[i].Part.Ring;
                double minX = ring[0].X;
                double maxX = ring[0].X;
                double minY = ring[0].Y;
                double maxY = ring[0].Y;
                for (int pointIndex = 1; pointIndex < ring.Count; pointIndex++)
                {
                    RealMapPoint point = ring[pointIndex];
                    if (point.X < minX) minX = point.X;
                    if (point.X > maxX) maxX = point.X;
                    if (point.Y < minY) minY = point.Y;
                    if (point.Y > maxY) maxY = point.Y;
                }

                float x0 = ClampGrid((minX + widthMeters * 0.5d) / CellSizeMeters, width);
                float x1 = ClampGrid((maxX + widthMeters * 0.5d) / CellSizeMeters, width);
                float y0 = ClampGrid((minY + heightMeters * 0.5d) / CellSizeMeters, height);
                float y1 = ClampGrid((maxY + heightMeters * 0.5d) / CellSizeMeters, height);
                if (x1 > x0 && y1 > y0)
                    zones.Add(new NoFlyZone(
                        new RectF(new Vec2(x0, y0), new Vec2(x1, y1)),
                        typeId: 100 + zones.Count));
            }

            return zones;
        }

        private static float ClampGrid(double value, int limit)
            => value < 0d ? 0f : value > limit ? limit : (float)value;

        private static double PolygonArea(IReadOnlyList<RealMapPoint> ring)
        {
            double twiceArea = 0d;
            for (int i = 0; i < ring.Count; i++)
            {
                RealMapPoint a = ring[i];
                RealMapPoint b = ring[(i + 1) % ring.Count];
                twiceArea += a.X * b.Y - b.X * a.Y;
            }

            return Math.Abs(twiceArea) * 0.5d;
        }

        private static List<DroneSpec> ChoosePads(
            CityData calmCity,
            int droneCount,
            int seed,
            PhysicsConfig.WeatherPreset weather,
            PhysicsConfig physics)
        {
            int width = calmCity.MapSize.X;
            int height = calmCity.MapSize.Y;
            int cellCount = width * height;
            float windMargin = PhysicsConfig.WindMargin(weather);
            var grid = new HazardGrid(calmCity);
            var candidates = new List<int>(cellCount);
            for (int cell = 0; cell < cellCount; cell++)
            {
                Vec2 centre = CellCentre(cell, width);
                if (!grid.IsBlocked(centre, physics.DroneRadius))
                    candidates.Add(cell);
            }

            if (candidates.Count < droneCount * 2)
                throw new InvalidDataException("The real map has too few open cells for the requested drone pads.");

            var rng = new Rng(seed);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int swapIndex = rng.NextInt(0, i + 1);
                int swap = candidates[i];
                candidates[i] = candidates[swapIndex];
                candidates[swapIndex] = swap;
            }

            float minimumDistance = MinimumPadDistanceFraction * MathF.Sqrt(width * width + height * height);
            float minimumDistanceSquared = minimumDistance * minimumDistance;
            int attempts = windMargin > 0f ? 3 : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                float marginForAttempt = attempt == 0
                    ? windMargin
                    : attempt == 1
                        ? windMargin * 0.5f
                        : 0f;
                float safetyMargin = physics.DroneRadius + marginForAttempt;
                var used = new bool[cellCount];
                var reachable = new bool[cellCount];
                var queue = new int[cellCount];
                var drones = new List<DroneSpec>(droneCount);

                for (int drone = 0; drone < droneCount; drone++)
                {
                    bool foundPair = false;
                    for (int startIndex = 0; startIndex < candidates.Count && !foundPair; startIndex++)
                    {
                        int startCell = candidates[startIndex];
                        if (used[startCell] || grid.IsBlocked(CellCentre(startCell, width), safetyMargin))
                            continue;

                        Array.Clear(reachable, 0, reachable.Length);
                        FloodOpenCells(grid, width, height, startCell, safetyMargin, reachable, queue);

                        int goalCell = -1;
                        float farthestDistanceSquared = -1f;
                        for (int goalIndex = 0; goalIndex < candidates.Count; goalIndex++)
                        {
                            int candidateGoal = candidates[goalIndex];
                            if (used[candidateGoal] || !reachable[candidateGoal])
                                continue;

                            GridPos startPos = new GridPos(startCell % width, startCell / width);
                            GridPos goalPos = new GridPos(candidateGoal % width, candidateGoal / width);
                            float dx = goalPos.X - startPos.X;
                            float dy = goalPos.Y - startPos.Y;
                            float distanceSquared = dx * dx + dy * dy;
                            if (distanceSquared >= minimumDistanceSquared && distanceSquared > farthestDistanceSquared)
                            {
                                goalCell = candidateGoal;
                                farthestDistanceSquared = distanceSquared;
                            }
                        }

                        if (goalCell < 0)
                            continue;

                        Vec2 start = CellCentre(startCell, width);
                        Vec2 goal = CellCentre(goalCell, width);
                        List<Vec2> path = AStar.FindPath(
                            calmCity, grid, start, goal, physics, safetyMargin);
                        if (path == null)
                            continue;

                        drones.Add(new DroneSpec(new Pad(start), new Pad(goal)));
                        used[startCell] = true;
                        used[goalCell] = true;
                        foundPair = true;
                    }

                    if (!foundPair)
                        break;
                }

                if (drones.Count == droneCount)
                    return drones;
            }

            throw new InvalidDataException(
                $"Could not find a connected pad pair at least {MinimumPadDistanceFraction:P0} of the grid diagonal apart.");
        }

        private static void FloodOpenCells(
            HazardGrid grid,
            int width,
            int height,
            int startCell,
            float safetyMargin,
            bool[] visited,
            int[] queue)
        {
            int head = 0;
            int tail = 0;
            visited[startCell] = true;
            queue[tail++] = startCell;
            while (head < tail)
            {
                int cell = queue[head++];
                int x = cell % width;
                int y = cell / width;
                Vec2 origin = new GridPos(x, y).Centre;

                for (int direction = 0; direction < NeighbourX.Length; direction++)
                {
                    int nextX = x + NeighbourX[direction];
                    int nextY = y + NeighbourY[direction];
                    if (nextX < 0 || nextX >= width || nextY < 0 || nextY >= height)
                        continue;

                    int nextCell = nextY * width + nextX;
                    if (visited[nextCell])
                        continue;

                    Vec2 destination = new GridPos(nextX, nextY).Centre;
                    if (grid.SegmentIntersectsHazard(origin, destination, safetyMargin))
                        continue;

                    visited[nextCell] = true;
                    queue[tail++] = nextCell;
                }
            }
        }

        private static Vec2 CellCentre(int cell, int width)
            => new GridPos(cell % width, cell / width).Centre;

        private static int HashSlug(string slug)
        {
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < slug.Length; i++)
                {
                    hash ^= char.ToLowerInvariant(slug[i]);
                    hash *= 16777619u;
                }
                return (int)hash;
            }
        }

        private readonly struct ParkZoneCandidate : IComparable<ParkZoneCandidate>
        {
            public readonly string Id;
            public readonly int PartIndex;
            public readonly double Area;
            public readonly RealMapPart Part;

            public ParkZoneCandidate(string id, int partIndex, double area, RealMapPart part)
            {
                Id = id;
                PartIndex = partIndex;
                Area = area;
                Part = part;
            }

            public int CompareTo(ParkZoneCandidate other)
            {
                int areaComparison = other.Area.CompareTo(Area);
                if (areaComparison != 0)
                    return areaComparison;

                int idComparison = string.Compare(Id, other.Id, StringComparison.Ordinal);
                return idComparison != 0 ? idComparison : PartIndex.CompareTo(other.PartIndex);
            }
        }

        private static JsonValue ReadProperty(JsonValue value, string name)
        {
            if (value.Kind != JsonKind.Object || !value.Object.TryGetValue(name, out JsonValue property))
                throw new InvalidDataException($"Real-map JSON is missing property '{name}'.");
            return property;
        }

        private static JsonValue ReadObject(JsonValue value, string name)
        {
            JsonValue property = ReadProperty(value, name);
            if (property.Kind != JsonKind.Object)
                throw new InvalidDataException($"Real-map property '{name}' must be an object.");
            return property;
        }

        private static List<JsonValue> ReadArray(JsonValue value, string name)
        {
            JsonValue property = ReadProperty(value, name);
            if (property.Kind != JsonKind.Array)
                throw new InvalidDataException($"Real-map property '{name}' must be an array.");
            return property.Array;
        }

        private static string ReadString(JsonValue value, string name)
        {
            JsonValue property = ReadProperty(value, name);
            if (property.Kind != JsonKind.String)
                throw new InvalidDataException($"Real-map property '{name}' must be a string.");
            return property.String;
        }

        private static double ReadNumber(JsonValue value, string name)
        {
            JsonValue property = ReadProperty(value, name);
            if (property.Kind != JsonKind.Number)
                throw new InvalidDataException($"Real-map property '{name}' must be a number.");
            return property.Number;
        }

        private static int ReadInt(JsonValue value, string name)
        {
            double number = ReadNumber(value, name);
            if (number < int.MinValue || number > int.MaxValue || number != Math.Truncate(number))
                throw new InvalidDataException($"Real-map property '{name}' must be an integer.");
            return (int)number;
        }

        private enum JsonKind
        {
            Object,
            Array,
            String,
            Number,
            Boolean,
            Null,
        }

        private sealed class JsonValue
        {
            public readonly JsonKind Kind;
            public readonly Dictionary<string, JsonValue> Object;
            public readonly List<JsonValue> Array;
            public readonly string String;
            public readonly double Number;

            public JsonValue(Dictionary<string, JsonValue> value) { Kind = JsonKind.Object; Object = value; }
            public JsonValue(List<JsonValue> value) { Kind = JsonKind.Array; Array = value; }
            public JsonValue(string value) { Kind = JsonKind.String; String = value; }
            public JsonValue(double value) { Kind = JsonKind.Number; Number = value; }
            public JsonValue(JsonKind kind) { Kind = kind; }
        }

        private sealed class JsonParser
        {
            private readonly string _text;
            private int _position;

            private JsonParser(string text)
            {
                _text = text;
            }

            public static JsonValue Parse(string text)
            {
                var parser = new JsonParser(text);
                JsonValue value = parser.ParseValue();
                parser.SkipWhitespace();
                if (parser._position != parser._text.Length)
                    throw parser.Error("Unexpected content after the JSON value.");
                return value;
            }

            private JsonValue ParseValue()
            {
                SkipWhitespace();
                if (_position >= _text.Length)
                    throw Error("Unexpected end of JSON.");

                char current = _text[_position];
                if (current == '{') return ParseObject();
                if (current == '[') return ParseArray();
                if (current == '"') return new JsonValue(ParseString());
                if (current == '-' || (current >= '0' && current <= '9')) return new JsonValue(ParseNumber());
                if (MatchLiteral("true")) return new JsonValue(JsonKind.Boolean);
                if (MatchLiteral("false")) return new JsonValue(JsonKind.Boolean);
                if (MatchLiteral("null")) return new JsonValue(JsonKind.Null);
                throw Error("Unexpected token.");
            }

            private JsonValue ParseObject()
            {
                _position++;
                SkipWhitespace();
                var values = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
                if (TryConsume('}'))
                    return new JsonValue(values);

                while (true)
                {
                    SkipWhitespace();
                    if (_position >= _text.Length || _text[_position] != '"')
                        throw Error("Expected an object property name.");
                    string key = ParseString();
                    SkipWhitespace();
                    if (!TryConsume(':'))
                        throw Error("Expected ':' after an object property name.");
                    values[key] = ParseValue();
                    SkipWhitespace();
                    if (TryConsume('}'))
                        return new JsonValue(values);
                    if (!TryConsume(','))
                        throw Error("Expected ',' or '}' in object.");
                }
            }

            private JsonValue ParseArray()
            {
                _position++;
                SkipWhitespace();
                var values = new List<JsonValue>();
                if (TryConsume(']'))
                    return new JsonValue(values);

                while (true)
                {
                    values.Add(ParseValue());
                    SkipWhitespace();
                    if (TryConsume(']'))
                        return new JsonValue(values);
                    if (!TryConsume(','))
                        throw Error("Expected ',' or ']' in array.");
                }
            }

            private string ParseString()
            {
                _position++;
                var value = new StringBuilder();
                while (_position < _text.Length)
                {
                    char current = _text[_position++];
                    if (current == '"')
                        return value.ToString();
                    if (current < 0x20)
                        throw Error("Unescaped control character in string.");
                    if (current != '\\')
                    {
                        value.Append(current);
                        continue;
                    }

                    if (_position >= _text.Length)
                        throw Error("Incomplete escape sequence.");
                    char escape = _text[_position++];
                    switch (escape)
                    {
                        case '"': value.Append('"'); break;
                        case '\\': value.Append('\\'); break;
                        case '/': value.Append('/'); break;
                        case 'b': value.Append('\b'); break;
                        case 'f': value.Append('\f'); break;
                        case 'n': value.Append('\n'); break;
                        case 'r': value.Append('\r'); break;
                        case 't': value.Append('\t'); break;
                        case 'u': value.Append(ParseUnicodeEscape()); break;
                        default: throw Error("Invalid string escape sequence.");
                    }
                }

                throw Error("Unterminated string.");
            }

            private char ParseUnicodeEscape()
            {
                if (_position + 4 > _text.Length)
                    throw Error("Incomplete Unicode escape sequence.");
                int value = 0;
                for (int i = 0; i < 4; i++)
                {
                    char digit = _text[_position++];
                    int hex = digit >= '0' && digit <= '9'
                        ? digit - '0'
                        : digit >= 'a' && digit <= 'f'
                            ? digit - 'a' + 10
                            : digit >= 'A' && digit <= 'F'
                                ? digit - 'A' + 10
                                : -1;
                    if (hex < 0)
                        throw Error("Invalid hexadecimal digit in Unicode escape.");
                    value = value * 16 + hex;
                }

                return (char)value;
            }

            private double ParseNumber()
            {
                int start = _position;
                if (TryConsume('-') && _position >= _text.Length)
                    throw Error("Incomplete number.");

                if (TryConsume('0'))
                {
                    if (_position < _text.Length && char.IsDigit(_text[_position]))
                        throw Error("Leading zero in number.");
                }
                else
                {
                    ConsumeDigits();
                }

                if (TryConsume('.'))
                {
                    int fractionStart = _position;
                    ConsumeDigits();
                    if (_position == fractionStart)
                        throw Error("Missing fraction digits.");
                }

                if (TryConsume('e') || TryConsume('E'))
                {
                    if (!TryConsume('+'))
                        TryConsume('-');
                    int exponentStart = _position;
                    ConsumeDigits();
                    if (_position == exponentStart)
                        throw Error("Missing exponent digits.");
                }

                string token = _text.Substring(start, _position - start);
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double result)
                    || double.IsNaN(result) || double.IsInfinity(result))
                    throw Error("Invalid number.");
                return result;
            }

            private void ConsumeDigits()
            {
                int start = _position;
                while (_position < _text.Length && _text[_position] >= '0' && _text[_position] <= '9')
                    _position++;
                if (_position == start)
                    throw Error("Expected a digit.");
            }

            private bool MatchLiteral(string literal)
            {
                if (_position + literal.Length > _text.Length
                    || string.Compare(_text, _position, literal, 0, literal.Length, StringComparison.Ordinal) != 0)
                    return false;
                _position += literal.Length;
                return true;
            }

            private bool TryConsume(char value)
            {
                if (_position >= _text.Length || _text[_position] != value)
                    return false;
                _position++;
                return true;
            }

            private void SkipWhitespace()
            {
                while (_position < _text.Length)
                {
                    char current = _text[_position];
                    if (current != ' ' && current != '\t' && current != '\r' && current != '\n')
                        break;
                    _position++;
                }
            }

            private FormatException Error(string message)
                => new FormatException($"{message} (at JSON offset {_position}).");
        }
    }
}
