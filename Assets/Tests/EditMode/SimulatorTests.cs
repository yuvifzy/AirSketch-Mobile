using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class SimulatorTests
    {
        private const float Eps = 1e-3f;

        private static CityData MakeCity(Vec2 windDir, float windStrength, params DroneSpec[] drones)
        {
            return new CityData(
                new GridPos(50, 50),
                new List<RectF>(),
                new List<NoFlyZone>(),
                new List<DroneSpec>(drones),
                windDir,
                windStrength);
        }

        [Test]
        public void StraightLine_HandCalculated_L_T_E()
        {
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");
            var city = MakeCity(Vec2.Right, clear.WindStrength,
                new DroneSpec(new Pad(new Vec2(5f, 5f)), new Pad(new Vec2(15f, 5f))));

            var path = new List<Vec2> { new Vec2(5f, 5f), new Vec2(15f, 5f) };
            var sim = new Simulator(
                city,
                new[] { path },
                new[] { 100f }, // plenty of battery
                new[] { 0f },
                physics,
                clear);

            IReadOnlyList<SimResult> results = sim.RunToCompletion();

            Assert.That(results.Count, Is.EqualTo(1));
            Assert.That(results[0].Status, Is.EqualTo(DroneStatus.Arrived));
            Assert.That(results[0].Length, Is.EqualTo(10f).Within(Eps));
            Assert.That(results[0].Turns, Is.EqualTo(0));
            Assert.That(results[0].Time, Is.EqualTo(2.5f).Within(Eps));
            Assert.That(results[0].Energy, Is.EqualTo(10f).Within(Eps));
        }

        [Test]
        public void HeadwindVsTailwind_ChangesEnergyOnlyNeverTimeOrPosition()
        {
            var physics = new PhysicsConfig();
            var wind = PhysicsConfig.GetPreset("wind"); // W = 0.50, m_weather = 1.05
            var path = new List<Vec2> { new Vec2(5f, 5f), new Vec2(17f, 5f) };
            var drone = new DroneSpec(new Pad(new Vec2(5f, 5f)), new Pad(new Vec2(17f, 5f)));

            var tailCity = MakeCity(Vec2.Right, wind.WindStrength, drone);
            var headCity = MakeCity(-Vec2.Right, wind.WindStrength, drone);

            var simTail = new Simulator(tailCity, new[] { path }, new[] { 100f }, new[] { 0f }, physics, wind);
            var simHead = new Simulator(headCity, new[] { path }, new[] { 100f }, new[] { 0f }, physics, wind);

            // Step both identically and compare positions at every step
            for (int step = 0; step < 200; step++)
            {
                simTail.Step();
                simHead.Step();

                Assert.That(simTail.Drones[0].Position.X, Is.EqualTo(simHead.Drones[0].Position.X).Within(1e-5f));
                Assert.That(simTail.Drones[0].Position.Y, Is.EqualTo(simHead.Drones[0].Position.Y).Within(1e-5f));
                Assert.That(simTail.Drones[0].AirborneTime, Is.EqualTo(simHead.Drones[0].AirborneTime).Within(1e-5f));
            }

            SimResult rTail = simTail.GetResult(0);
            SimResult rHead = simHead.GetResult(0);

            Assert.That(rTail.Time, Is.EqualTo(rHead.Time).Within(Eps));
            Assert.That(rHead.Energy, Is.GreaterThan(rTail.Energy));
        }

        [Test]
        public void BatteryFailure_WhenCapacityInsufficient_FailsBeforeArrival()
        {
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");
            var city = MakeCity(Vec2.Right, clear.WindStrength,
                new DroneSpec(new Pad(new Vec2(5f, 5f)), new Pad(new Vec2(25f, 5f))));

            var path = new List<Vec2> { new Vec2(5f, 5f), new Vec2(25f, 5f) };
            // Needs 20 energy, give only 10
            var sim = new Simulator(city, new[] { path }, new[] { 10f }, new[] { 0f }, physics, clear);
            IReadOnlyList<SimResult> results = sim.RunToCompletion();

            Assert.That(results[0].Status, Is.EqualTo(DroneStatus.Failed));
            Assert.That(results[0].FailReason, Is.EqualTo(FailReason.BatteryDepleted));
            Assert.That(sim.Drones[0].BatteryFraction, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(sim.Drones[0].DistanceTravelled, Is.LessThan(20f));
        }

        [Test]
        public void LaunchDelay_DoesNotChangeAirborneTime()
        {
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");
            var city = MakeCity(Vec2.Right, clear.WindStrength,
                new DroneSpec(new Pad(new Vec2(5f, 5f)), new Pad(new Vec2(15f, 5f))));
            var path = new List<Vec2> { new Vec2(5f, 5f), new Vec2(15f, 5f) };

            var simNoDelay = new Simulator(city, new[] { path }, new[] { 100f }, new[] { 0f }, physics, clear);
            var simDelayed = new Simulator(city, new[] { path }, new[] { 100f }, new[] { 3.5f }, physics, clear);

            // At t = 1.0s (50 steps), delayed drone is still Waiting
            for (int i = 0; i < 50; i++)
                simDelayed.Step();
            Assert.That(simDelayed.Drones[0].Status, Is.EqualTo(DroneStatus.Waiting));
            Assert.That(simDelayed.Drones[0].AirborneTime, Is.EqualTo(0f));

            SimResult r0 = simNoDelay.RunToCompletion()[0];
            SimResult rDelayed = simDelayed.RunToCompletion()[0];

            Assert.That(rDelayed.Status, Is.EqualTo(DroneStatus.Arrived));
            Assert.That(rDelayed.Time, Is.EqualTo(r0.Time).Within(Eps));
            Assert.That(rDelayed.Length, Is.EqualTo(r0.Length).Within(Eps));
            Assert.That(rDelayed.Energy, Is.EqualTo(r0.Energy).Within(Eps));
        }

        [Test]
        public void Simulator_IsDeterministic()
        {
            var physics = new PhysicsConfig();
            var storm = PhysicsConfig.GetPreset("storm");
            var city = MakeCity(new Vec2(1f, 1f), storm.WindStrength,
                new DroneSpec(new Pad(new Vec2(5f, 5f)), new Pad(new Vec2(20f, 15f))));
            var path = new List<Vec2>
            {
                new Vec2(5f, 5f),
                new Vec2(13f, 5f),
                new Vec2(13f, 15f),
                new Vec2(20f, 15f),
            };

            SimResult r1 = new Simulator(city, new[] { path }, new[] { 200f }, new[] { 1.25f }, physics, storm).RunToCompletion()[0];
            SimResult r2 = new Simulator(city, new[] { path }, new[] { 200f }, new[] { 1.25f }, physics, storm).RunToCompletion()[0];

            Assert.That(r1.Length, Is.EqualTo(r2.Length));
            Assert.That(r1.Time, Is.EqualTo(r2.Time));
            Assert.That(r1.Turns, Is.EqualTo(r2.Turns));
            Assert.That(r1.Energy, Is.EqualTo(r2.Energy));
            Assert.That(r1.Status, Is.EqualTo(r2.Status));
        }

        [Test]
        public void Consistency_TwentyRandomPaths_MatchPathMetricsWithin1e3()
        {
            var rng = new Rng(2026);
            var physics = new PhysicsConfig();
            var windPreset = PhysicsConfig.GetPreset("wind");

            for (int p = 0; p < 20; p++)
            {
                int vertices = rng.NextInt(2, 8);
                var path = new List<Vec2>(vertices);
                Vec2 cur = new Vec2(5f, 25f);
                path.Add(cur);
                for (int v = 1; v < vertices; v++)
                {
                    float nx = cur.X + rng.NextFloat(2f, 6f);
                    float ny = cur.Y + rng.NextFloat(-4f, 4f);
                    if (ny < 2f) ny = 2f;
                    if (ny > 48f) ny = 48f;
                    cur = new Vec2(nx, ny);
                    path.Add(cur);
                }

                Vec2 windDir = new Vec2(rng.NextFloat(-1f, 1f), rng.NextFloat(-1f, 1f));
                if (windDir.LengthSq < 1e-4f) windDir = Vec2.Right;

                var city = MakeCity(windDir, windPreset.WindStrength,
                    new DroneSpec(new Pad(path[0]), new Pad(path[path.Count - 1])));

                PathMetrics expected = PathMetrics.Measure(path, physics, windDir, windPreset);
                float capacity = 2.0f * expected.Energy; // 2x battery margin

                var sim = new Simulator(city, new[] { path }, new[] { capacity }, new[] { 0f }, physics, windPreset);
                SimResult actual = sim.RunToCompletion()[0];

                Assert.That(actual.Status, Is.EqualTo(DroneStatus.Arrived), $"Path {p} failed");
                Assert.That(actual.Length, Is.EqualTo(expected.Length).Within(Eps), $"Path {p} L mismatch");
                Assert.That(actual.Time, Is.EqualTo(expected.Time).Within(Eps), $"Path {p} T mismatch");
                Assert.That(actual.Turns, Is.EqualTo(expected.Turns), $"Path {p} N mismatch");
                Assert.That(actual.Energy, Is.EqualTo(expected.Energy).Within(Eps), $"Path {p} E mismatch");
            }
        }

        [Test]
        public void Step_AllocatesZeroBytes()
        {
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");
            var city = MakeCity(Vec2.Right, clear.WindStrength,
                new DroneSpec(new Pad(new Vec2(5f, 5f)), new Pad(new Vec2(25f, 5f))));
            var path = new List<Vec2> { new Vec2(5f, 5f), new Vec2(15f, 5f), new Vec2(25f, 10f) };
            var sim = new Simulator(city, new[] { path }, new[] { 200f }, new[] { 0f }, physics, clear);

            // Warmup JIT
            sim.Step();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                sim.Step();
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0));
        }
    }
}
