using AirSketch.Sim.Core;

namespace AirSketch.Sim.City
{
    /// <summary>
    /// Circular or rectangular no-fly zone with a visual/category type id.
    /// </summary>
    public readonly struct NoFlyZone
    {
        public readonly bool IsCircle;
        public readonly Vec2 Center;
        public readonly float Radius;
        public readonly RectF Rect;
        public readonly int TypeId;

        public NoFlyZone(Vec2 center, float radius, int typeId = 0)
        {
            IsCircle = true;
            Center = center;
            Radius = radius;
            Rect = default;
            TypeId = typeId;
        }

        public NoFlyZone(RectF rect, int typeId = 0)
        {
            IsCircle = false;
            Center = default;
            Radius = 0f;
            Rect = rect;
            TypeId = typeId;
        }
    }
}
