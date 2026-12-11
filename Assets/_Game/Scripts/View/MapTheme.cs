using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Pure data colour theme for 3D real-map city meshes.
    /// All city mesh colours are read from a <see cref="MapTheme"/> instance.
    /// </summary>
    public sealed class MapTheme
    {
        public readonly Color32 BuildingRoof;
        public readonly Color32 BuildingWall;
        public readonly Color32 Road;
        public readonly Color32 Park;
        public readonly Color32 Water;
        public readonly Color32 Ground;
        public readonly Color32 Window;

        /// <summary>Multiplier applied to wall base vertices for fake ambient occlusion.</summary>
        public readonly float WallBaseAoFactor;

        /// <summary>Maximum per-building deterministic brightness variation (e.g. 0.06 = ±6%).</summary>
        public readonly float BuildingTintRange;

        public MapTheme(
            Color32 buildingRoof,
            Color32 buildingWall,
            Color32 road,
            Color32 park,
            Color32 water,
            Color32 ground,
            Color32 window,
            float wallBaseAoFactor = 0.62f,
            float buildingTintRange = 0.06f)
        {
            BuildingRoof = buildingRoof;
            BuildingWall = buildingWall;
            Road = road;
            Park = park;
            Water = water;
            Ground = ground;
            Window = window;
            WallBaseAoFactor = wallBaseAoFactor;
            BuildingTintRange = buildingTintRange;
        }

        public static readonly MapTheme LightTheme = new MapTheme(
            buildingRoof: new Color32(236, 230, 218, 255),
            buildingWall: new Color32(204, 196, 182, 255),
            road:         new Color32(92, 98, 108, 255),
            park:         new Color32(166, 214, 158, 255),
            water:        new Color32(122, 184, 232, 255),
            ground:       new Color32(246, 240, 228, 255),
            window:       new Color32(58, 74, 94, 255),
            wallBaseAoFactor: 0.62f,
            buildingTintRange: 0.06f);
    }
}
