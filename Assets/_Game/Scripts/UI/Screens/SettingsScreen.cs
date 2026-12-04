using AirSketch.App;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI.Screens
{
    public sealed class SettingsScreen : MonoBehaviour
    {
        [SerializeField] private ScreenManager _manager;
        [SerializeField] private BrutalButton _defaultModeButton;
        [SerializeField] private BrutalButton _scorerModeButton;
        [SerializeField] private BrutalButton _hapticsToggleButton;
        [SerializeField] private Slider _hapticsIntensitySlider;
        [SerializeField] private TMP_Text _hapticsValueLabel;
        [SerializeField] private BrutalButton _soundToggleButton;
        [SerializeField] private BrutalButton _resetProgressButton;
        [SerializeField] private BrutalButton _backButton;

        public void Configure(
            ScreenManager manager,
            BrutalButton defaultModeButton,
            BrutalButton hapticsToggleButton,
            Slider hapticsIntensitySlider,
            TMP_Text hapticsValueLabel,
            BrutalButton soundToggleButton,
            BrutalButton resetProgressButton,
            BrutalButton backButton,
            BrutalButton scorerModeButton)
        {
            _manager = manager;
            _defaultModeButton = defaultModeButton;
            _scorerModeButton = scorerModeButton;
            _hapticsToggleButton = hapticsToggleButton;
            _hapticsIntensitySlider = hapticsIntensitySlider;
            _hapticsValueLabel = hapticsValueLabel;
            _soundToggleButton = soundToggleButton;
            _resetProgressButton = resetProgressButton;
            _backButton = backButton;
        }

        private void Awake()
        {
            if (_backButton != null)
                _backButton.OnClicked += () =>
                {
                    Save();
                    _manager.Show(ScreenId.Home);
                };

            if (_defaultModeButton != null)
                _defaultModeButton.OnClicked += () =>
                    _manager.ShowToast("AR unsupported — default remains 2D");

            if (_scorerModeButton != null)
                _scorerModeButton.OnClicked += ToggleScorerMode;

            if (_hapticsToggleButton != null)
                _hapticsToggleButton.OnClicked += ToggleHaptics;

            if (_hapticsIntensitySlider != null)
                _hapticsIntensitySlider.onValueChanged.AddListener(OnIntensityChanged);

            if (_soundToggleButton != null)
                _soundToggleButton.OnClicked += ToggleSound;

            if (_resetProgressButton != null)
                _resetProgressButton.OnClicked += () =>
                {
                    _manager.ResetProgress();
                    Refresh();
                };
        }

        private void OnEnable()
        {
            Refresh();
        }

        public void Refresh()
        {
            if (_manager == null || _manager.GameFlow == null) return;
            UserSettings s = _manager.GameFlow.SaveData.Settings;
            s.DefaultArMode = false;
            _manager.ApplyHapticsSettings();

            if (_defaultModeButton != null)
                _defaultModeButton.SetText("DEFAULT MODE: 2D (AR UNSUPPORTED)");

            if (_scorerModeButton != null)
                _scorerModeButton.SetText(s.UseMlScorer ? "SCORER: ML" : "SCORER: EXACT");

            if (_hapticsToggleButton != null)
                _hapticsToggleButton.SetText(s.HapticsEnabled ? "HAPTICS: ON" : "HAPTICS: OFF");

            if (_hapticsIntensitySlider != null)
                _hapticsIntensitySlider.SetValueWithoutNotify(s.HapticsIntensity);

            if (_hapticsValueLabel != null)
                _hapticsValueLabel.text = $"Haptics Intensity: {Mathf.RoundToInt(s.HapticsIntensity * 100f)}%";

            if (_soundToggleButton != null)
                _soundToggleButton.SetText(s.SoundEnabled ? "SOUND: ON" : "SOUND: OFF");
        }

        private void ToggleHaptics()
        {
            UserSettings s = _manager.GameFlow.SaveData.Settings;
            s.HapticsEnabled = !s.HapticsEnabled;
            Save();
            Refresh();
        }

        private void ToggleScorerMode()
        {
            UserSettings s = _manager.GameFlow.SaveData.Settings;
            s.UseMlScorer = !s.UseMlScorer;
            Save();
            Refresh();
        }

        private void OnIntensityChanged(float val)
        {
            UserSettings s = _manager.GameFlow.SaveData.Settings;
            s.HapticsIntensity = val;
            Save();
            _manager.ApplyHapticsSettings();
            if (_hapticsValueLabel != null)
                _hapticsValueLabel.text = $"Haptics Intensity: {Mathf.RoundToInt(val * 100f)}%";
        }

        private void ToggleSound()
        {
            UserSettings s = _manager.GameFlow.SaveData.Settings;
            s.SoundEnabled = !s.SoundEnabled;
            Save();
            Refresh();
        }

        private void Save()
        {
            if (_manager != null && _manager.SaveService != null && _manager.GameFlow != null)
                _manager.SaveService.Save(_manager.GameFlow.SaveData);
        }
    }
}
