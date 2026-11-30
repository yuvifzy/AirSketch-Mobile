using System;
using AirSketch.Sim.Core;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Positions and sizes an orthographic top-down camera to fit the city map
    /// inside the responsive gameplay HUD viewport.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class TopDownCameraFitter : MonoBehaviour
    {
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
            float safeAspect = aspect > 0.1f ? aspect : 0.5625f; // default 9:16 portrait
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
    }
}
