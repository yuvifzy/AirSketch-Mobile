using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class SimIntegrationTests
    {
        private readonly struct LevelSpec
        {
            public readonly int Id;
            public readonly GenParams Params;
            public readonly int Seed;
            public readonly string Weather;
            public readonly float BatteryMargin;

            public LevelSpec(int id, GenParams genParams, int seed, string weather, float batteryMargin)
            {
                Id = id;
                Params = genParams;
                Seed = seed;
                Weather = weather;
                BatteryMargin = batteryMargin;
            }
        }

        private static LevelSpec[] Levels1To5()
        {
            return new[]
            {
                new LevelSpec(1, new GenParams(new GridPos(40, 40), 1, 25f, 1, 0.30f, Vec2.Right, 0.00f, CityGenerator.ArchetypeOrganicGridParks), 1001, "clear",  2.00f),
                new LevelSpec(2, new GenParams(new GridPos(50, 50), 1, 35f, 2, 0.35f, Vec2.Right, 0.25f, CityGenerator.ArchetypePeninsulaCoast),   1002, "breeze", 1.80f),
                new LevelSpec(3, new GenParams(new GridPos(55, 55), 1, 40f, 3, 0.40f, Vec2.Up,    0.25f, CityGenerator.ArchetypeRadialAxis),       1003, "breeze", 1.65f),
                new LevelSpec(4, new GenParams(new GridPos(60, 60), 2, 40f, 3, 0.40f, Vec2.Right, 0.00f, CityGenerator.ArchetypeRadialStar),       1004, "clear",  1.60f),
                new LevelSpec(5, new GenParams(new GridPos(65, 65), 2, 45f, 4, 0.40f, Vec2.Right, 0.50f, CityGenerator.ArchetypeIrregularRiver),   1005, "wind",   1.50f),
            };
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void Levels1To5_ReferencePaths_ScoreNear100AndCostNear1_AndDeterministic100Runs(int levelIndex)
        {
            LevelSpec spec = Levels1To5()[levelIndex];
            var physics = new PhysicsConfig();
            var scoreCfg = new ScoreConfig();
            PhysicsConfig.WeatherPreset weather = PhysicsConfig.GetPreset(spec.Weather);

            CityData city = CityGenerator.Generate(spec.Params, spec.Seed, physics);
            ReferenceMetrics refs = ReferenceMetrics.Compute(city, physics, weather, spec.Params.SafetyMargin);

            var refPaths = new List<IReadOnlyList<Vec2>>(refs.Count);
            var capacities = new float[refs.Count];
            var delays = new float[refs.Count];
            for (int d = 0; d < refs.Count; d++)
            {
                refPaths.Add(refs[d].Path);
                capacities[d] = spec.BatteryMargin * refs[d].Energy;
            }

            ScoreResult baselineScore = null;
            for (int run = 0; run < 100; run++)
            {
                var sim = new Simulator(city, refPaths, capacities, delays, physics, weather);
                IReadOnlyList<SimResult> simResults = sim.RunToCompletion();
                ScoreResult score = CostFunction.Evaluate(simResults, refs, sim.NearMissCount, sim.CongestionIndex, scoreCfg);

                if (run == 0)
                {
                    baselineScore = score;
                    if (spec.Id == 5)
                    {
                        Assert.That(score.AnyFailure, Is.True,
                            "W1 wind drift is expected to push the level 5 reference route into a no-fly zone.");
                        Assert.That(simResults[0].Status, Is.EqualTo(DroneStatus.Arrived));
                        Assert.That(simResults[1].FailReason, Is.EqualTo(FailReason.NoFlyZone));
                    }
                    else
                    {
                        Assert.That(score.AnyFailure, Is.False, $"Level {spec.Id} reference path failed");
                        // Multi-drone reference paths may incur small congestion if routes share a block;
                        // single-drone levels have 0 congestion and exact 1.0 cost.
                        if (spec.Params.Drones == 1)
                        {
                            Assert.That(score.CostLevel, Is.EqualTo(1.0f).Within(0.02f), $"Level {spec.Id} Cost_level");
                            Assert.That(score.Efficiency, Is.EqualTo(100f).Within(2.0f), $"Level {spec.Id} Efficiency");
                        }
                        else
                        {
                            Assert.That(score.Drones[0].CostDrone, Is.EqualTo(1.0f).Within(0.02f));
                            Assert.That(score.Drones[1].CostDrone, Is.EqualTo(1.0f).Within(0.02f));
                            Assert.That(score.Efficiency, Is.GreaterThan(80f));
                        }
                    }
                }
                else
                {
                    Assert.That(score.CostLevel, Is.EqualTo(baselineScore.CostLevel));
                    Assert.That(score.Efficiency, Is.EqualTo(baselineScore.Efficiency));
                    Assert.That(score.Stars, Is.EqualTo(baselineScore.Stars));
                }
            }
        }

        [Test]
        public void FullPipeline_AllFourFailConditions_GiveZeroEfficiency()
        {
            var physics = new PhysicsConfig();
            var scoreCfg = new ScoreConfig();
            var clear = PhysicsConfig.GetPreset("clear");

            var buildings = new List<RectF> { new RectF(new Vec2(12f, 8f), new Vec2(16f, 12f)) };
            var zones = new List<NoFlyZone> { new NoFlyZone(new Vec2(22f, 20f), 2.5f, typeId: 1) };
            var drones = new List<DroneSpec>
            {
                new DroneSpec(new Pad(new Vec2(5f, 10f)), new Pad(new Vec2(30f, 10f))),
                new DroneSpec(new Pad(new Vec2(30f, 10f)), new Pad(new Vec2(5f, 10f))),
            };
            var city = new CityData(new GridPos(40, 40), buildings, zones, drones, Vec2.Right, 0f);
            var refs = new[]
            {
                new DroneReferenceMetrics(25f, 6.25f, 0, 25f, new[] { new Vec2(5f, 10f), new Vec2(30f, 10f) }),
                new DroneReferenceMetrics(25f, 6.25f, 0, 25f, new[] { new Vec2(30f, 10f), new Vec2(5f, 10f) }),
            };

            // 1. Building hit
            ScoreResult bHit = RunAndScore(city, refs,
                new[] { new Vec2(5f, 10f), new Vec2(20f, 10f) },
                new[] { new Vec2(30f, 30f), new Vec2(35f, 30f) },
                200f, 200f, physics, clear, scoreCfg, out FailReason bReason);
            Assert.That(bReason, Is.EqualTo(FailReason.BuildingCollision));
            Assert.That(bHit.Efficiency, Is.EqualTo(0f));
            Assert.That(bHit.Stars, Is.EqualTo(0));

            // 2. No-fly zone entry
            ScoreResult zHit = RunAndScore(city, refs,
                new[] { new Vec2(5f, 20f), new Vec2(28f, 20f) },
                new[] { new Vec2(30f, 30f), new Vec2(35f, 30f) },
                200f, 200f, physics, clear, scoreCfg, out FailReason zReason);
            Assert.That(zReason, Is.EqualTo(FailReason.NoFlyZone));
            Assert.That(zHit.Efficiency, Is.EqualTo(0f));
            Assert.That(zHit.Stars, Is.EqualTo(0));

            // 3. Drone-drone collision
            ScoreResult dHit = RunAndScore(city, refs,
                new[] { new Vec2(5f, 30f), new Vec2(30f, 30f) },
                new[] { new Vec2(30f, 30f), new Vec2(5f, 30f) },
                200f, 200f, physics, clear, scoreCfg, out FailReason dReason);
            Assert.That(dReason, Is.EqualTo(FailReason.DroneCollision));
            Assert.That(dHit.Efficiency, Is.EqualTo(0f));
            Assert.That(dHit.Stars, Is.EqualTo(0));

            // 4. Battery depletion
            ScoreResult batHit = RunAndScore(city, refs,
                new[] { new Vec2(5f, 30f), new Vec2(30f, 30f) },
                new[] { new Vec2(5f, 35f), new Vec2(10f, 35f) },
                5f, 200f, physics, clear, scoreCfg, out FailReason batReason);
            Assert.That(batReason, Is.EqualTo(FailReason.BatteryDepleted));
            Assert.That(batHit.Efficiency, Is.EqualTo(0f));
            Assert.That(batHit.Stars, Is.EqualTo(0));
        }

        [Test]
        public void RandomPaths_PropertyTest_NoExceptionsAndFiniteOutputs()
        {
            var rng = new Rng(999);
            var physics = new PhysicsConfig();
            var scoreCfg = new ScoreConfig();
            var clear = PhysicsConfig.GetPreset("clear");

            LevelSpec lvl = Levels1To5()[0];
            CityData city = CityGenerator.Generate(lvl.Params, lvl.Seed, physics);
            ReferenceMetrics refs = ReferenceMetrics.Compute(city, physics, clear, lvl.Params.SafetyMargin);

            for (int trial = 0; trial < 50; trial++)
            {
                int count = rng.NextInt(2, 10);
                var poly = new List<Vec2>(count) { city.Drones[0].Start.Center };
                for (int v = 1; v < count - 1; v++)
                    poly.Add(new Vec2(rng.NextFloat(1f, 39f), rng.NextFloat(1f, 39f)));
                poly.Add(city.Drones[0].Goal.Center);

                var sim = new Simulator(
                    city,
                    new IReadOnlyList<Vec2>[] { poly },
                    new[] { lvl.BatteryMargin * refs[0].Energy },
                    new[] { rng.NextFloat(0f, 5f) },
                    physics,
                    clear);
                IReadOnlyList<SimResult> res = sim.RunToCompletion();
                ScoreResult score = CostFunction.Evaluate(res, refs, sim.NearMissCount, sim.CongestionIndex, scoreCfg);
                HintResult hint = HintEngine.PickHint(score, res, new[] { refs[0] }, sim.NearMissCount, sim.CongestionIndex, scoreCfg);

                Assert.That(float.IsFinite(score.CostLevel), Is.True);
                Assert.That(float.IsFinite(score.Efficiency), Is.True);
                Assert.That(score.Efficiency, Is.GreaterThanOrEqualTo(0f).And.LessThanOrEqualTo(100f));
                Assert.That(score.Stars, Is.InRange(0, 3));
                Assert.That(hint.Id, Is.Not.Null);
            }
        }

        private static ScoreResult RunAndScore(
            CityData city,
            DroneReferenceMetrics[] refs,
            IReadOnlyList<Vec2> p0,
            IReadOnlyList<Vec2> p1,
            float cap0,
            float cap1,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            ScoreConfig scoreCfg,
            out FailReason drone0Reason)
        {
            var sim = new Simulator(
                city,
                new[] { p0, p1 },
                new[] { cap0, cap1 },
                new[] { 0f, 0f },
                physics,
                weather);
            IReadOnlyList<SimResult> results = sim.RunToCompletion();
            drone0Reason = results[0].FailReason;
            return CostFunction.Evaluate(results, refs, sim.NearMissCount, sim.CongestionIndex, scoreCfg);
        }
    }
}
