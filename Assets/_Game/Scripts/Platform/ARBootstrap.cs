using System;
using System.Collections;
using AirSketch.View;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARCore;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace AirSketch.Platform
{
    public sealed class ARBootstrap : MonoBehaviour
    {
        private const string CameraPermission = "android.permission.CAMERA";

        [SerializeField] private ARSession _session;
        [SerializeField] private GameObject _originRoot;
        [SerializeField] private Camera _arCamera;
        [SerializeField] private Camera _fallbackCamera;
        [SerializeField] private ARPlaneManager _planeManager;
        [SerializeField] private ARRaycastManager _raycastManager;

        private Material _planeMaterial;
        private Color _planeHighlight;
        private bool _isStarting;

        public bool IsArAvailable { get; private set; }
        public string AvailabilityMessage { get; private set; }
        public bool IsSessionActive => _session != null && _session.enabled;

        public event Action AvailabilityChanged;

        public void Configure(
            ARSession session,
            GameObject originRoot,
            Camera arCamera,
            Camera fallbackCamera,
            ARPlaneManager planeManager,
            ARRaycastManager raycastManager,
            Color planeHighlight)
        {
            _session = session != null ? session : throw new ArgumentNullException(nameof(session));
            _originRoot = originRoot != null ? originRoot : throw new ArgumentNullException(nameof(originRoot));
            _arCamera = arCamera != null ? arCamera : throw new ArgumentNullException(nameof(arCamera));
            _fallbackCamera = fallbackCamera != null ? fallbackCamera : throw new ArgumentNullException(nameof(fallbackCamera));
            _planeManager = planeManager != null ? planeManager : throw new ArgumentNullException(nameof(planeManager));
            _raycastManager = raycastManager != null ? raycastManager : throw new ArgumentNullException(nameof(raycastManager));

            _session.attemptUpdate = false;
            _session.enabled = false;
            _originRoot.SetActive(false);
            _arCamera.enabled = false;
            _arCamera.tag = "Untagged";
            _planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            _planeManager.enabled = false;
            _raycastManager.enabled = false;

            planeHighlight.a = 0.25f;
            _planeHighlight = planeHighlight;
        }

        private void Start()
        {
            if (Application.isEditor)
            {
                SetAvailability(false, "AR mode is unavailable in the Editor. Choose 2D mode.");
                return;
            }

            StartCoroutine(CheckAvailability());
        }

        public void BeginSession(Action<bool, string> completed)
        {
            if (completed == null)
                throw new ArgumentNullException(nameof(completed));
            if (_isStarting)
            {
                completed(false, "AR is already starting.");
                return;
            }

            StartCoroutine(BeginSessionRoutine(completed));
        }

        public void StopPlaneDetection()
        {
            if (_planeManager == null) return;

            _planeManager.enabled = false;
            foreach (ARPlane plane in _planeManager.trackables)
                SetPlaneVisible(plane, false);
        }

        public void StopSession()
        {
            StopPlaneDetection();
            if (_raycastManager != null) _raycastManager.enabled = false;
            if (_session != null) _session.enabled = false;
            if (_originRoot != null) _originRoot.SetActive(false);

            if (_arCamera != null)
            {
                _arCamera.enabled = false;
                _arCamera.tag = "Untagged";
            }

            if (_fallbackCamera != null)
            {
                _fallbackCamera.enabled = true;
                _fallbackCamera.tag = "MainCamera";
            }
        }

        private IEnumerator CheckAvailability()
        {
            if (ARSession.state == ARSessionState.None ||
                ARSession.state == ARSessionState.CheckingAvailability)
                yield return ARSession.CheckAvailability();

            if (ARSession.state == ARSessionState.Ready ||
                ARSession.state == ARSessionState.NeedsInstall ||
                ARSession.state == ARSessionState.SessionInitializing ||
                ARSession.state == ARSessionState.SessionTracking)
            {
                string message = ARSession.state == ARSessionState.NeedsInstall
                    ? "Google Play Services for AR will be installed when AR starts."
                    : "AR is available.";
                SetAvailability(true, message);
            }
            else
            {
                SetAvailability(false, "AR is unsupported on this device. Choose 2D mode.");
            }
        }

        private IEnumerator BeginSessionRoutine(Action<bool, string> completed)
        {
            _isStarting = true;
            if (Application.isEditor)
            {
                _isStarting = false;
                completed(false, "AR mode is unavailable in the Editor. Choose 2D mode.");
                yield break;
            }

            if (ARSession.state == ARSessionState.None ||
                ARSession.state == ARSessionState.CheckingAvailability)
                yield return ARSession.CheckAvailability();

            if (ARSession.state == ARSessionState.Unsupported)
            {
                const string unsupported = "AR is unsupported on this device. Continuing in 2D.";
                SetAvailability(false, unsupported);
                _isStarting = false;
                completed(false, unsupported);
                yield break;
            }

            if (ARSession.state == ARSessionState.NeedsInstall)
                yield return ARSession.Install();

            if (ARSession.state != ARSessionState.Ready &&
                ARSession.state != ARSessionState.SessionInitializing &&
                ARSession.state != ARSessionState.SessionTracking)
            {
                const string installDeclined = "Google Play Services for AR was not installed. Continuing in 2D.";
                SetAvailability(false, installDeclined);
                _isStarting = false;
                completed(false, installDeclined);
                yield break;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            bool permissionCompleted = false;
            bool permissionGranted = false;
            ARCorePermissionManager.RequestPermission(CameraPermission, (_, granted) =>
            {
                permissionGranted = granted;
                permissionCompleted = true;
            });
            while (!permissionCompleted)
                yield return null;

            if (!permissionGranted)
            {
                const string permissionDenied = "Camera permission was denied. Continuing in 2D.";
                SetAvailability(false, permissionDenied);
                _isStarting = false;
                completed(false, permissionDenied);
                yield break;
            }
#endif

            _originRoot.SetActive(true);
            _fallbackCamera.enabled = false;
            _fallbackCamera.tag = "Untagged";
            _arCamera.tag = "MainCamera";
            _arCamera.enabled = true;
            _session.enabled = true;
            _raycastManager.enabled = true;
            _planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            _planeManager.enabled = true;
            SetAvailability(true, "AR is available.");
            _isStarting = false;
            completed(true, null);
        }

        private void Update()
        {
            if (_planeManager == null || !_planeManager.enabled)
                return;

            foreach (ARPlane plane in _planeManager.trackables)
            {
                if (plane == null) continue;

                ARPlaneMeshVisualizer visualizer = plane.GetComponent<ARPlaneMeshVisualizer>();
                if (visualizer == null)
                {
                    if (plane.GetComponent<MeshFilter>() == null)
                        plane.gameObject.AddComponent<MeshFilter>();
                    if (_planeMaterial == null)
                        _planeMaterial = CreatePlaneMaterial(_planeHighlight);
                    MeshRenderer meshRenderer = plane.GetComponent<MeshRenderer>();
                    if (meshRenderer == null)
                        meshRenderer = plane.gameObject.AddComponent<MeshRenderer>();
                    meshRenderer.sharedMaterial = _planeMaterial;
                    visualizer = plane.gameObject.AddComponent<ARPlaneMeshVisualizer>();
                }

                if (!visualizer.enabled)
                    visualizer.enabled = true;
            }
        }

        private static void SetPlaneVisible(ARPlane plane, bool visible)
        {
            if (plane == null) return;
            ARPlaneMeshVisualizer visualizer = plane.GetComponent<ARPlaneMeshVisualizer>();
            if (visualizer != null)
            {
                visualizer.enabled = visible;
                return;
            }

            MeshRenderer meshRenderer = plane.GetComponent<MeshRenderer>();
            if (meshRenderer != null) meshRenderer.enabled = visible;
        }

        private void SetAvailability(bool available, string message)
        {
            IsArAvailable = available;
            AvailabilityMessage = message;
            AvailabilityChanged?.Invoke();
        }

        private static Material CreatePlaneMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");
            if (shader == null)
                throw new InvalidOperationException("No supported unlit shader was found for AR plane highlights.");

            var material = new Material(shader) { name = "AR Plane Highlight" };
            material.color = color;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_ZWrite", 0f);
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }

            return material;
        }

        private void OnDestroy()
        {
            if (_planeMaterial != null)
                Destroy(_planeMaterial);
        }
    }
}
