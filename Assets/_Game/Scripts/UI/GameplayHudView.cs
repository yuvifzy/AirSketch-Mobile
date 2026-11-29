using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using AirSketch.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI
{
    /// <summary>
    /// Real Gameplay HUD replacing temporary OnGUI buttons (Blueprint §10.3).
    /// Zero per-frame allocations, no LINQ.
    /// </summary>
    public sealed class GameplayHudView : MonoBehaviour
    {
        [SerializeField] private ThemeConfig _theme;
        [SerializeField] private EfficiencyGauge _gauge;
        [SerializeField] private Sticker _weatherSticker;
        [SerializeField] private RectTransform _windArrow;
        [SerializeField] private Image[] _batteryFills;
        [SerializeField] private GameObject[] _batteryRoots;
        [SerializeField] private BrutalButton[] _droneChips;
        [SerializeField] private GameObject _delayPanel;
        [SerializeField] private Slider _delaySlider;
        [SerializeField] private TMP_Text _delayLabel;
        [SerializeField] private BrutalButton _backButton;
        [SerializeField] private BrutalButton _undoButton;
        [SerializeField] private BrutalButton _clearButton;
        [SerializeField] private BrutalButton _launchButton;
        [SerializeField] private BrutalButton _speed1xButton;
        [SerializeField] private BrutalButton _speed2xButton;
        [SerializeField] private BrutalButton _skipButton;

        private PathDrawingController _drawer;
        private SimulationPlayback _playback;
        private IScoreSource _scoreSource;
        private float[] _launchDelays;
        private bool _wired;

        public event System.Action OnBackClicked;

        public void Configure(
            ThemeConfig theme,
            EfficiencyGauge gauge,
            Sticker weatherSticker,
            RectTransform windArrow,
            Image[] batteryFills,
            GameObject[] batteryRoots,
            BrutalButton[] droneChips,
            GameObject delayPanel,
            Slider delaySlider,
            TMP_Text delayLabel,
            BrutalButton backButton,
            BrutalButton undoButton,
            BrutalButton clearButton,
            BrutalButton launchButton,
            BrutalButton speed1xButton,
            BrutalButton speed2xButton,
            BrutalButton skipButton)
        {
            _theme = theme;
            _gauge = gauge;
            _weatherSticker = weatherSticker;
            _windArrow = windArrow;
            _batteryFills = batteryFills;
            _batteryRoots = batteryRoots;
            _droneChips = droneChips;
            _delayPanel = delayPanel;
            _delaySlider = delaySlider;
            _delayLabel = delayLabel;
            _backButton = backButton;
            _undoButton = undoButton;
            _clearButton = clearButton;
            _launchButton = launchButton;
            _speed1xButton = speed1xButton;
            _speed2xButton = speed2xButton;
            _skipButton = skipButton;
        }

        public void Bind(
            CityData city,
            string weatherName,
            PathDrawingController drawer,
            SimulationPlayback playback,
            IScoreSource scoreSource,
            float[] launchDelays)
        {
            if (_drawer != null) _drawer.OnPathsChanged -= RefreshPlanningState;
            if (_playback != null) _playback.OnCompleted -= OnPlaybackCompleted;

            _drawer = drawer;
            _playback = playback;
            _scoreSource = scoreSource;
            _launchDelays = launchDelays;

            int droneCount = city.Drones != null ? city.Drones.Count : 0;

            if (_weatherSticker != null)
                _weatherSticker.SetText(weatherName.ToUpperInvariant());

            if (_windArrow != null)
            {
                float deg = Mathf.Atan2(city.WindDirection.Y, city.WindDirection.X) * Mathf.Rad2Deg;
                _windArrow.localRotation = Quaternion.Euler(0f, 0f, deg);
                _windArrow.gameObject.SetActive(city.WindStrength > 0f);
            }

            if (_batteryRoots != null)
            {
                for (int i = 0; i < _batteryRoots.Length; i++)
                {
                    if (_batteryRoots[i] != null)
                        _batteryRoots[i].SetActive(i < droneCount);
                }
            }

            if (_droneChips != null)
            {
                for (int i = 0; i < _droneChips.Length; i++)
                {
                    if (_droneChips[i] != null)
                        _droneChips[i].gameObject.SetActive(droneCount > 1 && i < droneCount);
                }
            }

            if (_delayPanel != null)
                _delayPanel.SetActive(droneCount > 1);

            WireButtonsOnce();
            _drawer.OnPathsChanged += RefreshPlanningState;
            _playback.OnCompleted += OnPlaybackCompleted;

            RefreshPlanningState();
            SetPlaybackControls(false);
        }

        public void SetPlaybackControls(bool running)
        {
            if (_backButton != null) _backButton.SetInteractable(!running);
            if (_undoButton != null) _undoButton.SetInteractable(!running);
            if (_clearButton != null) _clearButton.SetInteractable(!running);
            if (_launchButton != null) _launchButton.SetInteractable(!running && _drawer != null && _drawer.AreAllPathsValid());
            if (_speed1xButton != null) _speed1xButton.gameObject.SetActive(running);
            if (_speed2xButton != null) _speed2xButton.gameObject.SetActive(running);
            if (_skipButton != null) _skipButton.gameObject.SetActive(running);
        }

        private void WireButtonsOnce()
        {
            if (_wired) return;
            _wired = true;

            if (_backButton != null) _backButton.OnClicked += () => OnBackClicked?.Invoke();
            if (_undoButton != null) _undoButton.OnClicked += () => _drawer?.Undo();
            if (_clearButton != null) _clearButton.OnClicked += () => _drawer?.ClearSelected();
            if (_launchButton != null) _launchButton.OnClicked += OnLaunchClicked;
            if (_speed1xButton != null) _speed1xButton.OnClicked += () => _playback?.SetSpeed(1f);
            if (_speed2xButton != null) _speed2xButton.OnClicked += () => _playback?.SetSpeed(2f);
            if (_skipButton != null) _skipButton.OnClicked += () => _playback?.Skip();

            if (_droneChips != null)
            {
                for (int i = 0; i < _droneChips.Length; i++)
                {
                    int idx = i;
                    if (_droneChips[i] != null)
                        _droneChips[i].OnClicked += () =>
                        {
                            _drawer?.SelectDrone(idx);
                            RefreshDelaySlider();
                        };
                }
            }

            if (_delaySlider != null)
                _delaySlider.onValueChanged.AddListener(OnDelayChanged);
        }

        private void OnDelayChanged(float val)
        {
            if (_drawer == null || _launchDelays == null) return;
            int idx = _drawer.SelectedDroneIndex;
            if (idx >= 0 && idx < _launchDelays.Length)
                _launchDelays[idx] = val;
            if (_delayLabel != null)
                _delayLabel.SetText("Delay D{0}: {1:0.0}s", idx + 1, val);
        }

        private void RefreshDelaySlider()
        {
            if (_delaySlider == null || _drawer == null || _launchDelays == null) return;
            int idx = _drawer.SelectedDroneIndex;
            if (idx >= 0 && idx < _launchDelays.Length)
            {
                _delaySlider.SetValueWithoutNotify(_launchDelays[idx]);
                if (_delayLabel != null)
                    _delayLabel.SetText("Delay D{0}: {1:0.0}s", idx + 1, _launchDelays[idx]);
            }
        }

        private void RefreshPlanningState()
        {
            if (_drawer == null) return;

            if (_launchButton != null)
                _launchButton.SetInteractable(_drawer.AreAllPathsValid() && (_playback == null || !_playback.IsRunning));

            if (_batteryFills != null)
            {
                for (int i = 0; i < _batteryFills.Length && i < _drawer.DroneCount; i++)
                {
                    if (_batteryFills[i] != null)
                        _batteryFills[i].fillAmount = _drawer.GetBatteryRemaining(i);
                }
            }

            if (_gauge != null && _scoreSource != null)
            {
                if (_scoreSource.TryEstimateScore(_drawer.GetPaths(), _launchDelays, out float eff, out _))
                    _gauge.SetEfficiency(eff);
                else
                    _gauge.SetEfficiency(0f);
            }

            RefreshDelaySlider();
        }

        private void OnLaunchClicked()
        {
            if (_drawer == null || _playback == null || !_drawer.AreAllPathsValid()) return;
            SetPlaybackControls(true);
            _drawer.SetInputEnabled(false);
        }

        private void OnPlaybackCompleted(ScoreResult score)
        {
            SetPlaybackControls(false);
            if (_gauge != null)
                _gauge.SetEfficiency(score.Efficiency);
        }

        private void OnDestroy()
        {
            if (_drawer != null) _drawer.OnPathsChanged -= RefreshPlanningState;
            if (_playback != null) _playback.OnCompleted -= OnPlaybackCompleted;
        }
    }
}
