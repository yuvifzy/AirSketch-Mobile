using System;
using System.Collections.Generic;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class PathMetricsTests
    {
        private const float Eps = 1e-4f;

        [Test]
        public void Measure_StraightClear_ExactLengthTimeEnergy()
        {
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");
            var poly = new List<Vec2> { new Vec2(0f, 0f), new Vec2(10f, 0f) };

            PathMetrics m = PathMetrics.Measure(poly, physics, Vec2.Right, clear);

            Assert.That(m.Length, Is.EqualTo(10f).Within(Eps));
            Assert.That(m.Turns, Is.EqualTo(0));
            Assert.That(m.Time, Is.EqualTo(2.5f).Within(Eps));   // 10 / 4
            Assert.That(m.Energy, Is.EqualTo(10f).Within(Eps));  // 10 * 1.0 * 1.0
        }

        [Test]
        public void Measure_RightAngleTurnClear_AddsTurnTimeAndTurnEnergy()
        {
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");
            var poly = new List<Vec2>
            {
                new Vec2(0f, 0f),
                new Vec2(6f, 0f),
                new Vec2(6f, 4f),
            };

            PathMetrics m = PathMetrics.Measure(poly, physics, Vec2.Right, clear);

            Assert.That(m.Length, Is.EqualTo(10f).Within(Eps));
            Assert.That(m.Turns, Is.EqualTo(1));
            Assert.That(m.Time, Is.EqualTo(2.75f).Within(Eps));   // 10/4 + 0.25
            Assert.That(m.Energy, Is.EqualTo(11.5f).Within(Eps)); // 10 + 1.5*(90/90)
        }

        [Test]
        public void Measure_TurnThreshold25Deg_RespectsThreshold()
        {
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");

            // 20 deg turn (< 25 deg): not counted
            float rad20 = 20f * MathF.PI / 180f;
            var gentle = new List<Vec2>
            {
                new Vec2(0f, 0f),
                new Vec2(4f, 0f),
                new Vec2(4f + 4f * MathF.Cos(rad20), 4f * MathF.Sin(rad20)),
            };
            PathMetrics mGentle = PathMetrics.Measure(gentle, physics, Vec2.Right, clear);
            Assert.That(mGentle.Turns, Is.EqualTo(0));
            Assert.That(mGentle.Time, Is.EqualTo(8f / 4f).Within(Eps));
            Assert.That(mGentle.Energy, Is.EqualTo(8f).Within(Eps));

            // 30 deg turn (> 25 deg): counted
            float rad30 = 30f * MathF.PI / 180f;
            var sharp = new List<Vec2>
            {
                new Vec2(0f, 0f),
                new Vec2(4f, 0f),
                new Vec2(4f + 4f * MathF.Cos(rad30), 4f * MathF.Sin(rad30)),
            };
            PathMetrics mSharp = PathMetrics.Measure(sharp, physics, Vec2.Right, clear);
            Assert.That(mSharp.Turns, Is.EqualTo(1));
            Assert.That(mSharp.Time, Is.EqualTo(8f / 4f + 0.25f).Within(Eps));
            Assert.That(mSharp.Energy, Is.EqualTo(8f + 1.5f * (30f / 90f)).Within(Eps));
        }

        [Test]
        public void Measure_TailwindVsHeadwind_ChangesEnergyOnlyNotTime()
        {
            var physics = new PhysicsConfig();
            var wind = PhysicsConfig.GetPreset("wind"); // W = 0.50, m_weather = 1.05
            var poly = new List<Vec2> { new Vec2(0f, 0f), new Vec2(10f, 0f) };

            PathMetrics tailwind = PathMetrics.Measure(poly, physics, Vec2.Right, wind);
            PathMetrics headwind = PathMetrics.Measure(poly, physics, -Vec2.Right, wind);

            Assert.That(tailwind.Time, Is.EqualTo(2.5f).Within(Eps));
            Assert.That(headwind.Time, Is.EqualTo(2.5f).Within(Eps));

            // f_wind = 1 - 0.35*0.5*1 = 0.825; E = 10 * 0.825 * 1.05 = 8.6625
            Assert.That(tailwind.Energy, Is.EqualTo(8.6625f).Within(Eps));
            // f_wind = 1 + 0.35*0.5*1 = 1.175; E = 10 * 1.175 * 1.05 = 12.3375
            Assert.That(headwind.Energy, Is.EqualTo(12.3375f).Within(Eps));
        }

        [Test]
        public void Measure_StormPreset_AppliesWeatherMultiplierAndWind()
        {
            var physics = new PhysicsConfig();
            var storm = PhysicsConfig.GetPreset("storm"); // W = 0.80, m_weather = 1.30
            var poly = new List<Vec2> { new Vec2(0f, 0f), new Vec2(10f, 0f) };

            PathMetrics m = PathMetrics.Measure(poly, physics, -Vec2.Right, storm);

            // f_wind = 1 - 0.35*0.8*(-1) = 1.28; E = 10 * 1.28 * 1.30 = 16.64
            Assert.That(m.Energy, Is.EqualTo(16.64f).Within(Eps));
        }

        [Test]
        public void Measure_DegenerateAndDuplicatePoints_HandledCleanly()
        {
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");

            PathMetrics empty = PathMetrics.Measure(new List<Vec2>(), physics, Vec2.Right, clear);
            Assert.That(empty.Length, Is.EqualTo(0f));
            Assert.That(empty.Turns, Is.EqualTo(0));
            Assert.That(empty.Time, Is.EqualTo(0f));
            Assert.That(empty.Energy, Is.EqualTo(0f));

            var withDuplicates = new List<Vec2>
            {
                new Vec2(0f, 0f),
                new Vec2(0f, 0f),
                new Vec2(4f, 0f),
                new Vec2(4f, 0f),
                new Vec2(8f, 0f),
            };
            PathMetrics dup = PathMetrics.Measure(withDuplicates, physics, Vec2.Right, clear);
            Assert.That(dup.Length, Is.EqualTo(8f).Within(Eps));
            Assert.That(dup.Turns, Is.EqualTo(0));
        }
    }
}
