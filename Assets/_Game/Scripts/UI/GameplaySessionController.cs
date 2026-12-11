using System;
using System.Collections;
using System.Collections.Generic;
using AirSketch.App;
using AirSketch.Platform;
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
        [SerializeField] private RealCityView _realCityView;
        [SerializeField] private TopDownCameraFitter _cameraFitter;
        [SerializeField] private Map2DPointer _pointer;
        [SerializeField] private RealMapPointer _realMapPointer;
        [SerializeField] private RealMapCameraController _realMapCameraController;
        [SerializeField] private ARPointerToMap _arPointer;
        [SerializeField] private PathDrawingController _drawer;
        [SerializeField] private SimulationPlayback _playback;
        [SerializeField] private GameplayHudView _hud;
        [SerializeField] private BrutalButton _launchButton;
        [SerializeField] private ModelAsset _scorerModel;
        [SerializeField] private TextAsset _scorerNormalization;
        [SerializeField] private ARBootstrap _arBootstrap;
        [SerializeField] private ARPlacementController _arPlacement;

        private readonly PhysicsConfig _physics = new PhysicsConfig();
        private readonly ScoreConfig _scoreConfig = new ScoreConfig();
        private readonly List<Vector3> _padPosScratch = new List<Vector3>(6);
        private IScoreSource _scoreSource;
        private bool _wired;
        private bool _arPlacementPrepared;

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
            TextAsset scorerNormalization = null,
            ARPointerToMap arPointer = null,
            ARBootstrap arBootstrap = null,
            ARPlacementController arPlacement = null,
            RealCityView realCityView = null,
            RealMapPointer realMapPointer = null,
            RealMapCameraController realMapCameraController = null)
        {
            _screenManager = screenManager;
            _worldRoot = worldRoot;
            _cityView = cityView;
            _realCityView = realCityView;
            _cameraFitter = cameraFitter;
            _pointer = pointer;
            _realMapPointer = realMapPointer;
            _realMapCameraController = realMapCameraController;
            _drawer = drawer;
            _playback = playback;
            _hud = hud;
            _launchButton = launchButton;
            _scorerModel = scorerModel;
            _scorerNormalization = scorerNormalization;
            _arPointer = arPointer;
            _arBootstrap = arBootstrap;
            _arPlacement = arPlacement;
        }

        public static bool IsRealMapLevel(int levelId) => LevelLoader.IsRealMapLevel(levelId);

        public IPointerToMap SelectPointerForLevel(int levelId, bool arPlacement)
        {
            if (arPlacement)
                return SelectPointerForMode(true);
            return IsRealMapLevel(levelId) ? _realMapPointer : _pointer;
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
                if (_drawer != null) _drawer.OnPathsChanged += HandlePathsChanged;
                if (_playback != null)
                {
                    _playback.OnSimEvent += HandleSimEvent;
                    _playback.OnCompleted += HandlePlaybackCompleted;
                }
            }
        }

        private void HandleGameStateChanged(GameState prev, GameState next)
        {
            if (next == GameState.ARPlacement)
            {
                BeginPlanningSession(arPlacement: true);
            }
            else if (next == GameState.Planning && _arPlacementPrepared)
            {
                _arPlacementPrepared = false;
                _drawer.SetInputEnabled(true);
            }
            else if (next == GameState.Planning)
            {
                BeginPlanningSession(arPlacement: false);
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

        private void BeginPlanningSession(bool arPlacement)
        {
            DisposeScoreSource();
            GameFlow flow = _screenManager.GameFlow;
            CityData city = flow.CurrentCity;
            LevelDef def = flow.SelectedLevel;
            if (city == null || def == null) return;

            if (_worldRoot != null)
                _worldRoot.SetActive(true);

            bool isRealMap = IsRealMapLevel(def.Id) && !arPlacement && flow.CurrentRealMap != null;
            if (_cityView != null) _cityView.gameObject.SetActive(!isRealMap);
            if (_realCityView != null) _realCityView.gameObject.SetActive(isRealMap);

            _screenManager.Show(ScreenId.Gameplay);
            IPointerToMap pointerToMap = SelectPointerForLevel(def.Id, arPlacement);

            if (isRealMap)
            {
                RealMapLoadResult realMap = flow.CurrentRealMap;
                _worldRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                _worldRoot.transform.localScale = Vector3.one;

                if (_realCityView != null)
                    _realCityView.Build(realMap, MapTheme.LightTheme);

                Vector3 simOrigin = new Vector3(
                    -(float)realMap.WidthMeters * 0.5f,
                    0f,
                    -(float)realMap.HeightMeters * 0.5f);
                Vector3 simScale = Vector3.one * realMap.CellSizeMeters;

                if (_drawer != null && _drawer.transform != _worldRoot.transform)
                {
                    _drawer.transform.SetPositionAndRotation(simOrigin, Quaternion.identity);
                    _drawer.transform.localScale = simScale;
                }
                if (_playback != null && _playback.transform != _worldRoot.transform)
                {
                    _playback.transform.SetPositionAndRotation(simOrigin, Quaternion.identity);
                    _playback.transform.localScale = simScale;
                }

                if (Camera.main != null)
                    Camera.main.backgroundColor = MapTheme.LightTheme.SkyColor;

                RealCityView.CollectPadWorldPositions(realMap, _padPosScratch);
                _cameraFitter.FitRealMap(
                    (float)realMap.WidthMeters,
                    (float)realMap.HeightMeters,
                    _padPosScratch,
                    _hud != null ? _hud.TopHudRect : null,
                    _hud != null ? _hud.BottomHudRect : null);

                if (_realMapCameraController == null && _worldRoot != null)
                    _realMapCameraController = _worldRoot.GetComponent<RealMapCameraController>() ?? _worldRoot.AddComponent<RealMapCameraController>();
                if (_realMapCameraController != null)
                    _realMapCameraController.Initialize(Camera.main, (float)realMap.WidthMeters, (float)realMap.HeightMeters, _cameraFitter);

                if (_drawer != null)
                    _drawer.SetRealMapMode(true, Camera.main);

                if (_realMapPointer != null)
                {
                    _realMapPointer.Initialize(
                        Camera.main,
                        (float)realMap.WidthMeters,
                        (float)realMap.HeightMeters,
                        realMap.CellSizeMeters);
                }
            }
            else
            {
                if (_drawer != null && _drawer.transform != _worldRoot.transform)
                {
                    _drawer.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    _drawer.transform.localScale = Vector3.one;
                }
                if (_playback != null && _playback.transform != _worldRoot.transform)
                {
                    _playback.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    _playback.transform.localScale = Vector3.one;
                }

                if (_realMapCameraController != null)
                    _realMapCameraController.Disable();
                if (_drawer != null)
                    _drawer.SetRealMapMode(false, null);

                _cityView.Build(city, flow.CurrentWeather.WindStrength);
                if (!arPlacement)
                {
                    if (Camera.main != null && _screenManager.Theme != null)
                        Camera.main.backgroundColor = _screenManager.Theme.Cream;
                    _worldRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    _worldRoot.transform.localScale = Vector3.one;
                    _cameraFitter.Fit(city.MapSize, _hud.MapViewport);
                    _pointer.Initialize(Camera.main, _cityView.transform);
                }
            }

            InitializePathDrawing(city, def, flow, pointerToMap, !arPlacement);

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

            if (arPlacement)
            {
                if (_arPlacement == null)
                    throw new InvalidOperationException("AR placement is not configured in Main.unity.");
                _arPlacementPrepared = true;
                _arPlacement.BeginPlacement(
                    city,
                    () =>
                    {
                        if (flow.State == GameState.ARPlacement)
                        {
                            _arPointer.Initialize(Camera.main, _worldRoot.transform);
                            flow.StartPlanning();
                        }
                    },
                    SwitchPlanningTo2D);
            }
        }

        private IPointerToMap SelectPointerForMode(bool arPlacement)
        {
            if (!arPlacement)
                return _pointer;

            if (_arPointer == null)
                throw new InvalidOperationException("The AR map pointer is not configured in Main.unity.");

            _arPointer.Initialize(null, null);
            return _arPointer;
        }

        private void InitializePathDrawing(
            CityData city,
            LevelDef def,
            GameFlow flow,
            IPointerToMap pointerToMap,
            bool inputEnabled)
        {
            if (pointerToMap == null)
                throw new InvalidOperationException("The selected map pointer is not configured.");

            _drawer.Initialize(
                city,
                flow.ReferenceMetrics,
                def.BatteryMargin,
                _physics,
                flow.CurrentWeather,
                pointerToMap);
            _drawer.SetInputEnabled(inputEnabled);
        }

        private void SwitchPlanningTo2D()
        {
            GameFlow flow = _screenManager.GameFlow;
            if (flow.State != GameState.ARPlacement)
                return;

            flow.SetArMode(false);
            _worldRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _worldRoot.transform.localScale = Vector3.one;
            _cameraFitter.Fit(flow.CurrentCity.MapSize, _hud.MapViewport);
            _pointer.Initialize(Camera.main, _cityView.transform);
            InitializePathDrawing(
                flow.CurrentCity,
                flow.SelectedLevel,
                flow,
                _pointer,
                inputEnabled: false);
            flow.StartPlanning();
            _screenManager.ShowToast("AR unavailable. Continuing in 2D.", _screenManager.Theme.Amber);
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
            _screenManager.Haptics?.Trigger(HapticEvent.Launch);
        }

        private void HandlePathsChanged()
        {
            if (_drawer != null && _drawer.IsDrawing)
                _screenManager.Haptics?.Trigger(HapticEvent.Draw);
        }

        private void HandleSimEvent(SimEvent ev)
        {
            if (ev.Kind == SimEventKind.NearMissHazard || ev.Kind == SimEventKind.NearMissDrone)
            {
                _screenManager.Haptics?.Trigger(HapticEvent.NearMiss);
                _screenManager.ShowToast("Near miss!", _screenManager.Theme.Amber);
            }
            else if (ev.Kind == SimEventKind.BuildingCollision ||
                     ev.Kind == SimEventKind.NoFlyZone ||
                     ev.Kind == SimEventKind.DroneCollision)
            {
                _screenManager.Haptics?.Trigger(HapticEvent.Collision);
            }
        }

        private void HandlePlaybackCompleted(ScoreResult score)
        {
            GameFlow flow = _screenManager.GameFlow;
            if (flow.State != GameState.Simulating) return;

            flow.CompleteSimulation(
                _playback.LastResults,
                _playback.LastNearMissCount,
                _playback.LastCongestionIndex);

            _screenManager.Haptics?.Trigger(
                score.AnyFailure ? HapticEvent.Fail : HapticEvent.Success);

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
            _arPlacementPrepared = false;
            if (_realMapCameraController != null) _realMapCameraController.Disable();
            if (_arPlacement != null) _arPlacement.CancelPlacement();
            if (_arBootstrap != null) _arBootstrap.StopSession();
            if (_drawer != null)
            {
                _drawer.SetRealMapMode(false, null);
                _drawer.SetInputEnabled(false);
            }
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
            if (_drawer != null)
                _drawer.OnPathsChanged -= HandlePathsChanged;
            if (_playback != null)
            {
                _playback.OnSimEvent -= HandleSimEvent;
                _playback.OnCompleted -= HandlePlaybackCompleted;
            }
            if (_arBootstrap != null)
                _arBootstrap.StopSession();
            DisposeScoreSource();
        }
    }
}
