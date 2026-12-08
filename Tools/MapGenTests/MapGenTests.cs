using System;
using System.Collections.Generic;
using System.IO;
using AirSketch.Tools.MapGen;
using NUnit.Framework;

namespace AirSketch.Tools.MapGenTests
{
    [TestFixture]
    public class MapGeometryTests
    {
        [Test]
        public void Projection_RoundTripsLatitudeAndLongitude()
        {
            var projection = new MapProjection(new GeoCoordinate(12.8496783d, 77.6649749d));
            var original = new GeoCoordinate(12.8512345d, 77.6687654d);

            GeoCoordinate result = projection.Unproject(projection.Project(original));

            Assert.That(result.Latitude, Is.EqualTo(original.Latitude).Within(1e-10d));
            Assert.That(result.Longitude, Is.EqualTo(original.Longitude).Within(1e-10d));
        }

        [Test]
        public void ClipRing_RestrictsPolygonToAreaBounds()
        {
            var ring = new List<MapPoint>
            {
                new MapPoint(-70d, -10d),
                new MapPoint(70d, -10d),
                new MapPoint(70d, 10d),
                new MapPoint(-70d, 10d),
                new MapPoint(-70d, -10d),
            };

            List<MapPoint> clipped = MapGeometry.ClipRing(ring, 100d, 40d);

            Assert.That(clipped.Count, Is.GreaterThanOrEqualTo(4));
            Assert.That(clipped[0].X, Is.EqualTo(clipped[clipped.Count - 1].X).Within(1e-6d));
            Assert.That(clipped[0].Y, Is.EqualTo(clipped[clipped.Count - 1].Y).Within(1e-6d));
            AssertPointsInside(clipped, 100d, 40d);
        }

        [Test]
        public void ClipPolyline_ClipsAndKeepsContinuousInsidePart()
        {
            var line = new List<MapPoint>
            {
                new MapPoint(-60d, 0d),
                new MapPoint(0d, 0d),
                new MapPoint(60d, 0d),
            };

            List<List<MapPoint>> clipped = MapGeometry.ClipPolyline(line, 100d, 40d);

            Assert.That(clipped.Count, Is.EqualTo(1));
            Assert.That(clipped[0][0].X, Is.EqualTo(-50d).Within(1e-6d));
            Assert.That(clipped[0][clipped[0].Count - 1].X, Is.EqualTo(50d).Within(1e-6d));
            AssertPointsInside(clipped[0], 100d, 40d);
        }

        [Test]
        public void SimplifyRing_ReducesCollinearVerticesAndClosesRing()
        {
            var ring = new List<MapPoint>
            {
                new MapPoint(0d, 0d),
                new MapPoint(5d, 0d),
                new MapPoint(10d, 0d),
                new MapPoint(10d, 5d),
                new MapPoint(10d, 10d),
                new MapPoint(5d, 10d),
                new MapPoint(0d, 10d),
                new MapPoint(0d, 5d),
                new MapPoint(0d, 0d),
            };

            List<MapPoint> simplified = MapGeometry.SimplifyRing(ring, 0.5d);

            Assert.That(simplified.Count, Is.EqualTo(5));
            Assert.That(MapGeometry.IsClosedRing(simplified), Is.True);
        }

        private static void AssertPointsInside(
            IReadOnlyList<MapPoint> points,
            double widthMeters,
            double heightMeters)
        {
            for (int i = 0; i < points.Count; i++)
            {
                Assert.That(points[i].X, Is.InRange(-widthMeters * 0.5d, widthMeters * 0.5d));
                Assert.That(points[i].Y, Is.InRange(-heightMeters * 0.5d, heightMeters * 0.5d));
            }
        }
    }

    [TestFixture]
    public class OsmMapConverterTests
    {
        private static readonly MapArea TestArea = new MapArea(
            "fixture",
            "Fixture Area",
            12d,
            77d,
            100d,
            100d);

        private static string SamplePath => Path.Combine(
            TestContext.CurrentContext.TestDirectory,
            "Samples",
            "sample-overpass.json");

        [Test]
        public void Convert_DropsSmallFootprintsAndAppliesHeightSources()
        {
            RealMapDocument map = ConvertSample();

            Assert.That(map.Buildings.Count, Is.EqualTo(4));
            Assert.That(map.Buildings.Exists(building => building.Id == "103"), Is.False);
            Assert.That(map.Buildings.Find(building => building.Id == "101").HeightSource, Is.EqualTo("osm"));
            Assert.That(map.Buildings.Find(building => building.Id == "101").Height, Is.EqualTo(8.5d));
            Assert.That(map.Buildings.Find(building => building.Id == "102").Height, Is.EqualTo(12.8d));
            Assert.That(map.Buildings.Find(building => building.Id == "102").HeightSource, Is.EqualTo("estimated"));
            Assert.That(map.Buildings.Find(building => building.Id == "104").HeightSource, Is.EqualTo("estimated"));
        }

        [Test]
        public void Convert_ClipsBuildingsAndRoadsAndIgnoresRelationCourtyards()
        {
            RealMapDocument map = ConvertSample();
            BuildingFeature clippedBuilding = map.Buildings.Find(building => building.Id == "104");
            RoadFeature road = map.Roads.Find(item => item.Id == "201");
            BuildingFeature relationBuilding = map.Buildings.Find(building => building.Id == "105");

            Assert.That(clippedBuilding, Is.Not.Null);
            Assert.That(road, Is.Not.Null);
            Assert.That(relationBuilding, Is.Not.Null);
            Assert.That(clippedBuilding.Ring.Exists(point => Math.Abs(point.X - 50d) < 0.02d), Is.True);
            Assert.That(road.Points[0].X, Is.EqualTo(-50d).Within(0.02d));
            Assert.That(road.Points[road.Points.Count - 1].X, Is.EqualTo(50d).Within(0.02d));
            Assert.That(relationBuilding.Ring.Count, Is.EqualTo(5));
            Assert.That(map.Parks.Count, Is.EqualTo(1));
            Assert.That(map.Water.Exists(item => item.GeometryType == "line"), Is.True);
            Assert.That(map.Water.Exists(item => item.GeometryType == "polygon"), Is.True);
        }

        [Test]
        public void Convert_ProducesByteIdenticalJsonForRepeatedRuns()
        {
            RealMapDocument first = ConvertSample();
            RealMapDocument second = ConvertSample();

            CollectionAssert.AreEqual(MapOutput.Serialize(first), MapOutput.Serialize(second));
        }

        private static RealMapDocument ConvertSample()
        {
            string json = File.ReadAllText(SamplePath);
            return OsmMapConverter.Convert(json, TestArea, new GeoCoordinate(12d, 77d));
        }
    }

    [TestFixture]
    public class HeightRulesTests
    {
        [Test]
        public void Calculate_UsesOsmHeightBeforeLevels()
        {
            var tags = new Dictionary<string, string>
            {
                ["height"] = "10 ft",
                ["building:levels"] = "4",
                ["building"] = "house",
            };

            HeightEstimate result = HeightRules.Calculate(tags, 200d, "501");

            Assert.That(result.Source, Is.EqualTo("osm"));
            Assert.That(result.Meters, Is.EqualTo(3d).Within(0.1d));
        }

        [Test]
        public void Calculate_UsesLevelsBeforeTypeAndAreaEstimate()
        {
            var tags = new Dictionary<string, string>
            {
                ["building:levels"] = "3",
                ["building"] = "house",
            };

            HeightEstimate result = HeightRules.Calculate(tags, 900d, "502");

            Assert.That(result.Source, Is.EqualTo("estimated"));
            Assert.That(result.Meters, Is.EqualTo(9.6d));
        }

        [Test]
        public void Calculate_TypeAreaAndPcgHashProduceRepeatableEstimate()
        {
            var tags = new Dictionary<string, string> { ["building"] = "apartments" };

            HeightEstimate first = HeightRules.Calculate(tags, 100d, "503");
            HeightEstimate second = HeightRules.Calculate(tags, 100d, "503");
            HeightEstimate larger = HeightRules.Calculate(tags, 400d, "503");

            Assert.That(first.Source, Is.EqualTo("estimated"));
            Assert.That(first.Meters, Is.EqualTo(second.Meters));
            Assert.That(larger.Meters, Is.GreaterThan(first.Meters));
        }
    }
}
