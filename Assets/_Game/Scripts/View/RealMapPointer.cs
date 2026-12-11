using AirSketch.Sim.Core;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Perspective 3D implementation of <see cref="IPointerToMap"/> for real-map levels.
    /// Projects screen touches onto the ground plane (Y = 0, origin at map centre)
    /// and converts metres back to Sim grid cells (5 m per cell).
    /// </summary>
    public sealed class RealMapPointer : MonoBehaviour, IPointerToMap
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private float _widthMeters = 500f;
        [SerializeField] private float _heightMeters = 900f;
        [SerializeField] private float _cellSizeMeters = 5f;

        public void Initialize(Camera cam, float widthMeters, float heightMeters, float cellSizeMeters)
        {
            _camera = cam;
            _widthMeters = widthMeters;
            _heightMeters = heightMeters;
            _cellSizeMeters = cellSizeMeters > 0f ? cellSizeMeters : 5f;
        }

        public bool TryGetMapPoint(Vector2 screenPos, out Vec2 mapPoint)
        {
            if (_camera == null) _camera = Camera.main;
            if (_camera == null)
            {
                mapPoint = Vec2.Zero;
                return false;
            }

            Ray ray = _camera.ScreenPointToRay(screenPos);
            return TryProjectRay(ray, out mapPoint);
        }

        public bool TryProjectRay(Ray ray, out Vec2 mapPoint)
        {
            var gridOriginWorld = new Vector3(-_widthMeters * 0.5f, 0f, -_heightMeters * 0.5f);
            return ARPlacementMath.TryProjectRayToMap(
                ray.origin,
                ray.direction,
                gridOriginWorld,
                Vector3.up,
                Quaternion.identity,
                _cellSizeMeters,
                out mapPoint);
        }
    }
}
