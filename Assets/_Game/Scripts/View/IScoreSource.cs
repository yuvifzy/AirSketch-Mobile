using System.Collections.Generic;
using AirSketch.Sim.Core;

namespace AirSketch.View
{
    /// <summary>
    /// Provides real-time efficiency and failure-risk estimates while drawing.
    /// Implemented by <see cref="SimScoreSource"/> now and by the Sentis ML scorer later.
    /// </summary>
    public interface IScoreSource
    {
        bool TryEstimateScore(
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            float[] launchDelays,
            out float efficiency,
            out float failRisk);
    }
}
