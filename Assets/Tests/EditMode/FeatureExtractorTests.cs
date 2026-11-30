using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class FeatureExtractorTests
    {
        [Test]
        public void Extract_ReferencePathWithWind_MatchesExpectedOrderAndValues()
        {
            var city = new CityData(
                new GridPos(40, 40),
                new List<RectF>(),
                new List<NoFlyZone>(),
                new List<DroneSpec> { new DroneSpec(new Pad(new Vec2(5f, 20f)), new Pad(new Vec2(30f, 20f))) },
                Vec2.Right,
                0.5f);
            var grid = new HazardGrid(city);
            var physics = new PhysicsConfig();
            var wind = PhysicsConfig.GetPreset("wind");
            ReferenceMetrics refs = ReferenceMetrics.Compute(city, physics, wind, 0.4f);

            var features = new float[FeatureExtractor.FeatureCount];
            FeatureExtractor.Extract(
                city,
                grid,
                new IReadOnlyList<Vec2>[] { refs[0].Path },
                refs,
                batteryMargin: 2.0f,
                physics,
                wind,
                features);

            Assert.That(features[0], Is.EqualTo(1f).Within(1e-3f));   // n_L
            Assert.That(features[1], Is.EqualTo(1f).Within(1e-3f));   // n_N
            Assert.That(features[2], Is.EqualTo(1f).Within(1e-3f));   // n_T
            Assert.That(features[3], Is.EqualTo(0.5f).Within(1e-3f)); // n_E (1 / 2.0)
            Assert.That(features[4], Is.GreaterThan(1f));             // closestHazardDist
            Assert.That(features[5], Is.EqualTo(0f));                 // nearMisses
            Assert.That(features[6], Is.EqualTo(0f));                 // congestion
            Assert.That(features[7], Is.EqualTo(1f).Within(1e-3f));   // pure tailwind
        }

        [Test]
        public void Extract_PreallocatedBuffer_ZeroAllocations()
        {
            var city = new CityData(
                new GridPos(40, 40),
                new List<RectF>(),
                new List<NoFlyZone>(),
                new List<DroneSpec> { new DroneSpec(new Pad(new Vec2(5f, 20f)), new Pad(new Vec2(30f, 20f))) },
                Vec2.Right,
                0f);
            var grid = new HazardGrid(city);
            var physics = new PhysicsConfig();
            var clear = PhysicsConfig.GetPreset("clear");
            ReferenceMetrics refs = ReferenceMetrics.Compute(city, physics, clear, 0.4f);
            var paths = new IReadOnlyList<Vec2>[] { refs[0].Path };
            var buf = new float[FeatureExtractor.FeatureCount];

            // Warmup JIT
            FeatureExtractor.Extract(city, grid, paths, refs, 2.0f, physics, clear, buf);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++)
                FeatureExtractor.Extract(city, grid, paths, refs, 2.0f, physics, clear, buf);
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0));
        }
    }
}
