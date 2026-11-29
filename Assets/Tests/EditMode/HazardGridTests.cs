using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class HazardGridTests
    {
        private const float Eps = 1e-4f;

        private static CityData MakeTestCity()
        {
            var buildings = new List<RectF>
            {
                // Building 1: [10, 15] x [10, 16]
                new RectF(new Vec2(10f, 10f), new Vec2(15f, 16f)),
            };
            var zones = new List<NoFlyZone>
            {
                // Circle zone: center (25, 25), radius 3
                new NoFlyZone(new Vec2(25f, 25f), 3f, typeId: 1),
                // Rect zone: [30, 34] x [5, 9]
                new NoFlyZone(new RectF(new Vec2(30f, 5f), new Vec2(34f, 9f)), typeId: 2),
            };
            var drones = new List<DroneSpec>
            {
                new DroneSpec(new Pad(new Vec2(2f, 2f)), new Pad(new Vec2(37f, 37f))),
            };

            return new CityData(new GridPos(40, 40), buildings, zones, drones, Vec2.Right, 0f);
        }

        // ── IsBlocked: buildings & zones ──────────────────────────────────────

        [Test]
        public void IsBlocked_InsideBuilding_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.IsBlocked(new Vec2(12.5f, 13f), 0.4f), Is.True);
        }

        [Test]
        public void IsBlocked_NearBuildingWithinRadius_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            // Building min X is 10; point at 9.7 with radius 0.4 overlaps [9.3, 10.1]
            Assert.That(grid.IsBlocked(new Vec2(9.7f, 13f), 0.4f), Is.True);
        }

        [Test]
        public void IsBlocked_OutsideBuildingBeyondRadius_ReturnsFalse()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.IsBlocked(new Vec2(9.0f, 13f), 0.4f), Is.False);
        }

        [Test]
        public void IsBlocked_InsideCircleZone_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.IsBlocked(new Vec2(25f, 26f), 0.4f), Is.True);
        }

        [Test]
        public void IsBlocked_NearCircleZoneWithinRadius_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            // Circle center (25,25), r=3 -> edge at x=28. Point at 28.2 with r=0.4 -> 3.2 < 3.4
            Assert.That(grid.IsBlocked(new Vec2(28.2f, 25f), 0.4f), Is.True);
        }

        [Test]
        public void IsBlocked_OutsideCircleZoneBeyondRadius_ReturnsFalse()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.IsBlocked(new Vec2(28.6f, 25f), 0.4f), Is.False);
        }

        [Test]
        public void IsBlocked_InsideRectZone_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.IsBlocked(new Vec2(32f, 7f), 0.4f), Is.True);
        }

        [Test]
        public void IsBlocked_OutsideRectZone_ReturnsFalse()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.IsBlocked(new Vec2(35f, 7f), 0.4f), Is.False);
        }

        // ── IsBlocked: map boundaries ─────────────────────────────────────────

        [Test]
        public void IsBlocked_OutsideMapBoundary_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.IsBlocked(new Vec2(-0.5f, 20f), 0.4f), Is.True);
            Assert.That(grid.IsBlocked(new Vec2(40.5f, 20f), 0.4f), Is.True);
            Assert.That(grid.IsBlocked(new Vec2(20f, -0.5f), 0.4f), Is.True);
            Assert.That(grid.IsBlocked(new Vec2(20f, 40.5f), 0.4f), Is.True);
        }

        [Test]
        public void IsBlocked_TouchingMapBoundaryWithinRadius_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.IsBlocked(new Vec2(0.3f, 20f), 0.4f), Is.True);
            Assert.That(grid.IsBlocked(new Vec2(39.7f, 20f), 0.4f), Is.True);
        }

        // ── DistanceToNearestHazard ───────────────────────────────────────────

        [Test]
        public void DistanceToNearestHazard_InsideBuildingOrZone_ReturnsZero()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.DistanceToNearestHazard(new Vec2(12f, 13f)), Is.EqualTo(0f).Within(Eps));
            Assert.That(grid.DistanceToNearestHazard(new Vec2(25f, 25f)), Is.EqualTo(0f).Within(Eps));
            Assert.That(grid.DistanceToNearestHazard(new Vec2(32f, 7f)), Is.EqualTo(0f).Within(Eps));
        }

        [Test]
        public void DistanceToNearestHazard_NearBuildingCorner_ExactEuclidean()
        {
            var grid = new HazardGrid(MakeTestCity());
            // Building [10, 15] x [10, 16]. Point (7, 6) is (3, 4) away from corner (10, 10) -> dist 5.
            // Nearest map boundary is 6 away, so building is closer.
            float d = grid.DistanceToNearestHazard(new Vec2(7f, 6f));
            Assert.That(d, Is.EqualTo(5f).Within(Eps));
        }

        [Test]
        public void DistanceToNearestHazard_NearCircleZone_ExactRadial()
        {
            var grid = new HazardGrid(MakeTestCity());
            // Circle center (25, 25), r=3. Point (25, 20) is 5 from center -> 2 from edge.
            float d = grid.DistanceToNearestHazard(new Vec2(25f, 20f));
            Assert.That(d, Is.EqualTo(2f).Within(Eps));
        }

        [Test]
        public void DistanceToNearestHazard_EmptyCity_ReturnsDistanceToMapBoundary()
        {
            var emptyCity = new CityData(
                new GridPos(40, 40),
                new List<RectF>(),
                new List<NoFlyZone>(),
                new List<DroneSpec>(),
                Vec2.Right,
                0f);
            var grid = new HazardGrid(emptyCity);

            Assert.That(grid.DistanceToNearestHazard(new Vec2(3f, 20f)), Is.EqualTo(3f).Within(Eps));
            Assert.That(grid.DistanceToNearestHazard(new Vec2(20f, 38.5f)), Is.EqualTo(1.5f).Within(Eps));
            Assert.That(grid.DistanceToNearestHazard(new Vec2(-1f, 20f)), Is.EqualTo(0f).Within(Eps));
        }

        // ── SegmentIntersectsHazard: rect & circle edge cases ─────────────────

        [Test]
        public void SegmentIntersectsHazard_PassesThroughBuilding_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            // Crosses building [10, 15] x [10, 16] horizontally
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(8f, 13f), new Vec2(17f, 13f), 0.4f), Is.True);
        }

        [Test]
        public void SegmentIntersectsHazard_GrazesBuildingCornerWithinRadius_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            // Closest point on segment (8, 10) -> (10, 8) to corner (10, 10) is (9, 9), dist sqrt(2) ~ 1.414
            // Segment (9, 10) -> (10, 9) has closest distance 0.7071 to (10, 10); with radius 0.8 -> true
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(9f, 10f), new Vec2(10f, 9f), 0.8f), Is.True);
            // With radius 0.5 -> false
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(9f, 10f), new Vec2(10f, 9f), 0.5f), Is.False);
        }

        [Test]
        public void SegmentIntersectsHazard_PassesClearOfBuilding_ReturnsFalse()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(8f, 13f), new Vec2(8f, 20f), 0.4f), Is.False);
        }

        [Test]
        public void SegmentIntersectsHazard_ChordThroughCircleZone_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            // Circle center (25, 25), r=3. Endpoints outside, segment passes through.
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(20f, 26f), new Vec2(30f, 26f), 0.4f), Is.True);
        }

        [Test]
        public void SegmentIntersectsHazard_NearCircleEdge_RespectsRadius()
        {
            var grid = new HazardGrid(MakeTestCity());
            // Circle center (25, 25), r=3 -> top at y=28.
            // Horizontal segment at y=28.3 is 3.3 from center -> with radius 0.4 (3.4) -> true
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(20f, 28.3f), new Vec2(30f, 28.3f), 0.4f), Is.True);
            // Horizontal segment at y=28.5 is 3.5 from center -> with radius 0.4 (3.4) -> false
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(20f, 28.5f), new Vec2(30f, 28.5f), 0.4f), Is.False);
        }

        [Test]
        public void SegmentIntersectsHazard_CrossesMapBoundary_ReturnsTrue()
        {
            var grid = new HazardGrid(MakeTestCity());
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(2f, 2f), new Vec2(0.2f, 2f), 0.4f), Is.True);
            Assert.That(grid.SegmentIntersectsHazard(new Vec2(38f, 2f), new Vec2(39.8f, 2f), 0.4f), Is.True);
        }

        // ── Zero-allocation verification ──────────────────────────────────────

        [Test]
        public void Queries_AllocateZeroBytes()
        {
            var grid = new HazardGrid(MakeTestCity());
            var a = new Vec2(5f, 5f);
            var b = new Vec2(35f, 35f);

            // Warmup JIT
            grid.IsBlocked(a, 0.4f);
            grid.DistanceToNearestHazard(a);
            grid.SegmentIntersectsHazard(a, b, 0.4f);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                grid.IsBlocked(a, 0.4f);
                grid.DistanceToNearestHazard(a);
                grid.SegmentIntersectsHazard(a, b, 0.4f);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0));
        }
    }
}
