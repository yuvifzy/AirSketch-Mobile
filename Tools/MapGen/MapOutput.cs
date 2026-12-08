using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirSketch.Tools.MapGen
{
    public sealed class RealMapDocument
    {
        public int SchemaVersion { get; set; }
        public string Name { get; set; }
        public MapCentre Centre { get; set; }
        public MapSize SizeMeters { get; set; }
        public List<BuildingFeature> Buildings { get; set; } = new List<BuildingFeature>();
        public List<RoadFeature> Roads { get; set; } = new List<RoadFeature>();
        public List<ShapeFeature> Parks { get; set; } = new List<ShapeFeature>();
        public List<ShapeFeature> Water { get; set; } = new List<ShapeFeature>();
    }

    public sealed class MapCentre
    {
        public double Lat { get; set; }
        public double Lon { get; set; }
    }

    public sealed class MapSize
    {
        public double Width { get; set; }
        public double Height { get; set; }
    }

    public sealed class BuildingFeature
    {
        public string Id { get; set; }
        public List<MapPoint> Ring { get; set; }
        public double Height { get; set; }
        public string HeightSource { get; set; }
    }

    public sealed class RoadFeature
    {
        public string Id { get; set; }

        [JsonPropertyName("class")]
        public string Class { get; set; }

        public double WidthMeters { get; set; }
        public List<MapPoint> Points { get; set; }
    }

    public sealed class ShapeFeature
    {
        public string Id { get; set; }
        public string GeometryType { get; set; }
        public List<List<MapPoint>> Parts { get; set; }
    }

    public readonly struct HeightEstimate
    {
        public double Meters { get; }
        public string Source { get; }

        public HeightEstimate(double meters, string source)
        {
            Meters = meters;
            Source = source;
        }
    }

    public static class MapOutput
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        public static byte[] Serialize(RealMapDocument document)
        {
            return JsonSerializer.SerializeToUtf8Bytes(document, Options);
        }
    }
}
