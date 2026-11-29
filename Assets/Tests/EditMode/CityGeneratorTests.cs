using System;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class CityGeneratorTests
    {
        private static GenParams BangaloreParams(int drones = 1, int zones = 1, float minRoute = 25f)
            => new GenParams(
                mapSize: new GridPos(40, 40),
                drones: drones,
                minRouteLength: minRoute,
                noFlyZones: zones,
                buildingDensity: 0.30f,
                windDirection: Vec2.Right,
                windStrength: 0f,
                archetypeId: "organic_grid_parks");

        [TestCase(CityGenerator.ArchetypeOrganicGridParks)]
        [TestCase(CityGenerator.ArchetypePeninsulaCoast)]
        [TestCase(CityGenerator.ArchetypeRadialAxis)]
        [TestCase(CityGenerator.ArchetypeRadialStar)]
        [TestCase(CityGenerator.ArchetypeIrregularRiver)]
        [TestCase(CityGenerator.ArchetypeManhattanGridPark)]
        public void Generate_SameSeed_ProducesIdenticalCity(string archetypeId)
        {
            var p = new GenParams(
                mapSize: new GridPos(40, 40),
                drones: 2,
                minRouteLength: 20f,
                noFlyZones: 2,
                buildingDensity: 0.30f,
                windDirection: Vec2.Right,
                windStrength: 0f,
                archetypeId: archetypeId);

            CityData a = CityGenerator.Generate(p, seed: 1001);
            CityData b = CityGenerator.Generate(p, seed: 1001);

            Assert.That(a.MapSize, Is.EqualTo(b.MapSize));
            Assert.That(a.WindDirection, Is.EqualTo(b.WindDirection));
            Assert.That(a.WindStrength, Is.EqualTo(b.WindStrength));

            Assert.That(a.Buildings.Count, Is.EqualTo(b.Buildings.Count));
            for (int i = 0; i < a.Buildings.Count; i++)
            {
                Assert.That(a.Buildings[i].Min, Is.EqualTo(b.Buildings[i].Min));
                Assert.That(a.Buildings[i].Max, Is.EqualTo(b.Buildings[i].Max));
            }

            Assert.That(a.Zones.Count, Is.EqualTo(b.Zones.Count));
            for (int i = 0; i < a.Zones.Count; i++)
            {
                Assert.That(a.Zones[i].IsCircle, Is.EqualTo(b.Zones[i].IsCircle));
                Assert.That(a.Zones[i].Center, Is.EqualTo(b.Zones[i].Center));
                Assert.That(a.Zones[i].Radius, Is.EqualTo(b.Zones[i].Radius));
                Assert.That(a.Zones[i].Rect.Min, Is.EqualTo(b.Zones[i].Rect.Min));
                Assert.That(a.Zones[i].Rect.Max, Is.EqualTo(b.Zones[i].Rect.Max));
                Assert.That(a.Zones[i].TypeId, Is.EqualTo(b.Zones[i].TypeId));
            }

            Assert.That(a.Drones.Count, Is.EqualTo(b.Drones.Count));
            for (int i = 0; i < a.Drones.Count; i++)
            {
                Assert.That(a.Drones[i].Start.Center, Is.EqualTo(b.Drones[i].Start.Center));
                Assert.That(a.Drones[i].Goal.Center, Is.EqualTo(b.Drones[i].Goal.Center));
            }
        }

        [TestCase(CityGenerator.ArchetypeOrganicGridParks)]
        [TestCase(CityGenerator.ArchetypePeninsulaCoast)]
        [TestCase(CityGenerator.ArchetypeRadialAxis)]
        [TestCase(CityGenerator.ArchetypeRadialStar)]
        [TestCase(CityGenerator.ArchetypeIrregularRiver)]
        [TestCase(CityGenerator.ArchetypeManhattanGridPark)]
        public void Generate_FiftySeeds_AllSolvableWithValidPadsAndMinRouteLength(string archetypeId)
        {
            var p = new GenParams(
                mapSize: new GridPos(45, 45),
                drones: 1,
                minRouteLength: 22f,
                noFlyZones: 2,
                buildingDensity: 0.30f,
                windDirection: Vec2.Right,
                windStrength: 0f,
                archetypeId: archetypeId);
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");

            for (int seed = 1; seed <= 50; seed++)
            {
                CityData city = CityGenerator.Generate(p, seed, physics);
                var grid = new HazardGrid(city);

                Assert.That(city.Zones.Count, Is.EqualTo(p.NoFlyZones));
                Assert.That(city.Drones.Count, Is.EqualTo(p.Drones));
                Assert.That(city.Buildings.Count, Is.GreaterThan(0));

                for (int d = 0; d < city.Drones.Count; d++)
                {
                    DroneSpec spec = city.Drones[d];
                    Assert.That(grid.IsBlocked(spec.Start.Center, p.SafetyMargin), Is.False);
                    Assert.That(grid.IsBlocked(spec.Goal.Center, p.SafetyMargin), Is.False);

                    var path = AStar.FindPath(city, grid, spec.Start.Center, spec.Goal.Center, physics, p.SafetyMargin);
                    Assert.That(path, Is.Not.Null, $"Archetype {archetypeId} seed {seed} drone {d} was unsolvable");

                    PathMetrics metrics = PathMetrics.Measure(path, physics, city.WindDirection, clear);
                    Assert.That(metrics.Length, Is.GreaterThanOrEqualTo(p.MinRouteLength),
                        $"Archetype {archetypeId} seed {seed} drone {d} route too short: {metrics.Length}");
                }
            }
        }

        [TestCase(CityGenerator.ArchetypeOrganicGridParks)]
        [TestCase(CityGenerator.ArchetypePeninsulaCoast)]
        [TestCase(CityGenerator.ArchetypeRadialAxis)]
        [TestCase(CityGenerator.ArchetypeRadialStar)]
        [TestCase(CityGenerator.ArchetypeIrregularRiver)]
        [TestCase(CityGenerator.ArchetypeManhattanGridPark)]
        public void ReferenceMetrics_FiftySeeds_PositiveAndDeterministic(string archetypeId)
        {
            var p = new GenParams(
                mapSize: new GridPos(45, 45),
                drones: 1,
                minRouteLength: 22f,
                noFlyZones: 2,
                buildingDensity: 0.30f,
                windDirection: Vec2.Right,
                windStrength: 0.25f,
                archetypeId: archetypeId);
            var physics = new PhysicsConfig();
            var breeze = PhysicsConfig.GetPreset("breeze");

            for (int seed = 1; seed <= 50; seed++)
            {
                CityData city = CityGenerator.Generate(p, seed, physics);
                ReferenceMetrics r1 = ReferenceMetrics.Compute(city, physics, breeze, p.SafetyMargin);
                ReferenceMetrics r2 = ReferenceMetrics.Compute(city, physics, breeze, p.SafetyMargin);

                Assert.That(r1.Count, Is.EqualTo(p.Drones));
                Assert.That(r2.Count, Is.EqualTo(p.Drones));

                for (int d = 0; d < r1.Count; d++)
                {
                    DroneReferenceMetrics m1 = r1[d];
                    DroneReferenceMetrics m2 = r2[d];

                    Assert.That(m1.Length, Is.GreaterThan(0f));
                    Assert.That(m1.Time, Is.GreaterThan(0f));
                    Assert.That(m1.Energy, Is.GreaterThan(0f));
                    Assert.That(m1.Turns, Is.GreaterThanOrEqualTo(0));
                    Assert.That(m1.Path.Count, Is.GreaterThanOrEqualTo(2));

                    Assert.That(m1.Length, Is.EqualTo(m2.Length));
                    Assert.That(m1.Time, Is.EqualTo(m2.Time));
                    Assert.That(m1.Turns, Is.EqualTo(m2.Turns));
                    Assert.That(m1.Energy, Is.EqualTo(m2.Energy));
                }
            }
        }

        [Test]
        public void Generate_UnknownArchetype_Throws()
        {
            var p = new GenParams(
                mapSize: new GridPos(40, 40),
                drones: 1,
                minRouteLength: 20f,
                noFlyZones: 1,
                buildingDensity: 0.3f,
                windDirection: Vec2.Right,
                windStrength: 0f,
                archetypeId: "unknown_city");

            Assert.Throws<ArgumentException>(() => CityGenerator.Generate(p, seed: 1));
        }

        [Test]
        public void Generate_MultiDroneCity_ReferenceMetricsUsePrioritisedPaths()
        {
            var p = new GenParams(
                mapSize: new GridPos(60, 60),
                drones: 3,
                minRouteLength: 25f,
                noFlyZones: 3,
                buildingDensity: 0.30f,
                windDirection: Vec2.Right,
                windStrength: 0.25f,
                archetypeId: CityGenerator.ArchetypeRadialStar);
            var physics = new PhysicsConfig();
            var breeze = PhysicsConfig.GetPreset("breeze");

            CityData city = CityGenerator.Generate(p, seed: 42, physics);
            ReferenceMetrics refs = ReferenceMetrics.Compute(city, physics, breeze, p.SafetyMargin);

            Assert.That(refs.Count, Is.EqualTo(3));
            for (int d = 0; d < 3; d++)
            {
                Assert.That(refs[d].Length, Is.GreaterThanOrEqualTo(p.MinRouteLength));
                Assert.That(refs[d].Time, Is.GreaterThan(0f));
                Assert.That(refs[d].Energy, Is.GreaterThan(0f));
            }
        }
    }
}
