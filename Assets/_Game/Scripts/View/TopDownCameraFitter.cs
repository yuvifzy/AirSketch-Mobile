using AirSketch.Sim.Core;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Positions and sizes an orthographic top-down camera so the city map fits
    /// cleanly inside a portrait phone viewport with margins.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class TopDownCameraFitter : MonoBehaviour
    {
        [SerializeField] private float _marginCells = 3f;
        [SerializeField] private float _cameraHeight = 50f;

        private Camera _camera;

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

        public void Fit(GridPos mapSize)
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            _camera.orthographic = true;
            _camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            ComputeFit(
                mapSize,
                _camera.aspect,
                _marginCells,
                _cameraHeight,
                out Vector3 pos,
                out float orthoSize);

            _camera.transform.position = pos;
            _camera.orthographicSize = orthoSize;
        }
    }
}
