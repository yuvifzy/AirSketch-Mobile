using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class PrioritisedPlannerTests
    {
        private const float Dt = 0.02f;
        private const float BaseClearance = 0.4f;
        private const float ClearanceEpsilon = 1e-4f;

        private static CityData MakeSingleDroneCity(
            GridPos mapSize,
            List<RectF> buildings,
            Vec2 start,
            Vec2 goal)
        {
            return new CityData(
                mapSize,
                buildings,
                new List<NoFlyZone>(),
                new List<DroneSpec> { new DroneSpec(new Pad(start), new Pad(goal)) },
                Vec2.Right,
                0f);
        }

        private static CityData MakeNarrowCorridorCity(float halfWidth)
        {
            const float centerY = 10.5f;
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(0f, 0f), new Vec2(30f, centerY - halfWidth)),
                new RectF(new Vec2(0f, centerY + halfWidth), new Vec2(30f, 20f)),
            };
            return MakeSingleDroneCity(
                new GridPos(30, 20),
                buildings,
                new Vec2(2.5f, centerY),
                new Vec2(27.5f, centerY));
        }

        private static void AssertPathClear(HazardGrid grid, IReadOnlyList<Vec2> path, float clearance)
        {
            Assert.That(path, Is.Not.Null);
            for (int i = 0; i < path.Count - 1; i++)
                Assert.That(grid.SegmentIntersectsHazard(path[i], path[i + 1], clearance), Is.False);
        }

        private static List<Vec2> SampleAtFixedDt(IReadOnlyList<Vec2> path, PhysicsConfig physics, float dt)
        {
            var samples = new List<Vec2>();
            if (path == null || path.Count < 2)
                return samples;

            float speed = physics.CruiseSpeed;
            float turnThreshold = physics.TurnThresholdDeg;
            float turnCost = physics.TurnTimeCost;

            // Build segment list with start/end times including turn delays.
            var segStarts = new List<Vec2>();
            var segEnds = new List<Vec2>();
            var segT0 = new List<float>();
            var segT1 = new List<float>();

            float t = 0f;
            Vec2 prevDir = Vec2.Zero;
            bool hasPrev = false;

            for (int i = 0; i < path.Count - 1; i++)
            {
                Vec2 a = path[i];
                Vec2 b = path[i + 1];
                Vec2 delta = b - a;
                float len = delta.Length;
                if (len < 1e-6f) continue;

                Vec2 dir = delta / len;
                if (hasPrev && Vec2.AngleDegrees(prevDir, dir) > turnThreshold)
                    t += turnCost;

                float dur = len / speed;
                segStarts.Add(a);
                segEnds.Add(b);
                segT0.Add(t);
                segT1.Add(t + dur);

                t += dur;
                prevDir = dir;
                hasPrev = true;
            }

            if (segStarts.Count == 0)
                return samples;

            float totalTime = segT1[segT1.Count - 1];
            for (float cur = 0f; cur <= totalTime + 1e-5f; cur += dt)
            {
                Vec2 pos = segEnds[segEnds.Count - 1];
                for (int s = 0; s < segStarts.Count; s++)
                {
                    if (cur <= segT1[s])
                    {
                        if (cur <= segT0[s])
                        {
                            pos = segStarts[s];
                        }
                        else
                        {
                            float u = (cur - segT0[s]) / (segT1[s] - segT0[s]);
                            pos = segStarts[s] + (segEnds[s] - segStarts[s]) * u;
                        }
                        break;
                    }
                }
                samples.Add(pos);
            }

            return samples;
        }

        private static void AssertPairwiseSeparated(
            List<List<Vec2>> paths,
            PhysicsConfig physics)
        {
            var sampled = new List<List<Vec2>>(paths.Count);
            for (int i = 0; i < paths.Count; i++)
                sampled.Add(SampleAtFixedDt(paths[i], physics, Dt));

            float minSep = physics.DroneSeparation;
            for (int i = 0; i < sampled.Count; i++)
            {
                for (int j = i + 1; j < sampled.Count; j++)
                {
                    int overlap = System.Math.Min(sampled[i].Count, sampled[j].Count);
                    for (int k = 0; k < overlap; k++)
                    {
                        float d = Vec2.Distance(sampled[i][k], sampled[j][k]);
                        Assert.That(d, Is.GreaterThanOrEqualTo(minSep - 1e-3f),
                            $"Drones {i} and {j} came within {d:F3} < {minSep} at step {k} (t={k * Dt:F2}s)");
                    }
                }
            }
        }

        [Test]
        public void Plan_TwoCrossingDrones_NeverComeWithinDroneSeparation()
        {
            var drones = new List<DroneSpec>
            {
                new DroneSpec(new Pad(new Vec2(2.5f, 10.5f)), new Pad(new Vec2(17.5f, 10.5f))),
                new DroneSpec(new Pad(new Vec2(10.5f, 2.5f)), new Pad(new Vec2(10.5f, 17.5f))),
            };
            var city = new CityData(
                new GridPos(20, 20),
                new List<RectF>(),
                new List<NoFlyZone>(),
                drones,
                Vec2.Right,
                0f);
            var physics = new PhysicsConfig();

            List<List<Vec2>> paths = PrioritisedPlanner.Plan(city, physics, safetyMargin: 0.4f);

            Assert.That(paths, Is.Not.Null);
            Assert.That(paths.Count, Is.EqualTo(2));
            AssertPairwiseSeparated(paths, physics);
        }

        [Test]
        public void Plan_ThreeDronesSharedCorridor_AllValidAndSeparated()
        {
            // Wide corridor y in [6, 16] between two long walls
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(6f, 0f), new Vec2(18f, 6f)),
                new RectF(new Vec2(6f, 16f), new Vec2(18f, 22f)),
            };
            var drones = new List<DroneSpec>
            {
                new DroneSpec(new Pad(new Vec2(2.5f, 11.0f)), new Pad(new Vec2(21.5f, 11.0f))),
                new DroneSpec(new Pad(new Vec2(2.5f, 8.5f)),  new Pad(new Vec2(21.5f, 13.5f))),
                new DroneSpec(new Pad(new Vec2(2.5f, 13.5f)), new Pad(new Vec2(21.5f, 8.5f))),
            };
            var city = new CityData(
                new GridPos(24, 22),
                buildings,
                new List<NoFlyZone>(),
                drones,
                Vec2.Right,
                0f);
            var physics = new PhysicsConfig();

            List<List<Vec2>> paths = PrioritisedPlanner.Plan(city, physics, safetyMargin: 0.4f);

            Assert.That(paths, Is.Not.Null);
            Assert.That(paths.Count, Is.EqualTo(3));
            AssertPairwiseSeparated(paths, physics);
        }

        [Test]
        public void Plan_IsDeterministic()
        {
            var drones = new List<DroneSpec>
            {
                new DroneSpec(new Pad(new Vec2(2.5f, 10.5f)), new Pad(new Vec2(17.5f, 10.5f))),
                new DroneSpec(new Pad(new Vec2(10.5f, 2.5f)), new Pad(new Vec2(10.5f, 17.5f))),
            };
            var city = new CityData(
                new GridPos(20, 20),
                new List<RectF>(),
                new List<NoFlyZone>(),
                drones,
                Vec2.Right,
                0f);
            var physics = new PhysicsConfig();

            List<List<Vec2>> p1 = PrioritisedPlanner.Plan(city, physics, safetyMargin: 0.4f);
            List<List<Vec2>> p2 = PrioritisedPlanner.Plan(city, physics, safetyMargin: 0.4f);

            Assert.That(p1, Is.Not.Null);
            Assert.That(p2, Is.Not.Null);
            Assert.That(p1.Count, Is.EqualTo(p2.Count));
            for (int d = 0; d < p1.Count; d++)
            {
                Assert.That(p1[d].Count, Is.EqualTo(p2[d].Count));
                for (int i = 0; i < p1[d].Count; i++)
                    Assert.That(p1[d][i], Is.EqualTo(p2[d][i]));
            }
        }

        [Test]
        public void Plan_HeadOnInNarrowCorridor_ReturnsNull()
        {
            // 1.5-cell-wide corridor at y in [9.25, 10.75]: two drones cannot pass with d_sep = 2.0
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(0f, 0f), new Vec2(20f, 9.25f)),
                new RectF(new Vec2(0f, 10.75f), new Vec2(20f, 20f)),
            };
            var drones = new List<DroneSpec>
            {
                new DroneSpec(new Pad(new Vec2(2.5f, 10f)), new Pad(new Vec2(17.5f, 10f))),
                new DroneSpec(new Pad(new Vec2(17.5f, 10f)), new Pad(new Vec2(2.5f, 10f))),
            };
            var city = new CityData(
                new GridPos(20, 20),
                buildings,
                new List<NoFlyZone>(),
                drones,
                Vec2.Right,
                0f);
            var physics = new PhysicsConfig();

            List<List<Vec2>> paths = PrioritisedPlanner.Plan(city, physics, safetyMargin: 0.3f);
            Assert.That(paths, Is.Null);
        }

        [Test]
        public void ReferenceMetrics_CalmMatchesLegacyPlannerAndUsesZeroWindMargin()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(8f, 4f), new Vec2(12f, 16f)),
            };
            var city = MakeSingleDroneCity(
                new GridPos(24, 24),
                buildings,
                new Vec2(3.5f, 10.5f),
                new Vec2(20.5f, 10.5f));
            var physics = new PhysicsConfig();
            List<List<Vec2>> legacy = PrioritisedPlanner.Plan(city, physics, BaseClearance);

            ReferenceMetrics calm = ReferenceMetrics.Compute(
                city, physics, PhysicsConfig.GetPreset("calm"), BaseClearance);

            Assert.That(calm.UsedWindMargin, Is.EqualTo(PhysicsConfig.CalmWindMargin));
            Assert.That(calm[0].Path.Count, Is.EqualTo(legacy[0].Count));
            for (int i = 0; i < calm[0].Path.Count; i++)
                Assert.That(calm[0].Path[i], Is.EqualTo(legacy[0][i]));
        }

        [Test]
        public void ReferencePath_RespectsTheWeatherInflatedClearance()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(18f, 5f), new Vec2(22f, 25f)),
            };
            var drones = new List<DroneSpec>
            {
                new DroneSpec(new Pad(new Vec2(4.5f, 15.5f)), new Pad(new Vec2(35.5f, 15.5f))),
                new DroneSpec(new Pad(new Vec2(4.5f, 3.5f)), new Pad(new Vec2(35.5f, 3.5f))),
            };
            var city = new CityData(
                new GridPos(40, 30),
                buildings,
                new List<NoFlyZone>(),
                drones,
                Vec2.Right,
                0f);
            var physics = new PhysicsConfig();
            PhysicsConfig.WeatherPreset storm = PhysicsConfig.GetPreset("storm");

            ReferenceMetrics references = ReferenceMetrics.Compute(
                city, physics, storm, BaseClearance);
            float requestedClearance = BaseClearance + PhysicsConfig.WindMargin(storm);

            Assert.That(references.Count, Is.EqualTo(drones.Count));
            Assert.That(
                references.UsedWindMargin,
                Is.EqualTo(PhysicsConfig.WindMargin(storm)).Within(ClearanceEpsilon));
            var grid = new HazardGrid(city);
            for (int i = 0; i < references.Count; i++)
                AssertPathClear(grid, references[i].Path, requestedClearance);
        }

        [Test]
        public void NarrowCorridor_FallsBackToHalfThenZeroAndReportsUsedMargin()
        {
            var physics = new PhysicsConfig();
            PhysicsConfig.WeatherPreset windy = PhysicsConfig.GetPreset("windy");
            float windMargin = PhysicsConfig.WindMargin(windy);

            CityData halfMarginCity = MakeNarrowCorridorCity(0.55f);
            ReferenceMetrics halfMarginReferences = ReferenceMetrics.Compute(
                halfMarginCity, physics, windy, BaseClearance);
            float halfWindMargin = windMargin * 0.5f;

            Assert.That(halfMarginReferences.UsedWindMargin,
                Is.EqualTo(halfWindMargin).Within(ClearanceEpsilon));
            AssertPathClear(
                new HazardGrid(halfMarginCity),
                halfMarginReferences[0].Path,
                BaseClearance + halfWindMargin);

            CityData zeroMarginCity = MakeNarrowCorridorCity(0.47f);
            ReferenceMetrics zeroMarginReferences = ReferenceMetrics.Compute(
                zeroMarginCity, physics, windy, BaseClearance);

            Assert.That(zeroMarginReferences.UsedWindMargin, Is.EqualTo(0f));
            AssertPathClear(
                new HazardGrid(zeroMarginCity),
                zeroMarginReferences[0].Path,
                BaseClearance);
        }

        [Test]
        public void StrongerWeather_DoesNotProduceAShorterReferenceRouteOnSameMap()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(12f, 5f), new Vec2(18f, 15f)),
            };
            var city = MakeSingleDroneCity(
                new GridPos(30, 24),
                buildings,
                new Vec2(4.5f, 10.5f),
                new Vec2(25.5f, 10.5f));
            var physics = new PhysicsConfig();

            ReferenceMetrics calm = ReferenceMetrics.Compute(
                city, physics, PhysicsConfig.GetPreset("calm"), BaseClearance);
            ReferenceMetrics storm = ReferenceMetrics.Compute(
                city, physics, PhysicsConfig.GetPreset("storm"), BaseClearance);

            Assert.That(storm[0].Length, Is.GreaterThanOrEqualTo(calm[0].Length - ClearanceEpsilon));
        }
    }
}
