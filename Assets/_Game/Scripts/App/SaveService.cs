using System;
using System.Collections.Generic;
using System.IO;
using AirSketch.Sim.Scoring;
using Newtonsoft.Json;

namespace AirSketch.App
{
    /// <summary>
    /// Offline JSON save service with atomic .tmp write, .bak backup fallback,
    /// schema migration, and corrupt-save recovery (PRD_v2 §10 / Blueprint §11).
    /// </summary>
    public sealed class SaveService
    {
        public const string SaveFileName = "save.json";
        public const string TempFileName = "save.json.tmp";
        public const string BackupFileName = "save.json.bak";

        public string SaveDirectory { get; }
        public string SavePath { get; }
        public string TempPath { get; }
        public string BackupPath { get; }

        public SaveService(string saveDirectory)
        {
            if (string.IsNullOrEmpty(saveDirectory))
                throw new ArgumentException("Save directory cannot be null or empty.", nameof(saveDirectory));

            SaveDirectory = saveDirectory;
            SavePath = Path.Combine(saveDirectory, SaveFileName);
            TempPath = Path.Combine(saveDirectory, TempFileName);
            BackupPath = Path.Combine(saveDirectory, BackupFileName);
        }

        public static SaveData CreateDefault()
        {
            var data = new SaveData
            {
                SchemaVersion = SaveData.CurrentSchemaVersion,
                HighestUnlockedLevel = 1,
                Levels = new Dictionary<int, LevelProgress>
                {
                    { 1, new LevelProgress { Unlocked = true } }
                },
                Settings = new UserSettings(),
                UnlockedLearnCards = new List<string>()
            };
            return data;
        }

        public SaveData Load()
        {
            if (TryReadValid(SavePath, out SaveData primary))
                return Migrate(primary);

            if (TryReadValid(BackupPath, out SaveData backup))
                return Migrate(backup);

            return CreateDefault();
        }

        public void Save(SaveData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            Directory.CreateDirectory(SaveDirectory);
            data.SchemaVersion = SaveData.CurrentSchemaVersion;

            string json = JsonConvert.SerializeObject(data, Formatting.Indented);
            File.WriteAllText(TempPath, json);

            if (File.Exists(SavePath))
                File.Copy(SavePath, BackupPath, overwrite: true);

            if (File.Exists(SavePath))
                File.Delete(SavePath);

            File.Move(TempPath, SavePath);
        }

        public static SaveData Migrate(SaveData data)
        {
            if (data == null)
                return CreateDefault();

            if (data.Levels == null)
                data.Levels = new Dictionary<int, LevelProgress>();
            if (data.Settings == null)
                data.Settings = new UserSettings();
            if (data.UnlockedLearnCards == null)
                data.UnlockedLearnCards = new List<string>();
            if (data.HighestUnlockedLevel < 1)
                data.HighestUnlockedLevel = 1;

            if (!data.Levels.ContainsKey(1))
                data.Levels[1] = new LevelProgress { Unlocked = true };
            else
                data.Levels[1].Unlocked = true;

            data.SchemaVersion = SaveData.CurrentSchemaVersion;
            return data;
        }

        public void RecordRun(SaveData data, int levelId, ScoreResult score, string learnCardId = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (score == null) throw new ArgumentNullException(nameof(score));

            if (!data.Levels.TryGetValue(levelId, out LevelProgress prog))
            {
                prog = new LevelProgress { Unlocked = true };
                data.Levels[levelId] = prog;
            }

            prog.Attempts++;

            if (!score.AnyFailure)
            {
                if (score.Efficiency > prog.BestEfficiency)
                    prog.BestEfficiency = score.Efficiency;
                if (score.Stars > prog.Stars)
                    prog.Stars = score.Stars;
                if (score.BeatAlgorithm)
                    prog.BeatAlgorithm = true;

                if (score.Stars >= 1)
                {
                    int nextLevel = levelId + 1;
                    if (nextLevel > data.HighestUnlockedLevel)
                        data.HighestUnlockedLevel = nextLevel;

                    if (!data.Levels.TryGetValue(nextLevel, out LevelProgress nextProg))
                    {
                        nextProg = new LevelProgress();
                        data.Levels[nextLevel] = nextProg;
                    }
                    nextProg.Unlocked = true;
                }

                if (!string.IsNullOrEmpty(learnCardId) && !data.UnlockedLearnCards.Contains(learnCardId))
                    data.UnlockedLearnCards.Add(learnCardId);
            }
        }

        private static bool TryReadValid(string path, out SaveData data)
        {
            data = null;
            if (!File.Exists(path))
                return false;

            try
            {
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                    return false;

                SaveData parsed = JsonConvert.DeserializeObject<SaveData>(json);
                if (parsed == null)
                    return false;

                data = parsed;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
