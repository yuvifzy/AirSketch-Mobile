using System;
using System.Collections.Generic;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Simulator;

namespace AirSketch.Sim.Scoring
{
    public enum HintId
    {
        None,
        ReduceLength,
        ReduceTime,
        ReduceTurns,
        AvoidHeadwind,
        AvoidNearMiss,
        ReduceCongestion,
        Failed
    }

    public readonly struct HintResult
    {
        public readonly HintId Id;
        public readonly int PrimaryInt;
        public readonly int SecondaryInt;
        public readonly float PrimaryFloat;

        public HintResult(HintId id, int primaryInt, int secondaryInt, float primaryFloat)
        {
            Id = id;
            PrimaryInt = primaryInt;
            SecondaryInt = secondaryInt;
            PrimaryFloat = primaryFloat;
        }
    }

    /// <summary>
    /// Rule-based hint selector (Blueprint §8.6).
    /// Picks the dominant positive excess over the reference or penalty term and returns
    /// a structured <see cref="HintResult"/> (id + parameters, no final UI text).
    /// </summary>
    public static class HintEngine
    {
        public static HintResult PickHint(
            ScoreResult score,
            IReadOnlyList<SimResult> results,
            IReadOnlyList<DroneReferenceMetrics> refs,
            int nearMissCount,
            float congestionIndex,
            ScoreConfig cfg)
        {
            if (score == null) throw new ArgumentNullException(nameof(score));
            if (results == null) throw new ArgumentNullException(nameof(results));
            if (refs == null) throw new ArgumentNullException(nameof(refs));
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));

            if (score.AnyFailure)
                return new HintResult(HintId.Failed, 0, 0, 0f);

            int n = score.Drones.Length;
            float meanNL = 0f, meanNT = 0f, meanNN = 0f, meanNE = 0f;
            int totalTurns = 0, totalRefTurns = 0;

            for (int i = 0; i < n; i++)
            {
                DroneScore d = score.Drones[i];
                meanNL += d.RatioLength;
                meanNT += d.RatioTime;
                meanNN += d.RatioTurns;
                meanNE += d.RatioEnergy;
                totalTurns += results[i].Turns;
                totalRefTurns += refs[i].Turns;
            }

            meanNL /= n;
            meanNT /= n;
            meanNN /= n;
            meanNE /= n;

            float exL = cfg.WeightLength * (meanNL - 1f);
            float exT = cfg.WeightTime * (meanNT - 1f);
            float exN = cfg.WeightTurns * (meanNN - 1f);
            float exE = cfg.WeightEnergy * (meanNE - 1f);
            float exNear = cfg.PenaltyNearMiss * nearMissCount;
            float exCong = cfg.PenaltyCongestion * congestionIndex;

            const float eps = 1e-5f;
            HintId bestId = HintId.None;
            float bestExcess = eps;

            if (exL > bestExcess) { bestExcess = exL; bestId = HintId.ReduceLength; }
            if (exT > bestExcess) { bestExcess = exT; bestId = HintId.ReduceTime; }
            if (exN > bestExcess) { bestExcess = exN; bestId = HintId.ReduceTurns; }
            if (exE > bestExcess) { bestExcess = exE; bestId = HintId.AvoidHeadwind; }
            if (exNear > bestExcess) { bestExcess = exNear; bestId = HintId.AvoidNearMiss; }
            if (exCong > bestExcess) { bestExcess = exCong; bestId = HintId.ReduceCongestion; }

            switch (bestId)
            {
                case HintId.ReduceLength:
                    return new HintResult(HintId.ReduceLength, 0, 0, (meanNL - 1f) * 100f);
                case HintId.ReduceTime:
                    return new HintResult(HintId.ReduceTime, 0, 0, (meanNT - 1f) * 100f);
                case HintId.ReduceTurns:
                    return new HintResult(HintId.ReduceTurns, totalTurns, totalRefTurns, (meanNN - 1f) * 100f);
                case HintId.AvoidHeadwind:
                    return new HintResult(HintId.AvoidHeadwind, 0, 0, (meanNE - 1f) * 100f);
                case HintId.AvoidNearMiss:
                    return new HintResult(HintId.AvoidNearMiss, nearMissCount, 0, exNear);
                case HintId.ReduceCongestion:
                    return new HintResult(HintId.ReduceCongestion, 0, 0, congestionIndex * 100f);
                default:
                    return new HintResult(HintId.None, 0, 0, 0f);
            }
        }
    }
}
