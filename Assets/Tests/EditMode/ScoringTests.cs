using System.Collections.Generic;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class ScoringTests
    {
        private const float Eps = 1e-3f;

        private static DroneReferenceMetrics MakeRef(float l, float t, int n, float e)
            => new DroneReferenceMetrics(l, t, n, e, new List<Vec2> { Vec2.Zero, Vec2.Right });

        private static SimResult MakeSim(float l, float t, int n, float e, DroneStatus status = DroneStatus.Arrived)
            => new SimResult(l, t, n, e, status, status == DroneStatus.Arrived ? FailReason.None : FailReason.BatteryDepleted);

        [Test]
        public void Evaluate_PrdWorkedExample_MatchesExactNumbers()
        {
            // PRD_v2 §5 / Blueprint §8.2:
            // n_L = 1.20, n_T = 1.15, n_N = (7+1)/(4+1) = 1.60, n_E = 1.25
            // Cost = 1.2625, Efficiency = 79.2 (2 stars); +1 near-miss => Cost = 1.3625, Efficiency = 73.4
            var cfg = new ScoreConfig();
            var refs = new[] { MakeRef(10f, 10f, 4, 10f) };
            var sim = new[] { MakeSim(12f, 11.5f, 7, 12.5f) };

            ScoreResult r0 = CostFunction.Evaluate(sim, refs, nearMissCount: 0, congestionIndex: 0f, cfg);

            Assert.That(r0.Drones[0].RatioLength, Is.EqualTo(1.20f).Within(Eps));
            Assert.That(r0.Drones[0].RatioTime, Is.EqualTo(1.15f).Within(Eps));
            Assert.That(r0.Drones[0].RatioTurns, Is.EqualTo(1.60f).Within(Eps));
            Assert.That(r0.Drones[0].RatioEnergy, Is.EqualTo(1.25f).Within(Eps));
            Assert.That(r0.CostLevel, Is.EqualTo(1.2625f).Within(1e-4f));
            Assert.That(r0.Efficiency, Is.EqualTo(100f / 1.2625f).Within(0.05f)); // ~79.2
            Assert.That(r0.Stars, Is.EqualTo(2));
            Assert.That(r0.BeatAlgorithm, Is.False);

            ScoreResult r1 = CostFunction.Evaluate(sim, refs, nearMissCount: 1, congestionIndex: 0f, cfg);
            Assert.That(r1.Penalties, Is.EqualTo(0.10f).Within(1e-4f));
            Assert.That(r1.CostLevel, Is.EqualTo(1.3625f).Within(1e-4f));
            Assert.That(r1.Efficiency, Is.EqualTo(100f / 1.3625f).Within(0.05f)); // ~73.4
            Assert.That(r1.Stars, Is.EqualTo(2));
        }

        [Test]
        public void Evaluate_BeatAlgorithm_CapsAt100AndSetsFlag()
        {
            var cfg = new ScoreConfig();
            var refs = new[] { MakeRef(10f, 10f, 4, 10f) };
            var sim = new[] { MakeSim(9f, 9f, 2, 9f) }; // Cost < 1.0

            ScoreResult r = CostFunction.Evaluate(sim, refs, nearMissCount: 0, congestionIndex: 0f, cfg);

            Assert.That(r.CostLevel, Is.LessThan(1f));
            Assert.That(r.Efficiency, Is.EqualTo(100f));
            Assert.That(r.Stars, Is.EqualTo(3));
            Assert.That(r.BeatAlgorithm, Is.True);
        }

        [Test]
        public void Evaluate_AnyFailedDrone_GivesZeroEfficiencyAndZeroStars()
        {
            var cfg = new ScoreConfig();
            var refs = new[] { MakeRef(10f, 10f, 2, 10f), MakeRef(10f, 10f, 2, 10f) };
            var sim = new[]
            {
                MakeSim(10f, 10f, 2, 10f, DroneStatus.Arrived),
                MakeSim(5f, 5f, 1, 5f, DroneStatus.Failed),
            };

            ScoreResult r = CostFunction.Evaluate(sim, refs, nearMissCount: 0, congestionIndex: 0f, cfg);

            Assert.That(r.AnyFailure, Is.True);
            Assert.That(r.Efficiency, Is.EqualTo(0f));
            Assert.That(r.Stars, Is.EqualTo(0));
            Assert.That(r.BeatAlgorithm, Is.False);
        }

        [Test]
        public void Evaluate_StarThresholdsAtExactly65And85()
        {
            var cfg = new ScoreConfig();
            var refs = new[] { MakeRef(100f, 100f, 9, 100f) };

            // Efficiency = 65 => Cost = 100 / 65 = 1.5384615 (all ratios equal to 100/65)
            float ratio65 = 100f / 65f;
            var sim65 = new[] { MakeSim(100f * ratio65, 100f * ratio65, 9, 100f * ratio65) };
            // Set turns so n_N == ratio65: use WeightTurns=0 or exact turn count; simpler: check ScoreConfig directly & Evaluate
            // With n_N = 1.0 (turns=9) and n_L=n_T=n_E=x: 0.85*x + 0.15 = 100/65 => x = (100/65 - 0.15)/0.85
            float x65 = (100f / 65f - 0.15f) / 0.85f;
            ScoreResult r65 = CostFunction.Evaluate(
                new[] { MakeSim(100f * x65, 100f * x65, 9, 100f * x65) }, refs, 0, 0f, cfg);
            Assert.That(r65.Efficiency, Is.EqualTo(65f).Within(1e-3f));
            Assert.That(r65.Stars, Is.EqualTo(2));

            float x85 = (100f / 85f - 0.15f) / 0.85f;
            ScoreResult r85 = CostFunction.Evaluate(
                new[] { MakeSim(100f * x85, 100f * x85, 9, 100f * x85) }, refs, 0, 0f, cfg);
            Assert.That(r85.Efficiency, Is.EqualTo(85f).Within(1e-3f));
            Assert.That(r85.Stars, Is.EqualTo(3));
        }

        [Test]
        public void Evaluate_RoundingBoundaries_MatchDocumentedStars()
        {
            var cfg = new ScoreConfig();
            var refs = new[] { MakeRef(100f, 100f, 9, 100f) };

            // Helper to evaluate a target efficiency by setting n_L = n_T = n_E = x, n_N = 1.0
            ScoreResult EvalForEff(float targetEff)
            {
                float targetCost = 100f / targetEff;
                float x = (targetCost - 0.15f) / 0.85f;
                return CostFunction.Evaluate(
                    new[] { MakeSim(100f * x, 100f * x, 9, 100f * x) }, refs, 0, 0f, cfg);
            }

            // Direct float costs 100/65 and 100/85
            float eff65 = cfg.Efficiency(100f / 65f, false);
            Assert.That(eff65, Is.EqualTo(65.0f));
            Assert.That(cfg.Stars(eff65, false), Is.EqualTo(2));

            float eff85 = cfg.Efficiency(100f / 85f, false);
            Assert.That(eff85, Is.EqualTo(85.0f));
            Assert.That(cfg.Stars(eff85, false), Is.EqualTo(3));

            // 64.94 -> rounds to 64.9 -> 1 star
            ScoreResult r6494 = EvalForEff(64.94f);
            Assert.That(r6494.Efficiency, Is.EqualTo(64.9f));
            Assert.That(r6494.Stars, Is.EqualTo(1));

            // 64.95 -> rounds to 65.0 (AwayFromZero) -> 2 stars
            Assert.That(ScoreConfig.RoundEfficiency(64.95), Is.EqualTo(65.0f));
            Assert.That(cfg.Stars(ScoreConfig.RoundEfficiency(64.95), false), Is.EqualTo(2));

            // 84.94 -> rounds to 84.9 -> 2 stars
            ScoreResult r8494 = EvalForEff(84.94f);
            Assert.That(r8494.Efficiency, Is.EqualTo(84.9f));
            Assert.That(r8494.Stars, Is.EqualTo(2));

            // 84.96 -> rounds to 85.0 -> 3 stars
            ScoreResult r8496 = EvalForEff(84.96f);
            Assert.That(r8496.Efficiency, Is.EqualTo(85.0f));
            Assert.That(r8496.Stars, Is.EqualTo(3));
        }

        [Test]
        public void Evaluate_MultiDroneMean_AndBreakdownBars()
        {
            var cfg = new ScoreConfig();
            var refs = new[] { MakeRef(10f, 10f, 3, 10f), MakeRef(20f, 20f, 3, 20f) };
            var sim = new[]
            {
                MakeSim(10f, 10f, 3, 10f), // Cost 1.0
                MakeSim(30f, 30f, 7, 30f), // n_L=1.5, n_T=1.5, n_N=2.0, n_E=1.5 => 0.85*1.5 + 0.15*2.0 = 1.575
            };

            ScoreResult r = CostFunction.Evaluate(sim, refs, nearMissCount: 0, congestionIndex: 0.2f, cfg);

            float expectedMean = (1.0f + 1.575f) * 0.5f; // 1.2875
            float expectedCost = expectedMean + 0.15f * 0.2f; // 1.3175
            Assert.That(r.CostLevel, Is.EqualTo(expectedCost).Within(1e-4f));
            Assert.That(r.Breakdown.LengthPercent, Is.EqualTo(125f).Within(Eps));
            Assert.That(r.Breakdown.TimePercent, Is.EqualTo(125f).Within(Eps));
            Assert.That(r.Breakdown.TurnsPercent, Is.EqualTo(150f).Within(Eps));
            Assert.That(r.Breakdown.EnergyPercent, Is.EqualTo(125f).Within(Eps));
            Assert.That(r.Breakdown.SafetyPercent, Is.EqualTo(97f).Within(Eps)); // 100*(1 - 0.03)
        }

        [Test]
        public void HintEngine_PicksDominantTerm_AndPerfectRunHasNoHint()
        {
            var cfg = new ScoreConfig();
            var refs = new[] { MakeRef(10f, 10f, 4, 10f) };

            // Perfect run -> HintId.None
            var perfectSim = new[] { MakeSim(10f, 10f, 4, 10f) };
            ScoreResult perfectScore = CostFunction.Evaluate(perfectSim, refs, 0, 0f, cfg);
            HintResult noHint = HintEngine.PickHint(perfectScore, perfectSim, refs, 0, 0f, cfg);
            Assert.That(noHint.Id, Is.EqualTo(HintId.None));

            // Turn-dominated excess: 12 turns vs 4 ref => n_N = 13/5 = 2.6, excess = 0.15 * 1.6 = 0.24
            var turnHeavySim = new[] { MakeSim(10.5f, 10.5f, 12, 10.5f) };
            ScoreResult turnScore = CostFunction.Evaluate(turnHeavySim, refs, 0, 0f, cfg);
            HintResult turnHint = HintEngine.PickHint(turnScore, turnHeavySim, refs, 0, 0f, cfg);
            Assert.That(turnHint.Id, Is.EqualTo(HintId.ReduceTurns));
            Assert.That(turnHint.PrimaryInt, Is.EqualTo(12));
            Assert.That(turnHint.SecondaryInt, Is.EqualTo(4));

            // Near-miss-dominated excess: 3 near-misses => 0.30
            ScoreResult nearScore = CostFunction.Evaluate(perfectSim, refs, nearMissCount: 3, congestionIndex: 0f, cfg);
            HintResult nearHint = HintEngine.PickHint(nearScore, perfectSim, refs, nearMissCount: 3, congestionIndex: 0f, cfg);
            Assert.That(nearHint.Id, Is.EqualTo(HintId.AvoidNearMiss));
            Assert.That(nearHint.PrimaryInt, Is.EqualTo(3));
        }

        [Test]
        public void Evaluate_IsDeterministic()
        {
            var cfg = new ScoreConfig();
            var refs = new[] { MakeRef(10f, 10f, 4, 10f) };
            var sim = new[] { MakeSim(12f, 11.5f, 7, 12.5f) };

            ScoreResult a = CostFunction.Evaluate(sim, refs, 1, 0.25f, cfg);
            ScoreResult b = CostFunction.Evaluate(sim, refs, 1, 0.25f, cfg);

            Assert.That(a.CostLevel, Is.EqualTo(b.CostLevel));
            Assert.That(a.Efficiency, Is.EqualTo(b.Efficiency));
            Assert.That(a.Stars, Is.EqualTo(b.Stars));
        }
    }
}
