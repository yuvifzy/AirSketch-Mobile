using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AirSketch.View
{
    /// <summary>
    /// Handles finger/mouse path drawing via Input System <see cref="Pointer"/> and
    /// <see cref="IPointerToMap"/>, incremental <see cref="LineRenderer"/>, RDP simplification,
    /// Undo/Clear, and pooled <see cref="LiveFeedback"/> warning markers.
    /// </summary>
    public sealed class PathDrawingController : MonoBehaviour
    {
        public const float SampleStepCells = 0.15f;
        private const int MarkerPoolSize = 24;
        private const float LineY = 0.12f;

        private static readonly Color EfficientColor = new Color32(46, 212, 122, 255);
        private static readonly Color CostlyColor    = new Color32(255, 176, 32, 255);
        private static readonly Color FailingColor   = new Color32(255, 77, 77, 255);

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
        private LineRenderer[] _lines;
        private Vector3[] _lineBuffer = new Vector3[512];
        private LiveFeedback _feedback;

        private GameObject[] _markerPool;
        private MeshRenderer[] _markerRenderers;
        private Material _collisionMat;
        private Material _nearMissMat;
        private Material _lineMat;

        private bool _isDrawing;
        private bool _inputEnabled = true;

        public int SelectedDroneIndex { get; private set; }
        public int DroneCount => _city != null && _city.Drones != null ? _city.Drones.Count : 0;
        public LiveFeedback CurrentFeedback => _feedback;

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
            _feedback = new LiveFeedback(MarkerPoolSize);

            int n = DroneCount;
            _paths = new List<Vec2>[n];
            _previousPaths = new List<Vec2>[n];
            _pathValid = new bool[n];

            CleanupLines();
            _lines = new LineRenderer[n];
            _lineMat = CreateUnlitColorMaterial(Color.white);

            for (int i = 0; i < n; i++)
            {
                _paths[i] = new List<Vec2>(128);
                _previousPaths[i] = new List<Vec2>(128);

                var go = new GameObject($"DronePath_{i}");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.startWidth = 0.35f;
                lr.endWidth = 0.35f;
                lr.numCapVertices = 4;
                lr.numCornerVertices = 4;
                lr.sharedMaterial = _lineMat;
                lr.positionCount = 0;
                _lines[i] = lr;
            }

            EnsureMarkerPool();
            HideAllMarkers();
            SelectedDroneIndex = 0;
            _isDrawing = false;
            _inputEnabled = true;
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
        }

        public void Undo()
        {
            if (DroneCount == 0) return;
            int idx = SelectedDroneIndex;
            _paths[idx].Clear();
            _paths[idx].AddRange(_previousPaths[idx]);
            _previousPaths[idx].Clear();
            ValidatePath(idx);
            SyncLineRenderer(idx);
            EvaluateSelectedFeedback();
        }

        public void ClearSelected()
        {
            if (DroneCount == 0) return;
            int idx = SelectedDroneIndex;
            _previousPaths[idx].Clear();
            _previousPaths[idx].AddRange(_paths[idx]);
            _paths[idx].Clear();
            _pathValid[idx] = false;
            SyncLineRenderer(idx);
            _feedback.Clear();
            HideAllMarkers();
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
                        _isDrawing = true;
                        SyncLineRenderer(SelectedDroneIndex);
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
                        SyncLineRenderer(SelectedDroneIndex);
                        EvaluateSelectedFeedback();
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
                SyncLineRenderer(SelectedDroneIndex);
                EvaluateSelectedFeedback();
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

            Color lineCol = _feedback.Band switch
            {
                LivePathBand.Failing => FailingColor,
                LivePathBand.Costly => CostlyColor,
                _ => EfficientColor
            };
            _lines[idx].startColor = lineCol;
            _lines[idx].endColor = lineCol;

            IReadOnlyList<WarningPoint> warnings = _feedback.Warnings;
            int count = warnings.Count < MarkerPoolSize ? warnings.Count : MarkerPoolSize;
            for (int i = 0; i < count; i++)
            {
                WarningPoint w = warnings[i];
                _markerPool[i].SetActive(true);
                _markerPool[i].transform.localPosition = new Vector3(w.Position.X, 0.25f, w.Position.Y);
                _markerRenderers[i].sharedMaterial = w.Kind == WarningKind.Collision ? _collisionMat : _nearMissMat;
            }

            for (int i = count; i < MarkerPoolSize; i++)
                _markerPool[i].SetActive(false);
        }

        private void SyncLineRenderer(int idx)
        {
            List<Vec2> stroke = _paths[idx];
            LineRenderer lr = _lines[idx];
            int count = stroke.Count;
            if (count == 0)
            {
                lr.positionCount = 0;
                return;
            }

            if (_lineBuffer.Length < count)
                _lineBuffer = new Vector3[count * 2];

            for (int i = 0; i < count; i++)
                _lineBuffer[i] = new Vector3(stroke[i].X, LineY, stroke[i].Y);

            lr.positionCount = count;
            lr.SetPositions(_lineBuffer);
        }

        private void EnsureMarkerPool()
        {
            if (_markerPool != null) return;

            _collisionMat = CreateUnlitColorMaterial(FailingColor);
            _nearMissMat = CreateUnlitColorMaterial(CostlyColor);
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

        private void CleanupLines()
        {
            if (_lines == null) return;
            for (int i = 0; i < _lines.Length; i++)
            {
                if (_lines[i] != null) Destroy(_lines[i].gameObject);
            }
            if (_lineMat != null) Destroy(_lineMat);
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
            CleanupLines();
            if (_collisionMat != null) Destroy(_collisionMat);
            if (_nearMissMat != null) Destroy(_nearMissMat);
        }
    }
}
