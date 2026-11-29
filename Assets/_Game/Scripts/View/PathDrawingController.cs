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
    /// <summary>
    /// Handles finger/mouse path drawing via Input System <see cref="Pointer"/> and
    /// <see cref="IPointerToMap"/>, per-segment vertex-coloured ribbon meshes,
    /// RDP simplification (0.5 cell), Undo/Clear, and pooled <see cref="LiveFeedback"/> warning markers.
    /// Zero per-frame allocations.
    /// </summary>
    public sealed class PathDrawingController : MonoBehaviour
    {
        public const float SampleStepCells = 0.15f;
        private const int MarkerPoolSize = 24;
        private const float RibbonY = 0.12f;
        private const float RibbonHalfWidth = 0.18f;

        private static readonly Color32 EfficientColor = new Color32(46, 212, 122, 255);  // #2ED47A
        private static readonly Color32 CostlyColor    = new Color32(255, 176, 32, 255);  // #FFB020
        private static readonly Color32 FailingColor   = new Color32(255, 77, 77, 255);   // #FF4D4D
        private static readonly Color32 ZoneEdgeColor  = new Color32(255, 120, 40, 255);  // orange-red

        private CityData _city;
        private HazardGrid _grid;
        private PhysicsConfig _physics;
        private PhysicsConfig.WeatherPreset _weather;
        private ReferenceMetrics _refs;
        private float _batteryMargin;
        private IPointerToMap _pointerToMap;

        private List<Vec2>[] _paths;
        private List<Vec2>[] _previousPaths;
        private bool[] _pathValid;
        private float[] _batteryRemaining;

        private Mesh[] _ribbonMeshes;
        private GameObject[] _ribbonObjects;
        private Material _ribbonMat;
        private readonly List<Vector3> _verts = new List<Vector3>(1024);
        private readonly List<Color32> _colors = new List<Color32>(1024);
        private readonly List<int> _indices = new List<int>(2048);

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
        public LiveFeedback CurrentFeedback => _feedback;

        public event Action OnPathsChanged;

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
            _pathValid = new bool[n];
            _batteryRemaining = new float[n];

            CleanupRibbons();
            _ribbonMeshes = new Mesh[n];
            _ribbonObjects = new GameObject[n];
            _ribbonMat = CityMeshBuilder.CreateVertexColorMaterial();

            for (int i = 0; i < n; i++)
            {
                _paths[i] = new List<Vec2>(128);
                _previousPaths[i] = new List<Vec2>(128);
                _batteryRemaining[i] = 1f;

                var go = new GameObject($"DronePathRibbon_{i}");
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                var mesh = new Mesh { name = $"PathRibbon_{i}", indexFormat = IndexFormat.UInt32 };
                mesh.MarkDynamic();
                mf.sharedMesh = mesh;
                mr.sharedMaterial = _ribbonMat;

                _ribbonObjects[i] = go;
                _ribbonMeshes[i] = mesh;
            }

            EnsureMarkerPool();
            HideAllMarkers();
            SelectedDroneIndex = 0;
            _isDrawing = false;
            _inputEnabled = true;
            OnPathsChanged?.Invoke();
        }

        public float GetBatteryRemaining(int droneIndex)
        {
            if (_batteryRemaining == null || droneIndex < 0 || droneIndex >= _batteryRemaining.Length)
                return 1f;
            return _batteryRemaining[droneIndex];
        }

        public void SetInputEnabled(bool enabled)
        {
            _inputEnabled = enabled;
            if (!enabled) _isDrawing = false;
        }

        public void SelectDrone(int index)
        {
            if (index < 0 || index >= DroneCount) return;
            SelectedDroneIndex = index;
            _isDrawing = false;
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
            _pathValid[idx] = false;
            _batteryRemaining[idx] = 1f;
            _feedback.Clear();
            RebuildRibbon(idx);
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

        private void Update()
        {
            if (!_inputEnabled || _city == null || _pointerToMap == null || DroneCount == 0)
                return;

            Pointer pointer = Pointer.current;
            if (pointer == null)
                return;

            Vector2 screenPos = pointer.position.ReadValue();

            if (pointer.press.wasPressedThisFrame)
            {
                if (_pointerToMap.TryGetMapPoint(screenPos, out Vec2 pt))
                {
                    DroneSpec spec = _city.Drones[SelectedDroneIndex];
                    if (Vec2.Distance(pt, spec.Start.Center) <= spec.Start.Radius)
                    {
                        _previousPaths[SelectedDroneIndex].Clear();
                        _previousPaths[SelectedDroneIndex].AddRange(_paths[SelectedDroneIndex]);

                        _paths[SelectedDroneIndex].Clear();
                        _paths[SelectedDroneIndex].Add(pt);
                        _pathValid[SelectedDroneIndex] = false;
                        _batteryRemaining[SelectedDroneIndex] = 1f;
                        _isDrawing = true;
                        RebuildRibbon(SelectedDroneIndex);
                        OnPathsChanged?.Invoke();
                    }
                }
            }
            else if (_isDrawing && pointer.press.isPressed)
            {
                if (_pointerToMap.TryGetMapPoint(screenPos, out Vec2 pt))
                {
                    List<Vec2> stroke = _paths[SelectedDroneIndex];
                    Vec2 last = stroke[stroke.Count - 1];
                    if (Vec2.Distance(pt, last) > SampleStepCells)
                    {
                        stroke.Add(pt);
                        EvaluateSelectedFeedback();
                        RebuildRibbon(SelectedDroneIndex);
                        OnPathsChanged?.Invoke();
                    }
                }
            }

            if (_isDrawing && pointer.press.wasReleasedThisFrame)
            {
                _isDrawing = false;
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
                OnPathsChanged?.Invoke();
            }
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
            Mesh mesh = _ribbonMeshes[idx];
            List<Vec2> stroke = _paths[idx];
            mesh.Clear();

            if (stroke.Count < 2)
                return;

            _verts.Clear();
            _colors.Clear();
            _indices.Clear();

            IReadOnlyList<LivePathBand> bands = _feedback != null ? _feedback.SegmentBands : null;
            int segCount = stroke.Count - 1;

            for (int i = 0; i < segCount; i++)
            {
                Vec2 a = stroke[i];
                Vec2 b = stroke[i + 1];
                Vec2 d = b - a;
                float len = d.Length;
                if (len < 1e-6f) continue;

                Vec2 perp = new Vec2(-d.Y / len, d.X / len) * RibbonHalfWidth;
                LivePathBand band = (bands != null && i < bands.Count) ? bands[i] : LivePathBand.Efficient;
                Color32 col = band switch
                {
                    LivePathBand.Failing => FailingColor,
                    LivePathBand.Costly => CostlyColor,
                    _ => EfficientColor
                };

                int v = _verts.Count;
                _verts.Add(new Vector3(a.X - perp.X, RibbonY, a.Y - perp.Y));
                _verts.Add(new Vector3(a.X + perp.X, RibbonY, a.Y + perp.Y));
                _verts.Add(new Vector3(b.X + perp.X, RibbonY, b.Y + perp.Y));
                _verts.Add(new Vector3(b.X - perp.X, RibbonY, b.Y - perp.Y));

                _colors.Add(col);
                _colors.Add(col);
                _colors.Add(col);
                _colors.Add(col);

                _indices.Add(v); _indices.Add(v + 1); _indices.Add(v + 2);
                _indices.Add(v); _indices.Add(v + 2); _indices.Add(v + 3);
            }

            mesh.SetVertices(_verts);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_indices, 0);
        }

        private void EnsureMarkerPool()
        {
            if (_markerPool != null) return;

            _collisionMat = CreateUnlitColorMaterial(FailingColor);
            _zoneEdgeMat = CreateUnlitColorMaterial(ZoneEdgeColor);
            _nearMissMat = CreateUnlitColorMaterial(CostlyColor);
            _lowBatteryMat = CreateUnlitColorMaterial(new Color32(59, 108, 255, 255));
            _markerPool = new GameObject[MarkerPoolSize];
            _markerRenderers = new MeshRenderer[MarkerPoolSize];

            for (int i = 0; i < MarkerPoolSize; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"WarningMarker_{i}";
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * 0.65f;
                Destroy(go.GetComponent<Collider>());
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

        private void CleanupRibbons()
        {
            if (_ribbonMeshes != null)
            {
                for (int i = 0; i < _ribbonMeshes.Length; i++)
                {
                    if (_ribbonMeshes[i] != null) Destroy(_ribbonMeshes[i]);
                }
            }
            if (_ribbonObjects != null)
            {
                for (int i = 0; i < _ribbonObjects.Length; i++)
                {
                    if (_ribbonObjects[i] != null) Destroy(_ribbonObjects[i]);
                }
            }
            if (_ribbonMat != null) Destroy(_ribbonMat);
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
            CleanupRibbons();
            if (_collisionMat != null) Destroy(_collisionMat);
            if (_zoneEdgeMat != null) Destroy(_zoneEdgeMat);
            if (_nearMissMat != null) Destroy(_nearMissMat);
            if (_lowBatteryMat != null) Destroy(_lowBatteryMat);
        }
    }
}
