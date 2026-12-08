namespace AirSketch.Sim.Simulator
{
    /// <summary>
    /// Per-drone simulation output (L, T, N, E, status, fail reason).
    /// </summary>
    public readonly struct SimResult
    {
        public readonly float Length;
        public readonly float Time;
        public readonly int Turns;
        public readonly float Energy;
        public readonly DroneStatus Status;
        public readonly FailReason FailReason;
        public readonly float MaxDrift;

        public SimResult(
            float length,
            float time,
            int turns,
            float energy,
            DroneStatus status,
            FailReason failReason,
            float maxDrift = 0f)
        {
            Length = length;
            Time = time;
            Turns = turns;
            Energy = energy;
            Status = status;
            FailReason = failReason;
            MaxDrift = maxDrift;
        }
    }
}
