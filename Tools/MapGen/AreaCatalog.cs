using System;
using System.Collections.Generic;

namespace AirSketch.Tools.MapGen
{
    public sealed class MapArea
    {
        public string Slug { get; }
        public string Name { get; }
        public GeoCoordinate TableCentre { get; }
        public double WidthMeters { get; }
        public double HeightMeters { get; }

        public MapArea(
            string slug,
            string name,
            double latitude,
            double longitude,
            double widthMeters = 500d,
            double heightMeters = 900d)
        {
            Slug = slug;
            Name = name;
            TableCentre = new GeoCoordinate(latitude, longitude);
            WidthMeters = widthMeters;
            HeightMeters = heightMeters;
        }
    }

    public static class AreaCatalog
    {
        public static readonly IReadOnlyDictionary<string, MapArea> Areas
            = new Dictionary<string, MapArea>(StringComparer.OrdinalIgnoreCase)
            {
                {
                    "electronic-city",
                    new MapArea("electronic-city", "Electronic City Phase 1", 12.845d, 77.660d)
                },
                {
                    "hsr-layout",
                    new MapArea("hsr-layout", "HSR Layout", 12.912d, 77.645d)
                },
            };

        public static MapArea Get(string slug)
        {
            if (slug == null || !Areas.TryGetValue(slug, out MapArea area))
                throw new ArgumentException("Unknown area slug: " + (slug ?? "<null>"), nameof(slug));
            return area;
        }
    }
}
