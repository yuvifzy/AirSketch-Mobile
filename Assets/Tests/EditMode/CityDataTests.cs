using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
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
    }
}
