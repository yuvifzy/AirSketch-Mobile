using System;

namespace AirSketch.View
{
    public struct ZoomPanState
    {
        public float TargetX;
        public float TargetZ;
        public float Distance;
        public float MinDistance;
        public float MaxDistance;
    }

    /// <summary>
    /// Pure C# zoom and pan math for the 3D real-map perspective camera.
    /// Zero UnityEngine references so it can be unit-tested deterministically.
    /// </summary>
    public static class ZoomPanCamera
    {
        public const float MinVisibleWidthMeters = 120f;
        private const float DegToRad = (float)(Math.PI / 180.0);

        public static void ComputeDistanceBounds(
            float mapWidth,
            float aspect,
            float fovDegrees,
            float initialFitDistance,
            out float minDistance,
            out float maxDistance)
        {
            float safeAspect = aspect > 0.1f ? aspect : 0.5625f;
            float tanHalfH = (float)Math.Tan(fovDegrees * 0.5f * DegToRad) * safeAspect;
            if (tanHalfH < 1e-4f) tanHalfH = 1e-4f;

            minDistance = (MinVisibleWidthMeters * 0.5f) / tanHalfH;
            float wholeMapDist = (Math.Max(1f, mapWidth) * 0.5f) / tanHalfH;
            maxDistance = Math.Max(minDistance, Math.Max(wholeMapDist, initialFitDistance));
        }

        public static ZoomPanState CreateInitial(
            float targetX,
            float targetZ,
            float initialFitDistance,
            float mapWidth,
            float aspect,
            float fovDegrees)
        {
            ComputeDistanceBounds(mapWidth, aspect, fovDegrees, initialFitDistance,
                out float minDist, out float maxDist);

            return new ZoomPanState
            {
                TargetX = targetX,
                TargetZ = targetZ,
                Distance = Clamp(initialFitDistance, minDist, maxDist),
                MinDistance = minDist,
                MaxDistance = maxDist
            };
        }

        public static void ApplyZoom(
            ref ZoomPanState state,
            float distanceMultiplier,
            float mapWidth,
            float mapHeight,
            float aspect,
            float fovDegrees,
            float tiltDegrees)
        {
            if (distanceMultiplier <= 0f || float.IsNaN(distanceMultiplier) || float.IsInfinity(distanceMultiplier))
                return;

            state.Distance = Clamp(state.Distance * distanceMultiplier, state.MinDistance, state.MaxDistance);
            ClampPan(ref state, mapWidth, mapHeight, aspect, fovDegrees, tiltDegrees);
        }

        public static void ApplyPan(
            ref ZoomPanState state,
            float deltaWorldX,
            float deltaWorldZ,
            float mapWidth,
            float mapHeight,
            float aspect,
            float fovDegrees,
            float tiltDegrees)
        {
            state.TargetX += deltaWorldX;
            state.TargetZ += deltaWorldZ;
            ClampPan(ref state, mapWidth, mapHeight, aspect, fovDegrees, tiltDegrees);
        }

        public static void ClampPan(
            ref ZoomPanState state,
            float mapWidth,
            float mapHeight,
            float aspect,
            float fovDegrees,
            float tiltDegrees)
        {
            float safeAspect = aspect > 0.1f ? aspect : 0.5625f;
            float tanHalfV = (float)Math.Tan(fovDegrees * 0.5f * DegToRad);
            float tanHalfH = tanHalfV * safeAspect;
            float sinTilt = Math.Max(0.2f, (float)Math.Sin(tiltDegrees * DegToRad));

            float visHalfW = state.Distance * tanHalfH;
            float visHalfZ = (state.Distance * tanHalfV) / sinTilt;

            float halfMapW = Math.Max(1f, mapWidth) * 0.5f;
            float halfMapH = Math.Max(1f, mapHeight) * 0.5f;

            // Keep map edges from leaving the screen: pan limit shrinks as visible span grows.
            float maxPanX = Math.Max(0f, halfMapW - visHalfW);
            float maxPanZ = Math.Max(0f, halfMapH - visHalfZ * 0.5f);

            state.TargetX = Clamp(state.TargetX, -maxPanX, maxPanX);
            state.TargetZ = Clamp(state.TargetZ, -maxPanZ, maxPanZ);
        }

        public static void ComputeCameraPosition(
            in ZoomPanState state,
            float tiltDegrees,
            out float camX,
            out float camY,
            out float camZ)
        {
            float tiltRad = tiltDegrees * DegToRad;
            float sinT = (float)Math.Sin(tiltRad);
            float cosT = (float)Math.Cos(tiltRad);

            camX = state.TargetX;
            camY = state.Distance * sinT;
            camZ = state.TargetZ - state.Distance * cosT;
        }

        private static float Clamp(float v, float min, float max)
            => v < min ? min : (v > max ? max : v);
    }
}
