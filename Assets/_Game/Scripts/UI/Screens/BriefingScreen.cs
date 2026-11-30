using AirSketch.App;
using AirSketch.Sim.City;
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

        private CityMapSnapshotRenderer _snapshotRenderer;
        private float _lastStartClickTime = -10f;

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
            BrutalButton backButton)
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
        }

        private void OnEnable()
        {
            if (_backButton != null) _backButton.OnClicked += OnBackClicked;
            if (_modeArButton != null) _modeArButton.OnClicked += OnArClicked;
            if (_mode2DButton != null) _mode2DButton.OnClicked += On2DClicked;
            if (_startButton != null) _startButton.OnClicked += OnStartClicked;
            Refresh();
        }

        private void OnDisable()
        {
            if (_backButton != null) _backButton.OnClicked -= OnBackClicked;
            if (_modeArButton != null) _modeArButton.OnClicked -= OnArClicked;
            if (_mode2DButton != null) _mode2DButton.OnClicked -= On2DClicked;
            if (_startButton != null) _startButton.OnClicked -= OnStartClicked;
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

            if (_arNoteLabel != null)
                _arNoteLabel.text = "AR mode unavailable (unsupported on this device) — using 2D mode.";

            if (_modeArButton != null)
                _modeArButton.SetInteractable(false);

            if (_startButton != null)
                _startButton.SetInteractable(_manager.GameFlow.State == GameState.Briefing);

            if (_miniMapImage != null)
            {
                GenParams gp = LevelLoader.ToGenParams(def);
                CityData previewCity = CityGenerator.Generate(gp, def.Seed);
                float wind = PhysicsConfig.GetPreset(string.IsNullOrEmpty(def.Weather) ? "clear" : def.Weather).WindStrength;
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
            _manager.ShowToast("AR is unsupported on this device.");
        }

        private void On2DClicked()
        {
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
            _manager.GameFlow.StartPlanning();
            _manager.ShowToast($"Planning {_manager.GameFlow.SelectedLevel.Name} (2D)", _manager.Theme.Green);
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
