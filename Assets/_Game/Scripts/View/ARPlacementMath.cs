using System;
using UnityEngine;

namespace AirSketch.View
{
    public struct ARCityPlacement
    {
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        public float Scale { get; }

        public ARCityPlacement(Vector3 position, Quaternion rotation, float scale)
        {
            Position = position;
            Rotation = rotation;
            Scale = scale;
        }
    }

    public static class ARPlacementMath
    {
        public const float DefaultScale = 0.02f;
        public const float MinScale = 0.005f;
        public const float MaxScale = 0.04f;

        public static float ClampScale(float scale)
        {
            if (float.IsNaN(scale) || float.IsInfinity(scale))
                throw new ArgumentOutOfRangeException(nameof(scale), "Scale must be finite.");

            return Mathf.Clamp(scale, MinScale, MaxScale);
        }

        public static ARCityPlacement PlaceCityAtPose(
            Vector3 planeCenter,
            Quaternion planeRotation,
            Vector2 mapSize,
            float scale,
            float twistDegrees)
        {
            if (mapSize.x <= 0f || mapSize.y <= 0f)
                throw new ArgumentOutOfRangeException(nameof(mapSize), "Map dimensions must be positive.");
            if (float.IsNaN(twistDegrees) || float.IsInfinity(twistDegrees))
                throw new ArgumentOutOfRangeException(nameof(twistDegrees), "Rotation must be finite.");

            float clampedScale = ClampScale(scale);
            Quaternion rotation = planeRotation * Quaternion.AngleAxis(twistDegrees, Vector3.up);
            Vector3 localCenter = new Vector3(mapSize.x * 0.5f, 0f, mapSize.y * 0.5f) * clampedScale;
            Vector3 origin = planeCenter - rotation * localCenter;
            return new ARCityPlacement(origin, rotation, clampedScale);
        }

        public static float ScaleFromPinch(float currentScale, float previousDistance, float currentDistance)
        {
            if (previousDistance <= 0f || currentDistance <= 0f)
                return ClampScale(currentScale);

            return ClampScale(currentScale * currentDistance / previousDistance);
        }

        public static float AddTwist(float currentTwistDegrees, float deltaDegrees)
        {
            if (float.IsNaN(currentTwistDegrees) || float.IsInfinity(currentTwistDegrees))
                throw new ArgumentOutOfRangeException(nameof(currentTwistDegrees));
            if (float.IsNaN(deltaDegrees) || float.IsInfinity(deltaDegrees))
                throw new ArgumentOutOfRangeException(nameof(deltaDegrees));

            return Mathf.Repeat(currentTwistDegrees + deltaDegrees, 360f);
        }
    }
}
