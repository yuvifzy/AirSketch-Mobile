using AirSketch.Sim.Scoring;

namespace AirSketch.App
{
    /// <summary>
    /// Single text table mapping <see cref="HintResult"/> IDs and parameters
    /// to player-facing hint strings (Blueprint §8.6).
    /// </summary>
    public static class HintTextTable
    {
        public static string Format(HintResult hint)
        {
            switch (hint.Id)
            {
                case HintId.None:
                    return "Clean flight! You matched or beat the reference route.";

                case HintId.ReduceLength:
                    return $"Your route was {hint.PrimaryFloat:0}% longer than the shortest safe route. Cut corners where buildings allow.";

                case HintId.ReduceTime:
                    return $"Flight time was {hint.PrimaryFloat:0}% over the reference. Smooth out sharp turns.";

                case HintId.ReduceTurns:
                    return $"{hint.PrimaryInt} turns vs {hint.SecondaryInt} for the algorithm. Each sharp turn costs time and battery.";

                case HintId.AvoidHeadwind:
                    return $"Energy use was {hint.PrimaryFloat:0}% over the reference. Avoid flying into the headwind.";

                case HintId.AvoidNearMiss:
                    string plural = hint.PrimaryInt == 1 ? "" : "es";
                    return $"{hint.PrimaryInt} near-miss{plural}. Leave at least a drone-width of clearance.";

                case HintId.ReduceCongestion:
                    return $"Drones shared airspace for {hint.PrimaryFloat:0}% of the flight. Spread routes or delay one launch.";

                case HintId.Failed:
                    return "Flight failed before arrival. Avoid hazards, keep separation, and watch battery.";

                default:
                    return string.Empty;
            }
        }
    }
}
