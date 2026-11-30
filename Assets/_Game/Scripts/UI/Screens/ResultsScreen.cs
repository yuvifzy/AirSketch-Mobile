using AirSketch.App;
using AirSketch.Sim.Scoring;
using AirSketch.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI.Screens
{
    /// <summary>
    /// Results screen: sequential animated stars, big efficiency readout,
    /// per-term breakdown bars with weight stickers, HintTextTable tip,
    /// NEW BEST sticker, and Retry / Next / Compare buttons.
    /// </summary>
    public sealed class ResultsScreen : MonoBehaviour
    {
        [System.Serializable]
        public sealed class BreakdownBarRow
        {
            public Image FillImage;
            public TMP_Text ValueLabel;
            public Sticker WeightSticker;
        }

        [SerializeField] private ScreenManager _manager;
        [SerializeField] private TMP_Text _efficiencyLabel;
        [SerializeField] private Sticker _newBestSticker;
        [SerializeField] private Image[] _starImages;
        [SerializeField] private RectTransform[] _starRects;
        [SerializeField] private Sprite _starFilledSprite;
        [SerializeField] private Sprite _starEmptySprite;
        [SerializeField] private BreakdownBarRow[] _bars; // 0:Length, 1:Time, 2:Turns, 3:Energy, 4:Safety
        [SerializeField] private TMP_Text _hintLabel;
        [SerializeField] private BrutalButton _retryButton;
        [SerializeField] private BrutalButton _nextButton;
        [SerializeField] private BrutalButton _compareButton;
        [SerializeField] private RawImage _miniMapImage;

        private CityMapSnapshotRenderer _snapshotRenderer;
        private TweenTimer[] _starTweens;
        private float[] _starDelays;
        private bool[] _starLit;
        private int _earnedStars;

        public void Configure(
            ScreenManager manager,
            TMP_Text efficiencyLabel,
            Sticker newBestSticker,
            Image[] starImages,
            RectTransform[] starRects,
            Sprite starFilledSprite,
            Sprite starEmptySprite,
            BreakdownBarRow[] bars,
            TMP_Text hintLabel,
            BrutalButton retryButton,
            BrutalButton nextButton,
            BrutalButton compareButton,
            RawImage miniMapImage = null)
        {
            _manager = manager;
            _efficiencyLabel = efficiencyLabel;
            _newBestSticker = newBestSticker;
            _starImages = starImages;
            _starRects = starRects;
            _starFilledSprite = starFilledSprite;
            _starEmptySprite = starEmptySprite;
            _bars = bars;
            _hintLabel = hintLabel;
            _retryButton = retryButton;
            _nextButton = nextButton;
            _compareButton = compareButton;
            _miniMapImage = miniMapImage;
        }

        private void Awake()
        {
            _starTweens = new TweenTimer[3];
            _starDelays = new float[3];
            _starLit = new bool[3];

            if (_retryButton != null)
                _retryButton.OnClicked += () =>
                {
                    _manager.GameFlow.RetryLevel();
                    _manager.ShowToast("Retry ready");
                };

            if (_nextButton != null)
                _nextButton.OnClicked += OnNextClicked;

            if (_compareButton != null)
                _compareButton.OnClicked += () =>
                {
                    _manager.GameFlow.OpenCompare();
                    _manager.Show(ScreenId.Compare);
                };
        }

        private void OnEnable()
        {
            Refresh();
        }

        public void Refresh(bool isNewBest = false)
        {
            if (_manager == null || _manager.GameFlow == null) return;
            ScoreResult score = _manager.GameFlow.LastScore;
            if (score == null) return;

            ThemeConfig theme = _manager.Theme;

            if (_efficiencyLabel != null)
                _efficiencyLabel.SetText("{0:0.0}%", score.Efficiency);

            if (_miniMapImage != null && _manager.GameFlow.CurrentCity != null)
            {
                if (_snapshotRenderer == null) _snapshotRenderer = new CityMapSnapshotRenderer();
                _miniMapImage.texture = _snapshotRenderer.Render(
                    _manager.GameFlow.CurrentCity,
                    384,
                    _manager.GameFlow.CurrentWeather.WindStrength,
                    _manager.GameFlow.DrawnPaths);
            }

            if (_newBestSticker != null)
            {
                bool showBest = isNewBest || (!score.AnyFailure && IsBestForLevel(score));
                _newBestSticker.gameObject.SetActive(showBest);
            }

            _earnedStars = score.Stars;
            for (int i = 0; i < 3; i++)
            {
                _starLit[i] = false;
                _starDelays[i] = 0.12f * i;
                if (_starRects != null && i < _starRects.Length && _starRects[i] != null)
                    _starRects[i].localScale = i < _earnedStars ? Vector3.zero : Vector3.one * 0.85f;
                if (_starImages != null && i < _starImages.Length && _starImages[i] != null && theme != null)
                {
                    if (_starEmptySprite != null) _starImages[i].sprite = _starEmptySprite;
                    _starImages[i].color = Color.white;
                }
            }

            ScoreBreakdown b = score.Breakdown;
            SetBar(0, b.LengthPercent, "LENGTH", 40);
            SetBar(1, b.TimePercent, "TIME", 20);
            SetBar(2, b.TurnsPercent, "TURNS", 15);
            SetBar(3, b.EnergyPercent, "ENERGY", 25);
            SetBar(4, b.SafetyPercent, "SAFETY", 0);

            if (_hintLabel != null)
                _hintLabel.text = HintTextTable.Format(_manager.GameFlow.LastHint);

            if (_nextButton != null && _manager.GameFlow.SelectedLevel != null)
            {
                int nextId = _manager.GameFlow.SelectedLevel.Id + 1;
                _nextButton.SetInteractable(_manager.GameFlow.SaveData.IsLevelUnlocked(nextId));
            }
        }

        private bool IsBestForLevel(ScoreResult score)
        {
            LevelDef lvl = _manager.GameFlow.SelectedLevel;
            if (lvl == null) return false;
            if (_manager.GameFlow.SaveData.Levels.TryGetValue(lvl.Id, out LevelProgress p))
                return score.Efficiency >= p.BestEfficiency && score.Efficiency > 0f;
            return false;
        }

        private void SetBar(int idx, float pct, string name, int weightPct)
        {
            if (_bars == null || idx >= _bars.Length || _bars[idx] == null) return;
            BreakdownBarRow row = _bars[idx];
            if (row.FillImage != null)
                row.FillImage.fillAmount = Mathf.Clamp01(pct / 200f);
            if (row.ValueLabel != null)
                row.ValueLabel.text = $"{name}: {pct:0}%";
            if (row.WeightSticker != null)
                row.WeightSticker.SetText(weightPct > 0 ? $"W:{weightPct}%" : "PENALTY");
        }

        private void OnNextClicked()
        {
            LevelDef cur = _manager.GameFlow.SelectedLevel;
            if (cur == null) return;
            int nextId = cur.Id + 1;
            if (!_manager.GameFlow.SaveData.IsLevelUnlocked(nextId)) return;

            _manager.GameFlow.SelectLevel(nextId, _manager.GameFlow.UseArMode);
            _manager.Show(ScreenId.Briefing);
        }

        private void Update()
        {
            if (_starTweens == null || _starRects == null) return;
            float dt = Time.unscaledDeltaTime;
            ThemeConfig theme = _manager != null ? _manager.Theme : null;

            for (int i = 0; i < 3; i++)
            {
                if (i >= _earnedStars) continue;

                if (!_starLit[i])
                {
                    _starDelays[i] -= dt;
                    if (_starDelays[i] <= 0f)
                    {
                        _starLit[i] = true;
                        _starTweens[i].Start(0.25f, TweenTimer.EaseOutBack);
                        if (_starImages != null && i < _starImages.Length && _starImages[i] != null && theme != null)
                        {
                            if (_starFilledSprite != null) _starImages[i].sprite = _starFilledSprite;
                            _starImages[i].color = theme.Amber;
                        }
                    }
                }
                else if (_starTweens[i].IsActive && i < _starRects.Length && _starRects[i] != null)
                {
                    _starTweens[i].Step(dt, out float t);
                    _starRects[i].localScale = Vector3.LerpUnclamped(Vector3.zero, Vector3.one, t);
                }
            }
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
