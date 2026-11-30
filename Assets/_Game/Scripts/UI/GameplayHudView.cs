using System.Collections.Generic;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Scoring;
using AirSketch.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI
{
    /// <summary>
    /// Responsive Gameplay HUD (Blueprint §10.3):
    /// slim top bar (Back, level name, weather), gauge card (semicircle gauge,
    /// status sticker, segmented battery rows), and bottom control dock
    /// (Undo/Clear + Launch, or 1x/2x/Skip segmented control during simulation).
    /// Zero per-frame allocations, no LINQ.
    /// </summary>
    public sealed class GameplayHudView : MonoBehaviour
    {
        [SerializeField] private ThemeConfig _theme;
        [SerializeField] private BrutalButton _backButton;
        [SerializeField] private TMP_Text _levelNameLabel;
        [SerializeField] private EfficiencyGauge _gauge;
        [SerializeField] private Sticker _weatherSticker;
        [SerializeField] private RectTransform _windArrow;
        [SerializeField] private Sticker _statusSticker;
        [SerializeField] private Image _statusIcon;
        [SerializeField] private Sprite _statusOkSprite;
        [SerializeField] private Sprite _statusWarnSprite;
        [SerializeField] private SegmentedBatteryRow[] _batteryRows;
        [SerializeField] private Image[] _batteryFills;
        [SerializeField] private GameObject[] _batteryRoots;
        [SerializeField] private BrutalButton[] _droneChips;
        [SerializeField] private GameObject _delayPanel;
        [SerializeField] private Slider _delaySlider;
        [SerializeField] private TMP_Text _delayLabel;
        [SerializeField] private GameObject _planningDockGroup;
        [SerializeField] private GameObject _playbackSegmentedGroup;
        [SerializeField] private BrutalButton _undoButton;
        [SerializeField] private BrutalButton _clearButton;
        [SerializeField] private BrutalButton _launchButton;
        [SerializeField] private BrutalButton _speed1xButton;
        [SerializeField] private BrutalButton _speed2xButton;
        [SerializeField] private BrutalButton _skipButton;
        [SerializeField] private BrutalButton _viewResultsButton;

        private PathDrawingController _drawer;
        private SimulationPlayback _playback;
        private IScoreSource _scoreSource;
        private float[] _launchDelays;
        private bool _wired;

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
            BrutalButton undoButton,
            BrutalButton clearButton,
            BrutalButton launchButton,
            BrutalButton speed1xButton,
            BrutalButton speed2xButton,
            BrutalButton skipButton,
            BrutalButton backButton = null,
            TMP_Text levelNameLabel = null,
            Sticker statusSticker = null,
            Image statusIcon = null,
            Sprite statusOkSprite = null,
            Sprite statusWarnSprite = null,
            SegmentedBatteryRow[] batteryRows = null,
            GameObject planningDockGroup = null,
            GameObject playbackSegmentedGroup = null,
            BrutalButton viewResultsButton = null)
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
            _undoButton = undoButton;
            _clearButton = clearButton;
            _launchButton = launchButton;
            _speed1xButton = speed1xButton;
            _speed2xButton = speed2xButton;
            _skipButton = skipButton;
            _backButton = backButton;
            _levelNameLabel = levelNameLabel;
            _statusSticker = statusSticker;
            _statusIcon = statusIcon;
            _statusOkSprite = statusOkSprite;
            _statusWarnSprite = statusWarnSprite;
            _batteryRows = batteryRows;
            _planningDockGroup = planningDockGroup;
            _playbackSegmentedGroup = playbackSegmentedGroup;
            _viewResultsButton = viewResultsButton;
        }

        public void Bind(
            CityData city,
            string weatherName,
            PathDrawingController drawer,
            SimulationPlayback playback,
            IScoreSource scoreSource,
            float[] launchDelays,
            string levelTitle = null)
        {
            if (_drawer != null) _drawer.OnPathsChanged -= RefreshPlanningState;
            if (_playback != null) _playback.OnCompleted -= OnPlaybackCompleted;

            _drawer = drawer;
            _playback = playback;
            _scoreSource = scoreSource;
            _launchDelays = launchDelays;

            int droneCount = city.Drones != null ? city.Drones.Count : 0;

            if (_levelNameLabel != null && !string.IsNullOrEmpty(levelTitle))
                _levelNameLabel.text = levelTitle;

            if (_weatherSticker != null)
                _weatherSticker.SetText($"WEATHER: {weatherName.ToUpperInvariant()}");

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

            if (_planningDockGroup != null) _planningDockGroup.SetActive(!running);
            if (_playbackSegmentedGroup != null) _playbackSegmentedGroup.SetActive(running);

            if (_speed1xButton != null) _speed1xButton.gameObject.SetActive(running);
            if (_speed2xButton != null) _speed2xButton.gameObject.SetActive(running);
            if (_skipButton != null) _skipButton.gameObject.SetActive(running);
            if (_viewResultsButton != null) _viewResultsButton.gameObject.SetActive(false);
        }

        public void SetResultsFallbackVisible(bool visible)
        {
            if (_viewResultsButton == null) return;

            _viewResultsButton.gameObject.SetActive(visible);
            if (visible)
            {
                if (_planningDockGroup != null) _planningDockGroup.SetActive(false);
                if (_playbackSegmentedGroup != null) _playbackSegmentedGroup.SetActive(false);
            }
        }

        private void WireButtonsOnce()
        {
            if (_wired) return;
            _wired = true;

            if (_backButton != null) _backButton.OnClicked += OnBackClicked;
            if (_undoButton != null) _undoButton.OnClicked += () => _drawer?.Undo();
            if (_clearButton != null) _clearButton.OnClicked += () => _drawer?.ClearSelected();
            if (_launchButton != null) _launchButton.OnClicked += OnLaunchClicked;
            if (_speed1xButton != null) _speed1xButton.OnClicked += () => _playback?.SetSpeed(1f);
            if (_speed2xButton != null) _speed2xButton.OnClicked += () => _playback?.SetSpeed(2f);
            if (_skipButton != null) _skipButton.OnClicked += () => _playback?.Skip();
            if (_viewResultsButton != null) _viewResultsButton.OnClicked += OnViewResultsClicked;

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

        private void OnBackClicked()
        {
            var manager = GetComponentInParent<ScreenManager>();
            if (manager == null || manager.GameFlow == null) return;
            if (manager.GameFlow.State == GameState.Simulating) return;

            manager.GameFlow.ReturnToMenu();
            manager.Show(ScreenId.LevelSelect);
        }

        private void OnViewResultsClicked()
        {
            ScreenManager manager = GetComponentInParent<ScreenManager>();
            if (manager == null || manager.GameFlow == null ||
                manager.GameFlow.State != GameState.Results || manager.GameFlow.LastScore == null)
                return;

            try
            {
                manager.Show(ScreenId.Results);
                if (manager.IsScreenVisible(ScreenId.Results))
                    SetResultsFallbackVisible(false);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }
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

            if (_batteryRows != null)
            {
                for (int i = 0; i < _batteryRows.Length && i < _drawer.DroneCount; i++)
                {
                    if (_batteryRows[i] != null)
                        _batteryRows[i].SetFraction(_drawer.GetBatteryRemaining(i));
                }
            }
            else if (_batteryFills != null)
            {
                for (int i = 0; i < _batteryFills.Length && i < _drawer.DroneCount; i++)
                {
                    if (_batteryFills[i] != null)
                        _batteryFills[i].fillAmount = _drawer.GetBatteryRemaining(i);
                }
            }

            RefreshStatusSticker();

            if (_gauge != null && _scoreSource != null)
            {
                if (_scoreSource.TryEstimateScore(_drawer.GetPaths(), _launchDelays, out float eff, out _))
                    _gauge.SetEfficiency(eff);
                else
                    _gauge.SetEfficiency(0f);
            }

            RefreshDelaySlider();
        }

        private void RefreshStatusSticker()
        {
            if (_statusSticker == null || _drawer == null) return;

            bool hasCollision = false;
            bool hasZone = false;
            bool hasNearMiss = false;
            bool hasLowBatt = false;

            LiveFeedback fb = _drawer.CurrentFeedback;
            if (fb != null)
            {
                IReadOnlyList<WarningPoint> warnings = fb.Warnings;
                for (int i = 0; i < warnings.Count; i++)
                {
                    switch (warnings[i].Kind)
                    {
                        case WarningKind.Collision: hasCollision = true; break;
                        case WarningKind.ZoneEdge: hasZone = true; break;
                        case WarningKind.NearMiss: hasNearMiss = true; break;
                        case WarningKind.LowBattery: hasLowBatt = true; break;
                    }
                }
            }

            Color green = _theme != null ? _theme.Green : new Color32(0x2E, 0xD4, 0x7A, 0xFF);
            Color amber = _theme != null ? _theme.Amber : new Color32(0xFF, 0xB0, 0x20, 0xFF);
            Color red   = _theme != null ? _theme.Red   : new Color32(0xFF, 0x4D, 0x4D, 0xFF);
            Color ink   = _theme != null ? _theme.Ink   : new Color32(0x11, 0x11, 0x11, 0xFF);

            if (hasCollision)
            {
                _statusSticker.SetText("COLLISION!");
                _statusSticker.ApplyTheme(_theme, red, _theme != null ? _theme.Cream : Color.white);
                SetStatusIcon(_statusWarnSprite, _theme != null ? _theme.Cream : Color.white);
            }
            else if (hasZone)
            {
                _statusSticker.SetText("WARNING: ZONE");
                _statusSticker.ApplyTheme(_theme, red, _theme != null ? _theme.Cream : Color.white);
                SetStatusIcon(_statusWarnSprite, _theme != null ? _theme.Cream : Color.white);
            }
            else if (hasNearMiss)
            {
                _statusSticker.SetText("TOO CLOSE");
                _statusSticker.ApplyTheme(_theme, amber, ink);
                SetStatusIcon(_statusWarnSprite, ink);
            }
            else if (hasLowBatt)
            {
                _statusSticker.SetText("LOW BATTERY");
                _statusSticker.ApplyTheme(_theme, amber, ink);
                SetStatusIcon(_statusWarnSprite, ink);
            }
            else
            {
                _statusSticker.SetText("PATH CLEAR");
                _statusSticker.ApplyTheme(_theme, green, ink);
                SetStatusIcon(_statusOkSprite, ink);
            }
        }

        private void SetStatusIcon(Sprite sprite, Color color)
        {
            if (_statusIcon == null) return;
            _statusIcon.sprite = sprite;
            _statusIcon.color = color;
            _statusIcon.enabled = sprite != null;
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
