using Newtonsoft.Json;

namespace AirSketch.App
{
    /// <summary>
    /// Static level definition deserialised from JSON (Blueprint §6.4).
    /// </summary>
    public sealed class LevelDef
    {
        [JsonProperty("id")]
        public int Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("archetype")]
        public string Archetype { get; set; }

        [JsonProperty("cutBuildArchetype")]
        public string CutBuildArchetype { get; set; }

        [JsonProperty("seed")]
        public int Seed { get; set; }

        [JsonProperty("mapSize")]
        public int[] MapSize { get; set; }

        [JsonProperty("drones")]
        public int Drones { get; set; }

        [JsonProperty("minRouteLength")]
        public float MinRouteLength { get; set; }

        [JsonProperty("noFlyZones")]
        public int NoFlyZones { get; set; }

        [JsonProperty("buildingDensity")]
        public float BuildingDensity { get; set; }

        [JsonProperty("weather")]
        public string Weather { get; set; }

        [JsonProperty("windDirection")]
        public float[] WindDirection { get; set; }

        [JsonProperty("batteryMargin")]
        public float BatteryMargin { get; set; }

        [JsonProperty("learnCardId")]
        public string LearnCardId { get; set; }

        /// <summary>
        /// Returns the active archetype, substituting <see cref="CutBuildArchetype"/>
        /// when <c>FIVE_LEVEL_CUT</c> is defined.
        /// </summary>
        public string ResolveArchetype()
        {
#if FIVE_LEVEL_CUT
            return ResolveArchetype(fiveLevelCut: true);
#else
            return ResolveArchetype(fiveLevelCut: false);
#endif
        }

        /// <summary>
        /// Explicit overload for testing both cut-build and full-build archetype resolution.
        /// </summary>
        public string ResolveArchetype(bool fiveLevelCut)
        {
            if (fiveLevelCut && !string.IsNullOrEmpty(CutBuildArchetype))
                return CutBuildArchetype;

            return Archetype;
        }
    }
}
