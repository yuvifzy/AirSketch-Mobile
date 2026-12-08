using System;
using System.Collections.Generic;
using System.Globalization;

namespace AirSketch.Tools.MapGen
{
    public static class HeightRules
    {
        private const double LevelHeightMeters = 3.2d;

        public static HeightEstimate Calculate(
            IReadOnlyDictionary<string, string> tags,
            double footprintAreaSquareMeters,
            string osmId)
        {
            if (tags != null
                && tags.TryGetValue("height", out string heightTag)
                && TryParseHeight(heightTag, out double taggedHeight))
            {
                return new HeightEstimate(taggedHeight, "osm");
            }

            if (tags != null
                && tags.TryGetValue("building:levels", out string levelsTag)
                && double.TryParse(levelsTag, NumberStyles.Float, CultureInfo.InvariantCulture, out double levels)
                && levels > 0d)
            {
                return new HeightEstimate(Math.Round(levels * LevelHeightMeters, 1), "estimated");
            }

            string buildingType = tags != null && tags.TryGetValue("building", out string value)
                ? value.ToLowerInvariant()
                : "yes";
            double baseHeight = buildingType switch
            {
                "apartments" or "commercial" or "office" or "retail" => 12.8d,
                "industrial" => 9.6d,
                "warehouse" => 8d,
                "garage" or "shed" => 3.2d,
                "house" or "detached" or "residential" => 6.4d,
                _ => 6.4d,
            };
            double areaScale = Math.Sqrt(Math.Max(20d, footprintAreaSquareMeters) / 100d);
            areaScale = Math.Max(0.7d, Math.Min(2d, areaScale));
            double jitter = 0.9d + PcgStyleUnit(osmId) * 0.2d;
            return new HeightEstimate(Math.Round(baseHeight * areaScale * jitter, 1), "estimated");
        }

        private static bool TryParseHeight(string value, out double meters)
        {
            meters = 0d;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            string token = value.Trim().Split(';')[0].Trim();
            bool feet = token.EndsWith("ft", StringComparison.OrdinalIgnoreCase)
                || token.EndsWith("feet", StringComparison.OrdinalIgnoreCase)
                || token.EndsWith("foot", StringComparison.OrdinalIgnoreCase)
                || token.EndsWith("'", StringComparison.Ordinal);
            token = token.Replace("meters", "", StringComparison.OrdinalIgnoreCase)
                .Replace("meter", "", StringComparison.OrdinalIgnoreCase)
                .Replace("metres", "", StringComparison.OrdinalIgnoreCase)
                .Replace("metre", "", StringComparison.OrdinalIgnoreCase)
                .Replace("feet", "", StringComparison.OrdinalIgnoreCase)
                .Replace("foot", "", StringComparison.OrdinalIgnoreCase)
                .Replace("ft", "", StringComparison.OrdinalIgnoreCase)
                .Replace("m", "", StringComparison.OrdinalIgnoreCase)
                .Replace("'", "", StringComparison.Ordinal)
                .Trim();

            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                || number <= 0d)
            {
                return false;
            }

            meters = Math.Round(feet ? number * 0.3048d : number, 1);
            return true;
        }

        private static double PcgStyleUnit(string id)
        {
            ulong hash = 14695981039346656037UL;
            string text = id ?? string.Empty;
            for (int i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 1099511628211UL;
            }

            uint state = unchecked((uint)(hash ^ (hash >> 32)));
            state = unchecked(state * 747796405u + 2891336453u);
            uint shift = (state >> 28) + 4u;
            uint word = unchecked(((state >> (int)shift) ^ state) * 277803737u);
            word = (word >> 22) ^ word;
            return word / (double)uint.MaxValue;
        }
    }
}
