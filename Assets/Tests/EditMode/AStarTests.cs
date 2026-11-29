using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class AStarTests
    {
        private static PhysicsConfig DefaultPhysics() => new PhysicsConfig();

        private static CityData MakeCity(
            int width,
            int height,
            List<RectF> buildings = null,
            List<NoFlyZone> zones = null,
            Vec2? windDir = null,
            float windStrength = 0f)
        {
            return new CityData(
                new GridPos(width, height),
                buildings ?? new List<RectF>(),
                zones ?? new List<NoFlyZone>(),
                new List<DroneSpec>(),
                windDir ?? Vec2.Right,
                windStrength);
        }

        private static void AssertPathClear(HazardGrid grid, List<Vec2> path, float safetyMargin)
        {
            Assert.That(path, Is.Not.Null);
            Assert.That(path.Count, Is.GreaterThanOrEqualTo(2));
            for (int i = 0; i < path.Count - 1; i++)
            {
                Assert.That(
                    grid.SegmentIntersectsHazard(path[i], path[i + 1], safetyMargin),
                    Is.False,
                    $"Segment {i} ({path[i]} -> {path[i + 1]}) intersected hazard with margin {safetyMargin}");
            }
        }

        [Test]
        public void FindPath_OpenGrid_FindsClearPathFromStartToGoal()
        {
            var city = MakeCity(20, 20);
            var grid = new HazardGrid(city);
            var start = new Vec2(2.5f, 2.5f);
            var goal = new Vec2(17.5f, 17.5f);

            List<Vec2> path = AStar.FindPath(city, grid, start, goal, DefaultPhysics(), safetyMargin: 0.4f);

            AssertPathClear(grid, path, 0.4f);
            Assert.That(path[0], Is.EqualTo(start));
            Assert.That(path[path.Count - 1], Is.EqualTo(goal));
        }

        [Test]
        public void FindPath_OpenMapStraightPath_ZeroTurnsAndExactLength()
        {
            var city = MakeCity(20, 20);
            var grid = new HazardGrid(city);
            var physics = DefaultPhysics();
            var start = new Vec2(2.5f, 10.5f);
            var goal = new Vec2(17.5f, 10.5f);

            List<Vec2> raw = AStar.FindPath(city, grid, start, goal, physics, safetyMargin: 0.4f);
            List<Vec2> smoothed = PathSmoother.StringPull(raw, grid, safetyMargin: 0.4f);
            PathMetrics metrics = PathMetrics.Measure(smoothed, physics, Vec2.Right, PhysicsConfig.GetPreset("clear"));

            AssertPathClear(grid, smoothed, 0.4f);
            Assert.That(smoothed.Count, Is.EqualTo(2));
            Assert.That(metrics.Turns, Is.EqualTo(0));
            Assert.That(metrics.Length, Is.EqualTo(15f).Within(1e-4f));
        }

        [Test]
        public void FindPath_DetourAroundBuilding_LongerThanDirectAndHasTurns()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(9f, 5f), new Vec2(11f, 15f)),
            };
            var city = MakeCity(20, 20, buildings);
            var grid = new HazardGrid(city);
            var physics = DefaultPhysics();
            var start = new Vec2(4.5f, 10.5f);
            var goal = new Vec2(15.5f, 10.5f);

            List<Vec2> raw = AStar.FindPath(city, grid, start, goal, physics, safetyMargin: 0.4f);
            List<Vec2> smoothed = PathSmoother.StringPull(raw, grid, safetyMargin: 0.4f);
            PathMetrics metrics = PathMetrics.Measure(smoothed, physics, Vec2.Right, PhysicsConfig.GetPreset("clear"));

            AssertPathClear(grid, smoothed, 0.4f);
            Assert.That(smoothed.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(metrics.Turns, Is.GreaterThanOrEqualTo(1));
            Assert.That(metrics.Length, Is.GreaterThan(Vec2.Distance(start, goal)));
        }

        [Test]
        public void FindPath_AroundBuildingAndZone_IsCollisionFree()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(8f, 4f), new Vec2(12f, 16f)),
            };
            var zones = new List<NoFlyZone>
            {
                new NoFlyZone(new Vec2(15f, 10f), 2.5f, typeId: 1),
            };
            var city = MakeCity(24, 24, buildings, zones);
            var grid = new HazardGrid(city);

            List<Vec2> path = AStar.FindPath(
                city, grid,
                new Vec2(3.5f, 10.5f),
                new Vec2(20.5f, 10.5f),
                DefaultPhysics(),
                safetyMargin: 0.4f);

            AssertPathClear(grid, path, 0.4f);
        }

        [Test]
        public void FindPath_ConfigurableSafetyMargin_BlocksNarrowGapWhenMarginLarge()
        {
            // Two buildings leaving a 2-cell gap at y in [9, 11].
            // Path through cell y=10 (center 10.5) has distance 1.5 to each wall?
            // Wait: gap y in [9.5, 10.5] -> width 1.0, center 10.0, distance to wall 0.5.
            // Cell (x, 10) center is 10.5 -> distance to y=11 is 0.5, to y=9.5 is 1.0.
            // Use gap y in [9, 11]: cell y=10 center is 10.5, distance to y=11 is 0.5!
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(10f, 0f), new Vec2(12f, 9.5f)),
                new RectF(new Vec2(10f, 11f), new Vec2(12f, 20f)),
            };
            var city = MakeCity(22, 22, buildings);
            var grid = new HazardGrid(city);
            var start = new Vec2(5.5f, 10.5f);
            var goal = new Vec2(16.5f, 10.5f);

            // With small margin 0.2, gap is passable.
            List<Vec2> tightPath = AStar.FindPath(city, grid, start, goal, DefaultPhysics(), safetyMargin: 0.2f);
            AssertPathClear(grid, tightPath, 0.2f);

            // With large margin 0.6, gap (half-width 0.5 to y=11) is blocked -> returns null.
            List<Vec2> widePath = AStar.FindPath(city, grid, start, goal, DefaultPhysics(), safetyMargin: 0.6f);
            Assert.That(widePath, Is.Null);
        }

        [Test]
        public void FindPath_ClearanceWeight_StaysFurtherFromHazard()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(8f, 0f), new Vec2(12f, 10f)),
            };
            var city = MakeCity(24, 24, buildings);
            var grid = new HazardGrid(city);
            var start = new Vec2(4.5f, 10.5f);
            var goal = new Vec2(16.5f, 10.5f);

            List<Vec2> hugging = AStar.FindPath(city, grid, start, goal, DefaultPhysics(), safetyMargin: 0.4f, clearanceWeight: 0f);
            List<Vec2> cautious = AStar.FindPath(city, grid, start, goal, DefaultPhysics(), safetyMargin: 0.4f, clearanceWeight: 2.0f);

            AssertPathClear(grid, hugging, 0.4f);
            AssertPathClear(grid, cautious, 0.4f);

            float minDistHugging = MinHazardDistance(grid, hugging);
            float minDistCautious = MinHazardDistance(grid, cautious);
            Assert.That(minDistCautious, Is.GreaterThanOrEqualTo(minDistHugging));
        }

        [Test]
        public void FindPath_WithWind_FindsClearPath()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(9f, 5f), new Vec2(11f, 15f)),
            };
            var city = MakeCity(20, 20, buildings, windDir: Vec2.Right, windStrength: 0.8f);
            var grid = new HazardGrid(city);

            List<Vec2> path = AStar.FindPath(
                city, grid,
                new Vec2(4.5f, 10.5f),
                new Vec2(15.5f, 10.5f),
                DefaultPhysics(),
                safetyMargin: 0.4f);

            AssertPathClear(grid, path, 0.4f);
        }

        [Test]
        public void FindPath_UnsolvableWall_ReturnsNull()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(10f, 0f), new Vec2(12f, 20f)),
            };
            var city = MakeCity(20, 20, buildings);
            var grid = new HazardGrid(city);

            List<Vec2> path = AStar.FindPath(
                city, grid,
                new Vec2(4.5f, 10.5f),
                new Vec2(16.5f, 10.5f),
                DefaultPhysics(),
                safetyMargin: 0.4f);

            Assert.That(path, Is.Null);
        }

        [Test]
        public void FindPath_IsDeterministic()
        {
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(8f, 4f), new Vec2(12f, 16f)),
            };
            var city = MakeCity(20, 20, buildings, windDir: new Vec2(1f, 1f), windStrength: 0.5f);
            var grid = new HazardGrid(city);
            var start = new Vec2(3.5f, 10.5f);
            var goal = new Vec2(17.5f, 10.5f);
            var physics = DefaultPhysics();

            List<Vec2> p1 = AStar.FindPath(city, grid, start, goal, physics, safetyMargin: 0.4f);
            List<Vec2> p2 = AStar.FindPath(city, grid, start, goal, physics, safetyMargin: 0.4f);

            Assert.That(p1, Is.Not.Null);
            Assert.That(p2, Is.Not.Null);
            Assert.That(p1.Count, Is.EqualTo(p2.Count));
            for (int i = 0; i < p1.Count; i++)
                Assert.That(p1[i], Is.EqualTo(p2[i]));
        }

        private static float MinHazardDistance(HazardGrid grid, List<Vec2> path)
        {
            float min = float.PositiveInfinity;
            for (int i = 1; i < path.Count - 1; i++)
            {
                float d = grid.DistanceToNearestHazard(path[i]);
                if (d < min) min = d;
            }
            return min;
        }
    }
}
