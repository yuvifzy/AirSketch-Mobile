using AirSketch.Sim.Core;

namespace AirSketch.Sim.City
{
    /// <summary>
    /// Parameters controlling procedural city generation (Blueprint §6.1 / §6.4).
    /// </summary>
    public sealed class GenParams
    {
        public readonly GridPos MapSize;
        public readonly int Drones;
        public readonly float MinRouteLength;
        public readonly int NoFlyZones;
        public readonly float BuildingDensity;
        public readonly Vec2 WindDirection;
        public readonly float WindStrength;
        public readonly string ArchetypeId;
        public readonly float SafetyMargin;
        public readonly int MaxRetries;

        public GenParams(
            GridPos mapSize,
            int drones,
            float minRouteLength,
            int noFlyZones,
            float buildingDensity,
            Vec2 windDirection,
            float windStrength,
            string archetypeId,
            float safetyMargin = 0.4f,
            int maxRetries = 32)
        {
            MapSize = mapSize;
            Drones = drones;
            MinRouteLength = minRouteLength;
            NoFlyZones = noFlyZones;
            BuildingDensity = buildingDensity;
            WindDirection = windDirection;
            WindStrength = windStrength;
            ArchetypeId = archetypeId;
            SafetyMargin = safetyMargin;
            MaxRetries = maxRetries;
        }
    }
}
