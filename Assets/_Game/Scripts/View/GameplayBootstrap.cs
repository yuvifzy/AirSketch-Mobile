using System;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using UnityEngine;
using Unity.InferenceEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Scene bootstrap that loads a level via <see cref="LevelLoader"/>,
    /// generates the city, and wires drawing, playback, and score estimation.
    /// </summary>
    public sealed class GameplayBootstrap : MonoBehaviour
    {
        [SerializeField] private int _levelId = 1;
        [SerializeField] private CityView _cityView;
        [SerializeField] private TopDownCameraFitter _cameraFitter;
        [SerializeField] private Map2DPointer _pointer;
        [SerializeField] private PathDrawingController _drawer;
        [SerializeField] private SimulationPlayback _playback;
        [SerializeField] private ModelAsset _scorerModel;
        [SerializeField] private TextAsset _scorerNormalization;
        private RectTransform _mapViewport;

        public LevelDef LevelDef { get; private set; }
        public CityData City { get; private set; }
        public ReferenceMetrics Refs { get; private set; }
        public PhysicsConfig Physics { get; private set; }
        public PhysicsConfig.WeatherPreset Weather { get; private set; }
        public ScoreConfig ScoreConfig { get; private set; }
        public IScoreSource ScoreSource { get; private set; }
        public float[] LaunchDelays { get; private set; }

        public PathDrawingController Drawer => _drawer;
        public SimulationPlayback Playback => _playback;

        public void ConfigureScorerAssets(ModelAsset scorerModel, TextAsset normalization)
        {
            _scorerModel = scorerModel;
            _scorerNormalization = normalization;
        }

        public void SetMapViewport(RectTransform mapViewport)
        {
            _mapViewport = mapViewport;
            FitCamera();
        }

        private void Awake()
        {
            if (_cityView == null) _cityView = GetComponent<CityView>();
            if (_cameraFitter == null && Camera.main != null)
                _cameraFitter = Camera.main.GetComponent<TopDownCameraFitter>();
            if (_pointer == null) _pointer = GetComponent<Map2DPointer>();
            if (_drawer == null) _drawer = GetComponent<PathDrawingController>();
            if (_playback == null) _playback = GetComponent<SimulationPlayback>();

            Physics = new PhysicsConfig();
            ScoreConfig = new ScoreConfig();

            LevelDef = LevelLoader.Load(_levelId);
            GenParams genParams = LevelLoader.ToGenParams(LevelDef);
            Weather = PhysicsConfig.GetPreset(string.IsNullOrEmpty(LevelDef.Weather) ? "clear" : LevelDef.Weather);

            City = CityGenerator.Generate(genParams, LevelDef.Seed, Physics);
            Refs = ReferenceMetrics.Compute(City, Physics, Weather, genParams.SafetyMargin);
            var exactScoreSource = new SimScoreSource(City, Refs, LevelDef.BatteryMargin, Physics, Weather, ScoreConfig);
            ScoreSource = new ScorerService(
                exactScoreSource,
                City,
                Refs,
                LevelDef.BatteryMargin,
                Physics,
                Weather,
                _scorerModel,
                _scorerNormalization);
            LaunchDelays = new float[City.Drones.Count];
        }

        private void Start()
        {
            if (_cityView != null)
                _cityView.Build(City);

            FitCamera();

            if (_pointer != null && _cityView != null)
                _pointer.Initialize(Camera.main, _cityView.transform);

            if (_drawer != null && _pointer != null)
                _drawer.Initialize(City, Refs, LevelDef.BatteryMargin, Physics, Weather, _pointer);

            if (_playback != null)
            {
                _playback.OnSimEvent += HandleSimEvent;
                _playback.OnCompleted += HandleCompleted;
            }
        }

        public void Launch()
        {
            if (_drawer == null || _playback == null || !_drawer.AreAllPathsValid())
                return;

            _drawer.SetInputEnabled(false);
            _playback.Begin(City, _drawer.GetPaths(), Refs, LevelDef.BatteryMargin,
                LaunchDelays, Physics, Weather, ScoreConfig);
        }

        private void HandleSimEvent(SimEvent ev)
        {
            AppLog.Info($"[SimEvent] t={ev.Time:F2}s drone={ev.DroneId} kind={ev.Kind} pos={ev.Position}");
        }

        private void HandleCompleted(ScoreResult score)
        {
            if (_drawer != null)
                _drawer.SetInputEnabled(true);

            AppLog.Info($"[ScoreResult] Efficiency={score.Efficiency:F1} Stars={score.Stars} " +
                      $"Cost={score.CostLevel:F4} BeatAlgo={score.BeatAlgorithm} Failed={score.AnyFailure}");
        }

        private void FitCamera()
        {
            if (_cameraFitter != null && City != null)
                _cameraFitter.Fit(City.MapSize, _mapViewport);
        }

        private void OnDestroy()
        {
            if (ScoreSource is IDisposable disposable)
                disposable.Dispose();
        }
    }
}
