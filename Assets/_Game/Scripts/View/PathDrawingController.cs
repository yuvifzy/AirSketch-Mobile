using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    public enum StrokeInputAction
    {
        None,
        Begin,
        Continue,
        End
    }

    /// <summary>
    /// Handles finger/mouse path drawing via Input System <see cref="Pointer"/> and
    /// <see cref="IPointerToMap"/>, smooth rounded-cap + glow ribbons, direction chevrons,
    /// dashed ghost preview, hollow-circle waypoint nodes, RDP simplification (0.5 cell),
    /// Undo/Clear, and pooled <see cref="LiveFeedback"/> warning markers.
    /// Zero per-frame allocations.
    /// </summary>
    public sealed class PathDrawingController : MonoBehaviour
    {
        public const float SampleStepCells = 0.15f;
        private const int MarkerPoolSize = 24;
        private const float RibbonY = 0.12f;
        private const float RibbonHalfWidth = 0.18f;
        private const float ChevronSpacing = 2.2f;
        private const float ChevronSize = 0.34f;
        private const float WaypointRadius = 0.20f;
        public const float DrawingOffsetPixels = 60f;
        public const float MinPathScreenPixels = 5.5f;
        public const float EndHandleRadiusPixels = 44f;

        private static readonly Color32 EfficientColor = PathMeshBuilder.EfficientColor; // #2ED47A
        private static readonly Color32 CostlyColor    = PathMeshBuilder.CostlyColor;    // #FFB020
        private static readonly Color32 FailingColor   = PathMeshBuilder.FailingColor;   // #FF4D4D
        private static readonly Color32 ZoneEdgeColor  = new Color32(255, 120, 40, 255);
        private static readonly Color32 ChevronColor   = new Color32(0x11, 0x11, 0x11, 215);
        private static readonly Color32 WaypointColor  = new Color32(0x11, 0x11, 0x11, 230);
        private static readonly Color32 GhostColor     = new Color32(0x11, 0x11, 0x11, 165);

        private CityData _city;
        private HazardGrid _grid;
        private PhysicsConfig _physics;
        private PhysicsConfig.WeatherPreset _weather;
        private ReferenceMetrics _refs;
        private float _batteryMargin;
        private IPointerToMap _pointerToMap;

        private List<Vec2>[] _paths;
        private List<Vec2>[] _previousPaths;
        private List<LivePathBand>[] _droneBands;
        private List<Color32>[] _segmentColors;
        private bool[] _pathValid;
        private float[] _batteryRemaining;

        private Mesh[] _ribbonMeshes;
        private GameObject[] _ribbonObjects;
        private Material _ribbonMat;

        private Mesh[] _chevronMeshes;
        private GameObject[] _chevronObjects;
        private Material _chevronMat;

        private Mesh[] _waypointMeshes;
        private GameObject[] _waypointObjects;
        private Material _waypointMat;

        private Mesh _ghostMesh;
        private GameObject _ghostObject;
        private Material _ghostMat;

        private Mesh _fingerRingMesh;
        private GameObject _fingerRingObject;
        private Mesh _endHandleMesh;
        private GameObject _endHandleObject;
        private float _handlePulseTimer;
        private readonly List<Vec2> _singleRingPoint = new List<Vec2>(1);

        private bool _useTouchOffset;
        private Camera _realMapCamera;
        private float _activeHalfWidth = RibbonHalfWidth;
        private float _lastScaleCamDist = -1f;

        private readonly List<Vector3> _verts = new List<Vector3>(2048);
        private readonly List<Vector2> _uvs = new List<Vector2>(1024);
        private readonly List<Color32> _colors = new List<Color32>(2048);
        private readonly List<int> _indices = new List<int>(4096);

        private LiveFeedback _feedback;
        private GameObject[] _markerPool;
        private MeshRenderer[] _markerRenderers;
        private Material _collisionMat;
        private Material _zoneEdgeMat;
        private Material _nearMissMat;
        private Material _lowBatteryMat;

        private bool _isDrawing;
        private bool _inputEnabled = true;

        public int SelectedDroneIndex { get; private set; }
        public int DroneCount => _city != null && _city.Drones != null ? _city.Drones.Count : 0;
        public bool IsDrawing => _isDrawing;
        public bool IsHandlePulsing => _handlePulseTimer > 0f;
        public LiveFeedback CurrentFeedback => _feedback;

        public event Action OnPathsChanged;
        public event Action OnPathDrawingCompleted;

        public void Initialize(
            CityData city,
            ReferenceMetrics refs,
            float batteryMargin,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            IPointerToMap pointerToMap)
        {
            _city = city ?? throw new ArgumentNullException(nameof(city));
            _refs = refs ?? throw new ArgumentNullException(nameof(refs));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _weather = weather;
            _batteryMargin = batteryMargin;
            _pointerToMap = pointerToMap ?? throw new ArgumentNullException(nameof(pointerToMap));
            _grid = new HazardGrid(city);
            _feedback = new LiveFeedback(MarkerPoolSize, 256);

            int n = DroneCount;
            _paths = new List<Vec2>[n];
            _previousPaths = new List<Vec2>[n];
            _droneBands = new List<LivePathBand>[n];
            _segmentColors = new List<Color32>[n];
            _pathValid = new bool[n];
            _batteryRemaining = new float[n];

            CleanupVisuals();
            _ribbonMeshes = new Mesh[n];
            _ribbonObjects = new GameObject[n];
            _chevronMeshes = new Mesh[n];
            _chevronObjects = new GameObject[n];
            _waypointMeshes = new Mesh[n];
            _waypointObjects = new GameObject[n];

            _ribbonMat = CityMeshBuilder.CreateVertexColorMaterial();
            _chevronMat = CityMeshBuilder.CreateSpriteMaterial(
                Resources.Load<Texture2D>("Visuals/Chevron"), Color.white);
            _waypointMat = CityMeshBuilder.CreateSpriteMaterial(
                Resources.Load<Texture2D>("Visuals/WaypointRing"), Color.white);
            _ghostMat = CityMeshBuilder.CreateSpriteMaterial(
                Resources.Load<Texture2D>("Visuals/DashedLine"), Color.white);

            for (int i = 0; i < n; i++)
            {
                _paths[i] = new List<Vec2>(128);
                _previousPaths[i] = new List<Vec2>(128);
                _droneBands[i] = new List<LivePathBand>(128);
                _segmentColors[i] = new List<Color32>(128);
                _batteryRemaining[i] = 1f;

                CreateDynamicChild($"DronePathRibbon_{i}", $"PathRibbon_{i}", _ribbonMat, out _ribbonObjects[i], out _ribbonMeshes[i]);
                CreateDynamicChild($"DroneChevrons_{i}", $"PathChevrons_{i}", _chevronMat, out _chevronObjects[i], out _chevronMeshes[i]);
                CreateDynamicChild($"DroneWaypoints_{i}", $"PathWaypoints_{i}", _waypointMat, out _waypointObjects[i], out _waypointMeshes[i]);
            }

            CreateDynamicChild("GhostPreview", "GhostPreviewMesh", _ghostMat, out _ghostObject, out _ghostMesh);
            CreateDynamicChild("FingerOffsetRing", "FingerOffsetRingMesh", _waypointMat, out _fingerRingObject, out _fingerRingMesh);
            CreateDynamicChild("EndHandleRing", "EndHandleRingMesh", _waypointMat, out _endHandleObject, out _endHandleMesh);

            _useTouchOffset = false;
            _realMapCamera = null;
            _activeHalfWidth = RibbonHalfWidth;
            _lastScaleCamDist = -1f;

            EnsureMarkerPool();
            HideAllMarkers();
            SelectedDroneIndex = 0;
            _isDrawing = false;
            _inputEnabled = true;
            OnPathsChanged?.Invoke();
        }

        private void CreateDynamicChild(string goName, string meshName, Material mat, out GameObject go, out Mesh mesh)
        {
            go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mesh = new Mesh { name = meshName, indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            mf.sharedMesh = mesh;
            mr.sharedMaterial = mat;
        }

        public float GetBatteryRemaining(int droneIndex)
        {
            if (_batteryRemaining == null || droneIndex < 0 || droneIndex >= _batteryRemaining.Length)
                return 1f;
            return _batteryRemaining[droneIndex];
        }

        public void SetRealMapMode(bool enabled, Camera realMapCamera)
        {
            _useTouchOffset = enabled;
            _realMapCamera = realMapCamera;
            _lastScaleCamDist = -1f;
            if (!enabled)
            {
                _activeHalfWidth = RibbonHalfWidth;
                if (_fingerRingMesh != null) _fingerRingMesh.Clear();
            }
        }

        public static StrokeInputAction EvaluateStrokeInput(
            bool isDrawing,
            int activeTouchCount,
            bool wasPressed,
            bool isPressed,
            bool wasReleased)
        {
            if (activeTouchCount >= 2)
                return isDrawing ? StrokeInputAction.End : StrokeInputAction.None;

            if (wasPressed) return StrokeInputAction.Begin;
            if (isDrawing && wasReleased) return StrokeInputAction.End;
            if (isDrawing && isPressed) return StrokeInputAction.Continue;
            return StrokeInputAction.None;
        }

        public static float ComputeMinPathWorldHalfWidth(
            float cameraDistance,
            float fovDegrees,
            float screenHeight,
            float lossyScale,
            float baseHalfWidth)
        {
            float safeH = Mathf.Max(1f, screenHeight);
            float safeScale = Mathf.Max(0.01f, lossyScale);
            float worldPerPx = (2f * cameraDistance * Mathf.Tan(fovDegrees * 0.5f * Mathf.Deg2Rad)) / safeH;
            float minLocalHalfW = (0.5f * MinPathScreenPixels * worldPerPx) / safeScale;
            return Mathf.Max(baseHalfWidth, minLocalHalfW);
        }

        public void SetInputEnabled(bool enabled)
        {
            _inputEnabled = enabled;
            if (!enabled)
            {
                _isDrawing = false;
                if (_ghostMesh != null) _ghostMesh.Clear();
                if (_fingerRingMesh != null) _fingerRingMesh.Clear();
            }
        }

        public void SelectDrone(int index)
        {
            if (index < 0 || index >= DroneCount) return;
            SelectedDroneIndex = index;
            _isDrawing = false;
            if (_ghostMesh != null) _ghostMesh.Clear();
            EvaluateSelectedFeedback();
            OnPathsChanged?.Invoke();
        }

        public void Undo()
        {
            if (DroneCount == 0) return;
            int idx = SelectedDroneIndex;
            _paths[idx].Clear();
            _paths[idx].AddRange(_previousPaths[idx]);
            _previousPaths[idx].Clear();
            ValidatePath(idx);
            EvaluateSelectedFeedback();
            RebuildRibbon(idx);
            OnPathsChanged?.Invoke();
        }

        public void ClearSelected()
        {
            if (DroneCount == 0) return;
            int idx = SelectedDroneIndex;
            _previousPaths[idx].Clear();
            _previousPaths[idx].AddRange(_paths[idx]);
            _paths[idx].Clear();
            _droneBands[idx].Clear();
            _segmentColors[idx].Clear();
            _pathValid[idx] = false;
            _batteryRemaining[idx] = 1f;
            _feedback.Clear();
            RebuildRibbon(idx);
            if (_ghostMesh != null) _ghostMesh.Clear();
            HideAllMarkers();
            OnPathsChanged?.Invoke();
        }

        public bool AreAllPathsValid()
        {
            if (_pathValid == null || _pathValid.Length == 0) return false;
            for (int i = 0; i < _pathValid.Length; i++)
            {
                if (!_pathValid[i]) return false;
            }
            return true;
        }

        public IReadOnlyList<Vec2>[] GetPaths() => _paths;
        public IReadOnlyList<Color32>[] GetSegmentColors() => _segmentColors;

        private void Update()
        {
            if (!_inputEnabled || _city == null || _pointerToMap == null || DroneCount == 0)
                return;

            if (_useTouchOffset && _realMapCamera != null)
                UpdateDynamicPathWidth();

            UpdateEndHandle();

            Pointer pointer = Pointer.current;
            if (pointer == null)
                return;

            int activeTouches = CountActiveTouches();
            StrokeInputAction action = EvaluateStrokeInput(
                _isDrawing,
                activeTouches,
                pointer.press.wasPressedThisFrame,
                pointer.press.isPressed,
                pointer.press.wasReleasedThisFrame);

            if (action == StrokeInputAction.None)
                return;

            if (action == StrokeInputAction.End)
            {
                EndStroke();
                return;
            }

            Vector2 rawScreenPos = pointer.position.ReadValue();
            if (action == StrokeInputAction.Begin)
            {
                TryBeginOrResumeStroke(rawScreenPos);
            }
            else if (action == StrokeInputAction.Continue)
            {
                TryAppendStrokePoint(rawScreenPos);
            }
        }

        public bool TryBeginOrResumeStroke(Vector2 rawScreenPos, Camera cam = null)
        {
            if (!_inputEnabled || _city == null || _pointerToMap == null || DroneCount == 0)
                return false;

            List<Vec2> stroke = _paths[SelectedDroneIndex];
            if (stroke.Count > 0)
            {
                Camera activeCam = cam ?? (_useTouchOffset && _realMapCamera != null ? _realMapCamera : Camera.main);
                Vec2 lastMap = stroke[stroke.Count - 1];
                Vector3 worldEnd = transform.TransformPoint(new Vector3(lastMap.X, RibbonY, lastMap.Y));
                Vector2 endScreen = activeCam != null ? (Vector2)activeCam.WorldToScreenPoint(worldEnd) : Vector2.zero;

                if (Vector2.Distance(rawScreenPos, endScreen) <= EndHandleRadiusPixels)
                {
                    _previousPaths[SelectedDroneIndex].Clear();
                    _previousPaths[SelectedDroneIndex].AddRange(stroke);
                    _isDrawing = true;
                    if (_endHandleMesh != null) _endHandleMesh.Clear();
                    UpdateFingerRing(lastMap);
                    OnPathsChanged?.Invoke();
                    return true;
                }

                _handlePulseTimer = 0.45f;
                return false;
            }

            Vector2 drawScreenPos = _useTouchOffset
                ? rawScreenPos + new Vector2(0f, DrawingOffsetPixels)
                : rawScreenPos;

            if (_pointerToMap.TryGetMapPoint(drawScreenPos, out Vec2 pt))
            {
                DroneSpec spec = _city.Drones[SelectedDroneIndex];
                if (Vec2.Distance(pt, spec.Start.Center) <= spec.Start.Radius)
                {
                    _previousPaths[SelectedDroneIndex].Clear();
                    _previousPaths[SelectedDroneIndex].AddRange(stroke);

                    stroke.Clear();
                    stroke.Add(pt);
                    _droneBands[SelectedDroneIndex].Clear();
                    _segmentColors[SelectedDroneIndex].Clear();
                    _pathValid[SelectedDroneIndex] = false;
                    _batteryRemaining[SelectedDroneIndex] = 1f;
                    _isDrawing = true;
                    if (_endHandleMesh != null) _endHandleMesh.Clear();
                    RebuildRibbon(SelectedDroneIndex);
                    UpdateFingerRing(pt);
                    OnPathsChanged?.Invoke();
                    return true;
                }
            }

            return false;
        }

        public bool TryAppendStrokePoint(Vector2 rawScreenPos)
        {
            if (!_isDrawing || _pointerToMap == null || DroneCount == 0)
                return false;

            Vector2 drawScreenPos = _useTouchOffset
                ? rawScreenPos + new Vector2(0f, DrawingOffsetPixels)
                : rawScreenPos;

            if (!_pointerToMap.TryGetMapPoint(drawScreenPos, out Vec2 pt))
                return false;

            List<Vec2> stroke = _paths[SelectedDroneIndex];
            Vec2 last = stroke[stroke.Count - 1];
            bool added = false;
            if (Vec2.Distance(pt, last) > SampleStepCells)
            {
                stroke.Add(pt);
                EvaluateSelectedFeedback();
                RebuildRibbon(SelectedDroneIndex);
                OnPathsChanged?.Invoke();
                added = true;
            }

            if (_ghostMesh != null && stroke.Count >= 1)
            {
                PathMeshBuilder.BuildDashedSegment(
                    _ghostMesh, stroke[stroke.Count - 1], pt,
                    _activeHalfWidth * 0.55f, RibbonY + 0.005f, GhostColor, 1.3f,
                    _verts, _uvs, _colors, _indices);
            }
            UpdateFingerRing(pt);
            return added;
        }

        public void EndStroke()
        {
            _isDrawing = false;
            if (_ghostMesh != null) _ghostMesh.Clear();
            if (_fingerRingMesh != null) _fingerRingMesh.Clear();

            List<Vec2> stroke = _paths[SelectedDroneIndex];
            if (stroke.Count > 2)
            {
                List<Vec2> simplified = PathSimplifier.Rdp(stroke, PathSimplifier.DefaultTolerance);
                stroke.Clear();
                stroke.AddRange(simplified);
            }

            ValidatePath(SelectedDroneIndex);
            EvaluateSelectedFeedback();
            RebuildRibbon(SelectedDroneIndex);
            OnPathDrawingCompleted?.Invoke();
        }

        private void UpdateEndHandle()
        {
            if (_endHandleMesh == null) return;
            if (_handlePulseTimer > 0f)
                _handlePulseTimer = Mathf.Max(0f, _handlePulseTimer - Time.unscaledDeltaTime);

            List<Vec2> stroke = _paths[SelectedDroneIndex];
            if (_isDrawing || stroke == null || stroke.Count == 0)
            {
                _endHandleMesh.Clear();
                return;
            }

            float pulse = 1.0f + 0.25f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f));
            if (_handlePulseTimer > 0f)
                pulse += 0.45f * Mathf.PingPong(_handlePulseTimer * 10f, 1f);

            float radius = Mathf.Max(0.45f, _activeHalfWidth * 2.2f) * pulse;
            Color32 col = _handlePulseTimer > 0f ? CityMeshBuilder.AmberColor : CityMeshBuilder.BlueColor;
            _singleRingPoint.Clear();
            _singleRingPoint.Add(stroke[stroke.Count - 1]);
            _singleRingPoint.Add(stroke[stroke.Count - 1]);
            PathMeshBuilder.BuildWaypoints(
                _endHandleMesh, _singleRingPoint, radius,
                RibbonY + 0.022f, col, _verts, _uvs, _colors, _indices);
        }

        private void UpdateFingerRing(Vec2 pt)
        {
            if (!_useTouchOffset || _fingerRingMesh == null) return;
            _singleRingPoint.Clear();
            _singleRingPoint.Add(pt);
            _singleRingPoint.Add(pt);
            PathMeshBuilder.BuildWaypoints(
                _fingerRingMesh, _singleRingPoint, Mathf.Max(0.45f, _activeHalfWidth * 2.2f),
                RibbonY + 0.02f, CityMeshBuilder.BlueColor, _verts, _uvs, _colors, _indices);
        }

        private void UpdateDynamicPathWidth()
        {
            float dist = Vector3.Distance(_realMapCamera.transform.position, Vector3.zero);
            if (_lastScaleCamDist > 0f && Mathf.Abs(dist - _lastScaleCamDist) < 15f)
                return;

            _lastScaleCamDist = dist;
            _activeHalfWidth = ComputeMinPathWorldHalfWidth(
                dist, _realMapCamera.fieldOfView, Screen.height, transform.lossyScale.x, RibbonHalfWidth);

            for (int i = 0; i < DroneCount; i++)
                RebuildRibbon(i);
        }

        private static int CountActiveTouches()
        {
            Touchscreen ts = Touchscreen.current;
            if (ts == null) return 0;
            int count = 0;
            var touches = ts.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                if (touches[i].press.isPressed)
                    count++;
            }
            return count;
        }

        private void ValidatePath(int idx)
        {
            List<Vec2> stroke = _paths[idx];
            if (stroke.Count < 2)
            {
                _pathValid[idx] = false;
                return;
            }

            DroneSpec spec = _city.Drones[idx];
            bool startsInPad = Vec2.Distance(stroke[0], spec.Start.Center) <= spec.Start.Radius;
            bool endsInPad = Vec2.Distance(stroke[stroke.Count - 1], spec.Goal.Center) <= spec.Goal.Radius;
            _pathValid[idx] = startsInPad && endsInPad;
        }

        private void EvaluateSelectedFeedback()
        {
            if (_feedback == null || DroneCount == 0) return;

            int idx = SelectedDroneIndex;
            float refE = _refs[idx].Energy;
            _feedback.Evaluate(
                _paths[idx],
                _grid,
                _physics,
                _city.WindDirection,
                _weather,
                _batteryMargin * refE,
                refE);

            _batteryRemaining[idx] = _feedback.BatteryRemainingFraction;

            List<LivePathBand> cachedBands = _droneBands[idx];
            cachedBands.Clear();
            IReadOnlyList<LivePathBand> bands = _feedback.SegmentBands;
            for (int i = 0; i < bands.Count; i++)
                cachedBands.Add(bands[i]);

            IReadOnlyList<WarningPoint> warnings = _feedback.Warnings;
            int count = warnings.Count < MarkerPoolSize ? warnings.Count : MarkerPoolSize;
            for (int i = 0; i < count; i++)
            {
                WarningPoint w = warnings[i];
                _markerPool[i].SetActive(true);
                _markerPool[i].transform.localPosition = new Vector3(w.Position.X, 0.28f, w.Position.Y);
                _markerRenderers[i].sharedMaterial = w.Kind switch
                {
                    WarningKind.Collision => _collisionMat,
                    WarningKind.ZoneEdge => _zoneEdgeMat,
                    WarningKind.LowBattery => _lowBatteryMat,
                    _ => _nearMissMat
                };
            }

            for (int i = count; i < MarkerPoolSize; i++)
                _markerPool[i].SetActive(false);
        }

        private void RebuildRibbon(int idx)
        {
            List<Vec2> stroke = _paths[idx];
            List<LivePathBand> bands = _droneBands[idx];

            _segmentColors[idx].Clear();
            if (stroke.Count >= 2)
            {
                int segCount = stroke.Count - 1;
                for (int i = 0; i < segCount; i++)
                {
                    LivePathBand b = i < bands.Count ? bands[i] : LivePathBand.Efficient;
                    _segmentColors[idx].Add(PathMeshBuilder.BandToColor(b));
                }
            }

            PathMeshBuilder.BuildRibbonAndGlow(
                _ribbonMeshes[idx], stroke, bands, null,
                _activeHalfWidth, RibbonY, _verts, _colors, _indices);

            PathMeshBuilder.BuildChevrons(
                _chevronMeshes[idx], stroke, ChevronSpacing, ChevronSize,
                RibbonY + 0.012f, ChevronColor, _verts, _uvs, _colors, _indices);

            PathMeshBuilder.BuildWaypoints(
                _waypointMeshes[idx], stroke, WaypointRadius,
                RibbonY + 0.015f, WaypointColor, _verts, _uvs, _colors, _indices);
        }

        private void EnsureMarkerPool()
        {
            if (_markerPool != null) return;

            _collisionMat = CreateUnlitColorMaterial(FailingColor);
            _zoneEdgeMat = CreateUnlitColorMaterial(ZoneEdgeColor);
            _nearMissMat = CreateUnlitColorMaterial(CostlyColor);
            _lowBatteryMat = CreateUnlitColorMaterial(CityMeshBuilder.BlueColor);
            _markerPool = new GameObject[MarkerPoolSize];
            _markerRenderers = new MeshRenderer[MarkerPoolSize];

            for (int i = 0; i < MarkerPoolSize; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"WarningMarker_{i}";
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * 0.65f;
                DestroySafe(go.GetComponent<Collider>());
                _markerPool[i] = go;
                _markerRenderers[i] = go.GetComponent<MeshRenderer>();
                go.SetActive(false);
            }
        }

        private void HideAllMarkers()
        {
            if (_markerPool == null) return;
            for (int i = 0; i < _markerPool.Length; i++)
                _markerPool[i].SetActive(false);
        }

        private void CleanupVisuals()
        {
            DestroyArray(_ribbonMeshes);
            DestroyArray(_ribbonObjects);
            DestroyArray(_chevronMeshes);
            DestroyArray(_chevronObjects);
            DestroyArray(_waypointMeshes);
            DestroyArray(_waypointObjects);
            if (_ghostMesh != null) DestroySafe(_ghostMesh);
            if (_ghostObject != null) DestroySafe(_ghostObject);
            if (_fingerRingMesh != null) DestroySafe(_fingerRingMesh);
            if (_fingerRingObject != null) DestroySafe(_fingerRingObject);
            if (_endHandleMesh != null) DestroySafe(_endHandleMesh);
            if (_endHandleObject != null) DestroySafe(_endHandleObject);
            if (_ribbonMat != null) DestroySafe(_ribbonMat);
            if (_chevronMat != null) DestroySafe(_chevronMat);
            if (_waypointMat != null) DestroySafe(_waypointMat);
            if (_ghostMat != null) DestroySafe(_ghostMat);
        }

        private static void DestroyArray(UnityEngine.Object[] arr)
        {
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] != null) DestroySafe(arr[i]);
            }
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (!Application.isPlaying) DestroyImmediate(obj);
            else Destroy(obj);
        }

        private static Material CreateUnlitColorMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Unlit/Color");
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            return mat;
        }

        private void OnDestroy()
        {
            CleanupVisuals();
            if (_collisionMat != null) DestroySafe(_collisionMat);
            if (_zoneEdgeMat != null) DestroySafe(_zoneEdgeMat);
            if (_nearMissMat != null) DestroySafe(_nearMissMat);
            if (_lowBatteryMat != null) DestroySafe(_lowBatteryMat);
        }
    }
}
