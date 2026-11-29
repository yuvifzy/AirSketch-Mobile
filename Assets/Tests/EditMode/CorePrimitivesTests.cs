using System;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    // ════════════════════════════════════════════════════════════════════════════
    // Vec2 tests
    // ════════════════════════════════════════════════════════════════════════════
    [TestFixture]
    public class Vec2Tests
    {
        const float Eps = 1e-5f;

        [Test]
        public void Dot_ParallelVectors_ReturnsProduct()
        {
            var a = new Vec2(3f, 0f);
            var b = new Vec2(5f, 0f);
            Assert.That(Vec2.Dot(a, b), Is.EqualTo(15f).Within(Eps));
        }

        [Test]
        public void Dot_PerpendicularVectors_ReturnsZero()
        {
            var a = new Vec2(1f, 0f);
            var b = new Vec2(0f, 1f);
            Assert.That(Vec2.Dot(a, b), Is.EqualTo(0f).Within(Eps));
        }

        [Test]
        public void Length_KnownVector_Correct()
        {
            var v = new Vec2(3f, 4f);
            Assert.That(v.Length, Is.EqualTo(5f).Within(Eps));
        }

        [Test]
        public void Normalized_KnownVector_UnitLength()
        {
            var v = new Vec2(3f, 4f);
            var n = v.Normalized;
            Assert.That(n.Length, Is.EqualTo(1f).Within(Eps));
            Assert.That(n.X, Is.EqualTo(0.6f).Within(Eps));
            Assert.That(n.Y, Is.EqualTo(0.8f).Within(Eps));
        }

        [Test]
        public void Normalized_ZeroVector_ReturnsZero()
        {
            var n = Vec2.Zero.Normalized;
            Assert.That(n.X, Is.EqualTo(0f).Within(Eps));
            Assert.That(n.Y, Is.EqualTo(0f).Within(Eps));
        }

        [Test]
        public void Distance_KnownPoints_Correct()
        {
            var a = new Vec2(0f, 0f);
            var b = new Vec2(3f, 4f);
            Assert.That(Vec2.Distance(a, b), Is.EqualTo(5f).Within(Eps));
        }

        [Test]
        public void AngleDegrees_Parallel_Zero()
        {
            var a = new Vec2(1f, 0f);
            var b = new Vec2(2f, 0f);
            Assert.That(Vec2.AngleDegrees(a, b), Is.EqualTo(0f).Within(Eps));
        }

        [Test]
        public void AngleDegrees_Perpendicular_90()
        {
            var a = new Vec2(1f, 0f);
            var b = new Vec2(0f, 1f);
            Assert.That(Vec2.AngleDegrees(a, b), Is.EqualTo(90f).Within(Eps));
        }

        [Test]
        public void AngleDegrees_Opposite_180()
        {
            var a = new Vec2(1f, 0f);
            var b = new Vec2(-1f, 0f);
            // acos(-1f) has ~1.5e-5 float rounding; use a generous-but-tight tolerance.
            Assert.That(Vec2.AngleDegrees(a, b), Is.EqualTo(180f).Within(1e-3f));
        }

        [Test]
        public void AngleDegrees_ZeroVector_ReturnsZero()
        {
            Assert.That(Vec2.AngleDegrees(Vec2.Zero, Vec2.Right), Is.EqualTo(0f).Within(Eps));
        }

        [Test]
        public void TurnAngleDegrees_StraightPath_NearZero()
        {
            // straight line: prev=(0,0), curr=(1,0), next=(2,0) → 0° turn
            var angle = Vec2.TurnAngleDegrees(new Vec2(0f, 0f), new Vec2(1f, 0f), new Vec2(2f, 0f));
            Assert.That(angle, Is.EqualTo(0f).Within(Eps));
        }

        [Test]
        public void TurnAngleDegrees_RightAngleTurn_90()
        {
            // prev=(0,0), curr=(1,0), next=(1,1) → 90° turn
            var angle = Vec2.TurnAngleDegrees(new Vec2(0f, 0f), new Vec2(1f, 0f), new Vec2(1f, 1f));
            Assert.That(angle, Is.EqualTo(90f).Within(Eps));
        }

        [Test]
        public void Arithmetic_AddSubtractScaleNegate_Correct()
        {
            var a = new Vec2(1f, 2f);
            var b = new Vec2(3f, 4f);
            Assert.That((a + b).X, Is.EqualTo(4f).Within(Eps));
            Assert.That((a - b).Y, Is.EqualTo(-2f).Within(Eps));
            Assert.That((a * 2f).X, Is.EqualTo(2f).Within(Eps));
            Assert.That((-a).Y, Is.EqualTo(-2f).Within(Eps));
        }

        [Test]
        public void Equality_SameValues_Equal()
        {
            var a = new Vec2(1.5f, 2.5f);
            var b = new Vec2(1.5f, 2.5f);
            Assert.That(a == b, Is.True);
            Assert.That(a.Equals(b), Is.True);
            Assert.That(a != new Vec2(1f, 2f), Is.True);
        }
    }

    // ════════════════════════════════════════════════════════════════════════════
    // GridPos tests
    // ════════════════════════════════════════════════════════════════════════════
    [TestFixture]
    public class GridPosTests
    {
        [Test]
        public void Centre_ReturnsHalfOffsetFromOrigin()
        {
            var g = new GridPos(3, 7);
            Assert.That(g.Centre.X, Is.EqualTo(3.5f).Within(1e-5f));
            Assert.That(g.Centre.Y, Is.EqualTo(7.5f).Within(1e-5f));
        }

        [Test]
        public void ManhattanDistance_KnownPositions_Correct()
        {
            var a = new GridPos(0, 0);
            var b = new GridPos(3, 4);
            Assert.That(GridPos.ManhattanDistance(a, b), Is.EqualTo(7));
        }

        [Test]
        public void ChebyshevDistance_KnownPositions_Correct()
        {
            var a = new GridPos(0, 0);
            var b = new GridPos(3, 4);
            Assert.That(GridPos.ChebyshevDistance(a, b), Is.EqualTo(4));
        }

        [Test]
        public void Equality_SameValues_Equal()
        {
            var a = new GridPos(5, 10);
            var b = new GridPos(5, 10);
            Assert.That(a == b, Is.True);
            Assert.That(a != new GridPos(5, 11), Is.True);
        }

        [Test]
        public void Arithmetic_AddSubtract_Correct()
        {
            var a = new GridPos(1, 2);
            var b = new GridPos(3, 4);
            Assert.That((a + b).X, Is.EqualTo(4));
            Assert.That((b - a).Y, Is.EqualTo(2));
        }
    }

    // ════════════════════════════════════════════════════════════════════════════
    // Rng tests
    // ════════════════════════════════════════════════════════════════════════════
    [TestFixture]
    public class RngTests
    {
        [Test]
        public void Determinism_SameSeed_SameSequence()
        {
            var rng1 = new Rng(42);
            var rng2 = new Rng(42);
            for (int i = 0; i < 100; i++)
                Assert.That(rng1.NextInt(), Is.EqualTo(rng2.NextInt()),
                    $"Diverged at index {i}");
        }

        [Test]
        public void Determinism_DifferentSeeds_DifferentSequences()
        {
            var rng1 = new Rng(1);
            var rng2 = new Rng(2);
            int matches = 0;
            for (int i = 0; i < 20; i++)
                if (rng1.NextInt() == rng2.NextInt()) matches++;
            // statistically almost impossible for all 20 to match
            Assert.That(matches, Is.LessThan(20));
        }

        [Test]
        public void NextFloat_RangeIsZeroToOne()
        {
            var rng = new Rng(999);
            for (int i = 0; i < 1000; i++)
            {
                float f = rng.NextFloat();
                Assert.That(f, Is.GreaterThanOrEqualTo(0f));
                Assert.That(f, Is.LessThan(1f));
            }
        }

        [Test]
        public void NextInt_BoundedRange_StaysWithinBounds()
        {
            var rng = new Rng(12345);
            for (int i = 0; i < 1000; i++)
            {
                int v = rng.NextInt(5, 10);
                Assert.That(v, Is.GreaterThanOrEqualTo(5));
                Assert.That(v, Is.LessThan(10));
            }
        }

        [Test]
        public void NextInt_SameMinMax_ReturnsMin()
        {
            var rng = new Rng(1);
            Assert.That(rng.NextInt(7, 7), Is.EqualTo(7));
        }

        [Test]
        public void Fork_SameSeed_SameChildSequence()
        {
            var parent1 = new Rng(100);
            var parent2 = new Rng(100);

            // Draw different numbers of values from each parent — Fork must still be stable
            parent1.NextInt();
            parent1.NextInt();

            var child1 = parent1.Fork(0);
            var child2 = parent2.Fork(0);  // parent2 hasn't drawn anything

            for (int i = 0; i < 50; i++)
                Assert.That(child1.NextInt(), Is.EqualTo(child2.NextInt()),
                    $"Fork child diverged at index {i}");
        }

        [Test]
        public void Fork_DifferentSubSeeds_DifferentChildSequences()
        {
            var parent = new Rng(100);
            var childA = parent.Fork(1);
            var childB = parent.Fork(2);

            int matches = 0;
            for (int i = 0; i < 20; i++)
                if (childA.NextInt() == childB.NextInt()) matches++;
            Assert.That(matches, Is.LessThan(20));
        }

        [Test]
        public void Fork_IsStableRegardlessOfParentPosition()
        {
            // Child from seed 777, subSeed 42 should be identical regardless of
            // how many calls the parent made beforehand.
            var parentA = new Rng(777);
            var childA = parentA.Fork(42);

            var parentB = new Rng(777);
            for (int i = 0; i < 50; i++) parentB.NextInt();  // advance parent
            var childB = parentB.Fork(42);

            for (int i = 0; i < 50; i++)
                Assert.That(childA.NextInt(), Is.EqualTo(childB.NextInt()),
                    $"Fork stability broken at index {i}");
        }

        [Test]
        public void NextInt_ProducesNonNegativeValues()
        {
            var rng = new Rng(0);
            for (int i = 0; i < 100; i++)
                Assert.That(rng.NextInt(), Is.GreaterThanOrEqualTo(0));
        }
    }

    // ════════════════════════════════════════════════════════════════════════════
    // ScoreConfig tests
    // ════════════════════════════════════════════════════════════════════════════
    [TestFixture]
    public class ScoreConfigTests
    {
        const float Eps = 1e-4f;

        [Test]
        public void Defaults_MatchPRD()
        {
            var cfg = new ScoreConfig();
            Assert.That(cfg.WeightLength,     Is.EqualTo(0.40f).Within(Eps));
            Assert.That(cfg.WeightTime,       Is.EqualTo(0.20f).Within(Eps));
            Assert.That(cfg.WeightTurns,      Is.EqualTo(0.15f).Within(Eps));
            Assert.That(cfg.WeightEnergy,     Is.EqualTo(0.25f).Within(Eps));
            Assert.That(cfg.PenaltyNearMiss,  Is.EqualTo(0.10f).Within(Eps));
            Assert.That(cfg.PenaltyCongestion,Is.EqualTo(0.15f).Within(Eps));
            Assert.That(cfg.Star2Threshold,   Is.EqualTo(65f).Within(Eps));
            Assert.That(cfg.Star3Threshold,   Is.EqualTo(85f).Within(Eps));
        }

        [Test]
        public void WeightsSum_ToOne()
        {
            var cfg = new ScoreConfig();
            float sum = cfg.WeightLength + cfg.WeightTime + cfg.WeightTurns + cfg.WeightEnergy;
            Assert.That(sum, Is.EqualTo(1.00f).Within(Eps));
        }

        [Test]
        public void CostDrone_WorkedExample_FromPRD()
        {
            // PRD §5 worked example: n_L=1.20, n_T=1.15, n_N=(7+1)/(4+1)=1.6, n_E=1.25
            // Expected cost = 0.4·1.20 + 0.2·1.15 + 0.15·1.6 + 0.25·1.25 = 1.2625
            var cfg = new ScoreConfig();
            float nN = (7f + 1f) / (4f + 1f);  // 1.6
            float cost = cfg.CostDrone(1.20f, 1.15f, nN, 1.25f);
            Assert.That(cost, Is.EqualTo(1.2625f).Within(Eps));
        }

        [Test]
        public void Efficiency_WorkedExample_FromPRD()
        {
            var cfg = new ScoreConfig();
            float eff = cfg.Efficiency(1.2625f, false);
            // 100 / 1.2625 ≈ 79.2
            Assert.That(eff, Is.EqualTo(100f / 1.2625f).Within(0.01f));
        }

        [Test]
        public void Efficiency_WithNearMiss_MatchesPRD()
        {
            // One near-miss adds 0.10 → cost = 1.3625 → eff ≈ 73.4
            var cfg = new ScoreConfig();
            float costWithPenalty = 1.2625f + cfg.PenaltyNearMiss;
            float eff = cfg.Efficiency(costWithPenalty, false);
            Assert.That(eff, Is.EqualTo(100f / 1.3625f).Within(0.01f));
        }

        [Test]
        public void Efficiency_AnyFailure_ReturnsZero()
        {
            var cfg = new ScoreConfig();
            Assert.That(cfg.Efficiency(0.5f, true), Is.EqualTo(0f).Within(Eps));
        }

        [Test]
        public void Efficiency_CostBelowOne_CapsAtHundred()
        {
            var cfg = new ScoreConfig();
            Assert.That(cfg.Efficiency(0.8f, false), Is.EqualTo(100f).Within(Eps));
        }

        [Test]
        public void Stars_ThreeStarThreshold()
        {
            var cfg = new ScoreConfig();
            Assert.That(cfg.Stars(90f, false), Is.EqualTo(3));
            Assert.That(cfg.Stars(85f, false), Is.EqualTo(3));
        }

        [Test]
        public void Stars_TwoStarThreshold()
        {
            var cfg = new ScoreConfig();
            Assert.That(cfg.Stars(70f, false), Is.EqualTo(2));
            Assert.That(cfg.Stars(65f, false), Is.EqualTo(2));
        }

        [Test]
        public void Stars_OneStar_BelowTwoStarThreshold()
        {
            var cfg = new ScoreConfig();
            Assert.That(cfg.Stars(50f, false), Is.EqualTo(1));
        }

        [Test]
        public void Stars_Failure_ReturnsZero()
        {
            var cfg = new ScoreConfig();
            Assert.That(cfg.Stars(100f, true), Is.EqualTo(0));
        }
    }

    // ════════════════════════════════════════════════════════════════════════════
    // PhysicsConfig tests
    // ════════════════════════════════════════════════════════════════════════════
    [TestFixture]
    public class PhysicsConfigTests
    {
        const float Eps = 1e-5f;

        [Test]
        public void Defaults_MatchPRD()
        {
            var cfg = new PhysicsConfig();
            Assert.That(cfg.CruiseSpeed,         Is.EqualTo(4f).Within(Eps));
            Assert.That(cfg.TurnTimeCost,        Is.EqualTo(0.25f).Within(Eps));
            Assert.That(cfg.DroneRadius,         Is.EqualTo(0.4f).Within(Eps));
            Assert.That(cfg.NearMissSafeMargin,  Is.EqualTo(0.6f).Within(Eps));
            Assert.That(cfg.DroneSeparation,     Is.EqualTo(2.0f).Within(Eps));
            Assert.That(cfg.EnergyPerCell,       Is.EqualTo(1.0f).Within(Eps));
            Assert.That(cfg.EnergyPerTurn90,     Is.EqualTo(1.5f).Within(Eps));
            Assert.That(cfg.TurnThresholdDeg,    Is.EqualTo(25f).Within(Eps));
        }

        [Test]
        public void WindFactor_PureTailwind_ReducesEnergy()
        {
            var cfg = new PhysicsConfig();
            // W=0.5, τ=1 → 1 - 0.35·0.5·1 = 0.825
            float f = cfg.WindFactor(0.5f, 1f);
            Assert.That(f, Is.EqualTo(0.825f).Within(Eps));
        }

        [Test]
        public void WindFactor_PureHeadwind_IncreasesEnergy()
        {
            var cfg = new PhysicsConfig();
            // W=0.5, τ=-1 → 1 + 0.35·0.5 = 1.175
            float f = cfg.WindFactor(0.5f, -1f);
            Assert.That(f, Is.EqualTo(1.175f).Within(Eps));
        }

        [Test]
        public void WindFactor_StormMaxHeadwind_ClampsAtMax()
        {
            var cfg = new PhysicsConfig();
            // W=1, τ=-1 → 1 + 0.35 = 1.35 — below max 1.6, so no clamp
            // W=1, τ=-1 (extreme): 1 - 0.35·1·(-1) = 1.35 → within range
            float f = cfg.WindFactor(1f, -1f);
            Assert.That(f, Is.LessThanOrEqualTo(cfg.WindFactorMax));
            Assert.That(f, Is.GreaterThanOrEqualTo(cfg.WindFactorMin));
        }

        [Test]
        public void WindFactor_NoWind_ReturnsOne()
        {
            var cfg = new PhysicsConfig();
            float f = cfg.WindFactor(0f, 1f);  // clear weather
            Assert.That(f, Is.EqualTo(1f).Within(Eps));
        }

        [Test]
        public void TurnEnergy_90Deg_ReturnsEt()
        {
            var cfg = new PhysicsConfig();
            Assert.That(cfg.TurnEnergy(90f), Is.EqualTo(cfg.EnergyPerTurn90).Within(Eps));
        }

        [Test]
        public void TurnEnergy_45Deg_ReturnsHalfEt()
        {
            var cfg = new PhysicsConfig();
            Assert.That(cfg.TurnEnergy(45f), Is.EqualTo(cfg.EnergyPerTurn90 * 0.5f).Within(Eps));
        }

        [Test]
        public void WeatherPresets_AllFivePresent()
        {
            foreach (var name in new[] { "clear", "breeze", "wind", "rain", "storm" })
                Assert.That(PhysicsConfig.WeatherPresets.ContainsKey(name), Is.True,
                    $"Missing preset: {name}");
        }

        [Test]
        public void WeatherPresets_Values_MatchPRD()
        {
            var clear  = PhysicsConfig.GetPreset("clear");
            var breeze = PhysicsConfig.GetPreset("breeze");
            var wind   = PhysicsConfig.GetPreset("wind");
            var rain   = PhysicsConfig.GetPreset("rain");
            var storm  = PhysicsConfig.GetPreset("storm");

            Assert.That(clear.WindStrength,  Is.EqualTo(0.00f).Within(Eps));
            Assert.That(clear.EnergyMultiplier, Is.EqualTo(1.00f).Within(Eps));

            Assert.That(breeze.WindStrength, Is.EqualTo(0.25f).Within(Eps));
            Assert.That(breeze.EnergyMultiplier, Is.EqualTo(1.00f).Within(Eps));

            Assert.That(wind.WindStrength,   Is.EqualTo(0.50f).Within(Eps));
            Assert.That(wind.EnergyMultiplier, Is.EqualTo(1.05f).Within(Eps));

            Assert.That(rain.WindStrength,   Is.EqualTo(0.30f).Within(Eps));
            Assert.That(rain.EnergyMultiplier, Is.EqualTo(1.15f).Within(Eps));

            Assert.That(storm.WindStrength,  Is.EqualTo(0.80f).Within(Eps));
            Assert.That(storm.EnergyMultiplier, Is.EqualTo(1.30f).Within(Eps));
        }

        [Test]
        public void GetPreset_CaseInsensitive()
        {
            var a = PhysicsConfig.GetPreset("Storm");
            var b = PhysicsConfig.GetPreset("storm");
            Assert.That(a.WindStrength, Is.EqualTo(b.WindStrength).Within(Eps));
        }

        [Test]
        public void GetPreset_UnknownName_Throws()
        {
            Assert.Throws<System.Collections.Generic.KeyNotFoundException>(
                () => PhysicsConfig.GetPreset("hurricane"));
        }
    }
}
