using AirSketch.Sim.Core;
using UnityEngine;

namespace AirSketch.View
{
    public sealed class ARPointerToMap : MonoBehaviour, IPointerToMap
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Transform _cityRoot;

        public void Initialize(Camera camera, Transform cityRoot)
        {
            _camera = camera;
            _cityRoot = cityRoot;
        }

        public bool TryGetMapPoint(Vector2 screenPos, out Vec2 mapPoint)
        {
            if (_camera == null || _cityRoot == null)
            {
                mapPoint = Vec2.Zero;
                return false;
            }

            Ray ray = _camera.ScreenPointToRay(screenPos);
            return ARPlacementMath.TryProjectRayToMap(
                ray.origin,
                ray.direction,
                _cityRoot.position,
                _cityRoot.up,
                _cityRoot.rotation,
                _cityRoot.lossyScale.x,
                out mapPoint);
        }
    }
}
