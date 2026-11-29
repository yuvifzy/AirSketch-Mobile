using AirSketch.Sim.Core;

namespace AirSketch.Sim.City
{
    /// <summary>
    /// Plain C# landmark overlay data (normalized [0, 1] map coordinates).
    /// Keeps open park/water footprints clear of procedural buildings (Blueprint §6.1).
    /// </summary>
    public sealed class LandmarkOverlay
    {
        public readonly RectF[] KeepOutRectsNormalized;

        public LandmarkOverlay(RectF[] keepOutRectsNormalized)
        {
            KeepOutRectsNormalized = keepOutRectsNormalized;
        }

        /// <summary>
        /// Bangalore ("organic_grid_parks"): Cubbon Park (central) and Ulsoor Lake (north-east).
        /// </summary>
        public static readonly LandmarkOverlay Bangalore = new LandmarkOverlay(new[]
        {
            new RectF(new Vec2(0.36f, 0.36f), new Vec2(0.60f, 0.58f)), // Cubbon Park
            new RectF(new Vec2(0.68f, 0.66f), new Vec2(0.84f, 0.80f)), // Ulsoor Lake
        });
    }
}
