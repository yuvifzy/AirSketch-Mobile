#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.View;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEditor;
using Unity.InferenceEngine;
using UnityEngine;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public sealed class ScorerGoldenVectorTests
    {
        private const string ModelPath = "Assets/_Game/ML/scorer.onnx";
        private const string NormalizationPath = "Assets/_Game/ML/norm.json";

        [Test]
        public void UserSettings_DefaultToMlIncludingLegacySaveData()
        {
            var settings = new UserSettings();
            Assert.That(settings.UseMlScorer, Is.True);

            UserSettings legacySettings =
                JsonConvert.DeserializeObject<UserSettings>("{\"soundEnabled\":false}");
            Assert.That(legacySettings.UseMlScorer, Is.True);
        }

        [Test]
        public void GoldenVectors_FeaturesMatchWithinOneTimesTenToTheMinusFour()
        {
            GoldenVector[] vectors = LoadJson<GoldenVector[]>("golden_vectors.json");
            var contexts = new Dictionary<int, ScoringContext>();

            for (int vectorIndex = 0; vectorIndex < vectors.Length; vectorIndex++)
            {
                GoldenVector vector = vectors[vectorIndex];
                ScoringContext context = GetContext(contexts, vector.levelId);
                IReadOnlyList<Vec2>[] paths = ConvertPaths(vector.paths);
                var actualFeatures = new float[FeatureExtractor.FeatureCount];

                FeatureExtractor.Extract(
                    context.City,
                    new HazardGrid(context.City),
                    paths,
                    context.References,
                    context.Level.BatteryMargin,
                    context.Physics,
                    context.Weather,
                    actualFeatures);

                Assert.That(vector.features.Length, Is.EqualTo(FeatureExtractor.FeatureCount));
                for (int featureIndex = 0; featureIndex < actualFeatures.Length; featureIndex++)
                {
                    Assert.That(
                        actualFeatures[featureIndex],
                        Is.EqualTo(vector.features[featureIndex]).Within(1e-4f),
                        $"{vector.category}, feature {featureIndex}");
                }
            }
        }

        [Test]
        public void GoldenVectors_ScorerOutputsMatchWithinOneTimesTenToTheMinusThree()
        {
            GoldenVector[] vectors = LoadJson<GoldenVector[]>("golden_vectors.json");
            GoldenOutputFile expected = LoadJson<GoldenOutputFile>("golden_expected.json");
            Assert.That(expected.vectors.Length, Is.EqualTo(vectors.Length));

            AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceUpdate);
            ModelAsset model = AssetDatabase.LoadAssetAtPath<ModelAsset>(ModelPath);
            TextAsset normalization = AssetDatabase.LoadAssetAtPath<TextAsset>(NormalizationPath);
            if (model == null || normalization == null)
                Assert.Ignore(
                    "Sentis 2.6.1 ModelAsset/TextAsset assets are unavailable in EditMode. " +
                    "Open the project in Unity, reimport Assets/_Game/ML/scorer.onnx, then run this test again.");

            var contexts = new Dictionary<int, ScoringContext>();
            for (int vectorIndex = 0; vectorIndex < vectors.Length; vectorIndex++)
            {
                GoldenVector vector = vectors[vectorIndex];
                GoldenExpected expectedOutput = expected.vectors[vectorIndex].expected;
                Assert.That(expected.vectors[vectorIndex].levelId, Is.EqualTo(vector.levelId));

                ScoringContext context = GetContext(contexts, vector.levelId);
                IReadOnlyList<Vec2>[] paths = ConvertPaths(vector.paths);
                var exactFallback = new SimScoreSource(
                    context.City,
                    context.References,
                    context.Level.BatteryMargin,
                    context.Physics,
                    context.Weather,
                    new ScoreConfig());

                using (var scorer = new ScorerService(
                           exactFallback,
                           context.City,
                           context.References,
                           context.Level.BatteryMargin,
                           context.Physics,
                           context.Weather,
                           model,
                           normalization))
                {
                    if (!scorer.IsMachineLearning)
                        Assert.Ignore(
                            "Sentis 2.6.1 CPU inference could not initialize in EditMode. " +
                            $"Run the scorer golden-vector check in Play Mode instead. Reason: {scorer.FallbackReason}");

                    bool scored = scorer.TryEstimateScore(
                        paths,
                        new float[paths.Length],
                        out float efficiency,
                        out float failRisk,
                        forceInference: true);

                    if (!scorer.IsMachineLearning)
                        Assert.Ignore(
                            "Sentis 2.6.1 CPU inference is unavailable in EditMode. " +
                            $"Run the scorer golden-vector check in Play Mode instead. Reason: {scorer.FallbackReason}");

                    Assert.That(scored, Is.True);
                    Assert.That(efficiency, Is.EqualTo(expectedOutput.efficiency).Within(1e-3f), vector.category);
                    Assert.That(failRisk, Is.EqualTo(expectedOutput.failRisk).Within(1e-3f), vector.category);
                }
            }
        }

        private static ScoringContext GetContext(
            Dictionary<int, ScoringContext> contexts,
            int levelId)
        {
            if (contexts.TryGetValue(levelId, out ScoringContext context))
                return context;

            LevelDef level = LevelLoader.Load(levelId);
            var physics = new PhysicsConfig();
            GenParams generation = LevelLoader.ToGenParams(level, fiveLevelCut: false);
            PhysicsConfig.WeatherPreset weather = PhysicsConfig.GetPreset(
                string.IsNullOrEmpty(level.Weather) ? "clear" : level.Weather);
            CityData city = CityGenerator.Generate(generation, level.Seed, physics);
            ReferenceMetrics references = ReferenceMetrics.Compute(
                city,
                physics,
                weather,
                generation.SafetyMargin);

            context = new ScoringContext(level, physics, weather, city, references);
            contexts.Add(levelId, context);
            return context;
        }

        private static IReadOnlyList<Vec2>[] ConvertPaths(float[][][] vectorPaths)
        {
            var paths = new IReadOnlyList<Vec2>[vectorPaths.Length];
            for (int drone = 0; drone < vectorPaths.Length; drone++)
            {
                float[][] points = vectorPaths[drone];
                var path = new List<Vec2>(points.Length);
                for (int point = 0; point < points.Length; point++)
                    path.Add(new Vec2(points[point][0], points[point][1]));
                paths[drone] = path;
            }
            return paths;
        }

        private static T LoadJson<T>(string fileName)
        {
            string path = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "Tools",
                "ml",
                fileName));
            Assert.That(File.Exists(path), Is.True, $"Missing golden-vector file: {path}");
            T value = JsonConvert.DeserializeObject<T>(File.ReadAllText(path));
            Assert.That(value, Is.Not.Null, $"Could not parse golden-vector file: {path}");
            return value;
        }

        [Serializable]
        private sealed class GoldenVector
        {
            public int levelId;
            public string category;
            public float[][][] paths;
            public float[] features;
        }

        [Serializable]
        private sealed class GoldenOutputFile
        {
            public GoldenOutput[] vectors;
        }

        [Serializable]
        private sealed class GoldenOutput
        {
            public int levelId;
            public GoldenExpected expected;
        }

        [Serializable]
        private sealed class GoldenExpected
        {
            public float efficiency;
            public float failRisk;
        }

        private sealed class ScoringContext
        {
            public readonly LevelDef Level;
            public readonly PhysicsConfig Physics;
            public readonly PhysicsConfig.WeatherPreset Weather;
            public readonly CityData City;
            public readonly ReferenceMetrics References;

            public ScoringContext(
                LevelDef level,
                PhysicsConfig physics,
                PhysicsConfig.WeatherPreset weather,
                CityData city,
                ReferenceMetrics references)
            {
                Level = level;
                Physics = physics;
                Weather = weather;
                City = city;
                References = references;
            }
        }
    }
}
#endif
