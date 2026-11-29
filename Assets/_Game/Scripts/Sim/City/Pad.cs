using AirSketch.Sim.Core;

namespace AirSketch.Sim.City
{
    /// <summary>
    /// Circular start or goal pad in map cells.
    /// </summary>
    public readonly struct Pad
    {
        public const float DefaultRadius = 1.5f;

        public readonly Vec2 Center;
        public readonly float Radius;

        public Pad(Vec2 center, float radius = DefaultRadius)
        {
            Center = center;
            Radius = radius;
        }
    }
}
