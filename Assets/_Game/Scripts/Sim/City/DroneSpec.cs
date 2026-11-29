namespace AirSketch.Sim.City
{
    /// <summary>
    /// Start and goal pad specification for a single drone.
    /// </summary>
    public readonly struct DroneSpec
    {
        public readonly Pad Start;
        public readonly Pad Goal;

        public DroneSpec(Pad start, Pad goal)
        {
            Start = start;
            Goal = goal;
        }
    }
}
