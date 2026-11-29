using System;
using System.IO;
using AirSketch.Sim.Scoring;
using Newtonsoft.Json;

namespace AirSketch.App
{
    /// <summary>
    /// JSON load/save helpers for <see cref="ScoreConfig"/> and <see cref="PhysicsConfig"/>
    /// using Newtonsoft.Json (Blueprint §4.2).
    /// </summary>
    public static class ConfigJson
    {
        public static string SerializeScoreConfig(ScoreConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            return JsonConvert.SerializeObject(config, Formatting.Indented);
        }

        public static ScoreConfig DeserializeScoreConfig(string json)
        {
            if (string.IsNullOrEmpty(json))
                throw new ArgumentException("JSON cannot be null or empty.", nameof(json));
            return JsonConvert.DeserializeObject<ScoreConfig>(json);
        }

        public static void SaveScoreConfig(ScoreConfig config, string path)
            => File.WriteAllText(path, SerializeScoreConfig(config));

        public static ScoreConfig LoadScoreConfig(string path)
            => DeserializeScoreConfig(File.ReadAllText(path));

        public static string SerializePhysicsConfig(PhysicsConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            return JsonConvert.SerializeObject(config, Formatting.Indented);
        }

        public static PhysicsConfig DeserializePhysicsConfig(string json)
        {
            if (string.IsNullOrEmpty(json))
                throw new ArgumentException("JSON cannot be null or empty.", nameof(json));
            return JsonConvert.DeserializeObject<PhysicsConfig>(json);
        }

        public static void SavePhysicsConfig(PhysicsConfig config, string path)
            => File.WriteAllText(path, SerializePhysicsConfig(config));

        public static PhysicsConfig LoadPhysicsConfig(string path)
            => DeserializePhysicsConfig(File.ReadAllText(path));
    }
}
