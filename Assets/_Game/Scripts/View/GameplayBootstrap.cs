using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Minimal scene bootstrap that loads a level via <see cref="LevelLoader"/>,
    /// generates the city, wires drawing + playback, and provides a temporary OnGUI bar.
    /// </summary>
    public sealed class GameplayBootstrap : MonoBehaviour
    {
        [SerializeField] private int _levelId = 1;
        [SerializeField] private CityView _cityView;
        [SerializeField] private TopDownCameraFitter _cameraFitter;
        [SerializeField] private Map2DPointer _pointer;
        [SerializeField] private PathDrawingController _drawer;
        [SerializeField] private SimulationPlayback _playback;

        private LevelDef _levelDef;
        private CityData _city;
        private ReferenceMetrics _refs;
        private PhysicsConfig _physics;
        private PhysicsConfig.WeatherPreset _weather;
        private ScoreConfig _scoreConfig;

        private void Start()
        {
            if (_cityView == null) _cityView = GetComponent<CityView>();
            if (_cameraFitter == null && Camera.main != null)
                _cameraFitter = Camera.main.GetComponent<TopDownCameraFitter>();
            if (_pointer == null) _pointer = GetComponent<Map2DPointer>();
            if (_drawer == null) _drawer = GetComponent<PathDrawingController>();
            if (_playback == null) _playback = GetComponent<SimulationPlayback>();

            _physics = new PhysicsConfig();
            _scoreConfig = new ScoreConfig();

            _levelDef = LevelLoader.Load(_levelId);
            GenParams genParams = LevelLoader.ToGenParams(_levelDef);
            _weather = PhysicsConfig.GetPreset(string.IsNullOrEmpty(_levelDef.Weather) ? "clear" : _levelDef.Weather);

            _city = CityGenerator.Generate(genParams, _levelDef.Seed, _physics);
            _refs = ReferenceMetrics.Compute(_city, _physics, _weather, genParams.SafetyMargin);

            if (_cityView != null)
                _cityView.Build(_city);

            if (_cameraFitter != null)
                _cameraFitter.Fit(_city.MapSize);

            if (_pointer != null && _cityView != null)
                _pointer.Initialize(Camera.main, _cityView.transform);

            if (_drawer != null && _pointer != null)
                _drawer.Initialize(_city, _refs, _levelDef.BatteryMargin, _physics, _weather, _pointer);

            if (_playback != null)
            {
                _playback.OnSimEvent += HandleSimEvent;
                _playback.OnCompleted += HandleCompleted;
            }
        }

        private void Launch()
        {
            if (_drawer == null || _playback == null || !_drawer.AreAllPathsValid())
                return;

            _drawer.SetInputEnabled(false);
            var delays = new float[_city.Drones.Count];
            _playback.Begin(_city, _drawer.GetPaths(), _refs, _levelDef.BatteryMargin,
                delays, _physics, _weather, _scoreConfig);
        }

        private void HandleSimEvent(SimEvent ev)
        {
            Debug.Log($"[SimEvent] t={ev.Time:F2}s drone={ev.DroneId} kind={ev.Kind} pos={ev.Position}");
        }

        private void HandleCompleted(ScoreResult score)
        {
            if (_drawer != null)
                _drawer.SetInputEnabled(true);

            Debug.Log($"[ScoreResult] Efficiency={score.Efficiency:F1} Stars={score.Stars} " +
                      $"Cost={score.CostLevel:F4} BeatAlgo={score.BeatAlgorithm} Failed={score.AnyFailure}");
        }

        private void OnGUI()
        {
            if (_drawer == null) return;

            GUILayout.BeginArea(new Rect(16, 16, 460, 120));
            GUILayout.BeginHorizontal();

            if (_drawer.DroneCount > 1)
            {
                for (int i = 0; i < _drawer.DroneCount; i++)
                {
                    if (GUILayout.Button($"Drone {i + 1}", GUILayout.Height(36)))
                        _drawer.SelectDrone(i);
                }
            }

            GUI.enabled = _playback == null || !_playback.IsRunning;
            if (GUILayout.Button("Undo", GUILayout.Height(36)))
                _drawer.Undo();
            if (GUILayout.Button("Clear", GUILayout.Height(36)))
                _drawer.ClearSelected();

            GUI.enabled = _drawer.AreAllPathsValid() && (_playback == null || !_playback.IsRunning);
            if (GUILayout.Button("Launch", GUILayout.Height(36)))
                Launch();

            GUI.enabled = _playback != null && _playback.IsRunning;
            if (GUILayout.Button("1x", GUILayout.Height(36)))
                _playback.SetSpeed(1f);
            if (GUILayout.Button("2x", GUILayout.Height(36)))
                _playback.SetSpeed(2f);
            if (GUILayout.Button("Skip", GUILayout.Height(36)))
                _playback.Skip();

            GUI.enabled = true;
            GUILayout.EndHorizontal();

            if (_drawer.CurrentFeedback != null)
            {
                LiveFeedback fb = _drawer.CurrentFeedback;
                GUILayout.Label($"Band: {fb.Band} | Battery: {fb.BatteryRemainingFraction * 100f:F0}% | Warnings: {fb.Warnings.Count}");
            }

            GUILayout.EndArea();
        }
    }
}
