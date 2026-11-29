using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class SimulatorCollisionAndEventsTests
    {
        private static CityData MakeCity(
            List<RectF> buildings = null,
            List<NoFlyZone> zones = null,
            params DroneSpec[] drones)
        {
            return new CityData(
                new GridPos(50, 50),
                buildings ?? new List<RectF>(),
                zones ?? new List<NoFlyZone>(),
                new List<DroneSpec>(drones),
                Vec2.Right,
                0f);
        }

        [Test]
        public void BuildingCollision_FailsAndEmitsBuildingCollisionEvent()
        {
            var buildings = new List<RectF> { new RectF(new Vec2(12f, 8f), new Vec2(16f, 12f)) };
            var city = MakeCity(buildings: buildings, drones: new[]
            {
                new DroneSpec(new Pad(new Vec2(5f, 10f)), new Pad(new Vec2(20f, 10f)))
            });
            var path = new List<Vec2> { new Vec2(5f, 10f), new Vec2(20f, 10f) };
            var sim = new Simulator(city, new[] { path }, new[] { 200f }, new[] { 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));

            IReadOnlyList<SimResult> results = sim.RunToCompletion();

            Assert.That(results[0].Status, Is.EqualTo(DroneStatus.Failed));
            Assert.That(results[0].FailReason, Is.EqualTo(FailReason.BuildingCollision));
            Assert.That(HasEvent(sim.Events, SimEventKind.BuildingCollision, 0), Is.True);
        }

        [Test]
        public void NoFlyZoneEntry_FailsAndEmitsNoFlyZoneEvent()
        {
            var zones = new List<NoFlyZone> { new NoFlyZone(new Vec2(15f, 10f), 2f, typeId: 1) };
            var city = MakeCity(zones: zones, drones: new[]
            {
                new DroneSpec(new Pad(new Vec2(5f, 10f)), new Pad(new Vec2(25f, 10f)))
            });
            var path = new List<Vec2> { new Vec2(5f, 10f), new Vec2(25f, 10f) };
            var sim = new Simulator(city, new[] { path }, new[] { 200f }, new[] { 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));

            IReadOnlyList<SimResult> results = sim.RunToCompletion();

            Assert.That(results[0].Status, Is.EqualTo(DroneStatus.Failed));
            Assert.That(results[0].FailReason, Is.EqualTo(FailReason.NoFlyZone));
            Assert.That(HasEvent(sim.Events, SimEventKind.NoFlyZone, 0), Is.True);
        }

        [Test]
        public void DroneDroneCollision_BothFailAndEmitDroneCollisionEvent()
        {
            var city = MakeCity(drones: new[]
            {
                new DroneSpec(new Pad(new Vec2(5f, 10f)), new Pad(new Vec2(25f, 10f))),
                new DroneSpec(new Pad(new Vec2(25f, 10f)), new Pad(new Vec2(5f, 10f))),
            });
            var p0 = new List<Vec2> { new Vec2(5f, 10f), new Vec2(25f, 10f) };
            var p1 = new List<Vec2> { new Vec2(25f, 10f), new Vec2(5f, 10f) };
            var sim = new Simulator(city, new[] { p0, p1 }, new[] { 200f, 200f }, new[] { 0f, 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));

            IReadOnlyList<SimResult> results = sim.RunToCompletion();

            Assert.That(results[0].Status, Is.EqualTo(DroneStatus.Failed));
            Assert.That(results[0].FailReason, Is.EqualTo(FailReason.DroneCollision));
            Assert.That(results[1].Status, Is.EqualTo(DroneStatus.Failed));
            Assert.That(results[1].FailReason, Is.EqualTo(FailReason.DroneCollision));
            Assert.That(HasEvent(sim.Events, SimEventKind.DroneCollision, 0), Is.True);
            Assert.That(HasEvent(sim.Events, SimEventKind.DroneCollision, 1), Is.True);
        }

        [Test]
        public void BatteryDepletion_EmitsBatteryDepletedEvent()
        {
            var city = MakeCity(drones: new[]
            {
                new DroneSpec(new Pad(new Vec2(5f, 10f)), new Pad(new Vec2(25f, 10f)))
            });
            var path = new List<Vec2> { new Vec2(5f, 10f), new Vec2(25f, 10f) };
            var sim = new Simulator(city, new[] { path }, new[] { 10f }, new[] { 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));

            IReadOnlyList<SimResult> results = sim.RunToCompletion();

            Assert.That(results[0].Status, Is.EqualTo(DroneStatus.Failed));
            Assert.That(results[0].FailReason, Is.EqualTo(FailReason.BatteryDepleted));
            Assert.That(HasEvent(sim.Events, SimEventKind.BatteryDepleted, 0), Is.True);
        }

        [Test]
        public void NearMissHazard_CountedOncePerEntryAndRearmedAfterLeaving()
        {
            // Building [12, 16] x [10.7, 14]. Drone flies at y = 10.0 (dist 0.7 < 0.4 + 0.6 = 1.0 -> near miss),
            // then dips to y = 8.0 (dist 2.7 -> leaves margin), then returns to y = 10.0 (2nd entry).
            var buildings = new List<RectF> { new RectF(new Vec2(12f, 10.7f), new Vec2(16f, 14f)) };
            var city = MakeCity(buildings: buildings, drones: new[]
            {
                new DroneSpec(new Pad(new Vec2(5f, 10f)), new Pad(new Vec2(25f, 10f)))
            });
            var path = new List<Vec2>
            {
                new Vec2(5f, 10f),
                new Vec2(14f, 10f),  // enters margin near [12,16]
                new Vec2(14f, 8f),   // leaves margin
                new Vec2(15f, 8f),
                new Vec2(15f, 10f),  // re-enters margin
                new Vec2(25f, 10f),
            };
            var sim = new Simulator(city, new[] { path }, new[] { 200f }, new[] { 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));

            IReadOnlyList<SimResult> results = sim.RunToCompletion();

            Assert.That(results[0].Status, Is.EqualTo(DroneStatus.Arrived));
            Assert.That(sim.NearMissCount, Is.EqualTo(2));
            Assert.That(CountEvents(sim.Events, SimEventKind.NearMissHazard), Is.EqualTo(2));
        }

        [Test]
        public void CongestionIndex_OneDroneLevel_IsZero()
        {
            var city = MakeCity(drones: new[]
            {
                new DroneSpec(new Pad(new Vec2(5f, 10f)), new Pad(new Vec2(25f, 10f)))
            });
            var path = new List<Vec2> { new Vec2(5f, 10f), new Vec2(25f, 10f) };
            var sim = new Simulator(city, new[] { path }, new[] { 200f }, new[] { 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));

            sim.RunToCompletion();

            Assert.That(sim.CongestionIndex, Is.EqualTo(0f));
        }

        [Test]
        public void CongestionIndex_SeparatedDrones_IsZero()
        {
            // Drone 0 at y = 5, Drone 1 at y = 35 -> different 8x8 blocks and > 1.5 cells apart
            var city = MakeCity(drones: new[]
            {
                new DroneSpec(new Pad(new Vec2(5f, 5f)), new Pad(new Vec2(25f, 5f))),
                new DroneSpec(new Pad(new Vec2(5f, 35f)), new Pad(new Vec2(25f, 35f))),
            });
            var p0 = new List<Vec2> { new Vec2(5f, 5f), new Vec2(25f, 5f) };
            var p1 = new List<Vec2> { new Vec2(5f, 35f), new Vec2(25f, 35f) };
            var sim = new Simulator(city, new[] { p0, p1 }, new[] { 200f, 200f }, new[] { 0f, 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));

            sim.RunToCompletion();

            Assert.That(sim.CongestionIndex, Is.EqualTo(0f));
        }

        [Test]
        public void CongestionIndex_SameBlockOrSharedPath_IsPositiveAndDeterministic()
        {
            var city = MakeCity(drones: new[]
            {
                new DroneSpec(new Pad(new Vec2(5f, 10f)), new Pad(new Vec2(25f, 10f))),
                new DroneSpec(new Pad(new Vec2(5f, 11f)), new Pad(new Vec2(25f, 11f))),
            });
            var p0 = new List<Vec2> { new Vec2(5f, 10f), new Vec2(25f, 10f) };
            var p1 = new List<Vec2> { new Vec2(5f, 11f), new Vec2(25f, 11f) };

            var sim1 = new Simulator(city, new[] { p0, p1 }, new[] { 200f, 200f }, new[] { 0f, 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));
            sim1.RunToCompletion();

            var sim2 = new Simulator(city, new[] { p0, p1 }, new[] { 200f, 200f }, new[] { 0f, 0f },
                new PhysicsConfig(), PhysicsConfig.GetPreset("clear"));
            sim2.RunToCompletion();

            Assert.That(sim1.CongestionIndex, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));
            Assert.That(sim1.CongestionIndex, Is.EqualTo(sim2.CongestionIndex));
        }

        private static bool HasEvent(IReadOnlyList<SimEvent> events, SimEventKind kind, int droneId)
        {
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i].Kind == kind && events[i].DroneId == droneId)
                    return true;
            }
            return false;
        }

        private static int CountEvents(IReadOnlyList<SimEvent> events, SimEventKind kind)
        {
            int c = 0;
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i].Kind == kind) c++;
            }
            return c;
        }
    }
}
