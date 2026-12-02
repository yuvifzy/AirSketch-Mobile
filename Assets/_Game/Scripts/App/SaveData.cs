using System.Collections.Generic;
using Newtonsoft.Json;

namespace AirSketch.App
{
    public sealed class LevelProgress
    {
        [JsonProperty("unlocked")]
        public bool Unlocked { get; set; }

        [JsonProperty("bestEfficiency")]
        public float BestEfficiency { get; set; }

        [JsonProperty("stars")]
        public int Stars { get; set; }

        [JsonProperty("attempts")]
        public int Attempts { get; set; }

        [JsonProperty("beatAlgorithm")]
        public bool BeatAlgorithm { get; set; }
    }

    public sealed class UserSettings
    {
        [JsonProperty("defaultArMode")]
        public bool DefaultArMode { get; set; }

        [JsonProperty("hapticsEnabled")]
        public bool HapticsEnabled { get; set; } = true;

        [JsonProperty("hapticsIntensity")]
        public float HapticsIntensity { get; set; } = 1.0f;

        [JsonProperty("soundEnabled")]
        public bool SoundEnabled { get; set; } = true;

        [JsonProperty("useMlScorer")]
        public bool UseMlScorer { get; set; } = true;
    }

    /// <summary>
    /// Persistent player progress and settings (PRD_v2 §10 / Blueprint §11).
    /// </summary>
    public sealed class SaveData
    {
        public const int CurrentSchemaVersion = 1;

        [JsonProperty("schemaVersion")]
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        [JsonProperty("highestUnlockedLevel")]
        public int HighestUnlockedLevel { get; set; } = 1;

        [JsonProperty("levels")]
        public Dictionary<int, LevelProgress> Levels { get; set; } = new Dictionary<int, LevelProgress>();

        [JsonProperty("settings")]
        public UserSettings Settings { get; set; } = new UserSettings();

        [JsonProperty("unlockedLearnCards")]
        public List<string> UnlockedLearnCards { get; set; } = new List<string>();

        public bool IsLevelUnlocked(int levelId)
        {
            if (levelId <= 1) return true;
            if (levelId <= HighestUnlockedLevel) return true;
            return Levels != null && Levels.TryGetValue(levelId, out LevelProgress p) && p.Unlocked;
        }
    }
}
