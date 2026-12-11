using System;
using System.Collections.Generic;
using AirSketch.Sim.Core;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Positions and sizes an orthographic top-down camera (levels 1-10)
    /// or perspective cover-fit camera (real-map levels 11-12).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class TopDownCameraFitter : MonoBehaviour
    {
        public const float RealMapTiltDegrees = 50f;
        public const float RealMapDefaultFov = 55f;
        public const float SafeTopFraction = 0.18f;
        public const float SafeBottomFraction = 0.22f;

        [SerializeField] private float _marginCells = 3f;
        [SerializeField] private float _cameraHeight = 50f;

        private Camera _camera;
        private readonly Vector3[] _viewportCorners = new Vector3[4];

        public static void ComputeFit(
            GridPos mapSize,
            float aspect,
            float marginCells,
            float cameraHeight,
            out Vector3 position,
            out float orthographicSize)
        {
            position = new Vector3(mapSize.X * 0.5f, cameraHeight, mapSize.Y * 0.5f);
            float halfH = mapSize.Y * 0.5f + marginCells;
            float halfW = mapSize.X * 0.5f + marginCells;
            float safeAspect = aspect > 0.1f ? aspect : 0.5625f;
            orthographicSize = Mathf.Max(halfH, halfW / safeAspect);
        }

        public void Fit(GridPos mapSize, RectTransform mapViewport = null)
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            _camera.orthographic = true;
            _camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            float aspect = _camera.aspect;
            float viewportHeightFraction = 1f;
            float viewportCenterY = Screen.height * 0.5f;
            if (mapViewport != null)
            {
                Canvas.ForceUpdateCanvases();
                mapViewport.GetWorldCorners(_viewportCorners);
                Vector2 bottomLeft = RectTransformUtility.WorldToScreenPoint(null, _viewportCorners[0]);
                Vector2 topRight = RectTransformUtility.WorldToScreenPoint(null, _viewportCorners[2]);
                float viewportWidth = topRight.x - bottomLeft.x;
                float viewportHeight = topRight.y - bottomLeft.y;
                if (Screen.width <= 0 || Screen.height <= 0 || viewportWidth <= 0f || viewportHeight <= 0f)
                    throw new InvalidOperationException("The gameplay map viewport must have a non-zero screen-space size.");

                aspect = viewportWidth / viewportHeight;
                viewportHeightFraction = viewportHeight / Screen.height;
                viewportCenterY = (bottomLeft.y + topRight.y) * 0.5f;
            }

            ComputeFit(
                mapSize,
                aspect,
                _marginCells,
                _cameraHeight,
                out Vector3 pos,
                out float orthoSize);

            if (mapViewport != null)
            {
                orthoSize /= viewportHeightFraction;
                pos.z += (Screen.height * 0.5f - viewportCenterY) * (2f * orthoSize / Screen.height);
            }

            _camera.transform.position = pos;
            _camera.orthographicSize = orthoSize;
        }

        public static void FitCamera(
            float mapWidth,
            float mapHeight,
            float aspect,
            float fovDegrees,
            float tiltDegrees,
            out Vector3 position,
            out Quaternion rotation)
        {
            float safeAspect = aspect > 0.1f ? aspect : 0.5625f;
            float safeFov = Mathf.Clamp(fovDegrees, 10f, 120f);
            float vFovRad = safeFov * Mathf.Deg2Rad;

            float halfWidth = Mathf.Max(1f, mapWidth) * 0.5f;
            float distance = halfWidth / (Mathf.Tan(vFovRad * 0.5f) * safeAspect);

            rotation = Quaternion.Euler(tiltDegrees, 0f, 0f);
            Vector3 forward = rotation * Vector3.forward;
            position = -forward * distance;
        }

        public static void FitCameraCover(
            float mapWidth,
            float mapHeight,
            float aspect,
            float fovDegrees,
            float tiltDegrees,
            Vector3 padA,
            Vector3 padB,
            float safeTop,
            float safeBottom,
            out Vector3 position,
            out Quaternion rotation)
        {
            Vector3[] twoPads = { padA, padB };
            FitCameraCover(mapWidth, mapHeight, aspect, fovDegrees, tiltDegrees,
                twoPads, safeTop, safeBottom, out position, out rotation);
        }

        public static void FitCameraCover(
            float mapWidth,
            float mapHeight,
            float aspect,
            float fovDegrees,
            float tiltDegrees,
            IReadOnlyList<Vector3> pads,
            float safeTop,
            float safeBottom,
            out Vector3 position,
            out Quaternion rotation)
        {
            float safeAspect = aspect > 0.1f ? aspect : 0.5625f;
            float safeFov = Mathf.Clamp(fovDegrees, 10f, 120f);
            float tanHalfV = Mathf.Tan(safeFov * 0.5f * Mathf.Deg2Rad);
            float tanHalfH = tanHalfV * safeAspect;

            rotation = Quaternion.Euler(tiltDegrees, 0f, 0f);
            Vector3 forward = rotation * Vector3.forward;
            Vector3 up = rotation * Vector3.up;
            float sinTilt = Mathf.Sin(tiltDegrees * Mathf.Deg2Rad);

            // Minimum distance so map width covers screen width
            float coverDist = (Mathf.Max(1f, mapWidth) * 0.5f) / tanHalfH;

            if (pads == null || pads.Count == 0)
            {
                position = -forward * coverDist;
                return;
            }

            float minX = pads[0].x, maxX = pads[0].x;
            float minZ = pads[0].z, maxZ = pads[0].z;
            for (int i = 1; i < pads.Count; i++)
            {
                Vector3 p = pads[i];
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.z < minZ) minZ = p.z;
                if (p.z > maxZ) maxZ = p.z;
            }

            float targetX = (minX + maxX) * 0.5f;
            float midZ = (minZ + maxZ) * 0.5f;
            float safeCenterVpY = 0.5f * (safeBottom + (1f - safeTop));

            float lo = coverDist;
            float hi = Mathf.Max(coverDist * 2.5f, 3500f);

            // If coverDist already fits all pads inside safe rect, keep coverDist; else binary search.
            if (AllPadsInSafeRect(pads, targetX, midZ, safeCenterVpY, lo, forward, up, tanHalfH, tanHalfV, sinTilt, safeTop, safeBottom))
            {
                hi = lo;
            }
            else
            {
                for (int iter = 0; iter < 22; iter++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (AllPadsInSafeRect(pads, targetX, midZ, safeCenterVpY, mid, forward, up, tanHalfH, tanHalfV, sinTilt, safeTop, safeBottom))
                        hi = mid;
                    else
                        lo = mid;
                }
            }

            position = ComputeCamPos(targetX, midZ, safeCenterVpY, hi, forward, tanHalfV, sinTilt);
        }

        private static Vector3 ComputeCamPos(
            float targetX,
            float midZ,
            float safeCenterVpY,
            float dist,
            Vector3 forward,
            float tanHalfV,
            float sinTilt)
        {
            // Shift ground aim point in Z so midZ lands at safeCenterVpY instead of 0.5
            float offsetUp = (safeCenterVpY - 0.5f) * 2f * dist * tanHalfV;
            float zShift = sinTilt > 0.05f ? offsetUp / sinTilt : 0f;
            var target = new Vector3(targetX, 0f, midZ - zShift);
            return target - forward * dist;
        }

        private static bool AllPadsInSafeRect(
            IReadOnlyList<Vector3> pads,
            float targetX,
            float midZ,
            float safeCenterVpY,
            float dist,
            Vector3 forward,
            Vector3 up,
            float tanHalfH,
            float tanHalfV,
            float sinTilt,
            float safeTop,
            float safeBottom)
        {
            Vector3 camPos = ComputeCamPos(targetX, midZ, safeCenterVpY, dist, forward, tanHalfV, sinTilt);
            float minVpY = safeBottom + 0.015f;
            float maxVpY = 1f - safeTop - 0.015f;

            for (int i = 0; i < pads.Count; i++)
            {
                Vector3 rel = pads[i] - camPos;
                float cz = Vector3.Dot(rel, forward);
                if (cz <= 1f) return false;

                float vpX = 0.5f + rel.x / (2f * cz * tanHalfH);
                float vpY = 0.5f + Vector3.Dot(rel, up) / (2f * cz * tanHalfV);

                if (vpX < 0.05f || vpX > 0.95f || vpY < minVpY || vpY > maxVpY)
                    return false;
            }
            return true;
        }

        public void FitRealMap(
            float mapWidthMeters,
            float mapHeightMeters,
            IReadOnlyList<Vector3> padWorldPositions = null,
            float fovDegrees = RealMapDefaultFov)
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            _camera.orthographic = false;
            _camera.fieldOfView = fovDegrees;

            float aspect = _camera.aspect > 0.1f ? _camera.aspect : 0.5625f;
            FitCameraCover(
                mapWidthMeters,
                mapHeightMeters,
                aspect,
                fovDegrees,
                RealMapTiltDegrees,
                padWorldPositions,
                SafeTopFraction,
                SafeBottomFraction,
                out Vector3 pos,
                out Quaternion rot);

            _camera.nearClipPlane = 1f;
            _camera.farClipPlane = Mathf.Max(6000f, pos.magnitude + mapHeightMeters * 3f);
            _camera.transform.SetPositionAndRotation(pos, rot);
        }
    }
}
