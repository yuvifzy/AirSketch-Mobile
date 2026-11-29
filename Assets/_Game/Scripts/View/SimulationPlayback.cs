using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Steps <see cref="Simulator"/> at fixed dt (0.02 s) scaled by 1x/2x speed,
    /// animates drone visuals, fires typed <see cref="SimEvent"/> callbacks, supports Skip,
    /// and returns the final <see cref="ScoreResult"/>.
    /// </summary>
    public sealed class SimulationPlayback : MonoBehaviour
    {
        private static readonly Color[] DroneColors =
        {
            new Color32(59, 108, 255, 255),
            new Color32(46, 212, 122, 255),
            new Color32(255, 176, 32, 255),
        };

        private Simulator _sim;
        private ReferenceMetrics _refs;
        private ScoreConfig _scoreConfig;
        private GameObject[] _droneViews;
        private Material[] _droneMats;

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
            ScoreConfig scoreConfig)
        {
            _refs = refs ?? throw new ArgumentNullException(nameof(refs));
            _scoreConfig = scoreConfig ?? throw new ArgumentNullException(nameof(scoreConfig));

            int count = paths.Count;
            var capacities = new float[count];
            for (int i = 0; i < count; i++)
                capacities[i] = batteryMargin * refs[i].Energy;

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
            }
        }

        private void EnsureDroneViews(int count)
        {
            CleanupDroneViews();
            _droneViews = new GameObject[count];
            _droneMats = new Material[count];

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
            }
        }

        private void CleanupDroneViews()
        {
            if (_droneViews != null)
            {
                for (int i = 0; i < _droneViews.Length; i++)
                {
                    if (_droneViews[i] != null) Destroy(_droneViews[i]);
                }
            }
            if (_droneMats != null)
            {
                for (int i = 0; i < _droneMats.Length; i++)
                {
                    if (_droneMats[i] != null) Destroy(_droneMats[i]);
                }
            }
        }

        private void OnDestroy()
        {
            CleanupDroneViews();
        }
    }
}
