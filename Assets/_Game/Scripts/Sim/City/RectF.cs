using AirSketch.Sim.Core;

namespace AirSketch.Sim.City
{
    /// <summary>
    /// Axis-aligned bounding rectangle in map cells.
    /// </summary>
    public readonly struct RectF
    {
        public readonly Vec2 Min;
        public readonly Vec2 Max;

        public RectF(Vec2 min, Vec2 max)
        {
            Min = min;
            Max = max;
        }
    }
}
