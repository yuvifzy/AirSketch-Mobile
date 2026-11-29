using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class PathSmoothingTests
    {
        private static CityData MakeCity(int width, int height, List<RectF> buildings = null)
        {
            return new CityData(
                new GridPos(width, height),
                buildings ?? new List<RectF>(),
                new List<NoFlyZone>(),
                new List<DroneSpec>(),
                Vec2.Right,
                0f);
        }

        // ── PathSmoother.StringPull ───────────────────────────────────────────

        [Test]
        public void StringPull_OpenGridStaircase_CollapsesToTwoEndpoints()
        {
            var city = MakeCity(20, 20);
            var grid = new HazardGrid(city);
            var staircase = new List<Vec2>
            {
                new Vec2(2f, 2f),
                new Vec2(3f, 2f),
                new Vec2(3f, 3f),
                new Vec2(4f, 3f),
                new Vec2(4f, 4f),
                new Vec2(10f, 10f),
            };

            List<Vec2> pulled = PathSmoother.StringPull(staircase, grid, safetyMargin: 0.4f);

            Assert.That(pulled.Count, Is.EqualTo(2));
            Assert.That(pulled[0], Is.EqualTo(new Vec2(2f, 2f)));
            Assert.That(pulled[1], Is.EqualTo(new Vec2(10f, 10f)));
        }

        [Test]
        public void StringPull_AroundBuilding_PreservesSafeCorner()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(8f, 4f), new Vec2(12f, 16f)),
            };
            var city = MakeCity(24, 24, buildings);
            var grid = new HazardGrid(city);
            var physics = new PhysicsConfig();

            List<Vec2> raw = AStar.FindPath(
                city, grid,
                new Vec2(3.5f, 10.5f),
                new Vec2(18.5f, 10.5f),
                physics,
                safetyMargin: 0.4f);

            List<Vec2> pulled = PathSmoother.StringPull(raw, grid, safetyMargin: 0.4f);

            Assert.That(pulled.Count, Is.LessThan(raw.Count));
            Assert.That(pulled.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(pulled[0], Is.EqualTo(raw[0]));
            Assert.That(pulled[pulled.Count - 1], Is.EqualTo(raw[raw.Count - 1]));

            for (int i = 0; i < pulled.Count - 1; i++)
                Assert.That(grid.SegmentIntersectsHazard(pulled[i], pulled[i + 1], 0.4f), Is.False);
        }

        // ── PathSimplifier.Rdp ────────────────────────────────────────────────

        [Test]
        public void Rdp_SmallJitterWithinTolerance_SimplifiedToEndpoints()
        {
            var stroke = new List<Vec2>
            {
                new Vec2(0f, 0f),
                new Vec2(2f, 0.2f),
                new Vec2(5f, -0.3f),
                new Vec2(8f, 0.4f),
                new Vec2(10f, 0f),
            };

            List<Vec2> simplified = PathSimplifier.Rdp(stroke); // default 0.5

            Assert.That(simplified.Count, Is.EqualTo(2));
            Assert.That(simplified[0], Is.EqualTo(new Vec2(0f, 0f)));
            Assert.That(simplified[1], Is.EqualTo(new Vec2(10f, 0f)));
        }

        [Test]
        public void Rdp_SharpCornerAboveTolerance_Preserved()
        {
            var stroke = new List<Vec2>
            {
                new Vec2(0f, 0f),
                new Vec2(2.5f, 2.1f), // within 0.5 of segment (0,0)->(5,4)
                new Vec2(5f, 4.0f),   // > 0.5 deviation from (0,0)->(10,0)
                new Vec2(10f, 0f),
            };

            List<Vec2> simplified = PathSimplifier.Rdp(stroke, PathSimplifier.DefaultTolerance);

            Assert.That(simplified.Count, Is.EqualTo(3));
            Assert.That(simplified[0], Is.EqualTo(new Vec2(0f, 0f)));
            Assert.That(simplified[1], Is.EqualTo(new Vec2(5f, 4.0f)));
            Assert.That(simplified[2], Is.EqualTo(new Vec2(10f, 0f)));
        }

        [Test]
        public void Rdp_ShortAndDegeneratePaths_HandledCleanly()
        {
            Assert.That(PathSimplifier.Rdp(new List<Vec2>()).Count, Is.EqualTo(0));

            var single = new List<Vec2> { new Vec2(1f, 2f) };
            Assert.That(PathSimplifier.Rdp(single).Count, Is.EqualTo(1));

            var loop = new List<Vec2>
            {
                new Vec2(0f, 0f),
                new Vec2(3f, 0f),
                new Vec2(0f, 0f),
            };
            List<Vec2> simplifiedLoop = PathSimplifier.Rdp(loop, 0.5f);
            Assert.That(simplifiedLoop.Count, Is.EqualTo(3));
        }
    }
}
