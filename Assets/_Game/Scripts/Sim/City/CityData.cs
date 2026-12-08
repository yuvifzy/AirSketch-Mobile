using System.Collections.Generic;
using AirSketch.Sim.Core;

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
}
