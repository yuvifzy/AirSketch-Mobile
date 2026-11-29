namespace AirSketch.Sim.Scoring
{
    /// <summary>
    /// Per-drone normalised ratios and weighted cost.
    /// </summary>
    public readonly struct DroneScore
    {
        public readonly float RatioLength;
        public readonly float RatioTime;
        public readonly float RatioTurns;
        public readonly float RatioEnergy;
        public readonly float CostDrone;

        public DroneScore(
            float ratioLength,
            float ratioTime,
            float ratioTurns,
            float ratioEnergy,
            float costDrone)
        {
            RatioLength = ratioLength;
            RatioTime = ratioTime;
            RatioTurns = ratioTurns;
            RatioEnergy = ratioEnergy;
            CostDrone = costDrone;
        }
    }

    /// <summary>
    /// Full level scoring output (PRD_v2 §5 / Blueprint §8.2).
    /// </summary>
    public sealed class ScoreResult
    {
        public readonly DroneScore[] Drones;
        public readonly float Penalties;
        public readonly float CostLevel;
        public readonly float Efficiency;
        public readonly int Stars;
        public readonly bool AnyFailure;
        public readonly bool BeatAlgorithm;
        public readonly ScoreBreakdown Breakdown;

        public ScoreResult(
            DroneScore[] drones,
            float penalties,
            float costLevel,
            float efficiency,
            int stars,
            bool anyFailure,
            bool beatAlgorithm,
            ScoreBreakdown breakdown)
        {
            Drones = drones;
            Penalties = penalties;
            CostLevel = costLevel;
            Efficiency = efficiency;
            Stars = stars;
            AnyFailure = anyFailure;
            BeatAlgorithm = beatAlgorithm;
            Breakdown = breakdown;
        }
    }
}
