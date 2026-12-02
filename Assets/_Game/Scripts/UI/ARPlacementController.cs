using System;
using System.Collections.Generic;
using AirSketch.Platform;
using AirSketch.Sim.City;
using AirSketch.View;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace AirSketch.UI
{
    public sealed class ARPlacementController : MonoBehaviour
    {
        [SerializeField] private GameObject _overlay;
        [SerializeField] private TMP_Text _promptLabel;
        [SerializeField] private BrutalButton _confirmButton;
        [SerializeField] private BrutalButton _switchTo2DButton;
        [SerializeField] private ARBootstrap _arBootstrap;
        [SerializeField] private ARRaycastManager _raycastManager;
        [SerializeField] private ARPlaneManager _planeManager;
        [SerializeField] private Transform _cityRoot;

        private readonly List<ARRaycastHit> _raycastHits = new List<ARRaycastHit>(8);
        private Action _confirmed;
        private Action _switchTo2D;
        private Vector2 _mapSize;
        private Pose _planePose;
        private float _scale;
        private float _twistDegrees;
        private float _previousPinchDistance;
        private float _previousPinchAngle;
        private bool _gestureActive;
        private bool _hasPlacement;
        private bool _isActive;
        private bool _hooksAttached;
        private bool _hasPromptState;
        private bool _lastPromptPlaneFound;

        public void Configure(
            GameObject overlay,
            TMP_Text promptLabel,
            BrutalButton confirmButton,
            BrutalButton switchTo2DButton,
            ARBootstrap arBootstrap,
            ARRaycastManager raycastManager,
            ARPlaneManager planeManager,
            Transform cityRoot)
        {
            _overlay = overlay;
            _promptLabel = promptLabel;
            _confirmButton = confirmButton;
            _switchTo2DButton = switchTo2DButton;
            _arBootstrap = arBootstrap;
            _raycastManager = raycastManager;
            _planeManager = planeManager;
            _cityRoot = cityRoot;
            HookButtons();
        }

        public void BeginPlacement(CityData city, Action confirmed, Action switchTo2D)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            _mapSize = new Vector2(city.MapSize.X, city.MapSize.Y);
            _confirmed = confirmed ?? throw new ArgumentNullException(nameof(confirmed));
            _switchTo2D = switchTo2D ?? throw new ArgumentNullException(nameof(switchTo2D));
            _scale = ARPlacementMath.DefaultScale;
            _twistDegrees = 0f;
            _hasPlacement = false;
            _gestureActive = false;
            _hasPromptState = false;
            _isActive = true;
            _cityRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _cityRoot.localScale = Vector3.one;
            if (_overlay != null) _overlay.SetActive(true);
            if (_confirmButton != null) _confirmButton.SetInteractable(false);
            RefreshPrompt();
        }

        public void CancelPlacement()
        {
            _isActive = false;
            _gestureActive = false;
            if (_overlay != null) _overlay.SetActive(false);
            _confirmed = null;
            _switchTo2D = null;
        }

        private void OnEnable()
        {
            HookButtons();
        }

        private void OnDisable()
        {
            UnhookButtons();
        }

        private void Update()
        {
            if (!_isActive)
                return;

            if (!_hasPlacement)
            {
                RefreshPrompt();
                TryPlaceCity();
            }
            else
                UpdatePinchAndTwist();
        }

        private void TryPlaceCity()
        {
            Pointer pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame)
                return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;

            _raycastHits.Clear();
            if (!_raycastManager.Raycast(
                    pointer.position.ReadValue(),
                    _raycastHits,
                    TrackableType.PlaneWithinPolygon) ||
                _raycastHits.Count == 0)
                return;

            _planePose = _raycastHits[0].pose;
            _hasPlacement = true;
            ApplyPlacement();
            if (_confirmButton != null) _confirmButton.SetInteractable(true);
            RefreshPrompt();
        }

        private void UpdatePinchAndTwist()
        {
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen == null || touchscreen.touches.Count < 2)
            {
                _gestureActive = false;
                return;
            }

            TouchControl first = touchscreen.touches[0];
            TouchControl second = touchscreen.touches[1];
            if (!first.press.isPressed || !second.press.isPressed)
            {
                _gestureActive = false;
                return;
            }

            Vector2 firstPosition = first.position.ReadValue();
            Vector2 secondPosition = second.position.ReadValue();
            float distance = Vector2.Distance(firstPosition, secondPosition);
            float angle = Mathf.Atan2(
                secondPosition.y - firstPosition.y,
                secondPosition.x - firstPosition.x) * Mathf.Rad2Deg;

            if (!_gestureActive)
            {
                _previousPinchDistance = distance;
                _previousPinchAngle = angle;
                _gestureActive = true;
                return;
            }

            if (distance > 0f && _previousPinchDistance > 0f)
                _scale = ARPlacementMath.ScaleFromPinch(_scale, _previousPinchDistance, distance);
            _twistDegrees = ARPlacementMath.AddTwist(
                _twistDegrees,
                Mathf.DeltaAngle(_previousPinchAngle, angle));
            _previousPinchDistance = distance;
            _previousPinchAngle = angle;
            ApplyPlacement();
        }

        private void ApplyPlacement()
        {
            ARCityPlacement placement = ARPlacementMath.PlaceCityAtPose(
                _planePose.position,
                _planePose.rotation,
                _mapSize,
                _scale,
                _twistDegrees);
            _cityRoot.SetPositionAndRotation(placement.Position, placement.Rotation);
            _cityRoot.localScale = Vector3.one * placement.Scale;
        }

        private void RefreshPrompt()
        {
            if (_promptLabel == null) return;

            if (_hasPlacement)
            {
                _promptLabel.text = "PINCH TO SCALE - TWIST TO ROTATE - CONFIRM WHEN READY";
                return;
            }

            bool planeFound = false;
            if (_planeManager != null)
            {
                foreach (ARPlane plane in _planeManager.trackables)
                {
                    if (plane != null && plane.trackingState == TrackingState.Tracking)
                    {
                        planeFound = true;
                        break;
                    }
                }
            }

            if (!_hasPromptState || planeFound != _lastPromptPlaneFound)
            {
                _promptLabel.text = planeFound
                    ? "PLANE FOUND - TAP TO PLACE CITY"
                    : "MOVE YOUR PHONE SLOWLY";
                _lastPromptPlaneFound = planeFound;
                _hasPromptState = true;
            }
        }

        private void ConfirmPlacement()
        {
            if (!_isActive || !_hasPlacement)
                return;

            _isActive = false;
            _gestureActive = false;
            _arBootstrap.StopPlaneDetection();
            if (_overlay != null) _overlay.SetActive(false);
            _confirmed?.Invoke();
        }

        private void SwitchTo2D()
        {
            if (!_isActive)
                return;

            _isActive = false;
            _gestureActive = false;
            _arBootstrap.StopSession();
            if (_overlay != null) _overlay.SetActive(false);
            _switchTo2D?.Invoke();
        }

        private void HookButtons()
        {
            if (_hooksAttached) return;
            if (_confirmButton != null) _confirmButton.OnClicked += ConfirmPlacement;
            if (_switchTo2DButton != null) _switchTo2DButton.OnClicked += SwitchTo2D;
            _hooksAttached = true;
        }

        private void UnhookButtons()
        {
            if (!_hooksAttached) return;
            if (_confirmButton != null) _confirmButton.OnClicked -= ConfirmPlacement;
            if (_switchTo2DButton != null) _switchTo2DButton.OnClicked -= SwitchTo2D;
            _hooksAttached = false;
        }
    }
}
