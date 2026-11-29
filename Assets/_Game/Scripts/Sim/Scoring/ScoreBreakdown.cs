namespace AirSketch.Sim.Scoring
{
    /// <summary>
    /// Per-term percentages vs reference for length, time, turns, energy,
    /// plus a safety percentage derived from level penalties (PRD_v2 §5).
    /// </summary>
    public readonly struct ScoreBreakdown
    {
        public readonly float LengthPercent;
        public readonly float TimePercent;
        public readonly float TurnsPercent;
        public readonly float EnergyPercent;
        public readonly float SafetyPercent;

        public ScoreBreakdown(
            float lengthPercent,
            float timePercent,
            float turnsPercent,
            float energyPercent,
            float safetyPercent)
        {
            LengthPercent = lengthPercent;
            TimePercent = timePercent;
            TurnsPercent = turnsPercent;
            EnergyPercent = energyPercent;
            SafetyPercent = safetyPercent;
        }
    }
}
