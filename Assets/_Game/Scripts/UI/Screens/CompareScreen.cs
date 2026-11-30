using System.Collections.Generic;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI.Screens
{
    /// <summary>
    /// Compare screen: toggle You / A* route overlays on the city mini-map,
    /// side-by-side metrics table (L, T, N, E), and green/red delta chips.
    /// </summary>
    public sealed class CompareScreen : MonoBehaviour
    {
        [System.Serializable]
        public sealed class MetricRowWidgets
        {
            public TMP_Text PlayerLabel;
            public TMP_Text RefLabel;
            public Image DeltaChipBg;
            public TMP_Text DeltaChipLabel;
        }

        [SerializeField] private ScreenManager _manager;
        [SerializeField] private RawImage _overlayImage;
        [SerializeField] private BrutalButton _toggleYouButton;
        [SerializeField] private BrutalButton _toggleRefButton;
        [SerializeField] private MetricRowWidgets[] _rows; // 0:L, 1:T, 2:N, 3:E
        [SerializeField] private BrutalButton _backButton;

        private bool _showYou = true;
        private bool _showRef = true;
        private CityMapSnapshotRenderer _snapshotRenderer;

        public void Configure(
            ScreenManager manager,
            RawImage overlayImage,
            BrutalButton toggleYouButton,
            BrutalButton toggleRefButton,
            MetricRowWidgets[] rows,
            BrutalButton backButton)
        {
            _manager = manager;
            _overlayImage = overlayImage;
            _toggleYouButton = toggleYouButton;
            _toggleRefButton = toggleRefButton;
            _rows = rows;
            _backButton = backButton;
        }

        private void Awake()
        {
            if (_backButton != null)
                _backButton.OnClicked += () =>
                {
                    _manager.GameFlow.BackToResults();
                    _manager.Show(ScreenId.Results);
                };

            if (_toggleYouButton != null)
                _toggleYouButton.OnClicked += () =>
                {
                    _showYou = !_showYou;
                    RefreshOverlay();
                };

            if (_toggleRefButton != null)
                _toggleRefButton.OnClicked += () =>
                {
                    _showRef = !_showRef;
                    RefreshOverlay();
                };
        }

        private void OnEnable()
        {
            _showYou = true;
            _showRef = true;
            RefreshMetrics();
            RefreshOverlay();
        }

        private void RefreshMetrics()
        {
            if (_manager == null || _manager.GameFlow == null) return;
            GameFlow flow = _manager.GameFlow;
            ScoreResult score = flow.LastScore;
            ReferenceMetrics refs = flow.ReferenceMetrics;
            if (score == null || refs == null || score.Drones.Length == 0) return;

            float sumL = 0f, sumT = 0f, sumN = 0f, sumE = 0f;
            float refL = 0f, refT = 0f, refN = 0f, refE = 0f;

            for (int i = 0; i < score.Drones.Length; i++)
            {
                DroneScore d = score.Drones[i];
                DroneReferenceMetrics r = refs[i];
                sumL += d.RatioLength * r.Length;
                sumT += d.RatioTime * r.Time;
                sumN += d.RatioTurns * (r.Turns + 1f) - 1f;
                sumE += d.RatioEnergy * r.Energy;

                refL += r.Length;
                refT += r.Time;
                refN += r.Turns;
                refE += r.Energy;
            }

            SetRow(0, "L", sumL, refL, "0.0");
            SetRow(1, "T", sumT, refT, "0.0s");
            SetRow(2, "N", sumN, refN, "0");
            SetRow(3, "E", sumE, refE, "0.0");
        }

        private void SetRow(int idx, string code, float playerVal, float refVal, string fmt)
        {
            if (_rows == null || idx >= _rows.Length || _rows[idx] == null) return;
            MetricRowWidgets row = _rows[idx];
            ThemeConfig theme = _manager.Theme;

            if (row.PlayerLabel != null) row.PlayerLabel.text = $"{code}: {playerVal.ToString(fmt)}";
            if (row.RefLabel != null) row.RefLabel.text = $"{code}*: {refVal.ToString(fmt)}";

            float delta = playerVal - refVal;
            bool playerWon = delta <= 1e-3f;
            if (row.DeltaChipBg != null && theme != null)
                row.DeltaChipBg.color = playerWon ? theme.Green : theme.Red;

            if (row.DeltaChipLabel != null)
            {
                string sign = delta > 0f ? "+" : "";
                row.DeltaChipLabel.text = $"{sign}{delta.ToString(fmt)}";
                if (theme != null)
                    row.DeltaChipLabel.color = playerWon ? theme.Ink : theme.Cream;
            }
        }

        private void RefreshOverlay()
        {
            if (_toggleYouButton != null)
                _toggleYouButton.SetText(_showYou ? "YOU: ON" : "YOU: OFF");
            if (_toggleRefButton != null)
                _toggleRefButton.SetText(_showRef ? "A*: ON" : "A*: OFF");

            if (_overlayImage == null || _manager == null || _manager.GameFlow == null) return;
            CityData city = _manager.GameFlow.CurrentCity;
            if (city == null) return;

            if (_snapshotRenderer == null) _snapshotRenderer = new CityMapSnapshotRenderer();
            _overlayImage.texture = _snapshotRenderer.Render(
                city,
                512,
                _manager.GameFlow.CurrentWeather.WindStrength,
                _showYou ? _manager.GameFlow.DrawnPaths : null,
                _showRef ? _manager.GameFlow.ReferenceMetrics : null);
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
