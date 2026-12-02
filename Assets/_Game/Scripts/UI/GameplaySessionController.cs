using System;
using System.Collections;
using System.Collections.Generic;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using AirSketch.View;
using Unity.InferenceEngine;
using UnityEngine;

namespace AirSketch.UI
{
    /// <summary>
    /// Bridges <see cref="GameFlow"/> and <see cref="ScreenManager"/> with the
    /// world-space gameplay view (<see cref="CityView"/>, <see cref="PathDrawingController"/>,
    /// <see cref="SimulationPlayback"/>, <see cref="GameplayHudView"/>) inside Main.unity.
    /// </summary>
    public sealed class GameplaySessionController : MonoBehaviour
    {
        [SerializeField] private ScreenManager _screenManager;
        [SerializeField] private GameObject _worldRoot;
        [SerializeField] private CityView _cityView;
        [SerializeField] private TopDownCameraFitter _cameraFitter;
        [SerializeField] private Map2DPointer _pointer;
        [SerializeField] private PathDrawingController _drawer;
        [SerializeField] private SimulationPlayback _playback;
        [SerializeField] private GameplayHudView _hud;
        [SerializeField] private BrutalButton _launchButton;
        [SerializeField] private ModelAsset _scorerModel;
        [SerializeField] private TextAsset _scorerNormalization;

        private readonly PhysicsConfig _physics = new PhysicsConfig();
        private readonly ScoreConfig _scoreConfig = new ScoreConfig();
        private IScoreSource _scoreSource;
        private bool _wired;

        public void Configure(
            ScreenManager screenManager,
            GameObject worldRoot,
            CityView cityView,
            TopDownCameraFitter cameraFitter,
            Map2DPointer pointer,
            PathDrawingController drawer,
            SimulationPlayback playback,
            GameplayHudView hud,
            BrutalButton launchButton,
            ModelAsset scorerModel = null,
            TextAsset scorerNormalization = null)
        {
            _screenManager = screenManager;
            _worldRoot = worldRoot;
            _cityView = cityView;
            _cameraFitter = cameraFitter;
            _pointer = pointer;
            _drawer = drawer;
            _playback = playback;
            _hud = hud;
            _launchButton = launchButton;
            _scorerModel = scorerModel;
            _scorerNormalization = scorerNormalization;
        }

        private void Start()
        {
            if (_screenManager == null || _screenManager.GameFlow == null) return;

            _screenManager.GameFlow.OnStateChanged += HandleGameStateChanged;

            if (_worldRoot != null)
                _worldRoot.SetActive(false);

            if (!_wired)
            {
                _wired = true;
                if (_launchButton != null) _launchButton.OnClicked += HandleLaunchClicked;
                if (_playback != null)
                {
                    _playback.OnSimEvent += HandleSimEvent;
                    _playback.OnCompleted += HandlePlaybackCompleted;
                }
            }
        }

        private void HandleGameStateChanged(GameState prev, GameState next)
        {
            if (next == GameState.Planning)
            {
                BeginPlanningSession();
            }
            else if (next == GameState.Simulating)
            {
                if (_hud != null)
                {
                    _hud.SetResultsFallbackVisible(false);
                    _hud.SetPlaybackControls(true);
                }
            }
            else if (next != GameState.Simulating)
            {
                TeardownWorld();
            }
        }

        private void BeginPlanningSession()
        {
            DisposeScoreSource();
            GameFlow flow = _screenManager.GameFlow;
            CityData city = flow.CurrentCity;
            LevelDef def = flow.SelectedLevel;
            if (city == null || def == null) return;

            if (_worldRoot != null)
                _worldRoot.SetActive(true);

            _cityView.Build(city, flow.CurrentWeather.WindStrength);
            _screenManager.Show(ScreenId.Gameplay);
            _cameraFitter.Fit(city.MapSize, _hud.MapViewport);
            _pointer.Initialize(Camera.main, _cityView.transform);

            _drawer.Initialize(
                city,
                flow.ReferenceMetrics,
                def.BatteryMargin,
                _physics,
                flow.CurrentWeather,
                _pointer);
            _drawer.SetInputEnabled(true);

            var exactScoreSource = new SimScoreSource(
                city,
                flow.ReferenceMetrics,
                def.BatteryMargin,
                _physics,
                flow.CurrentWeather,
                _scoreConfig);
            bool useMlScorer = flow.SaveData.Settings != null && flow.SaveData.Settings.UseMlScorer;
            _scoreSource = useMlScorer
                ? new ScorerService(
                    exactScoreSource,
                    city,
                    flow.ReferenceMetrics,
                    def.BatteryMargin,
                    _physics,
                    flow.CurrentWeather,
                    _scorerModel,
                    _scorerNormalization)
                : exactScoreSource;

            _hud.Bind(
                city,
                def.Weather,
                _drawer,
                _playback,
                _scoreSource,
                flow.LaunchDelays,
                $"{def.Id}. {def.Name.ToUpperInvariant()}");
        }

        private void HandleLaunchClicked()
        {
            GameFlow flow = _screenManager.GameFlow;
            if (flow.State != GameState.Planning || !_drawer.AreAllPathsValid())
                return;

            IReadOnlyList<Vec2>[] rawPaths = _drawer.GetPaths();
            var copiedPaths = new IReadOnlyList<Vec2>[rawPaths.Length];
            for (int i = 0; i < rawPaths.Length; i++)
                copiedPaths[i] = new List<Vec2>(rawPaths[i]);

            _drawer.SetInputEnabled(false);
            flow.StartSimulation(copiedPaths, flow.LaunchDelays);

            _playback.Begin(
                flow.CurrentCity,
                copiedPaths,
                flow.ReferenceMetrics,
                flow.SelectedLevel.BatteryMargin,
                flow.LaunchDelays,
                _physics,
                flow.CurrentWeather,
                _scoreConfig,
                _drawer.GetSegmentColors());
        }

        private void HandleSimEvent(SimEvent ev)
        {
            if (ev.Kind == SimEventKind.NearMissHazard || ev.Kind == SimEventKind.NearMissDrone)
                _screenManager.ShowToast("Near miss!", _screenManager.Theme.Amber);
        }

        private void HandlePlaybackCompleted(ScoreResult _)
        {
            GameFlow flow = _screenManager.GameFlow;
            if (flow.State != GameState.Simulating) return;

            flow.CompleteSimulation(
                _playback.LastResults,
                _playback.LastNearMissCount,
                _playback.LastCongestionIndex);

            try
            {
                _screenManager.Show(ScreenId.Results);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            StartCoroutine(ShowResultsFallbackIfNeeded());
        }

        private IEnumerator ShowResultsFallbackIfNeeded()
        {
            yield return new WaitForSecondsRealtime(1f);

            if (_screenManager == null ||
                _screenManager.IsScreenVisible(ScreenId.Results) ||
                _screenManager.GameFlow == null ||
                _screenManager.GameFlow.State != GameState.Results ||
                _screenManager.GameFlow.LastScore == null)
                yield break;

            if (_hud != null)
                _hud.SetResultsFallbackVisible(true);
        }

        private void TeardownWorld()
        {
            if (_drawer != null) _drawer.SetInputEnabled(false);
            if (_playback != null) _playback.StopAndClear();
            if (_worldRoot != null) _worldRoot.SetActive(false);
            DisposeScoreSource();
        }

        private void DisposeScoreSource()
        {
            if (_scoreSource is IDisposable disposable)
                disposable.Dispose();
            _scoreSource = null;
        }

        private void OnDestroy()
        {
            if (_screenManager != null && _screenManager.GameFlow != null)
                _screenManager.GameFlow.OnStateChanged -= HandleGameStateChanged;
            if (_launchButton != null)
                _launchButton.OnClicked -= HandleLaunchClicked;
            if (_playback != null)
            {
                _playback.OnSimEvent -= HandleSimEvent;
                _playback.OnCompleted -= HandlePlaybackCompleted;
            }
            DisposeScoreSource();
        }
    }
}
