using UnityEngine;

namespace AirSketch.View
{
    public readonly struct BuildingColorPair
    {
        public readonly Color32 Roof;
        public readonly Color32 Wall;

        public BuildingColorPair(Color32 roof, Color32 wall)
        {
            Roof = roof;
            Wall = wall;
        }
    }

    /// <summary>
    /// Pure data colour theme for 3D real-map city meshes.
    /// All city mesh colours are read from a <see cref="MapTheme"/> instance.
    /// </summary>
    public sealed class MapTheme
    {
        public readonly Color32 BuildingRoof;
        public readonly Color32 BuildingWall;
        public readonly BuildingColorPair[] BuildingPalette;
        public readonly Color32 Road;
        public readonly Color32 Park;
        public readonly Color32 Water;
        public readonly Color32 Ground;
        public readonly Color32 Window;
        public readonly Color32 NoFlyZoneColor;
        public readonly Color32 PadStartColor;
        public readonly Color32 PadGoalColor;
        public readonly Color SkyColor;

        /// <summary>Multiplier applied to wall base vertices for fake ambient occlusion.</summary>
        public readonly float WallBaseAoFactor;

        /// <summary>Directional brightness contrast (+/-) between lit and shaded wall faces.</summary>
        public readonly float WallDirectionalContrast;

        /// <summary>Maximum per-building deterministic brightness variation (e.g. 0.04 = ±4%).</summary>
        public readonly float BuildingTintRange;

        /// <summary>Flat ambient lighting colour for CityVertexColor shader.</summary>
        public readonly Color AmbientColor;

        /// <summary>Directional Lambert light intensity for CityVertexColor shader.</summary>
        public readonly float LightIntensity;

        public MapTheme(
            Color32 buildingRoof,
            Color32 buildingWall,
            BuildingColorPair[] buildingPalette,
            Color32 road,
            Color32 park,
            Color32 water,
            Color32 ground,
            Color32 window,
            Color32 noFlyZoneColor,
            Color32 padStartColor,
            Color32 padGoalColor,
            Color skyColor,
            float wallBaseAoFactor = 0.48f,
            float wallDirectionalContrast = 0.16f,
            float buildingTintRange = 0.04f,
            Color? ambientColor = null,
            float lightIntensity = 0.65f)
        {
            BuildingRoof = buildingRoof;
            BuildingWall = buildingWall;
            BuildingPalette = buildingPalette;
            Road = road;
            Park = park;
            Water = water;
            Ground = ground;
            Window = window;
            NoFlyZoneColor = noFlyZoneColor;
            PadStartColor = padStartColor;
            PadGoalColor = padGoalColor;
            SkyColor = skyColor;
            WallBaseAoFactor = wallBaseAoFactor;
            WallDirectionalContrast = wallDirectionalContrast;
            BuildingTintRange = buildingTintRange;
            AmbientColor = ambientColor ?? new Color(0.62f, 0.62f, 0.64f, 1f);
            LightIntensity = lightIntensity;
        }

        public void GetBuildingColors(string id, out Color32 roof, out Color32 wall)
        {
            uint hash = HashId(id);
            if (BuildingPalette != null && BuildingPalette.Length > 0)
            {
                BuildingColorPair pair = BuildingPalette[(int)(hash % (uint)BuildingPalette.Length)];
                roof = pair.Roof;
                wall = pair.Wall;
            }
            else
            {
                roof = BuildingRoof;
                wall = BuildingWall;
            }

            if (BuildingTintRange > 0f && !string.IsNullOrEmpty(id))
            {
                float normalized = ((hash >> 16) & 0xFFFFu) / 65535f;
                float mult = 1f + (normalized * 2f - 1f) * BuildingTintRange;
                roof = ScaleColor(roof, mult);
                wall = ScaleColor(wall, mult);
            }
        }

        public static uint HashId(string id)
        {
            if (string.IsNullOrEmpty(id)) return 2166136261u;
            uint hash = 2166136261u;
            for (int i = 0; i < id.Length; i++)
            {
                hash ^= id[i];
                hash *= 16777619u;
            }
            return hash;
        }

        public static Color32 ScaleColor(Color32 c, float m)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * m), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * m), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * m), 0, 255),
                c.a);
        }

        public static readonly MapTheme LightTheme = new MapTheme(
            buildingRoof: new Color32(236, 222, 198, 255),
            buildingWall: new Color32(206, 188, 162, 255),
            buildingPalette: new[]
            {
                new BuildingColorPair(new Color32(236, 222, 198, 255), new Color32(204, 188, 162, 255)), // warm beige
                new BuildingColorPair(new Color32(206, 216, 228, 255), new Color32(172, 184, 198, 255)), // soft blue-grey
                new BuildingColorPair(new Color32(226, 174, 148, 255), new Color32(194, 140, 116, 255)), // terracotta
                new BuildingColorPair(new Color32(244, 240, 232, 255), new Color32(212, 206, 196, 255)), // off-white
                new BuildingColorPair(new Color32(214, 214, 210, 255), new Color32(182, 182, 178, 255)), // light concrete
            },
            road:           new Color32(58, 62, 70, 255),     // dark asphalt
            park:           new Color32(94, 184, 108, 255),   // clear green
            water:          new Color32(54, 138, 222, 255),   // clear saturated blue
            ground:         new Color32(226, 224, 218, 255),  // warm light grey
            window:         new Color32(58, 74, 94, 255),
            noFlyZoneColor: new Color32(255, 77, 77, 88),     // translucent red
            padStartColor:  new Color32(46, 212, 122, 255),   // bright green
            padGoalColor:   new Color32(59, 108, 255, 255),   // bright blue
            skyColor:       new Color(0.68f, 0.83f, 0.96f, 1f),
            wallBaseAoFactor: 0.48f,
            wallDirectionalContrast: 0.16f,
            buildingTintRange: 0.04f,
            ambientColor: new Color(0.62f, 0.62f, 0.64f, 1f),
            lightIntensity: 0.65f);
    }
}
