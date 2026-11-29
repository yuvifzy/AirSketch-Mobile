using System;
using System.Collections.Generic;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Simulator;

namespace AirSketch.Sim.Scoring
{
    /// <summary>
    /// Evaluates simulation results against reference metrics using <see cref="ScoreConfig"/>.
    /// </summary>
    public static class CostFunction
    {
        public static ScoreResult Evaluate(
            IReadOnlyList<SimResult> results,
            ReferenceMetrics refs,
            int nearMissCount,
            float congestionIndex,
            ScoreConfig cfg)
        {
            if (refs == null) throw new ArgumentNullException(nameof(refs));
            if (results == null) throw new ArgumentNullException(nameof(results));
            if (refs.Count != results.Count)
                throw new ArgumentException("ReferenceMetrics count must match results count.", nameof(refs));

            var droneRefs = new DroneReferenceMetrics[refs.Count];
            for (int i = 0; i < refs.Count; i++)
                droneRefs[i] = refs[i];

            return Evaluate(results, droneRefs, nearMissCount, congestionIndex, cfg);
        }

        public static ScoreResult Evaluate(
            IReadOnlyList<SimResult> results,
            IReadOnlyList<DroneReferenceMetrics> refs,
            int nearMissCount,
            float congestionIndex,
            ScoreConfig cfg)
        {
            if (results == null) throw new ArgumentNullException(nameof(results));
            if (refs == null) throw new ArgumentNullException(nameof(refs));
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (results.Count == 0)
                throw new ArgumentException("Results cannot be empty.", nameof(results));
            if (refs.Count != results.Count)
                throw new ArgumentException("Reference count must match results count.", nameof(refs));

            int count = results.Count;
            var droneScores = new DroneScore[count];

            bool anyFailure = false;
            float sumCost = 0f;
            float sumNL = 0f;
            float sumNT = 0f;
            float sumNN = 0f;
            float sumNE = 0f;

            for (int i = 0; i < count; i++)
            {
                SimResult sim = results[i];
                DroneReferenceMetrics r = refs[i];
                if (sim.Status != DroneStatus.Arrived)
                    anyFailure = true;

                float nL = r.Length > 0f ? sim.Length / r.Length : 1f;
                float nT = r.Time > 0f ? sim.Time / r.Time : 1f;
                float nN = (sim.Turns + 1f) / (r.Turns + 1f);
                float nE = r.Energy > 0f ? sim.Energy / r.Energy : 1f;

                float costDrone = cfg.CostDrone(nL, nT, nN, nE);
                droneScores[i] = new DroneScore(nL, nT, nN, nE, costDrone);

                sumCost += costDrone;
                sumNL += nL;
                sumNT += nT;
                sumNN += nN;
                sumNE += nE;
            }

            float clampedCong = congestionIndex < 0f ? 0f : congestionIndex > 1f ? 1f : congestionIndex;
            float penalties = cfg.PenaltyNearMiss * nearMissCount + cfg.PenaltyCongestion * clampedCong;
            float costLevel = (sumCost / count) + penalties;

            float efficiency = cfg.Efficiency(costLevel, anyFailure);
            int stars = cfg.Stars(efficiency, anyFailure);
            bool beatAlgorithm = !anyFailure && costLevel < 1f;

            float invCount = 100f / count;
            float safetyPct = 100f * (1f - penalties);
            if (safetyPct < 0f) safetyPct = 0f;

            var breakdown = new ScoreBreakdown(
                sumNL * invCount,
                sumNT * invCount,
                sumNN * invCount,
                sumNE * invCount,
                safetyPct);

            return new ScoreResult(
                droneScores,
                penalties,
                costLevel,
                efficiency,
                stars,
                anyFailure,
                beatAlgorithm,
                breakdown);
        }
    }
}
