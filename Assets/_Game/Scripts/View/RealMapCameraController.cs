using AirSketch.Sim.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AirSketch.View
{
    /// <summary>
    /// Handles two-finger pinch zoom and drag pan (plus mouse scroll/middle/right drag
    /// in Editor) for real-map 3D levels, delegating bounds/clamping to <see cref="ZoomPanCamera"/>.
    /// </summary>
    public sealed class RealMapCameraController : MonoBehaviour
    {
        private Camera _camera;
        private float _mapWidth;
        private float _mapHeight;
        private bool _active;
        private ZoomPanState _state;

        private bool _wasPinching;
        private float _prevPinchDist;
        private Vector2 _prevMidpoint;
        private bool _isMousePanning;
        private Vector2 _prevMousePos;

        public bool IsMultiTouchActive { get; private set; }
        public ZoomPanState State => _state;

        public void Initialize(Camera cam, float mapWidth, float mapHeight, TopDownCameraFitter fitter)
        {
            _camera = cam;
            _mapWidth = mapWidth;
            _mapHeight = mapHeight;
            _active = cam != null && fitter != null;
            _wasPinching = false;
            _isMousePanning = false;
            IsMultiTouchActive = false;

            if (_active)
            {
                float aspect = cam.aspect > 0.1f ? cam.aspect : 0.5625f;
                _state = ZoomPanCamera.CreateInitial(
                    fitter.LastFitTarget.x,
                    fitter.LastFitTarget.z,
                    fitter.LastFitDistance,
                    mapWidth,
                    aspect,
                    cam.fieldOfView);
            }
        }

        public void Disable()
        {
            _active = false;
            _wasPinching = false;
            _isMousePanning = false;
            IsMultiTouchActive = false;
        }

        private void Update()
        {
            if (!_active || _camera == null) return;

            float aspect = _camera.aspect > 0.1f ? _camera.aspect : 0.5625f;
            float fov = _camera.fieldOfView;
            const float tilt = TopDownCameraFitter.RealMapTiltDegrees;
            bool changed = false;

            // 1. Touch: two-finger pinch zoom + drag pan
            Touchscreen ts = Touchscreen.current;
            if (ts != null)
            {
                int pressedCount = 0;
                Vector2 p0 = Vector2.zero;
                Vector2 p1 = Vector2.zero;

                var touches = ts.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    if (!touches[i].press.isPressed) continue;
                    Vector2 pos = touches[i].position.ReadValue();
                    if (pressedCount == 0) p0 = pos;
                    else if (pressedCount == 1) p1 = pos;
                    pressedCount++;
                }

                IsMultiTouchActive = pressedCount >= 2;
                if (IsMultiTouchActive)
                {
                    float dist = Vector2.Distance(p0, p1);
                    Vector2 mid = (p0 + p1) * 0.5f;

                    if (_wasPinching && _prevPinchDist > 5f && dist > 5f)
                    {
                        float ratio = _prevPinchDist / dist;
                        ZoomPanCamera.ApplyZoom(ref _state, ratio, _mapWidth, _mapHeight, aspect, fov, tilt);
                        ApplyScreenDeltaPan(mid - _prevMidpoint, aspect, fov, tilt);
                        changed = true;
                    }

                    _wasPinching = true;
                    _prevPinchDist = dist;
                    _prevMidpoint = mid;
                }
                else
                {
                    _wasPinching = false;
                }
            }
            else
            {
                IsMultiTouchActive = false;
                _wasPinching = false;
            }

            // 2. Editor/Mouse: scroll wheel zoom + middle/right drag pan
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    float mult = scroll > 0f ? 0.88f : 1.13f;
                    ZoomPanCamera.ApplyZoom(ref _state, mult, _mapWidth, _mapHeight, aspect, fov, tilt);
                    changed = true;
                }

                bool panPressed = mouse.middleButton.isPressed || mouse.rightButton.isPressed;
                Vector2 mPos = mouse.position.ReadValue();
                if (panPressed)
                {
                    if (_isMousePanning)
                    {
                        ApplyScreenDeltaPan(mPos - _prevMousePos, aspect, fov, tilt);
                        changed = true;
                    }
                    _isMousePanning = true;
                    _prevMousePos = mPos;
                }
                else
                {
                    _isMousePanning = false;
                }
            }

            if (changed)
            {
                ZoomPanCamera.ComputeCameraPosition(_state, tilt, out float cx, out float cy, out float cz);
                _camera.transform.SetPositionAndRotation(
                    new Vector3(cx, cy, cz),
                    Quaternion.Euler(tilt, 0f, 0f));
            }
        }

        private void ApplyScreenDeltaPan(Vector2 screenDelta, float aspect, float fov, float tilt)
        {
            if (screenDelta.sqrMagnitude < 1e-4f) return;

            float worldPerPx = (2f * _state.Distance * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad))
                             / Mathf.Max(1, Screen.height);
            float sinTilt = Mathf.Max(0.2f, Mathf.Sin(tilt * Mathf.Deg2Rad));

            float dx = -screenDelta.x * worldPerPx;
            float dz = -screenDelta.y * worldPerPx / sinTilt;
            ZoomPanCamera.ApplyPan(ref _state, dx, dz, _mapWidth, _mapHeight, aspect, fov, tilt);
        }
    }
}
