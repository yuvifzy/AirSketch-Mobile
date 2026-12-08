using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class CityDataTests
    {
        [Test]
        public void ConstructCityData_StoresAllFields()
        {
            var mapSize = new GridPos(40, 40);
            var buildings = new List<RectF>
            {
                new RectF(new Vec2(5f, 5f), new Vec2(10f, 12f)),
            };
            var zones = new List<NoFlyZone>
            {
                new NoFlyZone(new Vec2(20f, 20f), 4f, typeId: 1),
                new NoFlyZone(new RectF(new Vec2(28f, 10f), new Vec2(32f, 14f)), typeId: 2),
            };
            var drones = new List<DroneSpec>
            {
                new DroneSpec(new Pad(new Vec2(2f, 2f)), new Pad(new Vec2(37f, 37f))),
            };
            var windDir = Vec2.Right;
            const float windStrength = 0.25f;

            var city = new CityData(mapSize, buildings, zones, drones, windDir, windStrength);

            Assert.That(city.MapSize, Is.EqualTo(mapSize));
            Assert.That(city.Buildings.Count, Is.EqualTo(1));
            Assert.That(city.Buildings[0].Min, Is.EqualTo(new Vec2(5f, 5f)));
            Assert.That(city.Buildings[0].Max, Is.EqualTo(new Vec2(10f, 12f)));
            Assert.That(city.Zones.Count, Is.EqualTo(2));
            Assert.That(city.Zones[0].IsCircle, Is.True);
            Assert.That(city.Zones[0].TypeId, Is.EqualTo(1));
            Assert.That(city.Zones[1].IsCircle, Is.False);
            Assert.That(city.Zones[1].TypeId, Is.EqualTo(2));
            Assert.That(city.Drones.Count, Is.EqualTo(1));
            Assert.That(city.Drones[0].Start.Radius, Is.EqualTo(1.5f));
            Assert.That(city.Drones[0].Goal.Center, Is.EqualTo(new Vec2(37f, 37f)));
            Assert.That(city.WindDirection, Is.EqualTo(windDir));
            Assert.That(city.WindStrength, Is.EqualTo(windStrength));
        }

        [Test]
        public void RealMapCatalog_RegistersNewLevelsWithoutRenumberingExistingLevels()
        {
            Assert.That(RealMapLevelCatalog.GetById(11).Slug, Is.EqualTo("electronic-city"));
            Assert.That(RealMapLevelCatalog.GetById(12).Slug, Is.EqualTo("hsr-layout"));
            Assert.That(RealMapLevelCatalog.GetBySlug("electronic-city").Weather, Is.EqualTo("windy"));
            Assert.That(RealMapLevelCatalog.GetBySlug("hsr-layout").Weather, Is.EqualTo("windy"));
        }

        [Test]
        public void RealMapLoader_RasterizesEveryTouchedBuildingCellAndKeepsGeometry()
        {
            const string json =
                "{\"schemaVersion\":1,\"name\":\"Synthetic\",\"centre\":{\"lat\":12.8,\"lon\":77.6}," +
                "\"sizeMeters\":{\"width\":100,\"height\":100}," +
                "\"buildings\":[{\"id\":\"way/1\",\"ring\":[{\"x\":-10,\"y\":-10},{\"x\":0,\"y\":-10}," +
                "{\"x\":0,\"y\":0},{\"x\":-10,\"y\":0}],\"height\":12.5,\"heightSource\":\"osm\"}]," +
                "\"roads\":[],\"parks\":[],\"water\":[]}";

            RealMapLoadResult loaded = RealMapLoader.LoadJson("electronic-city", json, "calm");
            var hazardGrid = new HazardGrid(loaded.City);

            Assert.That(loaded.CellSizeMeters, Is.EqualTo(RealMapLoader.CellSizeMeters));
            Assert.That(loaded.City.MapSize, Is.EqualTo(new GridPos(20, 20)));
            Assert.That(loaded.IsBuildingCell(new GridPos(8, 8)), Is.True);
            Assert.That(loaded.IsBuildingCell(new GridPos(10, 10)), Is.True);
            Assert.That(loaded.IsBuildingCell(new GridPos(15, 15)), Is.False);
            Assert.That(hazardGrid.IsBlocked(new GridPos(8, 8).Centre, 0f), Is.True);
            Assert.That(hazardGrid.IsBlocked(new GridPos(15, 15).Centre, 0f), Is.False);
            Assert.That(loaded.Buildings[0].HeightMeters, Is.EqualTo(12.5d));
            Assert.That(loaded.Buildings[0].HeightSource, Is.EqualTo("osm"));
        }

        [Test]
        public void RealMapLoader_CreatesDistinctDeterministicPadsForMultipleDrones()
        {
            const string json =
                "{\"schemaVersion\":1,\"name\":\"Open map\",\"centre\":{\"lat\":12.8,\"lon\":77.6}," +
                "\"sizeMeters\":{\"width\":500,\"height\":900}," +
                "\"buildings\":[],\"roads\":[],\"parks\":[],\"water\":[]}";

            RealMapLoadResult first = RealMapLoader.LoadJson("electronic-city", json, "calm", droneCount: 3);
            RealMapLoadResult second = RealMapLoader.LoadJson("electronic-city", json, "calm", droneCount: 3);
            var endpoints = new HashSet<GridPos>();
            for (int i = 0; i < first.City.Drones.Count; i++)
            {
                DroneSpec drone = first.City.Drones[i];
                Assert.That(endpoints.Add(new GridPos((int)MathF.Floor(drone.Start.Center.X), (int)MathF.Floor(drone.Start.Center.Y))), Is.True);
                Assert.That(endpoints.Add(new GridPos((int)MathF.Floor(drone.Goal.Center.X), (int)MathF.Floor(drone.Goal.Center.Y))), Is.True);
                Assert.That(drone.Start.Center, Is.EqualTo(second.City.Drones[i].Start.Center));
                Assert.That(drone.Goal.Center, Is.EqualTo(second.City.Drones[i].Goal.Center));
            }

            Assert.That(first.City.Drones.Count, Is.EqualTo(3));
        }

        [TestCase(11, "electronic-city")]
        [TestCase(12, "hsr-layout")]
        public void RealMapLevels_AreDeterministicSafeAndRoutable(int levelId, string slug)
        {
            string root = FindRepositoryRoot();
            string jsonPath = Path.Combine(root, "Assets", "_Game", "Levels", "Real", slug + ".json");
            string json = File.ReadAllText(jsonPath, Encoding.UTF8);
            var physics = new PhysicsConfig();

            RealMapLoadResult windy = RealMapLoader.LoadRegistered(levelId, root, physics: physics);
            RealMapLoadResult sameAgain = RealMapLoader.LoadRegistered(levelId, root, physics: physics);
            Assert.That(SerializeCity(windy.City), Is.EqualTo(SerializeCity(sameAgain.City)));
            Assert.That(windy.City.MapSize, Is.EqualTo(new GridPos(100, 180)));
            Assert.That(windy.CellSizeMeters, Is.EqualTo(5f));
            Assert.That(windy.City.Drones.Count, Is.EqualTo(1));
            Assert.That(windy.City.WindStrength, Is.EqualTo(windy.Weather.WindStrength));
            Assert.That(windy.Buildings.Count, Is.GreaterThan(0));
            Assert.That(windy.Roads.Count, Is.GreaterThan(0));
            Assert.That(windy.Parks.Count, Is.GreaterThan(0));
            Assert.That(windy.City.Zones.Count, Is.GreaterThan(0).And.LessThanOrEqualTo(RealMapLoader.MaximumParkZones));

            var windyGrid = new HazardGrid(windy.City);
            foreach (DroneSpec drone in windy.City.Drones)
            {
                Assert.That(windyGrid.IsBlocked(drone.Start.Center, 0f), Is.False, "Start pad overlaps a building or no-fly zone.");
                Assert.That(windyGrid.IsBlocked(drone.Goal.Center, 0f), Is.False, "Goal pad overlaps a building or no-fly zone.");
                Assert.That(windy.IsBuildingCell(new GridPos((int)MathF.Floor(drone.Start.Center.X), (int)MathF.Floor(drone.Start.Center.Y))), Is.False);
                Assert.That(windy.IsBuildingCell(new GridPos((int)MathF.Floor(drone.Goal.Center.X), (int)MathF.Floor(drone.Goal.Center.Y))), Is.False);
            }

            RealMapLoadResult calm = RealMapLoader.LoadJson(slug, json, "calm", physics: physics);
            var calmGrid = new HazardGrid(calm.City);
            DroneSpec calmDrone = calm.City.Drones[0];
            DroneSpec windyDrone = windy.City.Drones[0];

            Stopwatch calmWatch = Stopwatch.StartNew();
            List<Vec2> calmPath = AStar.FindPath(
                calm.City, calmGrid, calmDrone.Start.Center, calmDrone.Goal.Center, physics, physics.DroneRadius);
            calmWatch.Stop();
            Assert.That(calmPath, Is.Not.Null, "A* must route the real map under Calm.");

            float windyClearance = physics.DroneRadius + PhysicsConfig.WindMargin(windy.Weather);
            Stopwatch windyWatch = Stopwatch.StartNew();
            List<Vec2> windyPath = AStar.FindPath(
                windy.City, windyGrid, windyDrone.Start.Center, windyDrone.Goal.Center, physics, windyClearance);
            windyWatch.Stop();
            Assert.That(windyPath, Is.Not.Null, "A* must route the real map under its Windy clearance.");

            ReferenceMetrics references = ReferenceMetrics.Compute(
                windy.City, physics, windy.Weather, physics.DroneRadius);
            var referencePaths = new IReadOnlyList<Vec2>[] { references[0].Path };
            var capacities = new[] { MathF.Max(1f, references[0].Energy * 2f) };
            var delays = new[] { 0f };
            var simulator = new Simulator(windy.City, referencePaths, capacities, delays, physics, windy.Weather);
            SimResult result = simulator.RunToCompletion()[0];

            Assert.That(result.Status, Is.EqualTo(DroneStatus.Arrived), "Reference route collided or failed under its own weather.");
            TestContext.WriteLine(
                $"{slug}: A* Calm {calmWatch.Elapsed.TotalMilliseconds:F1} ms, " +
                $"Windy {windyWatch.Elapsed.TotalMilliseconds:F1} ms; " +
                $"under 200 ms: Calm={calmWatch.Elapsed.TotalMilliseconds < 200d}, " +
                $"Windy={windyWatch.Elapsed.TotalMilliseconds < 200d}; " +
                $"reference margin={references.UsedWindMargin:F3} cells.");
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "PRD_v2.md")))
                    return directory.FullName;
                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Could not locate the AirSketch repository root from the test directory.");
        }

        private static byte[] SerializeCity(CityData city)
        {
            var text = new StringBuilder();
            text.Append(city.MapSize.X).Append(',').Append(city.MapSize.Y).Append('|')
                .Append(city.Seed).Append('|');
            AppendFloat(text, city.WindDirection.X);
            text.Append(',');
            AppendFloat(text, city.WindDirection.Y);
            text.Append('|');
            AppendFloat(text, city.WindStrength);

            for (int i = 0; i < city.Buildings.Count; i++)
            {
                RectF rect = city.Buildings[i];
                text.Append("|b:");
                AppendFloat(text, rect.Min.X);
                text.Append(',');
                AppendFloat(text, rect.Min.Y);
                text.Append(',');
                AppendFloat(text, rect.Max.X);
                text.Append(',');
                AppendFloat(text, rect.Max.Y);
            }

            for (int i = 0; i < city.Zones.Count; i++)
            {
                NoFlyZone zone = city.Zones[i];
                text.Append("|z:").Append(zone.IsCircle).Append(',').Append(zone.TypeId).Append(',');
                AppendFloat(text, zone.Center.X);
                text.Append(',');
                AppendFloat(text, zone.Center.Y);
                text.Append(',');
                AppendFloat(text, zone.Radius);
                text.Append(',');
                AppendFloat(text, zone.Rect.Min.X);
                text.Append(',');
                AppendFloat(text, zone.Rect.Min.Y);
                text.Append(',');
                AppendFloat(text, zone.Rect.Max.X);
                text.Append(',');
                AppendFloat(text, zone.Rect.Max.Y);
            }

            for (int i = 0; i < city.Drones.Count; i++)
            {
                DroneSpec drone = city.Drones[i];
                text.Append("|d:");
                AppendFloat(text, drone.Start.Center.X);
                text.Append(',');
                AppendFloat(text, drone.Start.Center.Y);
                text.Append(',');
                AppendFloat(text, drone.Goal.Center.X);
                text.Append(',');
                AppendFloat(text, drone.Goal.Center.Y);
            }

            return Encoding.UTF8.GetBytes(text.ToString());
        }

        private static void AppendFloat(StringBuilder text, float value)
            => text.Append(value.ToString("R", CultureInfo.InvariantCulture));
    }
}
