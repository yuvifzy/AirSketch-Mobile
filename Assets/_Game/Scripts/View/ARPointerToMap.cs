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

            var mapPlane = new Plane(_cityRoot.up, _cityRoot.position);
            Ray ray = _camera.ScreenPointToRay(screenPos);
            if (!mapPlane.Raycast(ray, out float distance))
            {
                mapPoint = Vec2.Zero;
                return false;
            }

            Vector3 localPoint = _cityRoot.InverseTransformPoint(ray.GetPoint(distance));
            mapPoint = new Vec2(localPoint.x, localPoint.z);
            return true;
        }
    }
}
