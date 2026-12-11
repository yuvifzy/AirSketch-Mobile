using System.Threading.Tasks;
using AirSketch.App;
using AirSketch.Platform;
using AirSketch.Sim.City;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI.Screens
{
    /// <summary>
    /// Level briefing screen: city mini-map, weather sticker, battery margin,
    /// AR/2D mode toggle (AR disabled with explanation for now), and Start button.
    /// </summary>
    public sealed class BriefingScreen : MonoBehaviour
    {
        [SerializeField] private ScreenManager _manager;
        [SerializeField] private TMP_Text _titleLabel;
        [SerializeField] private RawImage _miniMapImage;
        [SerializeField] private Sticker _weatherSticker;
        [SerializeField] private Sticker _batterySticker;
        [SerializeField] private BrutalButton _mode2DButton;
        [SerializeField] private BrutalButton _modeArButton;
        [SerializeField] private TMP_Text _arNoteLabel;
        [SerializeField] private BrutalButton _startButton;
        [SerializeField] private BrutalButton _backButton;
        [SerializeField] private ARBootstrap _arBootstrap;

        private CityMapSnapshotRenderer _snapshotRenderer;
        private float _lastStartClickTime = -10f;
        private readonly PhysicsConfig _realMapPhysics = new PhysicsConfig();
        private int _preparedLevelId;
        private RealMapLoadResult _preparedRealMap;
        private Task<ReferenceMetrics> _refTask;
        private bool _waitingForRoute;

        public void Configure(
            ScreenManager manager,
            TMP_Text titleLabel,
            RawImage miniMapImage,
            Sticker weatherSticker,
            Sticker batterySticker,
            BrutalButton mode2DButton,
            BrutalButton modeArButton,
            TMP_Text arNoteLabel,
            BrutalButton startButton,
            BrutalButton backButton,
            ARBootstrap arBootstrap)
        {
            _manager = manager;
            _titleLabel = titleLabel;
            _miniMapImage = miniMapImage;
            _weatherSticker = weatherSticker;
            _batterySticker = batterySticker;
            _mode2DButton = mode2DButton;
            _modeArButton = modeArButton;
            _arNoteLabel = arNoteLabel;
            _startButton = startButton;
            _backButton = backButton;
            _arBootstrap = arBootstrap;
        }

        private void OnEnable()
        {
            if (_backButton != null) _backButton.OnClicked += OnBackClicked;
            if (_modeArButton != null) _modeArButton.OnClicked += OnArClicked;
            if (_mode2DButton != null) _mode2DButton.OnClicked += On2DClicked;
            if (_startButton != null) _startButton.OnClicked += OnStartClicked;
            if (_arBootstrap != null) _arBootstrap.AvailabilityChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            if (_backButton != null) _backButton.OnClicked -= OnBackClicked;
            if (_modeArButton != null) _modeArButton.OnClicked -= OnArClicked;
            if (_mode2DButton != null) _mode2DButton.OnClicked -= On2DClicked;
            if (_startButton != null) _startButton.OnClicked -= OnStartClicked;
            if (_arBootstrap != null) _arBootstrap.AvailabilityChanged -= Refresh;
        }

        public void Refresh()
        {
            if (_manager == null || _manager.GameFlow == null) return;
            LevelDef def = _manager.GameFlow.SelectedLevel;
            if (def == null) return;

            if (_titleLabel != null)
                _titleLabel.text = $"{def.Id}. {def.Name} ({def.Drones} Drone{(def.Drones > 1 ? "s" : "")})";

            if (_weatherSticker != null)
                _weatherSticker.SetText($"WEATHER: {def.Weather.ToUpperInvariant()}");

            if (_batterySticker != null)
                _batterySticker.SetText($"BATTERY: {def.BatteryMargin:0.0}x");

            bool arAvailable = _arBootstrap != null && _arBootstrap.IsArAvailable;
            bool useArMode = _manager.GameFlow.UseArMode;
            if (_arNoteLabel != null)
            {
                _arNoteLabel.text = _arBootstrap != null
                    ? _arBootstrap.AvailabilityMessage
                    : "AR is not configured. Choose 2D mode.";
                if (arAvailable && useArMode)
                    _arNoteLabel.text = "AR selected. Camera access will be requested when you start.";
                _arNoteLabel.color = arAvailable ? _manager.Theme.Ink : _manager.Theme.Red;
            }

            if (_mode2DButton != null)
            {
                _mode2DButton.SetInteractable(_manager.GameFlow.State == GameState.Briefing);
                _mode2DButton.SetText(useArMode ? "2D MODE" : "2D MODE [SELECTED]");
            }
            if (_modeArButton != null)
            {
                _modeArButton.SetInteractable(arAvailable && _manager.GameFlow.State == GameState.Briefing);
                _modeArButton.SetText(useArMode ? "AR MODE [SELECTED]" : "AR MODE");
            }

            if (_startButton != null)
                _startButton.SetInteractable(_manager.GameFlow.State == GameState.Briefing);

            _waitingForRoute = false;
            CityData previewCity;
            float wind;
            if (LevelLoader.IsRealMapLevel(def.Id))
            {
                if (_preparedRealMap == null || _preparedLevelId != def.Id)
                {
                    _preparedLevelId = def.Id;
                    _preparedRealMap = LevelLoader.LoadRealMap(def.Id, def.Drones, _realMapPhysics);
                    CityData realCity = _preparedRealMap.City;
                    PhysicsConfig.WeatherPreset realWeather = _preparedRealMap.Weather;
                    PhysicsConfig physics = _realMapPhysics;
                    float safetyMargin = LevelLoader.ToGenParams(def).SafetyMargin;
                    _refTask = Task.Run(() => ReferenceMetrics.Compute(realCity, physics, realWeather, safetyMargin));
                }
                previewCity = _preparedRealMap.City;
                wind = _preparedRealMap.Weather.WindStrength;
            }
            else
            {
                _preparedRealMap = null;
                _refTask = null;
                GenParams gp = LevelLoader.ToGenParams(def);
                previewCity = CityGenerator.Generate(gp, def.Seed);
                wind = PhysicsConfig.GetPreset(string.IsNullOrEmpty(def.Weather) ? "clear" : def.Weather).WindStrength;
            }

            if (_miniMapImage != null)
            {
                if (_snapshotRenderer == null) _snapshotRenderer = new CityMapSnapshotRenderer();
                _miniMapImage.texture = _snapshotRenderer.Render(previewCity, 512, wind);
            }
        }

        private void OnBackClicked()
        {
            _manager.GameFlow.ReturnToMenu();
            _manager.Show(ScreenId.LevelSelect);
        }

        private void OnArClicked()
        {
            if (_arBootstrap == null || !_arBootstrap.IsArAvailable)
            {
                _manager.ShowToast(
                    _arBootstrap != null ? _arBootstrap.AvailabilityMessage : "AR is not configured.");
                return;
            }

            _manager.GameFlow.SetArMode(true);
            Refresh();
        }

        private void On2DClicked()
        {
            _manager.GameFlow.SetArMode(false);
            Refresh();
            _manager.ShowToast("2D Top-Down mode selected.");
        }

        private void OnStartClicked()
        {
            if (_manager == null || _manager.GameFlow == null) return;
            if (_manager.GameFlow.State != GameState.Briefing) return;

            float now = Time.unscaledTime;
            if (now - _lastStartClickTime < 0.35f) return;
            _lastStartClickTime = now;

            if (_startButton != null) _startButton.SetInteractable(false);

            LevelDef def = _manager.GameFlow.SelectedLevel;
            if (def != null && LevelLoader.IsRealMapLevel(def.Id) && _refTask != null)
            {
                if (!_refTask.IsCompleted)
                {
                    _waitingForRoute = true;
                    _manager.ShowToast("Preparing route...", _manager.Theme.Amber);
                    return;
                }
                if (_refTask.IsCompletedSuccessfully)
                    _manager.GameFlow.SetPreparedRealMapData(def.Id, _preparedRealMap, _refTask.Result);
            }

            if (_manager.GameFlow.UseArMode)
            {
                if (_arBootstrap == null)
                {
                    HandleArStartCompleted(false, "AR is not configured. Continuing in 2D.");
                    return;
                }

                _arBootstrap.BeginSession(HandleArStartCompleted);
                return;
            }

            StartPlanning();
        }

        private void HandleArStartCompleted(bool started, string message)
        {
            if (_manager == null || _manager.GameFlow == null ||
                _manager.GameFlow.State != GameState.Briefing)
            {
                if (started && _arBootstrap != null)
                    _arBootstrap.StopSession();
                return;
            }

            if (!started)
            {
                _manager.GameFlow.SetArMode(false);
                if (_arNoteLabel != null)
                {
                    _arNoteLabel.text = message;
                    _arNoteLabel.color = _manager.Theme.Red;
                }
            }
            else
            {
                _manager.GameFlow.BeginARPlacement();
                _manager.ShowToast("Scan a flat surface to place the city.", _manager.Theme.Green);
                return;
            }

            StartPlanning();
        }

        private void StartPlanning()
        {
            bool useArMode = _manager.GameFlow.UseArMode;
            _manager.GameFlow.StartPlanning();
            _manager.ShowToast(
                $"Planning {_manager.GameFlow.SelectedLevel.Name} ({(useArMode ? "AR" : "2D")})",
                _manager.Theme.Green);
        }

        private void Update()
        {
            if (!_waitingForRoute || _refTask == null || !_refTask.IsCompleted)
                return;

            _waitingForRoute = false;
            if (_manager == null || _manager.GameFlow == null ||
                _manager.GameFlow.State != GameState.Briefing)
                return;

            LevelDef def = _manager.GameFlow.SelectedLevel;
            if (def != null && _refTask.IsCompletedSuccessfully)
                _manager.GameFlow.SetPreparedRealMapData(def.Id, _preparedRealMap, _refTask.Result);

            StartPlanning();
        }

        private void OnDestroy()
        {
            if (_snapshotRenderer != null)
            {
                _snapshotRenderer.Dispose();
                _snapshotRenderer = null;
            }
        }
    }
}
