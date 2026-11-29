using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using Newtonsoft.Json;
using UnityEngine;

namespace AirSketch.App
{
    /// <summary>
    /// Loads <see cref="LevelDef"/> JSONs from <c>Resources/Levels</c> and converts
    /// them into <see cref="GenParams"/> for <see cref="CityGenerator"/>.
    /// </summary>
    public static class LevelLoader
    {
        public const string ResourcesFolder = "Levels";

        public static LevelDef Load(int levelId)
        {
            string path = $"{ResourcesFolder}/level_{levelId:D2}";
            TextAsset asset = Resources.Load<TextAsset>(path);
            if (asset == null)
                throw new InvalidOperationException($"Level JSON not found in Resources at '{path}'.");

            return Parse(asset.text);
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
