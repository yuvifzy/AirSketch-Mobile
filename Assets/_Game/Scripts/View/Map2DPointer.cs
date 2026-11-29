using AirSketch.Sim.Core;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Top-down 2D implementation of <see cref="IPointerToMap"/> projecting screen touches
    /// onto the city ground plane (local X/Z).
    /// </summary>
    public sealed class Map2DPointer : MonoBehaviour, IPointerToMap
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Transform _cityRoot;

        public void Initialize(Camera cam, Transform cityRoot)
        {
            _camera = cam;
            _cityRoot = cityRoot;
        }

        public bool TryGetMapPoint(Vector2 screenPos, out Vec2 mapPoint)
        {
            if (_camera == null) _camera = Camera.main;
            if (_camera == null)
            {
                mapPoint = Vec2.Zero;
                return false;
            }

            float planeY = _cityRoot != null ? _cityRoot.position.y : 0f;
            var groundPlane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));
            Ray ray = _camera.ScreenPointToRay(screenPos);

            if (!groundPlane.Raycast(ray, out float enter))
            {
                mapPoint = Vec2.Zero;
                return false;
            }

            Vector3 worldHit = ray.GetPoint(enter);
            Vector3 local = _cityRoot != null ? _cityRoot.InverseTransformPoint(worldHit) : worldHit;
            mapPoint = new Vec2(local.x, local.z);
            return true;
        }
    }
}
