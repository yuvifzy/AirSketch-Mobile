using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace AirSketch.Tools.MapGen
{
    public static class OsmMapConverter
    {
        private const double BuildingMinimumAreaSquareMeters = 20d;
        private const double SimplificationToleranceMeters = 0.5d;

        public static RealMapDocument Convert(
            string overpassJson,
            MapArea area,
            GeoCoordinate centre)
        {
            if (overpassJson == null) throw new ArgumentNullException(nameof(overpassJson));
            if (area == null) throw new ArgumentNullException(nameof(area));

            var document = new RealMapDocument
            {
                SchemaVersion = 1,
                Name = area.Name,
                Centre = new MapCentre { Lat = centre.Latitude, Lon = centre.Longitude },
                SizeMeters = new MapSize { Width = area.WidthMeters, Height = area.HeightMeters },
            };
            var projection = new MapProjection(centre);

            using (JsonDocument json = JsonDocument.Parse(overpassJson))
            {
                JsonElement elements = json.RootElement.GetProperty("elements");
                foreach (JsonElement element in elements.EnumerateArray())
                {
                    if (!element.TryGetProperty("tags", out JsonElement tagsElement)
                        || tagsElement.ValueKind != JsonValueKind.Object)
                        continue;

                    Dictionary<string, string> tags = ReadTags(tagsElement);
                    string id = GetString(element, "id");
                    if (tags.ContainsKey("building") && tags["building"] != "no")
                        AddBuildings(document.Buildings, element, tags, id, area, projection);

                    if (tags.TryGetValue("highway", out string roadClass))
                        AddRoads(document.Roads, element, id, roadClass, tags, area, projection);

                    if ((tags.TryGetValue("leisure", out string leisure) && leisure == "park")
                        || (tags.TryGetValue("landuse", out string landuse) && landuse == "grass"))
                    {
                        AddShape(document.Parks, element, id, area, projection);
                    }

                    if ((tags.TryGetValue("natural", out string natural) && natural == "water")
                        || tags.ContainsKey("waterway"))
                    {
                        AddShape(document.Water, element, id, area, projection);
                    }
                }
            }

            return document;
        }

        private static void AddBuildings(
            List<BuildingFeature> output,
            JsonElement element,
            IReadOnlyDictionary<string, string> tags,
            string id,
            MapArea area,
            MapProjection projection)
        {
            List<List<MapPoint>> rings = ReadOuterRings(element, projection);
            for (int i = 0; i < rings.Count; i++)
            {
                List<MapPoint> clipped = MapGeometry.ClipRing(
                    rings[i], area.WidthMeters, area.HeightMeters);
                if (clipped.Count < 4)
                    continue;

                double footprintArea = MapGeometry.PolygonArea(clipped);
                if (footprintArea < BuildingMinimumAreaSquareMeters)
                    continue;

                List<MapPoint> simplified = MapGeometry.SimplifyRing(
                    clipped, SimplificationToleranceMeters);
                if (simplified.Count < 4)
                    continue;

                HeightEstimate height = HeightRules.Calculate(tags, footprintArea, id);
                output.Add(new BuildingFeature
                {
                    Id = rings.Count == 1 ? id : id + "-" + (i + 1).ToString(CultureInfo.InvariantCulture),
                    Ring = MapGeometry.RoundPoints(simplified),
                    Height = height.Meters,
                    HeightSource = height.Source,
                });
            }
        }

        private static void AddRoads(
            List<RoadFeature> output,
            JsonElement element,
            string id,
            string roadClass,
            IReadOnlyDictionary<string, string> tags,
            MapArea area,
            MapProjection projection)
        {
            List<MapPoint> geometry = ReadElementGeometry(element, projection);
            List<List<MapPoint>> parts = MapGeometry.ClipPolyline(
                geometry, area.WidthMeters, area.HeightMeters);
            double width = RoadWidthMeters(roadClass, tags);

            for (int i = 0; i < parts.Count; i++)
            {
                List<MapPoint> simplified = MapGeometry.SimplifyPolyline(
                    parts[i], SimplificationToleranceMeters);
                if (simplified.Count < 2)
                    continue;

                output.Add(new RoadFeature
                {
                    Id = parts.Count == 1 ? id : id + "-" + (i + 1).ToString(CultureInfo.InvariantCulture),
                    Class = roadClass,
                    WidthMeters = width,
                    Points = MapGeometry.RoundPoints(simplified),
                });
            }
        }

        private static void AddShape(
            List<ShapeFeature> output,
            JsonElement element,
            string id,
            MapArea area,
            MapProjection projection)
        {
            List<List<MapPoint>> rings = ReadOuterRings(element, projection);
            if (rings.Count > 0)
            {
                var clippedParts = new List<List<MapPoint>>();
                for (int i = 0; i < rings.Count; i++)
                {
                    List<MapPoint> clipped = MapGeometry.ClipRing(
                        rings[i], area.WidthMeters, area.HeightMeters);
                    if (clipped.Count < 4)
                        continue;

                    List<MapPoint> simplified = MapGeometry.SimplifyRing(
                        clipped, SimplificationToleranceMeters);
                    if (simplified.Count >= 4)
                        clippedParts.Add(MapGeometry.RoundPoints(simplified));
                }

                if (clippedParts.Count > 0)
                {
                    output.Add(new ShapeFeature
                    {
                        Id = id,
                        GeometryType = "polygon",
                        Parts = clippedParts,
                    });
                }
                return;
            }

            var lineParts = new List<List<MapPoint>>();
            List<List<MapPoint>> sourceLines = ReadElementLinePaths(element, projection);
            for (int source = 0; source < sourceLines.Count; source++)
            {
                List<List<MapPoint>> lines = MapGeometry.ClipPolyline(
                    sourceLines[source], area.WidthMeters, area.HeightMeters);
                for (int i = 0; i < lines.Count; i++)
                {
                    List<MapPoint> simplified = MapGeometry.SimplifyPolyline(
                        lines[i], SimplificationToleranceMeters);
                    if (simplified.Count >= 2)
                        lineParts.Add(MapGeometry.RoundPoints(simplified));
                }
            }

            if (lineParts.Count > 0)
            {
                output.Add(new ShapeFeature
                {
                    Id = id,
                    GeometryType = "line",
                    Parts = lineParts,
                });
            }
        }

        private static List<List<MapPoint>> ReadOuterRings(JsonElement element, MapProjection projection)
        {
            var completed = new List<List<MapPoint>>();
            if (GetString(element, "type") == "way")
            {
                List<MapPoint> way = ReadElementGeometry(element, projection);
                if (MapGeometry.IsClosedRing(way))
                    completed.Add(way);
                return completed;
            }

            if (!element.TryGetProperty("members", out JsonElement members)
                || members.ValueKind != JsonValueKind.Array)
                return completed;

            var pending = new List<List<MapPoint>>();
            foreach (JsonElement member in members.EnumerateArray())
            {
                string role = GetString(member, "role");
                // Inner rings are courtyard holes; only outer building boundaries are exported.
                if (role != "outer" || !member.TryGetProperty("geometry", out JsonElement geometry))
                    continue;

                List<MapPoint> points = ReadGeoPoints(geometry, projection);
                if (MapGeometry.IsClosedRing(points))
                    completed.Add(points);
                else if (points.Count >= 2)
                    pending.Add(points);
            }

            while (pending.Count > 0)
            {
                List<MapPoint> ring = pending[0];
                pending.RemoveAt(0);
                bool joined = true;
                while (!MapGeometry.IsClosedRing(ring) && joined)
                {
                    joined = false;
                    for (int i = 0; i < pending.Count; i++)
                    {
                        if (TryAppend(ring, pending[i]))
                        {
                            pending.RemoveAt(i);
                            joined = true;
                            break;
                        }

                        if (TryPrepend(ring, pending[i]))
                        {
                            pending.RemoveAt(i);
                            joined = true;
                            break;
                        }
                    }
                }

                if (MapGeometry.IsClosedRing(ring))
                    completed.Add(ring);
            }

            return completed;
        }

        private static bool TryAppend(List<MapPoint> ring, IReadOnlyList<MapPoint> segment)
        {
            int last = ring.Count - 1;
            if (MapGeometry.SamePoint(ring[last], segment[0]))
            {
                for (int i = 1; i < segment.Count; i++)
                    ring.Add(segment[i]);
                return true;
            }

            if (MapGeometry.SamePoint(ring[last], segment[segment.Count - 1]))
            {
                for (int i = segment.Count - 2; i >= 0; i--)
                    ring.Add(segment[i]);
                return true;
            }

            return false;
        }

        private static bool TryPrepend(List<MapPoint> ring, IReadOnlyList<MapPoint> segment)
        {
            bool reverse = MapGeometry.SamePoint(ring[0], segment[0]);
            if (!reverse && !MapGeometry.SamePoint(ring[0], segment[segment.Count - 1]))
                return false;

            var joined = new List<MapPoint>(segment.Count + ring.Count - 1);
            if (reverse)
            {
                for (int i = segment.Count - 1; i > 0; i--)
                    joined.Add(segment[i]);
            }
            else
            {
                for (int i = 0; i < segment.Count - 1; i++)
                    joined.Add(segment[i]);
            }
            joined.AddRange(ring);
            ring.Clear();
            ring.AddRange(joined);
            return true;
        }

        private static List<MapPoint> ReadElementGeometry(JsonElement element, MapProjection projection)
        {
            if (!element.TryGetProperty("geometry", out JsonElement geometry))
                return new List<MapPoint>();
            return ReadGeoPoints(geometry, projection);
        }

        private static List<List<MapPoint>> ReadElementLinePaths(
            JsonElement element,
            MapProjection projection)
        {
            var paths = new List<List<MapPoint>>();
            if (GetString(element, "type") == "way")
            {
                List<MapPoint> way = ReadElementGeometry(element, projection);
                if (way.Count >= 2)
                    paths.Add(way);
                return paths;
            }

            if (!element.TryGetProperty("members", out JsonElement members)
                || members.ValueKind != JsonValueKind.Array)
                return paths;

            foreach (JsonElement member in members.EnumerateArray())
            {
                if (GetString(member, "role") == "inner"
                    || !member.TryGetProperty("geometry", out JsonElement geometry))
                    continue;

                List<MapPoint> line = ReadGeoPoints(geometry, projection);
                if (line.Count >= 2)
                    paths.Add(line);
            }
            return paths;
        }

        private static List<MapPoint> ReadGeoPoints(JsonElement geometry, MapProjection projection)
        {
            var points = new List<MapPoint>();
            if (geometry.ValueKind != JsonValueKind.Array)
                return points;

            foreach (JsonElement coordinate in geometry.EnumerateArray())
            {
                if (!coordinate.TryGetProperty("lat", out JsonElement lat)
                    || !coordinate.TryGetProperty("lon", out JsonElement lon))
                    continue;
                points.Add(projection.Project(new GeoCoordinate(lat.GetDouble(), lon.GetDouble())));
            }
            return points;
        }

        private static Dictionary<string, string> ReadTags(JsonElement tags)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty property in tags.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                    result[property.Name] = property.Value.GetString();
            }
            return result;
        }

        private static string GetString(JsonElement element, string propertyName)
        {
            return element.TryGetProperty(propertyName, out JsonElement value)
                ? value.ToString()
                : string.Empty;
        }

        private static double RoadWidthMeters(string roadClass, IReadOnlyDictionary<string, string> tags)
        {
            if (tags.TryGetValue("width", out string widthTag) && TryParseMeters(widthTag, out double taggedWidth))
                return taggedWidth;

            if (tags.TryGetValue("lanes", out string lanesTag)
                && double.TryParse(lanesTag.Split(';')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double lanes)
                && lanes > 0d)
                return Math.Round(Math.Max(2d, lanes * 3d), 1);

            switch (roadClass)
            {
                case "motorway": return 12d;
                case "trunk": return 10d;
                case "primary": return 8d;
                case "secondary": return 7d;
                case "tertiary": return 6d;
                case "residential": return 5d;
                case "service": return 3d;
                case "cycleway": return 2.5d;
                case "footway":
                case "path": return 1.5d;
                case "track": return 3d;
                default: return 4d;
            }
        }

        private static bool TryParseMeters(string text, out double value)
        {
            string token = text.Trim().Split(';')[0].Trim();
            bool feet = token.EndsWith("ft", StringComparison.OrdinalIgnoreCase);
            token = token.Replace("ft", "", StringComparison.OrdinalIgnoreCase)
                .Replace("m", "", StringComparison.OrdinalIgnoreCase)
                .Trim();
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || value <= 0d)
                return false;
            if (feet)
                value *= 0.3048d;
            return true;
        }
    }
}
