using System;
using System.Collections.Generic;
using System.IO;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using Newtonsoft.Json;
using UnityEngine;

namespace AirSketch.App
{
    /// <summary>
    /// Loads <see cref="LevelDef"/> JSONs from <c>Resources/Levels</c> and converts
    /// them into <see cref="GenParams"/> for <see cref="CityGenerator"/>,
    /// plus real-map levels (IDs 11 and 12).
    /// </summary>
    public static class LevelLoader
    {
        public const string ResourcesFolder = "Levels";
        public const string RealMapsResourcesFolder = "RealMaps";

        public static bool IsRealMapLevel(int levelId) => levelId == 11 || levelId == 12;

        public static LevelDef Load(int levelId)
        {
            string path = $"{ResourcesFolder}/level_{levelId:D2}";
            TextAsset asset = Resources.Load<TextAsset>(path);
            if (asset != null)
                return Parse(asset.text);

            if (IsRealMapLevel(levelId))
                return CreateRealMapLevelDef(RealMapLevelCatalog.GetById(levelId));

            throw new InvalidOperationException($"Level JSON not found in Resources at '{path}'.");
        }

        public static RealMapLoadResult LoadRealMap(int levelId, int droneCount = 1, PhysicsConfig physics = null)
        {
            RealMapLevelDefinition def = RealMapLevelCatalog.GetById(levelId);
            TextAsset asset = Resources.Load<TextAsset>($"{RealMapsResourcesFolder}/{def.Slug}");
            if (asset != null)
                return RealMapLoader.LoadJson(def.Slug, asset.text, def.Weather, droneCount, physics);

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return RealMapLoader.LoadRegistered(levelId, projectRoot, droneCount, physics);
        }

        private static LevelDef CreateRealMapLevelDef(RealMapLevelDefinition def)
        {
            return new LevelDef
            {
                Id = def.Id,
                Name = def.Id == 11 ? "Electronic City" : def.DisplayName,
                Archetype = def.Slug,
                Seed = def.Id,
                MapSize = new[] { 100, 180 },
                Drones = 1,
                MinRouteLength = 60f,
                NoFlyZones = 0,
                BuildingDensity = 0f,
                Weather = def.Weather,
                WindDirection = new[] { 0.8f, 0.6f },
                BatteryMargin = 1.6f
            };
        }

        public static LevelDef Parse(string json)
        {
            if (string.IsNullOrEmpty(json))
                throw new ArgumentException("Level JSON cannot be null or empty.", nameof(json));

            LevelDef def = JsonConvert.DeserializeObject<LevelDef>(json);
            if (def == null)
                throw new InvalidOperationException("Failed to deserialise LevelDef JSON.");
            return def;
        }

        public static List<LevelDef> LoadAll()
        {
            TextAsset[] assets = Resources.LoadAll<TextAsset>(ResourcesFolder);
            var list = new List<LevelDef>(assets.Length);
            for (int i = 0; i < assets.Length; i++)
                list.Add(Parse(assets[i].text));

            list.Sort((a, b) => a.Id.CompareTo(b.Id));
#if FIVE_LEVEL_CUT
            if (list.Count > 5)
                list.RemoveRange(5, list.Count - 5);
#else
            IReadOnlyList<RealMapLevelDefinition> realLevels = RealMapLevelCatalog.Levels;
            for (int r = 0; r < realLevels.Count; r++)
            {
                int realId = realLevels[r].Id;
                bool exists = false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Id == realId) { exists = true; break; }
                }
                if (!exists)
                    list.Add(CreateRealMapLevelDef(realLevels[r]));
            }
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
#endif
            return list;
        }

        public static GenParams ToGenParams(LevelDef def)
        {
#if FIVE_LEVEL_CUT
            return ToGenParams(def, fiveLevelCut: true);
#else
            return ToGenParams(def, fiveLevelCut: false);
#endif
        }

        public static GenParams ToGenParams(LevelDef def, bool fiveLevelCut)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (def.MapSize == null || def.MapSize.Length < 2)
                throw new ArgumentException("LevelDef.MapSize must have 2 elements.", nameof(def));

            var mapSize = new GridPos(def.MapSize[0], def.MapSize[1]);
            Vec2 windDir = (def.WindDirection != null && def.WindDirection.Length >= 2)
                ? new Vec2(def.WindDirection[0], def.WindDirection[1])
                : Vec2.Right;

            PhysicsConfig.WeatherPreset weather = PhysicsConfig.GetPreset(
                string.IsNullOrEmpty(def.Weather) ? "clear" : def.Weather);

            return new GenParams(
                mapSize: mapSize,
                drones: def.Drones,
                minRouteLength: def.MinRouteLength,
                noFlyZones: def.NoFlyZones,
                buildingDensity: def.BuildingDensity,
                windDirection: windDir,
                windStrength: weather.WindStrength,
                archetypeId: def.ResolveArchetype(fiveLevelCut));
        }
    }
}
