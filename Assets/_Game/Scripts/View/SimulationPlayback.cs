using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    /// <summary>
    /// Steps <see cref="Simulator"/> at fixed dt (0.02 s) scaled by 1x/2x speed,
    /// animates drone visuals and fading path-coloured trails, fires typed <see cref="SimEvent"/>
    /// callbacks, supports Skip, and returns the final <see cref="ScoreResult"/>.
    /// Zero per-frame allocations.
    /// </summary>
    public sealed class SimulationPlayback : MonoBehaviour
    {
        private const int TrailCapacity = 28;
        private const float TrailSampleStepSq = 0.04f; // 0.2 cell
        private const float TrailHalfWidth = 0.22f;
        private const float TrailY = 0.16f;

        private static readonly Color[] DroneColors =
        {
            new Color32(59, 108, 255, 255),
            new Color32(46, 212, 122, 255),
            new Color32(255, 176, 32, 255),
        };

        private sealed class DroneTrail
        {
            public readonly Vec2[] Points = new Vec2[TrailCapacity];
            public readonly Color32[] Colors = new Color32[TrailCapacity];
            public int Head;
            public int Count;
            public GameObject Go;
            public Mesh Mesh;
        }

        private Simulator _sim;
        private ReferenceMetrics _refs;
        private ScoreConfig _scoreConfig;
        private GameObject[] _droneViews;
        private Material[] _droneMats;

        private DroneTrail[] _trails;
        private Material _trailMat;
        private float[][] _cumSegDist;
        private Color32[][] _segColors;

        private readonly List<Vector3> _trailVerts = new List<Vector3>(TrailCapacity * 2);
        private readonly List<Color32> _trailColors = new List<Color32>(TrailCapacity * 2);
        private readonly List<int> _trailIndices = new List<int>(TrailCapacity * 6);

        private float _accumulator;
        private int _drainedEventCount;

        public bool IsRunning { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1f;
        public ScoreResult LastScore { get; private set; }
        public SimResult[] LastResults { get; private set; }
        public int LastNearMissCount { get; private set; }
        public float LastCongestionIndex { get; private set; }

        public event Action<SimEvent> OnSimEvent;
        public event Action<ScoreResult> OnCompleted;

        public void Begin(
            CityData city,
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            ReferenceMetrics refs,
            float batteryMargin,
            float[] launchDelays,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            ScoreConfig scoreConfig,
            IReadOnlyList<Color32>[] pathSegmentColors = null)
        {
            _refs = refs ?? throw new ArgumentNullException(nameof(refs));
            _scoreConfig = scoreConfig ?? throw new ArgumentNullException(nameof(scoreConfig));

            int count = paths.Count;
            var capacities = new float[count];
            for (int i = 0; i < count; i++)
                capacities[i] = batteryMargin * refs[i].Energy;

            BuildPathColorLookup(paths, pathSegmentColors);

            _sim = new Simulator(city, paths, capacities, launchDelays, physics, weather);
            _accumulator = 0f;
            _drainedEventCount = 0;
            LastScore = null;
            IsRunning = true;

            EnsureDroneViews(count);
            SyncDroneViews();
        }

        public void SetSpeed(float multiplier)
        {
            SpeedMultiplier = multiplier >= 2f ? 2f : 1f;
        }

        public ScoreResult Skip()
        {
            if (_sim == null) return LastScore;

            if (IsRunning)
            {
                _sim.RunToCompletion();
                DrainEvents();
                SyncDroneViews();
                Finish();
            }

            return LastScore;
        }

        private void Update()
        {
            if (!IsRunning || _sim == null)
                return;

            _accumulator += Time.deltaTime * SpeedMultiplier;
            bool stillActive = true;

            while (_accumulator >= Simulator.FixedDt && stillActive)
            {
                _accumulator -= Simulator.FixedDt;
                stillActive = _sim.Step();
                DrainEvents();
            }

            SyncDroneViews();

            if (!stillActive)
                Finish();
        }

        private void DrainEvents()
        {
            IReadOnlyList<SimEvent> events = _sim.Events;
            while (_drainedEventCount < events.Count)
            {
                OnSimEvent?.Invoke(events[_drainedEventCount]);
                _drainedEventCount++;
            }
        }

        private void Finish()
        {
            IsRunning = false;
            var results = new SimResult[_sim.Drones.Count];
            for (int i = 0; i < results.Length; i++)
                results[i] = _sim.GetResult(i);

            LastResults = results;
            LastNearMissCount = _sim.NearMissCount;
            LastCongestionIndex = _sim.CongestionIndex;
            LastScore = CostFunction.Evaluate(
                results, _refs, _sim.NearMissCount, _sim.CongestionIndex, _scoreConfig);
            OnCompleted?.Invoke(LastScore);
        }

        public void StopAndClear()
        {
            IsRunning = false;
            _sim = null;
            CleanupDroneViews();
        }

        private void BuildPathColorLookup(
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            IReadOnlyList<Color32>[] pathSegmentColors)
        {
            int count = paths.Count;
            _cumSegDist = new float[count][];
            _segColors = new Color32[count][];

            for (int i = 0; i < count; i++)
            {
                IReadOnlyList<Vec2> p = paths[i];
                int segs = p != null && p.Count >= 2 ? p.Count - 1 : 0;
                _cumSegDist[i] = new float[segs];
                _segColors[i] = new Color32[segs];

                float acc = 0f;
                Color32 fallback = (Color32)DroneColors[i % DroneColors.Length];
                IReadOnlyList<Color32> src = pathSegmentColors != null && i < pathSegmentColors.Length
                    ? pathSegmentColors[i]
                    : null;

                for (int s = 0; s < segs; s++)
                {
                    acc += Vec2.Distance(p[s], p[s + 1]);
                    _cumSegDist[i][s] = acc;
                    _segColors[i][s] = (src != null && s < src.Count) ? src[s] : fallback;
                }
            }
        }

        private Color32 SamplePathColor(int droneIndex, float distTravelled)
        {
            float[] dists = _cumSegDist[droneIndex];
            Color32[] cols = _segColors[droneIndex];
            if (dists == null || dists.Length == 0)
                return (Color32)DroneColors[droneIndex % DroneColors.Length];

            for (int s = 0; s < dists.Length; s++)
            {
                if (distTravelled <= dists[s])
                    return cols[s];
            }
            return cols[cols.Length - 1];
        }

        private void SyncDroneViews()
        {
            IReadOnlyList<DroneState> drones = _sim.Drones;
            for (int i = 0; i < drones.Count; i++)
            {
                DroneState d = drones[i];
                Transform t = _droneViews[i].transform;
                t.localPosition = new Vector3(d.Position.X, 0.5f, d.Position.Y);
                if (d.Heading.LengthSq > 1e-6f)
                {
                    var fwd = new Vector3(d.Heading.X, 0f, d.Heading.Y);
                    t.localRotation = Quaternion.LookRotation(fwd, Vector3.up);
                }

                UpdateDroneTrail(i, d);
            }
        }

        private void UpdateDroneTrail(int idx, DroneState d)
        {
            if (_trails == null || idx >= _trails.Length) return;
            DroneTrail trail = _trails[idx];

            if (d.Status == DroneStatus.Waiting)
                return;

            bool shouldSample = trail.Count == 0;
            if (!shouldSample)
            {
                int newest = (trail.Head - 1 + TrailCapacity) % TrailCapacity;
                Vec2 delta = d.Position - trail.Points[newest];
                if (delta.LengthSq >= TrailSampleStepSq)
                    shouldSample = true;
            }

            if (shouldSample)
            {
                trail.Points[trail.Head] = d.Position;
                trail.Colors[trail.Head] = SamplePathColor(idx, d.DistanceTravelled);
                trail.Head = (trail.Head + 1) % TrailCapacity;
                if (trail.Count < TrailCapacity) trail.Count++;
                RebuildTrailMesh(trail);
            }
        }

        private void RebuildTrailMesh(DroneTrail trail)
        {
            trail.Mesh.Clear();
            if (trail.Count < 2) return;

            _trailVerts.Clear();
            _trailColors.Clear();
            _trailIndices.Clear();

            int start = (trail.Head - trail.Count + TrailCapacity) % TrailCapacity;

            for (int i = 0; i < trail.Count; i++)
            {
                int slot = (start + i) % TrailCapacity;
                Vec2 p = trail.Points[slot];
                Vec2 dir;

                if (i < trail.Count - 1)
                {
                    int nextSlot = (start + i + 1) % TrailCapacity;
                    dir = trail.Points[nextSlot] - p;
                }
                else
                {
                    int prevSlot = (start + i - 1) % TrailCapacity;
                    dir = p - trail.Points[prevSlot];
                }

                float len = dir.Length;
                Vec2 perp = len > 1e-5f
                    ? new Vec2(-dir.Y / len, dir.X / len)
                    : new Vec2(0f, 1f);

                float frac = (float)i / (trail.Count - 1);
                float hw = TrailHalfWidth * Mathf.Lerp(0.25f, 1.0f, frac);
                byte alpha = (byte)(frac * frac * 200f);

                Color32 baseCol = trail.Colors[slot];
                var col = new Color32(baseCol.r, baseCol.g, baseCol.b, alpha);

                _trailVerts.Add(new Vector3(p.X - perp.X * hw, TrailY, p.Y - perp.Y * hw));
                _trailVerts.Add(new Vector3(p.X + perp.X * hw, TrailY, p.Y + perp.Y * hw));
                _trailColors.Add(col);
                _trailColors.Add(col);
            }

            for (int i = 0; i < trail.Count - 1; i++)
            {
                int v = i * 2;
                _trailIndices.Add(v); _trailIndices.Add(v + 1); _trailIndices.Add(v + 3);
                _trailIndices.Add(v); _trailIndices.Add(v + 3); _trailIndices.Add(v + 2);
            }

            trail.Mesh.SetVertices(_trailVerts);
            trail.Mesh.SetColors(_trailColors);
            trail.Mesh.SetTriangles(_trailIndices, 0);
        }

        private void EnsureDroneViews(int count)
        {
            CleanupDroneViews();
            _droneViews = new GameObject[count];
            _droneMats = new Material[count];
            _trails = new DroneTrail[count];
            _trailMat = CityMeshBuilder.CreateVertexColorMaterial();

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Unlit/Color");

            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"DroneView_{i}";
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(0.75f, 0.35f, 1.0f);
                Destroy(go.GetComponent<Collider>());

                var mat = new Material(shader);
                Color col = DroneColors[i % DroneColors.Length];
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;

                _droneViews[i] = go;
                _droneMats[i] = mat;

                var trail = new DroneTrail();
                var tGo = new GameObject($"DroneTrail_{i}");
                tGo.transform.SetParent(transform, false);
                var mf = tGo.AddComponent<MeshFilter>();
                var mr = tGo.AddComponent<MeshRenderer>();
                var tMesh = new Mesh { name = $"DroneTrailMesh_{i}", indexFormat = IndexFormat.UInt32 };
                tMesh.MarkDynamic();
                mf.sharedMesh = tMesh;
                mr.sharedMaterial = _trailMat;
                trail.Go = tGo;
                trail.Mesh = tMesh;
                _trails[i] = trail;
            }
        }

        private void CleanupDroneViews()
        {
            if (_droneViews != null)
            {
                for (int i = 0; i < _droneViews.Length; i++)
                    if (_droneViews[i] != null) Destroy(_droneViews[i]);
            }
            if (_droneMats != null)
            {
                for (int i = 0; i < _droneMats.Length; i++)
                    if (_droneMats[i] != null) Destroy(_droneMats[i]);
            }
            if (_trails != null)
            {
                for (int i = 0; i < _trails.Length; i++)
                {
                    if (_trails[i] == null) continue;
                    if (_trails[i].Mesh != null) Destroy(_trails[i].Mesh);
                    if (_trails[i].Go != null) Destroy(_trails[i].Go);
                }
            }
            if (_trailMat != null) Destroy(_trailMat);
            _trails = null;
            _trailMat = null;
        }

        private void OnDestroy()
        {
            CleanupDroneViews();
        }
    }
}
