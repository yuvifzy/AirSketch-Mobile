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

        /// <summary>
        /// Mumbai ("peninsula_coast"): curved Marine Drive / western coastline water keep-out.
        /// </summary>
        public static readonly LandmarkOverlay Mumbai = new LandmarkOverlay(new[]
        {
            new RectF(new Vec2(0.00f, 0.00f), new Vec2(0.18f, 0.45f)), // Southern tip / Back Bay
            new RectF(new Vec2(0.00f, 0.45f), new Vec2(0.12f, 0.78f)), // Marine Drive curve
            new RectF(new Vec2(0.00f, 0.78f), new Vec2(0.20f, 1.00f)), // Northern coast bend
        });

        /// <summary>
        /// Delhi ("radial_axis"): long east-west ceremonial axis road and central hexagon plaza.
        /// </summary>
        public static readonly LandmarkOverlay Delhi = new LandmarkOverlay(new[]
        {
            new RectF(new Vec2(0.12f, 0.46f), new Vec2(0.88f, 0.54f)), // Long axis avenue
            new RectF(new Vec2(0.72f, 0.40f), new Vec2(0.86f, 0.60f)), // India Gate plaza
        });

        /// <summary>
        /// Paris ("radial_star"): Place de l'Étoile roundabout and cardinal boulevards.
        /// </summary>
        public static readonly LandmarkOverlay Paris = new LandmarkOverlay(new[]
        {
            new RectF(new Vec2(0.42f, 0.42f), new Vec2(0.58f, 0.58f)), // Étoile roundabout
            new RectF(new Vec2(0.47f, 0.15f), new Vec2(0.53f, 0.85f)), // N-S avenue
            new RectF(new Vec2(0.15f, 0.47f), new Vec2(0.85f, 0.53f)), // E-W avenue
        });

        /// <summary>
        /// London ("irregular_river"): Thames river bend curving west-to-east across the map.
        /// </summary>
        public static readonly LandmarkOverlay London = new LandmarkOverlay(new[]
        {
            new RectF(new Vec2(0.05f, 0.40f), new Vec2(0.38f, 0.50f)), // West reach
            new RectF(new Vec2(0.35f, 0.48f), new Vec2(0.65f, 0.58f)), // Central bend
            new RectF(new Vec2(0.62f, 0.42f), new Vec2(0.95f, 0.52f)), // East reach
        });

        /// <summary>
        /// New York ("manhattan_grid_park"): Central Park rectangular green in mid-upper Manhattan.
        /// </summary>
        public static readonly LandmarkOverlay NewYork = new LandmarkOverlay(new[]
        {
            new RectF(new Vec2(0.36f, 0.40f), new Vec2(0.64f, 0.72f)), // Central Park
        });
    }
}
