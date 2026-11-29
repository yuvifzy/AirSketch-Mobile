#if UNITY_5_3_OR_NEWER
using System.Collections.Generic;
using System.IO;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class LevelLoaderAndConfigTests
    {
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void Levels1To5_LoadAndGenerateSolvableMaps(int levelId)
        {
            LevelDef def = LevelLoader.Load(levelId);
            Assert.That(def.Id, Is.EqualTo(levelId));

            GenParams genParams = LevelLoader.ToGenParams(def, fiveLevelCut: false);
            var physics = new PhysicsConfig();

            CityData city = CityGenerator.Generate(genParams, def.Seed, physics);
            List<List<Vec2>> paths = PrioritisedPlanner.Plan(city, physics, genParams.SafetyMargin);

            Assert.That(paths, Is.Not.Null);
            Assert.That(paths.Count, Is.EqualTo(def.Drones));
        }

        [Test]
        public void FiveLevelCut_SwapsLevel5ArchetypeToManhattanGridPark()
        {
            LevelDef level5 = LevelLoader.Load(5);

            Assert.That(level5.ResolveArchetype(fiveLevelCut: false), Is.EqualTo("irregular_river"));
            Assert.That(level5.ResolveArchetype(fiveLevelCut: true), Is.EqualTo("manhattan_grid_park"));

            GenParams cutParams = LevelLoader.ToGenParams(level5, fiveLevelCut: true);
            Assert.That(cutParams.ArchetypeId, Is.EqualTo("manhattan_grid_park"));

            var physics = new PhysicsConfig();
            CityData cutCity = CityGenerator.Generate(cutParams, level5.Seed, physics);
            List<List<Vec2>> paths = PrioritisedPlanner.Plan(cutCity, physics, cutParams.SafetyMargin);

            Assert.That(paths, Is.Not.Null);
            Assert.That(paths.Count, Is.EqualTo(level5.Drones));
        }

        [Test]
        public void ConfigJson_ScoreConfig_RoundTrips()
        {
            var original = new ScoreConfig
            {
                WeightLength = 0.35f,
                WeightTime = 0.25f,
                WeightTurns = 0.15f,
                WeightEnergy = 0.25f,
                PenaltyNearMiss = 0.12f,
                PenaltyCongestion = 0.18f,
                Star2Threshold = 68f,
                Star3Threshold = 88f,
            };

            string tempPath = Path.Combine(Path.GetTempPath(), $"airsketch_score_{System.Guid.NewGuid():N}.json");
            try
            {
                ConfigJson.SaveScoreConfig(original, tempPath);
                ScoreConfig loaded = ConfigJson.LoadScoreConfig(tempPath);

                Assert.That(loaded.WeightLength, Is.EqualTo(original.WeightLength));
                Assert.That(loaded.WeightTime, Is.EqualTo(original.WeightTime));
                Assert.That(loaded.WeightTurns, Is.EqualTo(original.WeightTurns));
                Assert.That(loaded.WeightEnergy, Is.EqualTo(original.WeightEnergy));
                Assert.That(loaded.PenaltyNearMiss, Is.EqualTo(original.PenaltyNearMiss));
                Assert.That(loaded.PenaltyCongestion, Is.EqualTo(original.PenaltyCongestion));
                Assert.That(loaded.Star2Threshold, Is.EqualTo(original.Star2Threshold));
                Assert.That(loaded.Star3Threshold, Is.EqualTo(original.Star3Threshold));
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        [Test]
        public void ConfigJson_PhysicsConfig_RoundTrips()
        {
            var original = new PhysicsConfig
            {
                CruiseSpeed = 5f,
                TurnTimeCost = 0.3f,
                DroneRadius = 0.45f,
                NearMissSafeMargin = 0.7f,
                DroneSeparation = 2.2f,
                EnergyPerCell = 1.1f,
                EnergyPerTurn90 = 1.6f,
                TurnThresholdDeg = 20f,
            };

            string json = ConfigJson.SerializePhysicsConfig(original);
            PhysicsConfig loaded = ConfigJson.DeserializePhysicsConfig(json);

            Assert.That(loaded.CruiseSpeed, Is.EqualTo(original.CruiseSpeed));
            Assert.That(loaded.TurnTimeCost, Is.EqualTo(original.TurnTimeCost));
            Assert.That(loaded.DroneRadius, Is.EqualTo(original.DroneRadius));
            Assert.That(loaded.NearMissSafeMargin, Is.EqualTo(original.NearMissSafeMargin));
            Assert.That(loaded.DroneSeparation, Is.EqualTo(original.DroneSeparation));
            Assert.That(loaded.EnergyPerCell, Is.EqualTo(original.EnergyPerCell));
            Assert.That(loaded.EnergyPerTurn90, Is.EqualTo(original.EnergyPerTurn90));
            Assert.That(loaded.TurnThresholdDeg, Is.EqualTo(original.TurnThresholdDeg));
        }
    }
}
#endif
