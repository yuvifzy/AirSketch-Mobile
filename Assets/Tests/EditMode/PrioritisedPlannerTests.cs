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
    }
}
