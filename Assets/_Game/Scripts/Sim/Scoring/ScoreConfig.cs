namespace AirSketch.Sim.Scoring
{
    /// <summary>
    /// All scoring weights, penalty constants, and star thresholds.
    /// Defaults match PRD_v2 §5 exactly.
    ///
    /// Instances are plain C# objects; JSON serialisation lives in the App layer.
    /// Never hardcode these values elsewhere — always read from an ScoreConfig instance.
    /// </summary>
    public sealed class ScoreConfig
    {
        // ── Cost function weights (must sum to 1.0) ───────────────────────────
        /// <summary>Weight for normalised path length  (w1).</summary>
        public float WeightLength { get; set; } = 0.40f;

        /// <summary>Weight for normalised flight time  (w2).</summary>
        public float WeightTime { get; set; } = 0.20f;

        /// <summary>Weight for normalised turn count   (w3).</summary>
        public float WeightTurns { get; set; } = 0.15f;

        /// <summary>Weight for normalised energy used  (w4).</summary>
        public float WeightEnergy { get; set; } = 0.25f;

        // ── Penalty constants ─────────────────────────────────────────────────
        /// <summary>Added to Cost_level per near-miss event (p_near).</summary>
        public float PenaltyNearMiss { get; set; } = 0.10f;

        /// <summary>Multiplied by congestionIndex ∈ [0,1] (p_cong).</summary>
        public float PenaltyCongestion { get; set; } = 0.15f;

        // ── Star thresholds ───────────────────────────────────────────────────
        /// <summary>Minimum efficiency for 2 stars (inclusive).</summary>
        public float Star2Threshold { get; set; } = 65f;

        /// <summary>Minimum efficiency for 3 stars (inclusive).</summary>
        public float Star3Threshold { get; set; } = 85f;

        // ── Derived scoring helpers ───────────────────────────────────────────

        /// <summary>
        /// Compute Cost_drone for one drone.
        /// All ratio arguments are the normalised metrics (n_L, n_T, n_N, n_E).
        /// </summary>
        public float CostDrone(float nL, float nT, float nN, float nE)
            => WeightLength * nL
             + WeightTime   * nT
             + WeightTurns  * nN
             + WeightEnergy * nE;

        /// <summary>
        /// Rounds an efficiency value to 1 decimal place using MidpointRounding.AwayFromZero
        /// (e.g. 64.94 -&gt; 64.9, 64.95 -&gt; 65.0, 84.94 -&gt; 84.9, 84.96 -&gt; 85.0).
        /// Uses <c>double</c> so exact decimal midpoints like 64.95 are not truncated below .95 by float32 representation.
        /// </summary>
        public static float RoundEfficiency(double efficiency)
            => (float)System.Math.Round(efficiency, 1, System.MidpointRounding.AwayFromZero);

        /// <summary>
        /// Compute Efficiency = round(100 × min(1, 1 / Cost_level), 1).
        /// Returns 0 if any fail condition occurred.
        /// </summary>
        public float Efficiency(float costLevel, bool anyFailure)
        {
            if (anyFailure) return 0f;
            if (costLevel <= 0f) return 100f;
            double eff = 100.0 / costLevel;
            if (eff > 100.0) eff = 100.0;
            return RoundEfficiency(eff);
        }

        /// <summary>Returns the star count (0–3) for a given efficiency and failure state.</summary>
        public int Stars(float efficiency, bool anyFailure)
        {
            if (anyFailure || efficiency <= 0f) return 0;
            if (efficiency >= Star3Threshold) return 3;
            if (efficiency >= Star2Threshold) return 2;
            return 1;
        }
    }
}
